using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using BuildingBlocks.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace BuildingBlocks.EventBus;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    /// <summary>
    /// Example: amqp://guest:guest@rabbitmq:5672
    /// </summary>
    public string ConnectionString { get; init; } = default!;

    /// <summary>
    /// Topic exchange name for integration events.
    /// </summary>
    public string ExchangeName { get; init; } = "enterprise.bus";

    public ushort PrefetchCount { get; init; } = 16;
}

public static class EventBusServiceCollectionExtensions
{
    public static IServiceCollection AddRabbitMqEventBus(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RabbitMqOptions>()
            .Bind(configuration.GetSection(RabbitMqOptions.SectionName))
            .Validate(o => !string.IsNullOrWhiteSpace(o.ConnectionString), "RabbitMq:ConnectionString is required.")
            .ValidateOnStart();

        services.AddSingleton<EventBusSubscriptions>();
        services.AddSingleton<IRabbitMqConnectionFactory, DefaultRabbitMqConnectionFactory>();
        services.AddSingleton<RabbitMqEventBus>();
        services.AddSingleton<IEventBus>(sp => sp.GetRequiredService<RabbitMqEventBus>());
        services.AddHostedService<RabbitMqSubscriberHostedService>();

        return services;
    }

    /// <summary>
    /// EF Core outbox that publishes pending messages to RabbitMQ.
    /// Register this in *the service that owns the DbContext* (Infrastructure).
    /// </summary>
    public static IServiceCollection AddEfCoreOutbox<TDbContext>(this IServiceCollection services, TimeSpan? publishInterval = null)
        where TDbContext : DbContext
    {
        services.AddScoped<IOutboxMessageWriter, EfCoreOutboxMessageWriter<TDbContext>>();
        services.AddHostedService(sp => new EfCoreOutboxPublisherBackgroundService<TDbContext>(
            sp,
            publishInterval ?? TimeSpan.FromSeconds(2)));

        return services;
    }
}

public interface IOutboxMessageWriter
{
    Task EnqueueAsync(IIntegrationEvent @event, CancellationToken cancellationToken);
}

public sealed class OutboxMessage
{
    public Guid Id { get; set; }
    public DateTime OccurredUtc { get; set; }
    public string Type { get; set; } = default!;
    public string PayloadJson { get; set; } = default!;

    public DateTime? ProcessedUtc { get; set; }
    public string? Error { get; set; }
}

