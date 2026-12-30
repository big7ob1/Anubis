using System.Net;
using System.Text;
using Anubis.Core.Models;
using Anubis.Core.Services;
using Xunit;

namespace Anubis.Tests;

public class ParsingTests
{
    [Theory]
    [InlineData("v1.0.0", 1, 0, 0, 0)]
    [InlineData("1.2.3", 1, 2, 3, 0)]
    [InlineData("v2.0.0-beta.1", 2, 0, 0, 0)]
    [InlineData("1.0", 1, 0, 0, 0)]
    [InlineData("", 0, 0, 0, 0)]
    public void ParseVersion_Works(string tag, int major, int minor, int build, int revision)
    {
        var v = UpdateService.ParseVersion(tag);
        Assert.Equal(new Version(major, minor, build, revision), v);
    }

    [Fact]
    public void ParseDevicesOutput_HandlesAllStates()
    {
        var output = "List of devices attached\n" +
                     "R58M12345              device usb:1-1 product:a52 model:SM_A525F device:a52 transport_id:1\n" +
                     "192.168.1.7:5555       device product:x model:Pixel_7 device:panther transport_id:2\n" +
                     "ABC123                 unauthorized usb:1-2 transport_id:3\n" +
                     "DEF456                 offline transport_id:4\n";
        var list = AdbService.ParseDevicesOutput(output);
        Assert.Equal(4, list.Count);
        Assert.Equal(DeviceState.Device, list[0].State);
        Assert.Equal("SM A525F", list[0].Model);
        Assert.False(list[0].IsWireless);
        Assert.True(list[1].IsWireless);
        Assert.Equal("Pixel 7", list[1].Model);
        Assert.Equal(DeviceState.Unauthorized, list[2].State);
        Assert.Equal(DeviceState.Offline, list[3].State);
    }

    [Fact]
    public void GnirehtetArgs_ContainSerialPortAndDns()
    {
        var svc = new GnirehtetService(new ToolPaths("/t", "/t/adb", "/t/gnirehtet", "/t/apk"), new ProcessRunner());
        Assert.Equal(new[] { "run", "R58M", "-p", "31416" }, svc.BuildRunArgs("R58M", 31416, null));
        Assert.Equal(new[] { "run", "R58M", "-p", "32000", "-d", "1.1.1.1" }, svc.BuildRunArgs("R58M", 32000, " 1.1.1.1 "));
    }

    [Fact]
    public void Format_Helpers()
    {
        Assert.Equal("0 KB", TestFormat.FormatBytes(512));
        Assert.Equal("1 KB", TestFormat.FormatBytes(1024));
        Assert.Equal("1.50 GB", TestFormat.FormatBytes((long)(1.5 * 1024 * 1024 * 1024)));
        Assert.Equal(("512", "KB/s"), TestFormat.FormatSpeed(512 * 1024));
        Assert.Equal(("1.5", "MB/s"), TestFormat.FormatSpeed(1.5 * 1024 * 1024));
        Assert.Equal("02:19:09", TestFormat.FormatDuration(new TimeSpan(2, 19, 9)));
    }

    [Fact]
    public void Sha256_KnownVector()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "abc");
            Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", UpdateService.ComputeSha256(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Localization_HasBothLanguages()
    {
        Loc.SetLanguage("ar");
        Assert.Equal("أنوبيس", Loc.T("App_Title"));
        Loc.SetLanguage("en");
        Assert.Equal("Anubis", Loc.T("App_Title"));
        Assert.Equal("Port 31416 is free", Loc.F("Diag_Port_Ok", 31416));
        Loc.SetLanguage("ar");
    }
}

public class UpdateServiceTests
{
    private sealed class StubHandler : HttpMessageHandler
    {
        public string Json { get; set; } = "";
        public string Checksums { get; set; } = "";
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.ToString();
            if (url.EndsWith("/releases/latest"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Json, Encoding.UTF8, "application/json") });
            if (url.EndsWith("SHA256SUMS.txt"))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Checksums) });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    [Fact]
    public async Task FetchLatest_ParsesReleaseAssets()
    {
        var sha = new string('a', 64);
        var handler = new StubHandler
        {
            Json = $$"""
            {
              "tag_name": "v1.2.0",
              "name": "Anubis v1.2.0",
              "body": "## Changes\n- Auto reconnect",
              "published_at": "2026-12-30T10:00:00Z",
              "html_url": "https://github.com/big7ob1/Anubis/releases/tag/v1.2.0",
              "assets": [
                { "name": "Anubis.exe", "size": 12345678, "browser_download_url": "https://example.com/Anubis.exe", "digest": "sha256:{{sha}}" },
                { "name": "SHA256SUMS.txt", "size": 90, "browser_download_url": "https://example.com/SHA256SUMS.txt" }
              ]
            }
            """,
            Checksums = $"{sha}  Anubis.exe\n"
        };
        var svc = new UpdateService("big7ob1", "Anubis", handler);
        var (rel, err) = await svc.FetchLatestAsync();
        Assert.Null(err);
        Assert.NotNull(rel);
        Assert.Equal(new Version(1, 2, 0, 0), rel!.Version);
        Assert.Equal("v1.2.0", rel.Tag);
        Assert.Equal(12345678, rel.SizeBytes);
        Assert.Equal("https://example.com/Anubis.exe", rel.DownloadUrl);
        Assert.Equal("https://example.com/SHA256SUMS.txt", rel.ChecksumsUrl);
        var expected = await svc.FetchExpectedShaAsync(rel);
        Assert.Equal(sha, expected);
    }

    [Fact]
    public async Task FetchLatest_ReturnsErrorWhenNoReleases()
    {
        var handler = new StubHandler();
        var svc = new UpdateService("big7ob1", "Anubis", new NotFoundHandler());
        var (rel, err) = await svc.FetchLatestAsync();
        Assert.Null(rel);
        Assert.Equal("no-releases", err);
    }

    private sealed class NotFoundHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}

