using System.Collections.ObjectModel;
using Anubis.Core.Models;

namespace Anubis.Core.Services;

/// <summary>
/// Orchestrates the whole reverse-tethering lifecycle: device discovery, APK install,
/// gnirehtet process, VPN detection, traffic sampling, watchdog and diagnostics.
/// </summary>
public sealed class ConnectionManager : IAsyncDisposable
{
    private const int MaxSamples = 90;

    private readonly ToolPaths _tools;
    private readonly IProcessRunner _runner;
    private readonly AdbService _adb;
    private readonly GnirehtetService _gn;
    private readonly AppSettings _settings;
    private readonly Func<CancellationToken, Task<bool>> _internetProbe;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private readonly List<TrafficSample> _samples = new();
    private readonly List<LogEntry> _logs = new();
    private readonly object _logLock = new();

    private Task? _watchdog;
    private bool _disposed;
    private bool _wantConnected;
    private string? _selectedSerial;
    private IReadOnlyList<DeviceInfo> _devices = Array.Empty<DeviceInfo>();
    private DeviceInfo? _currentDevice;
    private IReadOnlyList<DiagnosticItem> _diagnostics = Array.Empty<DiagnosticItem>();

    private string? _errorKey;
    private string? _errorDetail;
    private int _activePort;
    private string? _tunInterface;
    private DateTime? _connectedAt;
    private DateTime _startedAt;
    private DateTime _lastDevicesCheck = DateTime.MinValue;
    private DateTime _lastPropsCheck = DateTime.MinValue;
    private DateTime _lastDiag = DateTime.MinValue;
    private DateTime _lastSampleAt;
    private (long Rx, long Tx)? _lastStats;
    private long _totalRx, _totalTx;
    private double _downBps, _upBps;
    private int _lastExitCode;
    private string? _lastStderr;
    private int _recoveryAttempts;
    private int _tunnelMisses;
    private int _offlineReconnects;
    private bool _loggedWaitDevice, _loggedAuth, _loggedVpn, _loggedLost, _loggedMultiple;
    private string? _apkReadySerial;
    private bool _internetOnline;
    private DateTime _lastInternetCheck = DateTime.MinValue;

    public ConnectionManager(ToolPaths tools, IProcessRunner runner, AppSettings settings, bool startWatchdog = true,
        Func<CancellationToken, Task<bool>>? internetProbe = null)
    {
        _tools = tools;
        _runner = runner;
        _settings = settings;
        _internetProbe = internetProbe ?? (ct => NetworkProbe.HasInternetAsync(1200, ct));
        _adb = new AdbService(tools, runner);
        _gn = new GnirehtetService(tools, runner);
        _gn.Output += line => { if (!string.IsNullOrWhiteSpace(line)) Log("tunnel", line.Trim()); };
        _gn.ErrorOutput += line => { if (!string.IsNullOrWhiteSpace(line)) { _lastStderr = line.Trim(); Log("tunnel", line.Trim()); } };
        _gn.ProcessExited += code =>
        {
            _lastExitCode = code;
            if (State is ConnectionState.Connecting or ConnectionState.WaitingForVpn or ConnectionState.Connected)
                Log("warn", Loc.F("Log_ProcessExited", code));
        };
        if (startWatchdog)
            _watchdog = Task.Run(() => WatchdogLoopAsync(_cts.Token));
    }

    public ConnectionState State { get; private set; } = ConnectionState.Disconnected;
    public DeviceInfo? CurrentDevice => _currentDevice;
    public IReadOnlyList<DeviceInfo> Devices => _devices;
    public IReadOnlyList<DiagnosticItem> Diagnostics => _diagnostics;
    public ReadOnlyCollection<LogEntry> Logs { get { lock (_logLock) return _logs.ToList().AsReadOnly(); } }
    public IReadOnlyList<TrafficSample> Samples { get { lock (_samples) return _samples.ToList(); } }
    public int ActivePort => _activePort;
    public DateTime? ConnectedAt => _connectedAt;
    public double DownBytesPerSec => _downBps;
    public double UpBytesPerSec => _upBps;
    public long TotalRxBytes => _totalRx;
    public long TotalTxBytes => _totalTx;
    public string? ErrorKey => _errorKey;
    public string? ErrorDetail => _errorDetail;
    public bool NeedsDeviceSelection => State == ConnectionState.WaitingForDevice && _devices.Count(d => d.State is DeviceState.Device or DeviceState.Unauthorized) > 1 && _selectedSerial == null;
    public bool ToolsExist => File.Exists(_tools.AdbPath) && File.Exists(_tools.GnirehtetPath) && File.Exists(_tools.ApkPath);

