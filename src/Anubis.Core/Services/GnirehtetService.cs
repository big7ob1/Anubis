using System.Globalization;
using Anubis.Core.Models;

namespace Anubis.Core.Services;

public sealed class GnirehtetService
{
    private readonly ToolPaths _tools;
    private readonly IProcessRunner _runner;
    private IChildProcess? _process;
    private readonly object _sync = new();

    public GnirehtetService(ToolPaths tools, IProcessRunner runner)
    {
        _tools = tools;
        _runner = runner;
    }

    public event Action<string>? Output;
    public event Action<string>? ErrorOutput;
    public event Action<int>? ProcessExited;

    public bool IsRunning
    {
        get { lock (_sync) return _process != null && !_process.HasExited; }
    }

    public int? ProcessId
    {
        get { lock (_sync) return _process?.Id; }
    }

    public IReadOnlyList<string> BuildRunArgs(string serial, int port, string? dns)
    {
        var args = new List<string> { "run", serial, "-p", port.ToString(CultureInfo.InvariantCulture) };
        if (!string.IsNullOrWhiteSpace(dns))
        {
            args.Add("-d");
            args.Add(dns.Trim());
        }
        return args;
    }

    public void StartRun(string serial, int port, string? dns)
    {
        KillProcess();
        var args = BuildRunArgs(serial, port, dns);
        var proc = _runner.Start(_tools.GnirehtetPath, args, BuildEnv());
        proc.Output += line => Output?.Invoke(line);
        proc.Error += line => ErrorOutput?.Invoke(line);
        proc.Exited += code => ProcessExited?.Invoke(code);

        lock (_sync)
        {
            _process = proc;
        }
    }

    public void KillProcess()
    {
        IChildProcess? proc;
        lock (_sync)
        {
            proc = _process;
            _process = null;
        }
        if (proc == null) return;
        try { proc.Kill(); } catch { }
        try { proc.Dispose(); } catch { }
    }

    /// <summary>gnirehtet locates adb and the APK through these environment variables.</summary>
    private IReadOnlyDictionary<string, string> BuildEnv() => new Dictionary<string, string>
    {
        ["ADB"] = _tools.AdbPath,
        ["GNIREHTET_APK"] = _tools.ApkPath
    };

    /// <summary>Asks gnirehtet to stop the Android client and removes the adb reverse rule.</summary>
    public async Task StopClientAsync(string serial, int port, CancellationToken ct = default)
    {
        await _runner.RunAsync(_tools.GnirehtetPath, new[] { "stop", serial }, TimeSpan.FromSeconds(8), ct, BuildEnv()).ConfigureAwait(false);
        await _runner.RunAsync(_tools.AdbPath, new[] { "-s", serial, "reverse", "--remove", $"tcp:{port}" }, TimeSpan.FromSeconds(6), ct).ConfigureAwait(false);
    }
}
