using MensajesGateway.Application;
using MensajesGateway.Application.Dtos;
using MensajesGateway.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Cryptography;
using System.Text;
using System.Net;

namespace MensajesGateway.Api.Controllers;

[ApiController]
[Route("api/events")]
[Authorize]
public sealed class EventsController(IEventPublisher publisher, IConfiguration configuration, MensajesGateway.Infrastructure.IngestionActivity activity) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Publish(PublishMobilityEventRequest request, CancellationToken cancellationToken)
    {
        var key = configuration["Privacy:HmacKey"];
        if (string.IsNullOrWhiteSpace(key)) return Problem("Falta configurar Privacy:HmacKey.", statusCode: 503);
        if (!string.IsNullOrWhiteSpace(request.IpAddress) && !IPAddress.TryParse(request.IpAddress, out _))
            return BadRequest(new { error = "La dirección IP no es válida." });
        var mobilityEvent = new MobilityEvent(request.EventId, request.DeviceId, request.RouteId, request.OccurredAt,
            request.Latitude, request.Longitude, request.SpeedKph, request.Zone, request.SimulationId, request.Source,
            request.AnonymizeName ? Hash(request.FirstName, key) : request.FirstName,
            request.AnonymizeName ? Hash(request.LastName, key) : request.LastName,
            request.AnonymizeIp ? HashIp(request.IpAddress, key) : request.IpAddress,
            request.DeviceType, DateTimeOffset.UtcNow, request.AnonymizeName, request.AnonymizeIp);
        if (!mobilityEvent.IsValid()) return BadRequest(new { error = "Evento de movilidad invalido." });
        var delivery = await publisher.PublishAsync(mobilityEvent, cancellationToken);
        activity.RecordPublished(mobilityEvent.Source);
        return Accepted($"/api/events/{mobilityEvent.EventId}", new { mobilityEvent.EventId, delivery.Topic, delivery.Partition, delivery.Offset, confirmed = true });
    }

    private static string? Hash(string? value, string key) => string.IsNullOrWhiteSpace(value) ? null : Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(value.Trim().ToLowerInvariant())));
    private static string? HashIp(string? value, string key) => string.IsNullOrWhiteSpace(value) ? null :
        IPAddress.TryParse(value, out var address) ? Hash(address.ToString(), key) : throw new ArgumentException("La dirección IP no es válida.");
}
