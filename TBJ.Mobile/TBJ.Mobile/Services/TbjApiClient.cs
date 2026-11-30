using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace TBJ.Mobile.Services;

public sealed class TbjApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _httpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    private string? _cachedToken;
    private string? _cachedHost;
    private DateTime _tokenExpiresAtUtc;

    public async Task<(bool Ok, string Message)> CheckConnectivityAsync(string serverHost, CancellationToken cancellationToken)
    {
        var host = NormalizeHost(serverHost);
        try
        {
            var authRes = await _httpClient.GetAsync($"http://{host}:7100/health", cancellationToken);
            var gwRes = await _httpClient.GetAsync($"http://{host}:7102/health", cancellationToken);

            if (authRes.IsSuccessStatusCode && gwRes.IsSuccessStatusCode)
            {
                return (true, $"Conexión OK con Auth (7100) y Gateway (7102) en {host}.");
            }

            return (false, $"Respuesta inesperada: Auth={(int)authRes.StatusCode}, Gateway={(int)gwRes.StatusCode}.");
        }
        catch (Exception ex)
        {
            return (false, $"No se pudo conectar a {host} (revisa Wi-Fi y Firewall en puertos 7100/7102): {ex.Message}");
        }
    }

    public async Task<PublishEventResult> SendMobilityEventAsync(
        string serverHost,
        string username,
        string password,
        MobileEventInput input,
        CancellationToken cancellationToken)
    {
        var host = NormalizeHost(serverHost);
        var token = await GetTokenAsync(host, username, password, cancellationToken);

        var payload = new PublishMobilityEventPayload(
            EventId: Guid.NewGuid(),
            DeviceId: input.DeviceId,
            RouteId: input.RouteId,
            OccurredAt: DateTimeOffset.UtcNow,
            Latitude: input.Latitude,
            Longitude: input.Longitude,
            SpeedKph: input.SpeedKph,
            Zone: input.Zone,
            SimulationId: null,
            Source: "mobile",
            FirstName: input.FirstName,
            LastName: input.LastName,
            IpAddress: input.IpAddress,
            DeviceType: "mobile",
            AnonymizeName: false,
            AnonymizeIp: false);

        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://{host}:7102/api/events")
        {
            Content = JsonContent.Create(payload, options: JsonOptions)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"MensajesGateway devolvió {(int)response.StatusCode}: {body}");
        }

        var accepted = JsonSerializer.Deserialize<AcceptedEventResponse>(body, JsonOptions);
        return new PublishEventResult(
            accepted?.EventId ?? payload.EventId,
            accepted?.Topic ?? "mobility.events.v1",
            accepted?.Partition ?? 0,
            accepted?.Offset ?? 0);
    }

    private async Task<string> GetTokenAsync(string host, string username, string password, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(_cachedToken) &&
            string.Equals(_cachedHost, host, StringComparison.OrdinalIgnoreCase) &&
            DateTime.UtcNow < _tokenExpiresAtUtc.AddMinutes(-1))
        {
            return _cachedToken;
        }

        var response = await _httpClient.PostAsJsonAsync(
            $"http://{host}:7100/api/auth/token",
            new LoginPayload(username, password),
            JsonOptions,
            cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException($"Error de autenticación ({(int)response.StatusCode}): {errorBody}");
        }

        var tokenResponse = await response.Content.ReadFromJsonAsync<TokenApiResponse>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("Auth API devolvió una respuesta vacía.");

        _cachedToken = tokenResponse.AccessToken;
        _cachedHost = host;
        _tokenExpiresAtUtc = tokenResponse.ExpiresAtUtc;
        return _cachedToken;
    }

    private static string NormalizeHost(string rawHost)
    {
        var cleaned = rawHost.Trim()
            .Replace("http://", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("https://", string.Empty, StringComparison.OrdinalIgnoreCase)
            .TrimEnd('/');

        if (string.IsNullOrWhiteSpace(cleaned))
        {
            throw new InvalidOperationException("Debes indicar la IP o host del servidor.");
        }

        return cleaned;
    }

    private sealed record LoginPayload(string Username, string Password);

    private sealed record TokenApiResponse(string AccessToken, string TokenType, DateTime ExpiresAtUtc);

    private sealed record PublishMobilityEventPayload(
        Guid EventId,
        string DeviceId,
        string RouteId,
        DateTimeOffset OccurredAt,
        double Latitude,
        double Longitude,
        double SpeedKph,
        string Zone,
        Guid? SimulationId,
        string Source,
        string? FirstName,
        string? LastName,
        string? IpAddress,
        string? DeviceType,
        bool AnonymizeName,
        bool AnonymizeIp);

    private sealed record AcceptedEventResponse(Guid EventId, string Topic, int Partition, long Offset, bool Confirmed);
}

public sealed record MobileEventInput(
    string DeviceId,
    string RouteId,
    string Zone,
    double Latitude,
    double Longitude,
    double SpeedKph,
    string FirstName,
    string LastName,
    string? IpAddress);

public sealed record PublishEventResult(Guid EventId, string Topic, int Partition, long Offset);
