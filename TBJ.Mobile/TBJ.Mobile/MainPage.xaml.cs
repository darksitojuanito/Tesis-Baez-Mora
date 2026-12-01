using System.Globalization;
using TBJ.Mobile.Services;

namespace TBJ.Mobile;

public partial class MainPage : ContentPage
{
    private const string ServerHostPreferenceKey = "tbj_mobile_server_host";
    private readonly DeviceNetworkService _networkService;
    private readonly TbjApiClient _apiClient;

    private string _deviceId = string.Empty;
    private double? _latitude;
    private double? _longitude;
    private double _speedKph;
    private string? _ipAddress;
    private bool _ipIsPublic;
    private bool _busy;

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

        ServerHostEntry.Text = Preferences.Default.Get(ServerHostPreferenceKey, string.Empty);
        UpdateAuthenticationUi();
        await RefreshTelemetryAsync(requestPermissionIfNeeded: false);
    }

    private async void OnRefreshTelemetryClicked(object? sender, EventArgs e)
    {
        await SetBusyAsync(true, () => RefreshTelemetryAsync(requestPermissionIfNeeded: true));
    }

    private async void OnTestConnectionClicked(object? sender, EventArgs e)
    {
        var host = ServerHostEntry.Text?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(host))
        {
            ShowStatus("Escribe la IP o el nombre del PC en la misma Wi-Fi.", isError: true);
            return;
        }

        Preferences.Default.Set(ServerHostPreferenceKey, host);
        await SetBusyAsync(true, async () =>
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            var (ok, message) = await _apiClient.CheckConnectivityAsync(host, cts.Token);
            ShowStatus(message, isError: !ok);
        });
    }

    private async void OnLoginClicked(object? sender, EventArgs e)
    {
        var host = ServerHostEntry.Text?.Trim() ?? string.Empty;
        var username = LoginUsernameEntry.Text?.Trim() ?? string.Empty;
        var password = LoginPasswordEntry.Text ?? string.Empty;
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            ShowStatus("Completa el host del PC, el usuario y la contraseña para iniciar sesión.", isError: true);
            return;
        }

        Preferences.Default.Set(ServerHostPreferenceKey, host);
        await SetBusyAsync(true, async () =>
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
                await _apiClient.AuthenticateAsync(host, username, password, cts.Token);
                LoginPasswordEntry.Text = string.Empty;
                UpdateAuthenticationUi();
                ShowStatus($"Sesión iniciada para {username} en {host}. El bearer se conserva solo en memoria.", isError: false);
            }
            catch (Exception ex)
            {
                LoginPasswordEntry.Text = string.Empty;
                UpdateAuthenticationUi();
                ShowStatus($"No se pudo iniciar sesión: {ex.Message}", isError: true);
            }
        });
    }

    private void OnLogoutClicked(object? sender, EventArgs e)
    {
        _apiClient.Logout();
        LoginPasswordEntry.Text = string.Empty;
        UpdateAuthenticationUi();
        ShowStatus("Sesión cerrada. El bearer se eliminó de memoria.", isError: false);
    }

    private void OnServerHostChanged(object? sender, TextChangedEventArgs e)
    {
        UpdateAuthenticationUi();
    }

    private async void OnSendClicked(object? sender, EventArgs e)
    {
        var firstName = FirstNameEntry.Text?.Trim() ?? string.Empty;
        var lastName = LastNameEntry.Text?.Trim() ?? string.Empty;
        var routeId = string.IsNullOrWhiteSpace(RouteIdEntry.Text) ? "ruta-movil" : RouteIdEntry.Text.Trim();
        var zone = string.IsNullOrWhiteSpace(ZoneEntry.Text) ? "Movil" : ZoneEntry.Text.Trim();
        var host = ServerHostEntry.Text?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(firstName) || string.IsNullOrWhiteSpace(lastName))
        {
            ShowStatus("Ingresa los datos de prueba para nombre y apellido.", isError: true);
            return;
        }
        if (!_apiClient.IsAuthenticatedFor(host))
        {
            UpdateAuthenticationUi();
            ShowStatus("Inicia sesión en Auth para el host configurado antes de enviar.", isError: true);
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
                    ShowStatus("No se pudo obtener GPS. Activa la ubicación del teléfono, permite el acceso mientras se usa la app y vuelve a actualizar.", isError: true);
                    return;
                }

                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                var result = await _apiClient.SendMobilityEventAsync(
                    host,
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
                    AnonymizeNameSwitch.IsToggled,
                    AnonymizeIpSwitch.IsToggled,
                    cts.Token);

                ShowStatus(
                    $"Evento confirmado por Kafka.\nEventId: {result.EventId}\nTopic: {result.Topic} · partición {result.Partition} · offset {result.Offset}\nMonitoreo lo guardará en PostGIS en segundo plano. Actualiza Visualización en la PC para comprobarlo.",
                    isError: false);
            }
            catch (Exception ex)
            {
                ShowStatus($"No se pudo enviar el evento: {ex.Message}", isError: true);
            }
        });
    }

    private async Task RefreshTelemetryAsync(bool requestPermissionIfNeeded)
    {
        using var ipCts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var ip = await _networkService.ResolveIpAddressAsync(ipCts.Token);
        _ipAddress = ip.Address;
        _ipIsPublic = ip.IsPublic;
        IpLabel.Text = _ipAddress is null
            ? "IP: No disponible"
            : $"{(_ipIsPublic ? "IP pública" : "IP local de respaldo")}: {_ipAddress}";

        var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
        if (status != PermissionStatus.Granted && requestPermissionIfNeeded)
            status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();

        if (status != PermissionStatus.Granted)
        {
            _latitude = null;
            _longitude = null;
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
                _latitude = null;
                _longitude = null;
                CoordinatesLabel.Text = "GPS: Sin señal todavía";
                return;
            }

            _latitude = location.Latitude;
            _longitude = location.Longitude;
            _speedKph = location.Speed is > 0 ? Math.Round(location.Speed.Value * 3.6, 2) : 0d;
            CoordinatesLabel.Text = string.Create(CultureInfo.InvariantCulture, $"GPS: {_latitude.Value:F6}, {_longitude.Value:F6}");
        }
        catch (Exception ex)
        {
            _latitude = null;
            _longitude = null;
            CoordinatesLabel.Text = $"GPS error: {ex.Message}";
        }
    }

    private async Task SetBusyAsync(bool busy, Func<Task> action)
    {
        _busy = busy;
        BusyIndicator.IsVisible = busy;
        BusyIndicator.IsRunning = busy;
        RefreshTelemetryButton.IsEnabled = !busy;
        TestConnectionButton.IsEnabled = !busy;
        LoginButton.IsEnabled = !busy;
        LogoutButton.IsEnabled = !busy;
        ServerHostEntry.IsEnabled = !busy;
        LoginUsernameEntry.IsEnabled = !busy && !_apiClient.IsAuthenticatedFor(ServerHostEntry.Text ?? string.Empty);
        LoginPasswordEntry.IsEnabled = !busy && !_apiClient.IsAuthenticatedFor(ServerHostEntry.Text ?? string.Empty);
        UpdateAuthenticationUi();

        try { await action(); }
        finally
        {
            _busy = false;
            BusyIndicator.IsVisible = false;
            BusyIndicator.IsRunning = false;
            RefreshTelemetryButton.IsEnabled = true;
            TestConnectionButton.IsEnabled = true;
            ServerHostEntry.IsEnabled = true;
            UpdateAuthenticationUi();
        }
    }

    private void UpdateAuthenticationUi()
    {
        var host = ServerHostEntry.Text ?? string.Empty;
        var authenticated = _apiClient.IsAuthenticatedFor(host);
        LoginButton.IsVisible = !authenticated;
        LogoutButton.IsVisible = authenticated;
        LoginButton.IsEnabled = !_busy;
        LogoutButton.IsEnabled = !_busy;
        LoginUsernameEntry.IsEnabled = !_busy && !authenticated;
        LoginPasswordEntry.IsEnabled = !_busy && !authenticated;
        SendButton.IsEnabled = !_busy && authenticated;
        LoginStatusLabel.Text = authenticated
            ? $"Sesión activa: {LoginUsernameEntry.Text} · servidor {host}"
            : "Inicia sesión para habilitar el envío. Si cambias de servidor, autentícate de nuevo.";
    }

    private void ShowStatus(string message, bool isError)
    {
        StatusBorder.IsVisible = true;
        StatusBorder.BackgroundColor = Color.FromArgb(isError ? "#FEF2F2" : "#ECFDF5");
        StatusBorder.Stroke = Color.FromArgb(isError ? "#FECACA" : "#A7F3D0");
        StatusLabel.TextColor = Color.FromArgb(isError ? "#991B1B" : "#065F46");
        StatusLabel.Text = message;
    }
}
