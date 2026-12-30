using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Anubis.Core.Services;

public static class PortUtils
{
    public static bool IsPortInUse(int port)
    {
        try
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            listener.Stop();
            return false;
        }
        catch (SocketException)
        {
            return true;
        }
        catch
        {
            return true;
        }
    }

    public static int FindFreePort(int preferred, int attempts = 30)
    {
        for (int p = preferred; p < preferred + attempts; p++)
        {
            if (p is > 1024 and < 65535 && !IsPortInUse(p)) return p;
        }
        return preferred;
    }
}

public static class NetworkProbe
{
    private static readonly (string Host, int Port)[] Probes =
    {
        ("1.1.1.1", 53), ("8.8.8.8", 53), ("9.9.9.9", 53), ("208.67.222.222", 53)
    };

    public static async Task<bool> HasInternetAsync(int timeoutMs = 1200, CancellationToken ct = default)
    {
        var tasks = Probes.Select(async probe =>
        {
            try
            {
                using var client = new TcpClient();
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(timeoutMs);
                await client.ConnectAsync(IPAddress.Parse(probe.Host), probe.Port, cts.Token).ConfigureAwait(false);
                return client.Connected;
            }
            catch { return false; }
        }).ToList();

        while (tasks.Count > 0)
        {
            var done = await Task.WhenAny(tasks).ConfigureAwait(false);
            if (await done.ConfigureAwait(false)) return true;
            tasks.Remove(done);
        }
        return false;
    }

    public static (string Name, bool Up) GetActiveInterface()
    {
        try
        {
            var ni = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                            n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .OrderByDescending(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet)
                .ThenByDescending(n => n.Speed)
                .FirstOrDefault();
            if (ni != null) return (ni.Name, true);
        }
        catch { }
        return ("-", false);
    }
}
