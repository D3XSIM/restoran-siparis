using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace RestoranSiparis.Server.Infrastructure;

/// <summary>Sunucunun dinlediği port ve telefonların bağlanabileceği yerel ağ adresleri.</summary>
public class ServerAddress
{
    public int Port { get; internal set; }

    public static List<string> LocalAddresses() =>
        [.. NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .Select(n => n.GetIPProperties())
            // Sanal makine/VPN bağdaştırıcılarının çoğunda ağ geçidi olmaz; gerçek ağ başa gelsin.
            .OrderByDescending(p => p.GatewayAddresses.Any(g => !g.Address.Equals(IPAddress.Any)))
            .SelectMany(p => p.UnicastAddresses)
            .Select(a => a.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && IsPrivate(a))
            .Select(a => a.ToString())
            .Distinct()];

    internal static bool IsPrivate(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
    }
}
