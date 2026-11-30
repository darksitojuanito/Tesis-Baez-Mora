using System.Globalization;
using TBJ.Mobile.Services;

namespace TBJ.Mobile;

public partial class MainPage : ContentPage
{
    private const string ServerHostPreferenceKey = "tbj_mobile_server_host";
    // 10.0.2.2 = IP de la PC anfitriona vista desde el emulador Android
    // Cambiar a 192.168.18.75 cuando se pruebe en teléfono físico en la misma red Wi-Fi
    private const string DefaultServerHost = "10.0.2.2";
    private const string DemoUsername = "Superadmin";
    private const string DemoPassword = "Passw0rd";

    private readonly DeviceNetworkService _networkService;
    private readonly TbjApiClient _apiClient;

    private string _deviceId = string.Empty;
    private double? _latitude;
    private double? _longitude;
    private double _speedKph;
    private string? _ipAddress;

    public MainPage(DeviceNetworkService networkService, TbjApiClient apiClient)
    {
        InitializeComponent();
        _networkService = networkService;
        _apiClient = apiClient;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();

        _deviceId = _networkService.GetOrCreateDeviceId();
        DeviceIdLabel.Text = $"Dispositivo: {_deviceId}";

        var savedHost = Preferences.Default.Get(ServerHostPreferenceKey, DefaultServerHost);
        ServerHostEntry.Text = string.IsNullOrWhiteSpace(savedHost) ? DefaultServerHost : savedHost;

        await RefreshTelemetryAsync(requestPermissionIfNeeded: false);
    }

    private async void OnRefreshTelemetryClicked(object? sender, EventArgs e)
    {
        await SetBusyAsync(true, async () =>
        {
            await RefreshTelemetryAsync(requestPermissionIfNeeded: true);
        });
    }

    private async void OnTestConnectionClicked(object? sender, EventArgs e)
    {
        var host = ServerHostEntry.Text?.Trim() ?? DefaultServerHost;
        Preferences.Default.Set(ServerHostPreferenceKey, host);

        await SetBusyAsync(true, async () =>
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            var (ok, message) = await _apiClient.CheckConnectivityAsync(host, cts.Token);
            ShowStatus(message, isError: !ok);
        });
    }

    private async void OnSendClicked(object? sender, EventArgs e)
    {
        var firstName = FirstNameEntry.Text?.Trim() ?? string.Empty;
        var lastName = LastNameEntry.Text?.Trim() ?? string.Empty;
        var routeId = string.IsNullOrWhiteSpace(RouteIdEntry.Text) ? "ruta-movil" : RouteIdEntry.Text.Trim();
        var zone = string.IsNullOrWhiteSpace(ZoneEntry.Text) ? "Movil" : ZoneEntry.Text.Trim();
        var host = string.IsNullOrWhiteSpace(ServerHostEntry.Text) ? DefaultServerHost : ServerHostEntry.Text.Trim();

        if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName))
        {
            ShowStatus("Ingresa tu nombre y apellido antes de enviar.", isError: true);
            return;
        }

        Preferences.Default.Set(ServerHostPreferenceKey, host);

        await SetBusyAsync(true, async () =>
        {
            try
            {
                await RefreshTelemetryAsync(requestPermissionIfNeeded: true);

                if (_latitude is null || _longitude is null)
                {
                    ShowStatus("No se pudo obtener la ubicación GPS. Activa la ubicación del teléfono y otorga el permiso.", isError: true);
                    return;
                }

                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var result = await _apiClient.SendMobilityEventAsync(
                    host,
                    DemoUsername,
                    DemoPassword,
                    new MobileEventInput(
                        _deviceId,
                        routeId,
                        zone,
                        _latitude.Value,
                        _longitude.Value,
                        _speedKph,
                        firstName,
                        lastName,
                        _ipAddress),
                    cts.Token);

                ShowStatus(
                    $"Enviado correctamente.\nEventId: {result.EventId}\nKafka: {result.Topic} (offset {result.Offset})\nNombre: {firstName} {lastName}\nIP: {_ipAddress ?? "N/D"}",
                    isError: false);
            }
            catch (Exception ex)
            {
                ShowStatus($"No se pudo enviar: {ex.Message}", isError: true);
            }
        });
    }

    private async Task RefreshTelemetryAsync(bool requestPermissionIfNeeded)
    {
        using var ipCts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        _ipAddress = await _networkService.ResolveIpAddressAsync(ipCts.Token);
        IpLabel.Text = $"IP detectada: {_ipAddress ?? "No disponible"}";

        var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
        if (status != PermissionStatus.Granted && requestPermissionIfNeeded)
        {
            status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
        }

        if (status != PermissionStatus.Granted)
        {
            CoordinatesLabel.Text = "GPS: Permiso de ubicación pendiente";
            return;
        }

        try
        {
            var request = new GeolocationRequest(GeolocationAccuracy.High, TimeSpan.FromSeconds(10));
            var location = await Geolocation.Default.GetLocationAsync(request)
                ?? await Geolocation.Default.GetLastKnownLocationAsync();

            if (location is null)
            {
                CoordinatesLabel.Text = "GPS: Sin señal todavía";
                return;
            }

            _latitude = location.Latitude;
            _longitude = location.Longitude;
            _speedKph = location.Speed is > 0 ? Math.Round(location.Speed.Value * 3.6, 2) : 0d;

            CoordinatesLabel.Text = string.Create(
                CultureInfo.InvariantCulture,
                $"GPS: {_latitude.Value:F6}, {_longitude.Value:F6}");
        }
        catch (Exception ex)
        {
            CoordinatesLabel.Text = $"GPS error: {ex.Message}";
        }
    }

    private async Task SetBusyAsync(bool busy, Func<Task> action)
    {
        BusyIndicator.IsVisible = busy;
        BusyIndicator.IsRunning = busy;
        SendButton.IsEnabled = !busy;
        RefreshTelemetryButton.IsEnabled = !busy;
        TestConnectionButton.IsEnabled = !busy;

        try
        {
            await action();
        }
        finally
        {
            BusyIndicator.IsVisible = false;
            BusyIndicator.IsRunning = false;
            SendButton.IsEnabled = true;
            RefreshTelemetryButton.IsEnabled = true;
            TestConnectionButton.IsEnabled = true;
        }
    }

    private void ShowStatus(string message, bool isError)
    {
        StatusFrame.IsVisible = true;
        StatusFrame.BackgroundColor = Color.FromArgb(isError ? "#FEF2F2" : "#ECFDF5");
        StatusFrame.BorderColor = Color.FromArgb(isError ? "#FECACA" : "#A7F3D0");
        StatusLabel.TextColor = Color.FromArgb(isError ? "#991B1B" : "#065F46");
        StatusLabel.Text = message;
    }
}