public class ConnectionFlowTests
{
    private sealed class FakeChild : IChildProcess
    {
        private int _killed;
        public int Id => 4242;
        public bool HasExited => _killed == 1;
        public event Action<string>? Output;
        public event Action<string>? Error;
        public event Action<int>? Exited;
        public Task WaitForExitAsync(CancellationToken ct = default) => Task.CompletedTask;
        public void Kill() { if (Interlocked.Exchange(ref _killed, 1) == 0) Exited?.Invoke(137); }
        public void Dispose() { }
    }

    private sealed class FakeRunner : IProcessRunner
    {
        public bool DevicePresent;
        public string DeviceState = "device";
        public bool TunUp;
        public bool PackageInstalled;
        public readonly List<string> Calls = new();
        public FakeChild? Child;
        public long Rx = 1_000_000, Tx = 500_000;

        public Task<ProcessResult> RunAsync(string file, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct = default, IReadOnlyDictionary<string, string>? env = null)
        {
            var joined = string.Join(" ", args);
            Calls.Add(Path.GetFileName(file) + " " + joined);
            if (file.EndsWith("gnirehtet") && args.Count > 0 && args[0] == "stop")
                return Task.FromResult(new ProcessResult(0, "", ""));
            if (args.Contains("devices"))
            {
                var text = DevicePresent ? $"List of devices attached\nRMX3630 {DeviceState} product:RMX3630 model:RMX3630 device:x transport_id:1\n" : "List of devices attached\n";
                return Task.FromResult(new ProcessResult(0, text, ""));
            }
            if (args.Contains("getprop"))
                return Task.FromResult(new ProcessResult(0, "RMX3630\nRealme\n14\n34\n", ""));
            if (args.Contains("pm")) return Task.FromResult(new ProcessResult(0, PackageInstalled ? "package:com.genymobile.gnirehtet\n" : "", ""));
            if (args.Contains("install")) { PackageInstalled = true; return Task.FromResult(new ProcessResult(0, "Performing Streamed Install\nSuccess\n", "")); }
            if (args.Contains("/proc/net/dev"))
                return Task.FromResult(new ProcessResult(0, TunUp ? "Inter-|   Receive\n face |bytes packets\n  tun0: 123 1 0 0 0 0 0 0 456 1 0 0 0 0 0 0\n" : "Inter-|   Receive\n face |bytes packets\n", ""));
            if (args.Any(a => a.Contains("/sys/class/net/")))
                return Task.FromResult(new ProcessResult(0, $"{Rx}\n{Tx}\n", ""));
            if (args.Contains("pidof")) return Task.FromResult(new ProcessResult(0, TunUp ? "1234\n" : "", ""));
            if (args.Contains("settings")) return Task.FromResult(new ProcessResult(0, args.Contains("always_on_vpn_app") ? "null" : "off\n", ""));
            return Task.FromResult(new ProcessResult(0, "", ""));
        }

        public IChildProcess Start(string file, IReadOnlyList<string> args, IReadOnlyDictionary<string, string>? env = null)
        {
            Calls.Add(Path.GetFileName(file) + " " + string.Join(" ", args) + (env != null ? " [env]" : ""));
            Child = new FakeChild();
            return Child;
        }

        public string AllCalls => string.Join("\n", Calls);
    }