internal sealed class EfCoreOutboxMessageWriter<TDbContext> : IOutboxMessageWriter
    where TDbContext : DbContext
{
    private readonly TDbContext _dbContext;

    public EfCoreOutboxMessageWriter(TDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public Task EnqueueAsync(IIntegrationEvent @event, CancellationToken cancellationToken)
    {
        var message = new OutboxMessage
        {
            Id = @event.Id,
            OccurredUtc = @event.OccurredUtc,
            Type = @event.Type,
            PayloadJson = JsonSerializer.Serialize(@event, @event.GetType(), new JsonSerializerOptions(JsonSerializerDefaults.Web))
        };

        _dbContext.Set<OutboxMessage>().Add(message);
        return Task.CompletedTask;
    }
}

internal sealed class EfCoreOutboxPublisherBackgroundService<TDbContext> : BackgroundService
    where TDbContext : DbContext
{
    private readonly IServiceProvider _serviceProvider;
    private readonly TimeSpan _publishInterval;

    public EfCoreOutboxPublisherBackgroundService(IServiceProvider serviceProvider, TimeSpan publishInterval)
    {
        _serviceProvider = serviceProvider;
        _publishInterval = publishInterval;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _serviceProvider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<TDbContext>();
                var bus = scope.ServiceProvider.GetRequiredService<RabbitMqEventBus>();
                var logger = scope.ServiceProvider.GetRequiredService<ILogger<EfCoreOutboxPublisherBackgroundService<TDbContext>>>();

                // Process in small batches for predictable load.
                var pending = await db.Set<OutboxMessage>()
                    .Where(x => x.ProcessedUtc == null)
                    .OrderBy(x => x.OccurredUtc)
                    .Take(50)
                    .ToListAsync(stoppingToken);

                if (pending.Count == 0)
                {
                    await Task.Delay(_publishInterval, stoppingToken);
                    continue;
                }

                foreach (var message in pending)
                {
                    try
                    {
                        // Rehydrate as raw JSON payload; consumers rely on Type mapping.
                        await bus.PublishRawAsync(message.Type, message.PayloadJson, stoppingToken);
                        message.ProcessedUtc = DateTime.UtcNow;
                        message.Error = null;
                    }
                    catch (Exception ex)
                    {
                        message.Error = ex.Message;
                        logger.LogError(ex, "Outbox publish failed for {MessageId} ({Type})", message.Id, message.Type);
                    }
                }

                await db.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // normal shutdown
            }
            catch
            {
                // Avoid tight error loops.
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }
}

internal interface IRabbitMqConnectionFactory
{
    IConnection CreateConnection();
}

internal sealed class DefaultRabbitMqConnectionFactory : IRabbitMqConnectionFactory
{
    private readonly RabbitMqOptions _options;

    public DefaultRabbitMqConnectionFactory(IOptions<RabbitMqOptions> options)
    {
        _options = options.Value;
    }

    public IConnection CreateConnection()
    {
        var factory = new ConnectionFactory
        {
            Uri = new Uri(_options.ConnectionString),
            DispatchConsumersAsync = true
        };

        return factory.CreateConnection();
    }
}

public sealed class EventBusSubscriptions
{
    private readonly ConcurrentDictionary<string, Type> _eventTypeByName = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, List<Type>> _handlersByEventName = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, HashSet<string>> _queuesByEventName = new(StringComparer.Ordinal);

    public void AddSubscription<TEvent, THandler>(string queueName)
        where TEvent : class, IIntegrationEvent
        where THandler : class, IIntegrationEventHandler<TEvent>
    {
        var eventName = typeof(TEvent).Name;

        _eventTypeByName[eventName] = typeof(TEvent);
        _handlersByEventName.AddOrUpdate(
            eventName,
            _ => new List<Type> { typeof(THandler) },
            (_, handlers) =>
            {
                if (!handlers.Contains(typeof(THandler)))
                {
                    handlers.Add(typeof(THandler));
                }

                return handlers;
            });

        _queuesByEventName.AddOrUpdate(
            eventName,
            _ => new HashSet<string>(StringComparer.OrdinalIgnoreCase) { queueName },
            (_, queues) =>
            {
                queues.Add(queueName);
                return queues;
            });
    }

    internal bool TryGetEventType(string eventName, out Type eventType) => _eventTypeByName.TryGetValue(eventName, out eventType!);

    internal IReadOnlyList<Type> GetHandlers(string eventName) =>
        _handlersByEventName.TryGetValue(eventName, out var handlers) ? handlers : Array.Empty<Type>();

    internal IEnumerable<(string eventName, IEnumerable<string> queues)> GetQueueBindings() =>
        _queuesByEventName.Select(kvp => (kvp.Key, kvp.Value.AsEnumerable()));
}

internal sealed class RabbitMqEventBus : IEventBus
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private readonly IRabbitMqConnectionFactory _connectionFactory;
    private readonly RabbitMqOptions _options;

    public RabbitMqEventBus(IRabbitMqConnectionFactory connectionFactory, IOptions<RabbitMqOptions> options)
    {
        _connectionFactory = connectionFactory;
        _options = options.Value;
    }

    public Task PublishAsync(IIntegrationEvent @event, CancellationToken cancellationToken = default)
    {
        var json = JsonSerializer.Serialize(@event, @event.GetType(), SerializerOptions);
        return PublishRawAsync(@event.Type, json, cancellationToken);
    }

    internal Task PublishRawAsync(string eventName, string payloadJson, CancellationToken cancellationToken)
    {
        using var connection = _connectionFactory.CreateConnection();
        using var channel = connection.CreateModel();

        channel.ExchangeDeclare(exchange: _options.ExchangeName, type: ExchangeType.Topic, durable: true, autoDelete: false);

        var body = Encoding.UTF8.GetBytes(payloadJson);
        var props = channel.CreateBasicProperties();
        props.Persistent = true;
        props.ContentType = "application/json";
        props.Type = eventName;

        channel.BasicPublish(
            exchange: _options.ExchangeName,
            routingKey: eventName,
            basicProperties: props,
            body: body);

        return Task.CompletedTask;
    }
}

