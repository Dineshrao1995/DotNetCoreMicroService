using BuildingBlocks.Abstractions;

namespace Contracts;

public sealed record OrderLineDto(Guid ProductId, int Quantity, decimal UnitPrice);

public sealed record OrderCreatedIntegrationEvent(
    Guid Id,
    DateTime OccurredUtc,
    Guid OrderId,
    string UserId,
    decimal TotalAmount,
    IReadOnlyList<OrderLineDto> Lines) : IntegrationEvent(Id, OccurredUtc);

public sealed record NotificationRequestedIntegrationEvent(
    Guid Id,
    DateTime OccurredUtc,
    string Channel,
    string Recipient,
    string Subject,
    string Body) : IntegrationEvent(Id, OccurredUtc);
