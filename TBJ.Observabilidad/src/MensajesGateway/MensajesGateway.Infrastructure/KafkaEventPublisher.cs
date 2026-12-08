using System.Text.Json;
using Confluent.Kafka;
using MensajesGateway.Application;
using MensajesGateway.Domain;
using Microsoft.Extensions.Configuration;

namespace MensajesGateway.Infrastructure;

public sealed class KafkaEventPublisher : IEventPublisher, IDisposable
{
    private static readonly System.Diagnostics.Metrics.Meter Meter = new("TBJ.Flujo");
    private static readonly System.Diagnostics.Metrics.Counter<long> Confirmed = Meter.CreateCounter<long>("tbj_events_published");
    private static readonly System.Diagnostics.Metrics.Counter<long> Bytes = Meter.CreateCounter<long>("tbj_payload_bytes");
    private readonly string topic;
    private readonly IProducer<Null, string> producer;

    public KafkaEventPublisher(IConfiguration configuration)
    {
        var kafka = configuration.GetSection("Kafka");
        topic = kafka["Topic"] ?? "mobility.events.v1";
        // Give rate() a baseline before the first publication, including short runs.
        foreach (var source in new[] { "generator", "mobile", "other" })
        {
            var tag = new KeyValuePair<string, object?>("source", source);
            var stream = new KeyValuePair<string, object?>("topic", topic);
            Confirmed.Add(0, tag, stream);
            Bytes.Add(0, tag, stream);
        }
        producer = new ProducerBuilder<Null, string>(new ProducerConfig { BootstrapServers = kafka["BootstrapServers"] }).Build();
    }

    public async Task<PublishReceipt> PublishAsync(MobilityEvent mobilityEvent, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Serialize(mobilityEvent);
        var result = await producer.ProduceAsync(topic, new Message<Null, string> { Value = payload }, cancellationToken);
        var source = mobilityEvent.Source switch { "generator" => "generator", "mobile" => "mobile", _ => "other" };
        var tag = new KeyValuePair<string, object?>("source", source);
        var stream = new KeyValuePair<string, object?>("topic", topic);
        Confirmed.Add(1, tag, stream);
        Bytes.Add(System.Text.Encoding.UTF8.GetByteCount(payload), tag, stream);
        return new PublishReceipt(result.Topic, result.Partition.Value, result.Offset.Value);
    }

    public void Dispose() => producer.Dispose();
}