internal sealed class RabbitMqSubscriberHostedService : BackgroundService
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web);
    private readonly IServiceProvider _serviceProvider;
    private readonly IRabbitMqConnectionFactory _connectionFactory;
    private readonly IOptions<RabbitMqOptions> _options;
    private readonly EventBusSubscriptions _subscriptions;
    private readonly ILogger<RabbitMqSubscriberHostedService> _logger;

    private IConnection? _connection;
    private IModel? _channel;

    public RabbitMqSubscriberHostedService(
        IServiceProvider serviceProvider,
        IRabbitMqConnectionFactory connectionFactory,
        IOptions<RabbitMqOptions> options,
        EventBusSubscriptions subscriptions,
        ILogger<RabbitMqSubscriberHostedService> logger)
    {
        _serviceProvider = serviceProvider;
        _connectionFactory = connectionFactory;
        _options = options;
        _subscriptions = subscriptions;
        _logger = logger;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // If a service doesn't subscribe to anything, do not start a consumer.
        if (!_subscriptions.GetQueueBindings().Any())
        {
            _logger.LogInformation("No event subscriptions registered; RabbitMQ consumer will not start.");
            return Task.CompletedTask;
        }

        _connection = _connectionFactory.CreateConnection();
        _channel = _connection.CreateModel();

        var exchangeName = _options.Value.ExchangeName;
        _channel.ExchangeDeclare(exchange: exchangeName, type: ExchangeType.Topic, durable: true, autoDelete: false);
        _channel.BasicQos(prefetchSize: 0, prefetchCount: _options.Value.PrefetchCount, global: false);

        foreach (var (eventName, queues) in _subscriptions.GetQueueBindings())
        {
            foreach (var queue in queues)
            {
                _channel.QueueDeclare(queue: queue, durable: true, exclusive: false, autoDelete: false, arguments: null);
                _channel.QueueBind(queue: queue, exchange: exchangeName, routingKey: eventName);
            }
        }

        // Start one consumer per queue.
        var uniqueQueues = _subscriptions.GetQueueBindings().SelectMany(x => x.queues).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var queue in uniqueQueues)
        {
            var consumer = new AsyncEventingBasicConsumer(_channel);
            consumer.Received += async (_, ea) => await OnMessageReceived(ea, stoppingToken);
            _channel.BasicConsume(queue: queue, autoAck: false, consumer: consumer);
        }

        _logger.LogInformation("RabbitMQ consumer started.");
        return Task.CompletedTask;
    }

    private async Task OnMessageReceived(BasicDeliverEventArgs ea, CancellationToken stoppingToken)
    {
        if (_channel is null)
        {
            return;
        }

        var eventName = ea.BasicProperties?.Type ?? ea.RoutingKey;
        var json = Encoding.UTF8.GetString(ea.Body.ToArray());

        try
        {
            if (!_subscriptions.TryGetEventType(eventName, out var eventType))
            {
                _logger.LogWarning("Received unknown integration event {EventName}; acking message.", eventName);
                _channel.BasicAck(ea.DeliveryTag, multiple: false);
                return;
            }

            var eventObj = JsonSerializer.Deserialize(json, eventType, SerializerOptions);
            if (eventObj is null)
            {
                _logger.LogWarning("Failed to deserialize integration event {EventName}; acking message.", eventName);
                _channel.BasicAck(ea.DeliveryTag, multiple: false);
                return;
            }

            using var scope = _serviceProvider.CreateScope();
            var handlerTypes = _subscriptions.GetHandlers(eventName);

            foreach (var handlerType in handlerTypes)
            {
                var handler = scope.ServiceProvider.GetRequiredService(handlerType);
                var method = handlerType.GetMethod("HandleAsync");
                if (method is null)
                {
                    continue;
                }

                var task = (Task)method.Invoke(handler, new[] { eventObj, stoppingToken })!;
                await task;
            }

            _channel.BasicAck(ea.DeliveryTag, multiple: false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error handling integration event {EventName}.", eventName);
            _channel.BasicNack(ea.DeliveryTag, multiple: false, requeue: false);
        }
    }

    public override void Dispose()
    {
        try
        {
            _channel?.Dispose();
            _connection?.Dispose();
        }
        catch
        {
            // ignore
        }

        base.Dispose();
    }
}