    public event Action? StateChanged;
    public event Action? TrafficChanged;
    public event Action? DiagnosticsChanged;
    public event Action? DevicesChanged;
    public event Action<LogEntry>? LogAdded;

    // ---------------------------------------------------------------- public API

    public async Task InitializeAsync()
    {
        Log("info", Loc.T("Log_AppStarted"));
        if (!ToolsExist)
        {
            Log("error", Loc.T("Err_NoTools"));
            return;
        }
        _ = Task.Run(async () =>
        {
            try { await _adb.StartServerAsync(_cts.Token).ConfigureAwait(false); } catch { }
        });
        await RunStepAsync(wait: true).ConfigureAwait(false);
    }

    /// <summary>Runs one iteration of the state machine immediately (used by tests and manual refresh).</summary>
    public Task TickAsync() => RunStepAsync(wait: true);

    public async Task ConnectAsync()
    {
        if (!ToolsExist)
        {
            SetError("Err_NoTools", null);
            return;
        }
        _errorKey = null;
        _errorDetail = null;
        _loggedAuth = _loggedWaitDevice = _loggedVpn = _loggedLost = _loggedMultiple = false;
        _offlineReconnects = 0;
        _recoveryAttempts = 0;
        _wantConnected = true;
        SetState(ConnectionState.Preparing);
        await RunStepAsync(wait: true).ConfigureAwait(false);
    }

    public async Task DisconnectAsync()
    {
        _wantConnected = false;
        if (!await _gate.WaitAsync(0).ConfigureAwait(false))
        {
            await _gate.WaitAsync().ConfigureAwait(false);
        }
        try
        {
            await StopTunnelCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
        await RefreshDiagnosticsAsync(force: true).ConfigureAwait(false);
    }

    public async Task SelectDeviceAsync(string serial)
    {
        _selectedSerial = serial;
        _settings.LastDeviceSerial = serial;
        _loggedMultiple = false;
        _loggedWaitDevice = false;
        _loggedAuth = false;
        Log("info", Loc.F("Log_SelectedDevice", serial));
        if (_wantConnected) await RunStepAsync(wait: true).ConfigureAwait(false);
    }

    public void ClearDeviceSelection()
    {
        _selectedSerial = null;
    }

    public async Task<(bool Ok, string Message)> ConnectWirelessAsync(string hostPort)
    {
        var r = await _adb.ConnectWirelessAsync(hostPort, _cts.Token).ConfigureAwait(false);
        if (r.Ok)
        {
            Log("info", Loc.F("Log_WirelessConnected", hostPort));
            await RunStepAsync(wait: true).ConfigureAwait(false);
        }
        return r;
    }

    public Task<(bool Ok, string Message)> DisconnectWirelessAsync(string hostPort)
        => _adb.DisconnectWirelessAsync(hostPort, _cts.Token);

    public async Task<(bool Ok, string Message)> PairWirelessAsync(string hostPort, string code)
    {
        var r = await _adb.PairWirelessAsync(hostPort, code, _cts.Token).ConfigureAwait(false);
        return r;
    }

    public async Task RefreshDiagnosticsAsync(bool force = false)
    {
        if (!ToolsExist) return;
        if (!await _gate.WaitAsync(0).ConfigureAwait(false)) return;
        try
        {
            var devs = _devices;
            if (devs.Count == 0 && force)
            {
                devs = await _adb.GetDevicesAsync(true, _cts.Token).ConfigureAwait(false);
                _devices = devs;
            }
            await BuildDiagnosticsAsync(devs, _cts.Token).ConfigureAwait(false);
            _lastDiag = DateTime.UtcNow;
        }
        catch (OperationCanceledException) { }
        catch { }
        finally { _gate.Release(); }
    }

    public string ExportLogText()
    {
        List<LogEntry> logs;
        lock (_logLock) logs = _logs.ToList();
        var lines = logs.Select(l => $"[{l.Time:HH:mm:ss}] [{l.Level}] {l.Message}");
        return string.Join(Environment.NewLine, lines);
    }

    public async Task<string> ExportLogToFileAsync(string path)
    {
        await File.WriteAllTextAsync(path, ExportLogText()).ConfigureAwait(false);
        return path;
    }

    // ---------------------------------------------------------------- watchdog

    private async Task WatchdogLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(1000, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
            if (_disposed) break;
            await RunStepAsync(wait: false).ConfigureAwait(false);
        }
    }

