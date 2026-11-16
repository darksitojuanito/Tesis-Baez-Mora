using MensajesGateway.Domain;

namespace MensajesGateway.Application;

public sealed record PublishReceipt(string Topic, int Partition, long Offset);

public interface IEventPublisher
{
    Task<PublishReceipt> PublishAsync(MobilityEvent mobilityEvent, CancellationToken cancellationToken);
}