    private static ToolPaths Tools()
    {
        var dir = Path.Combine(Path.GetTempPath(), "anubis-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        foreach (var f in new[] { "adb", "gnirehtet", "gnirehtet.apk" }) File.WriteAllText(Path.Combine(dir, f), "x");
        return new ToolPaths(dir, Path.Combine(dir, "adb"), Path.Combine(dir, "gnirehtet"), Path.Combine(dir, "gnirehtet.apk"));
    }

    [Fact]
    public async Task FullConnect_Traffic_Disconnect_AndReconnect()
    {
        Loc.SetLanguage("en");
        var runner = new FakeRunner();
        var settings = new AppSettings { RelayPort = 49311, AutoConnect = true };
        var mgr = new ConnectionManager(Tools(), runner, settings, startWatchdog: false, internetProbe: _ => Task.FromResult(true));
        try
        {
            await mgr.InitializeAsync();
            Assert.Equal(ConnectionState.Disconnected, mgr.State);
            Assert.Contains(mgr.Diagnostics, d => d.Key == "device" && d.Status == DiagnosticStatus.Fail);

            // No device: pressing connect waits.
            await mgr.ConnectAsync();
            Assert.Equal(ConnectionState.WaitingForDevice, mgr.State);

            // Device plugged but not yet authorized.
            runner.DevicePresent = true;
            runner.DeviceState = "unauthorized";
            await mgr.TickAsync();
            Assert.Equal(ConnectionState.WaitingForAuthorization, mgr.State);
            Assert.Contains(mgr.Diagnostics, d => d.Key == "auth" && d.Status == DiagnosticStatus.Warn);

            // User approves on the phone -> auto-continues and connects.
            runner.DeviceState = "device";
            await mgr.TickAsync();
            Assert.Equal(ConnectionState.Connecting, mgr.State);
            Assert.Contains("install", runner.AllCalls);
            Assert.Contains("gnirehtet run RMX3630 -p 49311 [env]", runner.AllCalls);

            // No tun yet -> still connecting.
            await mgr.TickAsync();
            Assert.Equal(ConnectionState.Connecting, mgr.State);

            // VPN comes up.
            runner.TunUp = true;
            await mgr.TickAsync();
            Assert.Equal(ConnectionState.Connected, mgr.State);
            await mgr.TickAsync(); // first sample establishes the byte-counter baseline
            await Task.Delay(250);
            runner.Rx += 524_288; runner.Tx += 262_144;
            await mgr.TickAsync();
            Assert.True(mgr.DownBytesPerSec > 0);
            Assert.True(mgr.UpBytesPerSec > 0);
            Assert.True(mgr.TotalRxBytes > 0);

            // Disconnect.
            await mgr.DisconnectAsync();
            Assert.Equal(ConnectionState.Disconnected, mgr.State);
            Assert.Contains("gnirehtet stop RMX3630", runner.AllCalls);
            Assert.Contains("adb -s RMX3630 reverse --remove tcp:49311", runner.AllCalls);
            Assert.True(runner.Child!.HasExited);

            // Reconnect automatically after the cable is unplugged and plugged back.
            await mgr.ConnectAsync();
            Assert.Equal(ConnectionState.Connecting, mgr.State);
            await mgr.TickAsync();
            Assert.Equal(ConnectionState.Connected, mgr.State);

            runner.DevicePresent = false;
            await mgr.TickAsync();
            Assert.Equal(ConnectionState.WaitingForDevice, mgr.State);

            runner.DevicePresent = true; runner.DeviceState = "device"; runner.TunUp = false;
            await mgr.TickAsync();
            Assert.Equal(ConnectionState.Connecting, mgr.State);
            runner.TunUp = true;
            await mgr.TickAsync();
            Assert.Equal(ConnectionState.Connected, mgr.State);
        }
        finally
        {
            await mgr.DisposeAsync();
        }
    }

    [Fact]
    public async Task NoInternetOnPc_FailsWithClearError()
    {
        Loc.SetLanguage("en");
        var runner = new FakeRunner { DevicePresent = true };
        var mgr = new ConnectionManager(Tools(), runner, new AppSettings { RelayPort = 49312 }, startWatchdog: false, internetProbe: _ => Task.FromResult(false));
        try
        {
            await mgr.InitializeAsync();
            await mgr.ConnectAsync();
            Assert.Equal(ConnectionState.Error, mgr.State);
            Assert.Equal("Err_NoInternet", mgr.ErrorKey);
        }
        finally { await mgr.DisposeAsync(); }
    }
}

internal static class TestFormat
{
    public static string FormatBytes(long bytes) => bytes < 1024 ? "0 KB" : bytes < 1024L * 1024 ? $"{bytes / 1024.0:0} KB" : bytes < 1024L * 1024 * 1024 ? $"{bytes / (1024.0 * 1024):0.0} MB" : $"{bytes / (1024.0 * 1024 * 1024):0.00} GB";
    public static (string Value, string Unit) FormatSpeed(double bps) => bps >= 1024 * 1024 ? ($"{bps / (1024 * 1024):0.0#}", "MB/s") : ($"{(int)Math.Round(bps / 1024.0)}", "KB/s");
    public static string FormatDuration(TimeSpan t) => $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
}
