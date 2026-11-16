using System.Text.Json;
using Confluent.Kafka;
using MensajesGateway.Application;
using MensajesGateway.Domain;
using Microsoft.Extensions.Configuration;

namespace MensajesGateway.Infrastructure;

public sealed class KafkaEventPublisher : IEventPublisher, IDisposable
{
    private readonly string topic;
    private readonly IProducer<Null, string> producer;

    public KafkaEventPublisher(IConfiguration configuration)
    {
        var kafka = configuration.GetSection("Kafka");
        topic = kafka["Topic"] ?? "mobility.events.v1";
        producer = new ProducerBuilder<Null, string>(new ProducerConfig { BootstrapServers = kafka["BootstrapServers"] }).Build();
    }

    public async Task<PublishReceipt> PublishAsync(MobilityEvent mobilityEvent, CancellationToken cancellationToken)
    {
        var result = await producer.ProduceAsync(topic, new Message<Null, string> { Value = JsonSerializer.Serialize(mobilityEvent) }, cancellationToken);
        return new PublishReceipt(result.Topic, result.Partition.Value, result.Offset.Value);
    }

    public void Dispose() => producer.Dispose();
}