    private async Task RunStepAsync(bool wait)
    {
        bool acquired = await _gate.WaitAsync(wait ? Timeout.Infinite : 0).ConfigureAwait(false);
        if (!acquired) return;
        try { await StepAsync(_cts.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log("error", ex.Message); }
        finally { _gate.Release(); }
    }

    private async Task StepAsync(CancellationToken ct)
    {
        if (!ToolsExist) return;
        var now = DateTime.UtcNow;

        // While connected, poll the device list every tick (cheap) but refresh device properties only every 3 s.
        bool connected = State == ConnectionState.Connected;
        bool propsDue = !connected || (now - _lastPropsCheck).TotalSeconds >= 3;
        var fresh = await _adb.GetDevicesAsync(propsDue, ct).ConfigureAwait(false);
        if (!propsDue)
        {
            foreach (var d in fresh)
            {
                var old = _devices.FirstOrDefault(x => x.Serial == d.Serial);
                if (old == null) continue;
                if (string.IsNullOrEmpty(d.Model)) d.Model = old.Model;
                if (string.IsNullOrEmpty(d.Manufacturer)) d.Manufacturer = old.Manufacturer;
                if (string.IsNullOrEmpty(d.AndroidVersion)) d.AndroidVersion = old.AndroidVersion;
                if (d.Sdk == 0) d.Sdk = old.Sdk;
            }
        }
        else
        {
            _lastPropsCheck = DateTime.UtcNow;
        }
        _lastDevicesCheck = DateTime.UtcNow;
        if (!SameDevices(fresh, _devices))
        {
            _devices = fresh;
            DevicesChanged?.Invoke();
        }

        if (!_wantConnected)
        {
            UpdateIdleDevice();
            if ((DateTime.UtcNow - _lastDiag).TotalSeconds > 3)
            {
                await BuildDiagnosticsAsync(_devices, ct).ConfigureAwait(false);
                _lastDiag = DateTime.UtcNow;
            }
            return;
        }

        switch (State)
        {
            case ConnectionState.Disconnected:
            case ConnectionState.Error:
            case ConnectionState.Preparing:
            case ConnectionState.WaitingForDevice:
            case ConnectionState.WaitingForAuthorization:
                await StepConnectAsync(ct).ConfigureAwait(false);
                break;
            case ConnectionState.Connecting:
                await EnsureDeviceStillThereAsync(ct).ConfigureAwait(false);
                if (State == ConnectionState.Connecting) await StepConnectingAsync(ct).ConfigureAwait(false);
                break;
            case ConnectionState.WaitingForVpn:
                await EnsureDeviceStillThereAsync(ct).ConfigureAwait(false);
                if (State == ConnectionState.WaitingForVpn) await StepWaitingVpnAsync(ct).ConfigureAwait(false);
                break;
            case ConnectionState.Connected:
                await EnsureDeviceStillThereAsync(ct).ConfigureAwait(false);
                if (State == ConnectionState.Connected) await StepConnectedAsync(ct).ConfigureAwait(false);
                break;
            default:
                break;
        }

        if ((DateTime.UtcNow - _lastDiag).TotalSeconds > 2.5 && State != ConnectionState.Connected)
        {
            await BuildDiagnosticsAsync(_devices, ct).ConfigureAwait(false);
            _lastDiag = DateTime.UtcNow;
        }
    }

    private async Task EnsureDeviceStillThereAsync(CancellationToken ct)
    {
        var cur = _devices.FirstOrDefault(d => d.Serial == _selectedSerial);
        if (cur == null)
        {
            await LoseDeviceAsync("missing", ct).ConfigureAwait(false);
            return;
        }
        if (cur.State == DeviceState.Unauthorized)
        {
            await LoseDeviceAsync("unauthorized", ct).ConfigureAwait(false);
            return;
        }
        if (cur.State == DeviceState.Offline)
        {
            if (_offlineReconnects < 2)
            {
                _offlineReconnects++;
                await _adb.ReconnectOfflineAsync(ct).ConfigureAwait(false);
                return;
            }
            await LoseDeviceAsync("offline", ct).ConfigureAwait(false);
            return;
        }
        if (cur.State == DeviceState.Device)
        {
            _currentDevice = cur;
            _offlineReconnects = 0;
        }
    }

    private async Task LoseDeviceAsync(string reason, CancellationToken ct)
    {
        if (!_loggedLost)
        {
            _loggedLost = true;
            Log("warn", Loc.T("Log_DeviceLost"));
        }
        _gn.KillProcess();
        _connectedAt = null;
        _tunInterface = null;
        _lastStats = null;
        _downBps = _upBps = 0;
        _tunnelMisses = 0;
        _wantConnected = true; // keep trying: reconnect automatically when the phone is back
        if (_selectedSerial != null)
            _currentDevice = _devices.FirstOrDefault(d => d.Serial == _selectedSerial);
        if (reason == "unauthorized")
        {
            SetState(ConnectionState.WaitingForAuthorization);
            if (!_loggedAuth) { _loggedAuth = true; Log("info", Loc.T("Log_WaitAuth")); }
        }
        else
        {
            SetState(ConnectionState.WaitingForDevice);
        }
        TrafficChanged?.Invoke();
        await BuildDiagnosticsAsync(_devices, ct).ConfigureAwait(false);
        _lastDiag = DateTime.UtcNow;
    }

    private void UpdateIdleDevice()
    {
        DeviceInfo? dev = null;
        if (_selectedSerial != null) dev = _devices.FirstOrDefault(d => d.Serial == _selectedSerial);
        dev ??= _devices.FirstOrDefault(d => d.State == DeviceState.Device);
        dev ??= _devices.FirstOrDefault();
        if (!ReferenceEquals(dev, _currentDevice))
        {
            _currentDevice = dev;
        }
    }

    // ---------------------------------------------------------------- connect flow

    private async Task StepConnectAsync(CancellationToken ct)
    {
        if (_gn.IsRunning) _gn.KillProcess();

        DeviceInfo? dev = null;
        if (_selectedSerial != null) dev = _devices.FirstOrDefault(d => d.Serial == _selectedSerial);
        if (dev == null)
        {
            var usable = _devices.Where(d => d.State is DeviceState.Device or DeviceState.Unauthorized or DeviceState.Offline).ToList();
            if (usable.Count == 1) dev = usable[0];
            else if (usable.Count > 1)
            {
                var prev = _settings.LastDeviceSerial != null ? usable.FirstOrDefault(d => d.Serial == _settings.LastDeviceSerial) : null;
                if (prev != null) dev = prev;
                else
                {
                    SetState(ConnectionState.WaitingForDevice, "Err_SelectDevice");
                    if (!_loggedMultiple) { _loggedMultiple = true; Log("info", Loc.T("Log_MultipleDevices")); }
                    await BuildDiagnosticsAsync(_devices, ct).ConfigureAwait(false);
                    return;
                }
            }
            else if (_devices.Count == 1) dev = _devices[0];
        }

        if (dev == null)
        {
            _currentDevice = null;
            SetState(ConnectionState.WaitingForDevice);
            if (!_loggedWaitDevice) { _loggedWaitDevice = true; Log("info", Loc.T("Log_WaitDevice")); }
            await BuildDiagnosticsAsync(_devices, ct).ConfigureAwait(false);
            return;
        }

        _selectedSerial = dev.Serial;
        _currentDevice = dev;
        _settings.LastDeviceSerial = dev.Serial;

        if (dev.State == DeviceState.Unauthorized)
        {
            SetState(ConnectionState.WaitingForAuthorization);
            if (!_loggedAuth) { _loggedAuth = true; Log("info", Loc.T("Log_WaitAuth")); }
            await BuildDiagnosticsAsync(_devices, ct).ConfigureAwait(false);
            return;
        }
        if (dev.State == DeviceState.Offline)
        {
            if (_offlineReconnects < 2)
            {
                _offlineReconnects++;
                await _adb.ReconnectOfflineAsync(ct).ConfigureAwait(false);
            }
            SetState(ConnectionState.WaitingForDevice, "Err_Offline");
            await BuildDiagnosticsAsync(_devices, ct).ConfigureAwait(false);
            return;
        }
        if (dev.State != DeviceState.Device)
        {
            SetState(ConnectionState.WaitingForDevice);
            await BuildDiagnosticsAsync(_devices, ct).ConfigureAwait(false);
            return;
        }

        _offlineReconnects = 0;
        if (!_loggedLost) Log("info", Loc.F("Log_DeviceDetected", dev.DisplayName, dev.IsWireless ? "Wi-Fi" : "USB"));
        else Log("info", Loc.T("Log_ConnectedAgain"));

        if (dev.Sdk is > 0 and < 21)
        {
            await FailAsync("Err_OldAndroid", null, ct).ConfigureAwait(false);
            return;
        }

        SetState(ConnectionState.Preparing);
        var online = await _internetProbe(ct).ConfigureAwait(false);
        _internetOnline = online;
        _lastInternetCheck = DateTime.UtcNow;
        if (!online)
        {
            Log("error", Loc.T("Log_PcOffline"));
            await FailAsync("Err_NoInternet", null, ct).ConfigureAwait(false);
            return;
        }

        // Make sure the gnirehtet APK is installed.
        if (_apkReadySerial != dev.Serial)
        {
            var installed = await _adb.IsPackageInstalledAsync(dev.Serial, ct).ConfigureAwait(false);
            if (!installed)
            {
                SetState(ConnectionState.Installing);
                Log("info", Loc.T("Log_Installing"));
                var (ok, msg) = await _adb.InstallApkAsync(dev.Serial, ct).ConfigureAwait(false);
                if (!ok)
                {
                    Log("error", Loc.F("Log_InstallFailed", msg));
                    await FailAsync("Err_Install", msg, ct).ConfigureAwait(false);
                    return;
                }
                Log("info", Loc.T("Log_Installed"));
            }
            _apkReadySerial = dev.Serial;
        }

        // Pick a free relay port.
        int preferred = _settings.RelayPort;
        int port = preferred;
        if (PortUtils.IsPortInUse(preferred))
        {
            port = PortUtils.FindFreePort(preferred + 1);
            if (port == preferred + 1 && PortUtils.IsPortInUse(port))
            {
                await FailAsync("Err_PortBusy", preferred.ToString(), ct).ConfigureAwait(false);
                return;
            }
            Log("warn", Loc.F("Log_PortBusy", preferred, port));
        }
        _activePort = port;

        _lastStderr = null;
        _tunnelMisses = 0;
        _recoveryAttempts = 0;
        _connectedAt = null;
        _tunInterface = null;
        _lastStats = null;
        _totalRx = _totalTx = 0;
        _downBps = _upBps = 0;
        lock (_samples) _samples.Clear();
        _startedAt = DateTime.UtcNow;

        Log("info", Loc.F("Log_StartingTunnel", port));
        SetState(ConnectionState.Connecting);
        _gn.StartRun(dev.Serial, port, _settings.Dns);
        await BuildDiagnosticsAsync(_devices, ct).ConfigureAwait(false);
    }

    private async Task StepConnectingAsync(CancellationToken ct)
    {
        var dev = _currentDevice;
        if (dev == null) return;

        if (!_gn.IsRunning)
        {
            var detail = _lastStderr ?? (_lastExitCode != 0 ? $"exit {_lastExitCode}" : null);
            await FailAsync("Err_TunnelStart", detail, ct).ConfigureAwait(false);
            return;
        }

        var iface = await _adb.FindTunInterfaceAsync(dev.Serial, ct).ConfigureAwait(false);
        if (iface != null)
        {
            GoConnected(iface);
            return;
        }

        double elapsed = (DateTime.UtcNow - _startedAt).TotalSeconds;
        if (elapsed > 9)
        {
            var appRunning = await _adb.IsAppProcessRunningAsync(dev.Serial, ct).ConfigureAwait(false);
            if (appRunning)
            {
                SetState(ConnectionState.WaitingForVpn);
                if (!_loggedVpn) { _loggedVpn = true; Log("info", Loc.T("Log_WaitVpn")); }
                await BuildDiagnosticsAsync(_devices, ct).ConfigureAwait(false);
            }
            else if (elapsed > 25)
            {
                await FailAsync("Err_TunnelStart", _lastStderr, ct).ConfigureAwait(false);
            }
        }
        else if (elapsed > 60)
        {
            await FailAsync("Err_Timeout", null, ct).ConfigureAwait(false);
        }
    }

    private async Task StepWaitingVpnAsync(CancellationToken ct)
    {
        var dev = _currentDevice;
        if (dev == null) return;
        if (!_gn.IsRunning)
        {
            await FailAsync("Err_TunnelStart", _lastStderr, ct).ConfigureAwait(false);
            return;
        }
        var iface = await _adb.FindTunInterfaceAsync(dev.Serial, ct).ConfigureAwait(false);
        if (iface != null)
        {
            GoConnected(iface);
            return;
        }
        double elapsed = (DateTime.UtcNow - _startedAt).TotalSeconds;
        if (elapsed > 180)
        {
            await FailAsync("Err_Timeout", null, ct).ConfigureAwait(false);
        }
    }

    private void GoConnected(string iface)
    {
        _tunInterface = iface;
        _connectedAt = DateTime.UtcNow;
        _tunnelMisses = 0;
        _loggedVpn = false;
        _loggedLost = false;
        SetState(ConnectionState.Connected);
        Log("info", Loc.F("Log_Connected", _activePort));
        _lastStats = null;
        _downBps = _upBps = 0;
        lock (_samples) _samples.Clear();
        TrafficChanged?.Invoke();
    }

    private async Task StepConnectedAsync(CancellationToken ct)
    {
        var dev = _currentDevice;
        if (dev == null) { await LoseDeviceAsync("missing", ct).ConfigureAwait(false); return; }

        if (!_gn.IsRunning)
        {
            await TryRecoverAsync("Err_ProcessDied", ct).ConfigureAwait(false);
            return;
        }

        _tunInterface ??= await _adb.FindTunInterfaceAsync(dev.Serial, ct).ConfigureAwait(false);
        if (_tunInterface == null)
        {
            _tunnelMisses++;
            if (_tunnelMisses >= 3)
                await TryRecoverAsync("Err_ProcessDied", ct).ConfigureAwait(false);
            return;
        }

        var stats = await _adb.GetInterfaceStatsAsync(dev.Serial, _tunInterface, ct).ConfigureAwait(false);
        if (stats == null)
        {
            _tunnelMisses++;
            if (_tunnelMisses >= 4)
                await TryRecoverAsync("Err_ProcessDied", ct).ConfigureAwait(false);
            return;
        }
        _tunnelMisses = 0;

        var now = DateTime.UtcNow;
        if (_lastStats is { } prev)
        {
            double dt = (now - _lastSampleAt).TotalSeconds;
            if (dt > 0.15)
            {
                long dRx = Math.Max(0, stats.Value.Rx - prev.Rx);
                long dTx = Math.Max(0, stats.Value.Tx - prev.Tx);
                _totalRx += dRx;
                _totalTx += dTx;
                _downBps = dRx / dt;
                _upBps = dTx / dt;
                lock (_samples)
                {
                    _samples.Add(new TrafficSample(now, _downBps, _upBps));
                    if (_samples.Count > MaxSamples) _samples.RemoveAt(0);
                }
            }
        }
        _lastStats = stats;
        _lastSampleAt = now;
        _recoveryAttempts = 0;
        TrafficChanged?.Invoke();
    }

    private async Task TryRecoverAsync(string errorKey, CancellationToken ct)
    {
        var dev = _currentDevice;
        if (dev == null) return;
        if (_recoveryAttempts >= 3)
        {
            await FailAsync(errorKey, _lastStderr, ct).ConfigureAwait(false);
            return;
        }
        _recoveryAttempts++;
        Log("warn", Loc.T("Log_AutoRecover"));
        _gn.KillProcess();
        _connectedAt = null;
        _tunInterface = null;
        _lastStats = null;
        _downBps = _upBps = 0;
        _totalRx = _totalTx = 0;
        lock (_samples) _samples.Clear();
        _startedAt = DateTime.UtcNow;
        _lastStderr = null;
        int port = _activePort != 0 ? _activePort : _settings.RelayPort;
        SetState(ConnectionState.Connecting);
        _gn.StartRun(dev.Serial, port, _settings.Dns);
        TrafficChanged?.Invoke();
        await Task.CompletedTask.ConfigureAwait(false);
    }

    private async Task FailAsync(string key, string? detail, CancellationToken ct)
    {
        if (State is ConnectionState.Connecting or ConnectionState.WaitingForVpn)
            _gn.KillProcess();
        _wantConnected = false;
        _errorKey = key;
        _errorDetail = detail;
        _connectedAt = null;
        _downBps = _upBps = 0;
        SetState(ConnectionState.Error);
        Log("error", Loc.T("Log_Error") + " " + Loc.T(key) + (string.IsNullOrWhiteSpace(detail) ? "" : " (" + detail + ")"));
        await BuildDiagnosticsAsync(_devices, ct).ConfigureAwait(false);
    }

    private async Task StopTunnelCoreAsync()
    {
        var serial = _selectedSerial ?? _currentDevice?.Serial;
        bool wasActive = _gn.IsRunning || State is ConnectionState.Connected or ConnectionState.Connecting or ConnectionState.WaitingForVpn;
        if (!wasActive)
        {
            SetState(ConnectionState.Disconnected);
            return;
        }
        SetState(ConnectionState.Disconnecting);
        Log("info", Loc.T("Log_StopClient"));
        try
        {
            if (serial != null)
            {
                var port = _activePort != 0 ? _activePort : _settings.RelayPort;
                await _adb.RemoveReverseAsync(serial, port, _cts.Token).ConfigureAwait(false);
                await _gn.StopClientAsync(serial, port, _cts.Token).ConfigureAwait(false);
            }
        }
        catch { }
        _gn.KillProcess();
        _connectedAt = null;
        _tunInterface = null;
        _lastStats = null;
        _downBps = _upBps = 0;
        _totalRx = _totalTx = 0;
        lock (_samples) _samples.Clear();
        TrafficChanged?.Invoke();
        SetState(ConnectionState.Disconnected);
        Log("info", Loc.T("Log_Disconnected"));
    }

    private void SetError(string key, string? detail)
    {
        _errorKey = key;
        _errorDetail = detail;
        SetState(ConnectionState.Error);
    }

    private void SetState(ConnectionState state, string? errorKey = null)
    {
        if (errorKey != null) _errorKey = errorKey;
        bool changed = State != state;
        State = state;
        if (changed) StateChanged?.Invoke();
        else if (errorKey != null) StateChanged?.Invoke();
    }

    // ---------------------------------------------------------------- diagnostics

    private async Task BuildDiagnosticsAsync(IReadOnlyList<DeviceInfo> devices, CancellationToken ct)
    {
        var items = new List<DiagnosticItem>();
        DeviceInfo? dev = null;
        if (_selectedSerial != null) dev = devices.FirstOrDefault(d => d.Serial == _selectedSerial);
        dev ??= _currentDevice != null ? devices.FirstOrDefault(d => d.Serial == _currentDevice.Serial) : null;
        dev ??= devices.FirstOrDefault(d => d.State == DeviceState.Device) ?? devices.FirstOrDefault();

        // 1. Device presence
        if (dev == null)
        {
            items.Add(new DiagnosticItem("device", DiagnosticStatus.Fail, Loc.T("Diag_Device_Title"), Loc.T("Diag_Device_None") + " · " + Loc.T("Diag_Device_NoneDetail")));
            items.Add(new DiagnosticItem("auth", DiagnosticStatus.Info, Loc.T("Diag_Auth_Title"), Loc.T("Info_None")));
        }
        else if (dev.State == DeviceState.Unauthorized)
        {
            items.Add(new DiagnosticItem("device", DiagnosticStatus.Ok, Loc.T("Diag_Device_Title"), Loc.T("Diag_Auth_Wait")));
            items.Add(new DiagnosticItem("auth", DiagnosticStatus.Warn, Loc.T("Diag_Auth_Title"), Loc.T("Diag_Auth_WaitDetail")));
        }
        else if (dev.State == DeviceState.Offline)
        {
            items.Add(new DiagnosticItem("device", DiagnosticStatus.Fail, Loc.T("Diag_Device_Title"), Loc.T("Diag_Device_Offline") + " · " + Loc.T("Diag_Device_OfflineDetail")));
            items.Add(new DiagnosticItem("auth", DiagnosticStatus.Info, Loc.T("Diag_Auth_Title"), Loc.T("Info_None")));
        }
        else if (dev.State != DeviceState.Device)
        {
            items.Add(new DiagnosticItem("device", DiagnosticStatus.Warn, Loc.T("Diag_Device_Title"), dev.State.ToString()));
            items.Add(new DiagnosticItem("auth", DiagnosticStatus.Info, Loc.T("Diag_Auth_Title"), Loc.T("Info_None")));
        }
        else
        {
            items.Add(new DiagnosticItem("device", DiagnosticStatus.Ok, Loc.T("Diag_Device_Title"), Loc.F("Diag_Device_Ok", dev.DisplayName, dev.IsWireless ? "Wi-Fi" : "USB")));
            items.Add(new DiagnosticItem("auth", DiagnosticStatus.Ok, Loc.T("Diag_Auth_Title"), Loc.T("Diag_Auth_OkDetail")));
            if (dev.Sdk is > 0 and < 21)
                items.Add(new DiagnosticItem("android", DiagnosticStatus.Fail, Loc.T("Diag_OldAndroid"), Loc.T("Diag_OldAndroidDetail")));

            // APK
            bool installed = _apkReadySerial == dev.Serial || await _adb.IsPackageInstalledAsync(dev.Serial, ct).ConfigureAwait(false);
            if (installed)
            {
                _apkReadySerial = dev.Serial;
                items.Add(new DiagnosticItem("apk", DiagnosticStatus.Ok, Loc.T("Diag_Apk_Title"), Loc.T("Diag_Apk_Ok")));
            }
            else
            {
                items.Add(new DiagnosticItem("apk", DiagnosticStatus.Info, Loc.T("Diag_Apk_Title"), Loc.T("Diag_Apk_Will")));
            }

            // Private DNS
            var dns = await _adb.GetPrivateDnsModeAsync(dev.Serial, ct).ConfigureAwait(false);
            if (string.Equals(dns, "hostname", StringComparison.OrdinalIgnoreCase))
                items.Add(new DiagnosticItem("dns", DiagnosticStatus.Warn, Loc.T("Diag_Dns_Title"), Loc.T("Diag_Dns_Warn") + " · " + Loc.T("Diag_Dns_WarnDetail")));
            else
                items.Add(new DiagnosticItem("dns", DiagnosticStatus.Ok, Loc.T("Diag_Dns_Title"), Loc.T("Diag_Dns_Ok")));

            // Always-on VPN
            var alwaysVpn = await _adb.GetAlwaysOnVpnAppAsync(dev.Serial, ct).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(alwaysVpn) && !alwaysVpn.Contains(AdbService.GnirehtetPackage, StringComparison.Ordinal))
                items.Add(new DiagnosticItem("alwaysvpn", DiagnosticStatus.Warn, Loc.T("Diag_AlwaysVpn_Title"), Loc.F("Diag_AlwaysVpn_Warn", alwaysVpn) + " · " + Loc.T("Diag_AlwaysVpn_WarnDetail")));
            else
                items.Add(new DiagnosticItem("alwaysvpn", DiagnosticStatus.Ok, Loc.T("Diag_AlwaysVpn_Title"), Loc.T("Diag_AlwaysVpn_Ok")));
        }

        // Internet
        if ((DateTime.UtcNow - _lastInternetCheck).TotalSeconds > 6)
        {
            _internetOnline = await _internetProbe(ct).ConfigureAwait(false);
            _lastInternetCheck = DateTime.UtcNow;
        }
        items.Add(_internetOnline
            ? new DiagnosticItem("internet", DiagnosticStatus.Ok, Loc.T("Diag_Internet_Title"), Loc.T("Diag_Internet_Ok"))
            : new DiagnosticItem("internet", DiagnosticStatus.Fail, Loc.T("Diag_Internet_Title"), Loc.T("Diag_Internet_Fail") + " · " + Loc.T("Diag_Internet_FailDetail")));

        // Tunnel port
        int preferred = _settings.RelayPort;
        if (State is ConnectionState.Connected or ConnectionState.Connecting or ConnectionState.WaitingForVpn && _gn.IsRunning)
        {
            items.Add(new DiagnosticItem("port", DiagnosticStatus.Ok, Loc.T("Diag_Port_Title"), Loc.F("Diag_Port_Ready", _activePort != 0 ? _activePort : preferred)));
        }
        else if (!PortUtils.IsPortInUse(preferred))
        {
            items.Add(new DiagnosticItem("port", DiagnosticStatus.Ok, Loc.T("Diag_Port_Title"), Loc.F("Diag_Port_Ok", preferred)));
        }
        else
        {
            int alt = PortUtils.FindFreePort(preferred + 1);
            if (alt > preferred && !PortUtils.IsPortInUse(alt))
                items.Add(new DiagnosticItem("port", DiagnosticStatus.Warn, Loc.T("Diag_Port_Title"), Loc.F("Diag_Port_Alt", preferred, alt)));
            else
                items.Add(new DiagnosticItem("port", DiagnosticStatus.Fail, Loc.T("Diag_Port_Title"), Loc.F("Diag_Port_Busy", preferred) + " · " + Loc.T("Diag_Port_BusyDetail")));
        }

        // VPN permission / tunnel
        if (State == ConnectionState.Connected)
            items.Add(new DiagnosticItem("vpn", DiagnosticStatus.Ok, Loc.T("Diag_Vpn_Title"), Loc.T("Diag_Vpn_Ok")));
        else if (State == ConnectionState.WaitingForVpn)
            items.Add(new DiagnosticItem("vpn", DiagnosticStatus.Warn, Loc.T("Diag_Vpn_Title"), Loc.T("Diag_Vpn_Wait") + " · " + Loc.T("Diag_Vpn_WaitDetail")));
        else
            items.Add(new DiagnosticItem("vpn", DiagnosticStatus.Info, Loc.T("Diag_Vpn_Title"), Loc.T("Diag_Vpn_Info")));

        _diagnostics = items;
        DiagnosticsChanged?.Invoke();
    }

