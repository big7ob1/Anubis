using System.Globalization;
using System.Text.RegularExpressions;
using Anubis.Core.Models;

namespace Anubis.Core.Services;

public sealed class AdbService
{
    public const string GnirehtetPackage = "com.genymobile.gnirehtet";

    private readonly ToolPaths _tools;
    private readonly IProcessRunner _runner;

    public AdbService(ToolPaths tools, IProcessRunner runner)
    {
        _tools = tools;
        _runner = runner;
    }

    private Task<ProcessResult> AdbAsync(TimeSpan timeout, CancellationToken ct, params string[] args)
        => _runner.RunAsync(_tools.AdbPath, args, timeout, ct);

    public async Task<bool> StartServerAsync(CancellationToken ct = default)
    {
        var r = await AdbAsync(TimeSpan.FromSeconds(20), ct, "start-server").ConfigureAwait(false);
        return r.ExitCode == 0;
    }

    public async Task KillServerAsync(CancellationToken ct = default)
    {
        await AdbAsync(TimeSpan.FromSeconds(10), ct, "kill-server").ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DeviceInfo>> GetDevicesAsync(bool fetchProps = true, CancellationToken ct = default)
    {
        var r = await AdbAsync(TimeSpan.FromSeconds(10), ct, "devices", "-l").ConfigureAwait(false);
        var list = ParseDevicesOutput(r.StdOut);

        if (fetchProps)
        {
            foreach (var d in list.Where(d => d.State == DeviceState.Device))
            {
                var props = await GetPropsAsync(d.Serial, ct).ConfigureAwait(false);
                if (props != null)
                {
                    d.Model = props.Value.Model;
                    d.Manufacturer = props.Value.Manufacturer;
                    d.AndroidVersion = props.Value.AndroidVersion;
                    d.Sdk = props.Value.Sdk;
                }
            }
        }
        return list;
    }

    public static List<DeviceInfo> ParseDevicesOutput(string output)
    {
        var result = new List<DeviceInfo>();
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("List of devices", StringComparison.OrdinalIgnoreCase) || line.StartsWith("*", StringComparison.Ordinal))
                continue;

            var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;

            var dev = new DeviceInfo { Serial = parts[0] };
            dev.State = parts[1].ToLowerInvariant() switch
            {
                "device" => DeviceState.Device,
                "unauthorized" => DeviceState.Unauthorized,
                "offline" => DeviceState.Offline,
                "no" => DeviceState.NoPermissions,
                "recovery" => DeviceState.Recovery,
                "sideload" => DeviceState.Sideload,
                "bootloader" => DeviceState.Bootloader,
                _ => DeviceState.Unknown
            };

            for (int i = 2; i < parts.Length; i++)
            {
                var kv = parts[i].Split(':', 2);
                if (kv.Length != 2) continue;
                if (kv[0] == "model") dev.Model = CleanModel(kv[1]);
                if (kv[0] == "product") dev.Product = kv[1];
            }

            // No-permissions lines look like: "XXXX no permissions (user in plugdev group; are your udev rules wrong?); see [http://...]"
            if (line.Contains("no permissions", StringComparison.OrdinalIgnoreCase))
                dev.State = DeviceState.NoPermissions;

            result.Add(dev);
        }
        return result;
    }

    private static string CleanModel(string model)
    {
        if (string.IsNullOrEmpty(model)) return model;
        return model.Replace('_', ' ');
    }

    private async Task<(string Model, string Manufacturer, string AndroidVersion, int Sdk)?> GetPropsAsync(string serial, CancellationToken ct)
    {
        var r = await AdbAsync(TimeSpan.FromSeconds(6), ct, "-s", serial, "shell",
            "getprop ro.product.model; getprop ro.product.manufacturer; getprop ro.build.version.release; getprop ro.build.version.sdk").ConfigureAwait(false);
        if (r.ExitCode != 0) return null;

        var lines = r.StdOut.Replace("\r", "").Split('\n', StringSplitOptions.None);
        string Get(int i) => i < lines.Length ? lines[i].Trim() : "";
        int.TryParse(Get(3), NumberStyles.Integer, CultureInfo.InvariantCulture, out var sdk);
        return (Get(0), Get(1), Get(2), sdk);
    }

    public async Task<bool> IsPackageInstalledAsync(string serial, CancellationToken ct = default, string package = GnirehtetPackage)
    {
        var r = await AdbAsync(TimeSpan.FromSeconds(8), ct, "-s", serial, "shell", "pm", "list", "packages", package).ConfigureAwait(false);
        return r.StdOut.Contains("package:" + package, StringComparison.Ordinal);
    }

    public async Task<(bool Ok, string Message)> InstallApkAsync(string serial, CancellationToken ct = default)
    {
        var r = await AdbAsync(TimeSpan.FromSeconds(120), ct, "-s", serial, "install", "-r", _tools.ApkPath).ConfigureAwait(false);
        var text = r.Combined;
        if (text.Contains("Success", StringComparison.OrdinalIgnoreCase))
            return (true, text.Trim());

        // Signature / version mismatch: uninstall the old copy and retry once.
        if (text.Contains("INSTALL_FAILED_UPDATE_INCOMPATIBLE", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("INSTALL_FAILED_VERSION_DOWNGRADE", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("signatures do not match", StringComparison.OrdinalIgnoreCase))
        {
            await AdbAsync(TimeSpan.FromSeconds(20), ct, "-s", serial, "uninstall", GnirehtetPackage).ConfigureAwait(false);
            var retry = await AdbAsync(TimeSpan.FromSeconds(120), ct, "-s", serial, "install", "-r", _tools.ApkPath).ConfigureAwait(false);
            if (retry.Combined.Contains("Success", StringComparison.OrdinalIgnoreCase))
                return (true, retry.Combined.Trim());
            return (false, retry.Combined.Trim());
        }
        return (false, text.Trim());
    }

    public async Task<bool> IsAppProcessRunningAsync(string serial, CancellationToken ct = default)
    {
        var r = await AdbAsync(TimeSpan.FromSeconds(6), ct, "-s", serial, "shell", "pidof", GnirehtetPackage).ConfigureAwait(false);
        return r.ExitCode == 0 && Regex.IsMatch(r.StdOut.Trim(), @"^\d+");
    }

    /// <summary>Finds the gnirehtet VPN tun interface name by reading /proc/net/dev on the device.</summary>
    public async Task<string?> FindTunInterfaceAsync(string serial, CancellationToken ct = default)
    {
        var r = await AdbAsync(TimeSpan.FromSeconds(6), ct, "-s", serial, "shell", "cat", "/proc/net/dev").ConfigureAwait(false);
        if (r.ExitCode != 0 || string.IsNullOrWhiteSpace(r.StdOut)) return null;

        foreach (var line in r.StdOut.Split('\n'))
        {
            var idx = line.IndexOf(':');
            if (idx <= 0) continue;
            var name = line[..idx].Trim();
            if (name.StartsWith("tun", StringComparison.Ordinal) && name != "tunl0")
                return name;
        }
        return null;
    }

    /// <summary>Returns raw byte counters (rx = downloaded by phone, tx = uploaded by phone) from the VPN interface.</summary>
    public async Task<(long Rx, long Tx)?> GetInterfaceStatsAsync(string serial, string iface, CancellationToken ct = default)
    {
        var cmd = $"cat /sys/class/net/{iface}/statistics/rx_bytes; cat /sys/class/net/{iface}/statistics/tx_bytes";
        var r = await AdbAsync(TimeSpan.FromSeconds(6), ct, "-s", serial, "shell", cmd).ConfigureAwait(false);
        if (r.ExitCode != 0) return null;
        var lines = r.StdOut.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2) return null;
        if (long.TryParse(lines[0].Trim(), out var rx) && long.TryParse(lines[1].Trim(), out var tx))
            return (rx, tx);
        return null;
    }

    public async Task<string?> GetPrivateDnsModeAsync(string serial, CancellationToken ct = default)
    {
        var r = await AdbAsync(TimeSpan.FromSeconds(6), ct, "-s", serial, "shell", "settings", "get", "global", "private_dns_mode").ConfigureAwait(false);
        var v = r.StdOut.Trim();
        return string.IsNullOrEmpty(v) || v == "null" ? null : v;
    }

    public async Task<string?> GetAlwaysOnVpnAppAsync(string serial, CancellationToken ct = default)
    {
        var r = await AdbAsync(TimeSpan.FromSeconds(6), ct, "-s", serial, "shell", "settings", "get", "secure", "always_on_vpn_app").ConfigureAwait(false);
        var v = r.StdOut.Trim();
        return string.IsNullOrEmpty(v) || v == "null" ? null : v;
    }

    public async Task<(bool Ok, string Message)> ConnectWirelessAsync(string hostPort, CancellationToken ct = default)
    {
        var r = await AdbAsync(TimeSpan.FromSeconds(15), ct, "connect", hostPort).ConfigureAwait(false);
        var text = r.Combined.Trim();
        var ok = text.Contains("connected to", StringComparison.OrdinalIgnoreCase) && !text.Contains("cannot", StringComparison.OrdinalIgnoreCase) && !text.Contains("failed", StringComparison.OrdinalIgnoreCase);
        return (ok, text);
    }

    public async Task<(bool Ok, string Message)> DisconnectWirelessAsync(string hostPort, CancellationToken ct = default)
    {
        var r = await AdbAsync(TimeSpan.FromSeconds(10), ct, "disconnect", hostPort).ConfigureAwait(false);
        return (r.ExitCode == 0, r.Combined.Trim());
    }

    public async Task<(bool Ok, string Message)> PairWirelessAsync(string hostPort, string code, CancellationToken ct = default)
    {
        var r = await AdbAsync(TimeSpan.FromSeconds(20), ct, "pair", hostPort, code).ConfigureAwait(false);
        var text = r.Combined.Trim();
        return (text.Contains("Successfully paired", StringComparison.OrdinalIgnoreCase), text);
    }

    public async Task ReconnectOfflineAsync(CancellationToken ct = default)
    {
        await AdbAsync(TimeSpan.FromSeconds(12), ct, "reconnect", "offline").ConfigureAwait(false);
    }

    public async Task RemoveReverseAsync(string serial, int port, CancellationToken ct = default)
    {
        await AdbAsync(TimeSpan.FromSeconds(6), ct, "-s", serial, "reverse", "--remove", $"tcp:{port}").ConfigureAwait(false);
    }
}
