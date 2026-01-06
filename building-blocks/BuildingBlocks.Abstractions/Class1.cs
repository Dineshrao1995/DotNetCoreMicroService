namespace BuildingBlocks.Abstractions;

public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
}

public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTime UtcNow => DateTime.UtcNow;
}

public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    string? UserId { get; }
    string? Email { get; }
    IReadOnlyCollection<string> Roles { get; }
    bool IsInRole(string role);
}

public interface IIntegrationEvent
{
    Guid Id { get; }
    DateTime OccurredUtc { get; }
    string Type { get; }
}

public abstract record IntegrationEvent(Guid Id, DateTime OccurredUtc) : IIntegrationEvent
{
    public string Type => GetType().Name;
}

public interface IIntegrationEventHandler<in TEvent>
    where TEvent : IIntegrationEvent
{
    Task HandleAsync(TEvent @event, CancellationToken cancellationToken);
}

public interface IEventBus
{
    Task PublishAsync(IIntegrationEvent @event, CancellationToken cancellationToken = default);
}
