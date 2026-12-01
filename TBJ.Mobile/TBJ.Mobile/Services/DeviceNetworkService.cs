using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace TBJ.Mobile.Services;

public sealed class DeviceNetworkService
{
    private const string DeviceIdPreferenceKey = "tbj_mobile_device_id";
    private readonly HttpClient _ipLookupClient = new() { Timeout = TimeSpan.FromSeconds(2) };

    public string GetOrCreateDeviceId()
    {
        var existing = Preferences.Default.Get(DeviceIdPreferenceKey, string.Empty);
        if (!string.IsNullOrWhiteSpace(existing))
        {
            return existing;
        }

        var generated = $"mobile-{Guid.NewGuid().ToString("N")[..8]}";
        Preferences.Default.Set(DeviceIdPreferenceKey, generated);
        return generated;
    }

    public async Task<(string? Address, bool IsPublic)> ResolveIpAddressAsync(CancellationToken cancellationToken)
    {
        // Try public IP first when the phone has internet access; fall back to local Wi-Fi IPv4.
        try
        {
            var raw = (await _ipLookupClient.GetStringAsync("https://api.ipify.org", cancellationToken)).Trim();
            if (IPAddress.TryParse(raw, out var publicIp))
            {
                return (publicIp.ToString(), true);
            }
        }
        catch
        {
            // Ignore and use local interface IP when testing offline on LAN/Wi-Fi.
        }

        return (GetLocalIPv4(), false);
    }

    public static string? GetLocalIPv4()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up ||
                    ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                var props = ni.GetIPProperties();
                foreach (var addr in props.UnicastAddresses)
                {
                    if (addr.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !IPAddress.IsLoopback(addr.Address))
                    {
                        return addr.Address.ToString();
                    }
                }
            }
        }
        catch
        {
            // Device restrictions may block interface enumeration on some builds.
        }

        return null;
    }
}