    // ---------------------------------------------------------------- helpers

    private void Log(string level, string message)
    {
        var entry = new LogEntry(DateTime.Now, level, message);
        lock (_logLock)
        {
            _logs.Add(entry);
            if (_logs.Count > 500) _logs.RemoveRange(0, _logs.Count - 500);
        }
        LogAdded?.Invoke(entry);
    }

    private static bool SameDevices(IReadOnlyList<DeviceInfo> a, IReadOnlyList<DeviceInfo> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i].Serial != b[i].Serial || a[i].State != b[i].State || a[i].Model != b[i].Model ||
                a[i].AndroidVersion != b[i].AndroidVersion || a[i].Manufacturer != b[i].Manufacturer) return false;
        }
        return true;
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            _wantConnected = false;
            try { _cts.Cancel(); } catch { }
            if (_watchdog != null) { try { await _watchdog.ConfigureAwait(false); } catch { } }
            var serial = _selectedSerial ?? _currentDevice?.Serial;
            if (_gn.IsRunning)
            {
                try
                {
                    if (serial != null)
                    {
                        await _adb.RemoveReverseAsync(serial, _activePort != 0 ? _activePort : _settings.RelayPort).ConfigureAwait(false);
                        await _gn.StopClientAsync(serial, _activePort != 0 ? _activePort : _settings.RelayPort).ConfigureAwait(false);
                    }
                }
                catch { }
                _gn.KillProcess();
            }
        }
        finally
        {
            _cts.Dispose();
            _gate.Dispose();
        }
    }
}
