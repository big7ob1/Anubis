using System.Diagnostics;
using System.Text;
using Anubis.Core.Models;

namespace Anubis.Core.Services;

public interface IChildProcess : IDisposable
{
    int Id { get; }
    bool HasExited { get; }
    event Action<string>? Output;
    event Action<string>? Error;
    event Action<int>? Exited;
    Task WaitForExitAsync(CancellationToken ct = default);
    void Kill();
}

public interface IProcessRunner
{
    Task<ProcessResult> RunAsync(string file, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct = default, IReadOnlyDictionary<string, string>? env = null);
    IChildProcess Start(string file, IReadOnlyList<string> args, IReadOnlyDictionary<string, string>? env = null);
}

public sealed class ProcessRunner : IProcessRunner
{
    public async Task<ProcessResult> RunAsync(string file, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken ct = default, IReadOnlyDictionary<string, string>? env = null)
    {
        var psi = new ProcessStartInfo
        {
            FileName = file,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        if (env != null) foreach (var kv in env) psi.Environment[kv.Key] = kv.Value;

        try
        {
            using var proc = new Process { StartInfo = psi };
            if (!proc.Start())
                return new ProcessResult(-1, "", "Failed to start process: " + file);

            var stdoutTask = proc.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = proc.StandardError.ReadToEndAsync(ct);

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeout);
            try
            {
                await proc.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                return new ProcessResult(-1, SafeResult(stdoutTask), SafeResult(stderrTask), TimedOut: true);
            }

            return new ProcessResult(proc.ExitCode, await stdoutTask.ConfigureAwait(false), await stderrTask.ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            return new ProcessResult(-1, "", ex.Message);
        }
    }

    private static string SafeResult(Task<string> t)
    {
        try { return t.Wait(300) ? t.Result : ""; } catch { return ""; }
    }

    public IChildProcess Start(string file, IReadOnlyList<string> args, IReadOnlyDictionary<string, string>? env = null)
    {
        var psi = new ProcessStartInfo
        {
            FileName = file,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        if (env != null) foreach (var kv in env) psi.Environment[kv.Key] = kv.Value;

        var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var child = new ChildProcess(proc);
        proc.Start();
        child.Attach();
        return child;
    }

    private sealed class ChildProcess : IChildProcess
    {
        private readonly Process _proc;
        private int _exitedRaised;

        public ChildProcess(Process proc) => _proc = proc;
        public int Id => _proc.Id;
        public bool HasExited { get { try { return _proc.HasExited; } catch { return true; } } }
        public event Action<string>? Output;
        public event Action<string>? Error;
        public event Action<int>? Exited;

        public void Attach()
        {
            _proc.OutputDataReceived += (_, e) => { if (e.Data != null) Output?.Invoke(e.Data); };
            _proc.ErrorDataReceived += (_, e) => { if (e.Data != null) Error?.Invoke(e.Data); };
            _proc.Exited += (_, _) =>
            {
                if (Interlocked.Exchange(ref _exitedRaised, 1) == 0)
                {
                    int code = -1;
                    try { code = _proc.ExitCode; } catch { }
                    Exited?.Invoke(code);
                }
            };
            _proc.BeginOutputReadLine();
            _proc.BeginErrorReadLine();
        }

        public Task WaitForExitAsync(CancellationToken ct = default) => _proc.WaitForExitAsync(ct);

        public void Kill()
        {
            try { if (!_proc.HasExited) _proc.Kill(entireProcessTree: true); } catch { }
        }

        public void Dispose()
        {
            try { _proc.Dispose(); } catch { }
        }
    }
}
