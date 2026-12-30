using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Media;
using Avalonia.Threading;
using Anubis.Core.Models;
using Anubis.Core.Services;
using Anubis.Services;

namespace Anubis.ViewModels;

public sealed class QuickCheckVM
{
    public string Title { get; init; } = "";
    public string Glyph { get; init; } = "✓";
    public string State { get; init; } = "ok";
    public IBrush Bg { get; init; } = Brushes.Transparent;
    public IBrush Border { get; init; } = Brushes.Transparent;
    public IBrush Fg { get; init; } = Brushes.White;
    public IBrush GlyphBg { get; init; } = Brushes.Transparent;
}

public sealed class DiagVM
{
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public string StatusText { get; init; } = "";
    public string Glyph { get; init; } = "✓";
    public IBrush Bg { get; init; } = Brushes.Transparent;
    public IBrush Border { get; init; } = Brushes.Transparent;
    public IBrush Fg { get; init; } = Brushes.White;
    public IBrush GlyphBg { get; init; } = Brushes.Transparent;
}

public sealed class EventVM
{
    public string Time { get; init; } = "";
    public string Text { get; init; } = "";
    public IBrush Dot { get; init; } = Brushes.Gray;
}

public sealed class LogVM
{
    public string Time { get; init; } = "";
    public string Text { get; init; } = "";
    public IBrush Dot { get; init; } = Brushes.Gray;
    public IBrush TextBrush { get; init; } = Brushes.White;
}

public sealed class DeviceChoiceVM
{
    public string Serial { get; init; } = "";
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
}

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly ConnectionManager _manager;
    private readonly SettingsStore _store;
    private readonly DispatcherTimer _timer;
    private string _ifaceName = "-";
    private bool _pcOnline;
    private int _tick;
    private readonly List<TrafficSample> _demoSamples = new();
    private readonly List<(string Time, string Text, string Level)> _demoEvents = new();
    private readonly IReadOnlyList<DiagnosticItem>? _demoDiag;
    private readonly DeviceInfo? _demoDevice;
    private readonly ConnectionState? _demoState;
    private readonly DateTime _demoConnectedAt;

    public SettingsViewModel SettingsVM { get; }
    public ObservableCollection<QuickCheckVM> QuickChecks { get; } = new();
    public ObservableCollection<DiagVM> Diagnostics { get; } = new();
    public ObservableCollection<EventVM> Events { get; } = new();
    public ObservableCollection<LogVM> Logs { get; } = new();
    public ObservableCollection<DeviceChoiceVM> DeviceChoices { get; } = new();

    public MainViewModel(ConnectionManager manager, SettingsStore store, UpdateService updates)
    {
        _manager = manager;
        _store = store;
        SettingsVM = new SettingsViewModel(store, updates, RaiseAll, OnLanguageChanged);
        SettingsVM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(SettingsViewModel.HasUpdate) or nameof(SettingsViewModel.UpdateBadge))
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasUpdateBadge)));
        };

        _manager.StateChanged += () => OnUi(() => { RefreshIfChanged(); RaiseAll(); });
        _manager.DevicesChanged += () => OnUi(() => { RebuildDeviceChoices(); RaiseAll(); });
        _manager.DiagnosticsChanged += () => OnUi(() => { RebuildDiagnostics(); RaiseAll(); });
        _manager.TrafficChanged += () => OnUi(RaiseTraffic);
        _manager.LogAdded += e => OnUi(() => AddLog(e));

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => OnTick();
        _timer.Start();

        var demo = App.DemoMode;
        if (demo is "connected" or "waiting")
        {
            _pcOnline = true;
            if (demo == "connected")
            {
                _demoState = ConnectionState.Connected;
                _demoConnectedAt = DateTime.UtcNow - new TimeSpan(2, 19, 9);
                _demoDevice = new DeviceInfo { Serial = "RMX3630", State = DeviceState.Device, Model = "RMX3630", Manufacturer = "Realme", AndroidVersion = "14", Sdk = 34 };
                _demoDiag = new List<DiagnosticItem>
                {
                    new("device", DiagnosticStatus.Ok, Loc.T("Diag_Device_Title"), Loc.F("Diag_Device_Ok", "RMX3630", "USB")),
                    new("auth", DiagnosticStatus.Ok, Loc.T("Diag_Auth_Title"), Loc.T("Diag_Auth_OkDetail")),
                    new("apk", DiagnosticStatus.Ok, Loc.T("Diag_Apk_Title"), Loc.T("Diag_Apk_Ok")),
                    new("internet", DiagnosticStatus.Ok, Loc.T("Diag_Internet_Title"), Loc.T("Diag_Internet_Ok")),
                    new("port", DiagnosticStatus.Ok, Loc.T("Diag_Port_Title"), Loc.F("Diag_Port_Ready", 31416)),
                    new("vpn", DiagnosticStatus.Ok, Loc.T("Diag_Vpn_Title"), Loc.T("Diag_Vpn_Ok")),
                };
                var rnd = new Random(7);
                var t0 = DateTime.UtcNow - TimeSpan.FromSeconds(70);
                for (int i = 0; i < 70; i++)
                {
                    double dn = (350 + 150 * Math.Sin(i / 5.0) + 70 * Math.Sin(i / 2.3) + rnd.Next(-25, 25)) * 1024;
                    double up = (140 + 60 * Math.Sin(i / 4.0 + 1) + 30 * Math.Sin(i / 2.0) + rnd.Next(-12, 12)) * 1024;
                    _demoSamples.Add(new TrafficSample(t0 + TimeSpan.FromSeconds(i), Math.Max(20000, dn), Math.Max(10000, up)));
                }
                _demoEvents.Add(("14:03:22", Loc.F("Log_Connected", 31416), "info"));
                _demoEvents.Add(("14:03:19", Loc.T("Log_Installed"), "tunnel"));
                _demoEvents.Add(("14:03:15", Loc.T("Log_Fingerprint"), "info"));
            }
            else
            {
                _demoState = ConnectionState.WaitingForAuthorization;
                _demoDevice = new DeviceInfo { Serial = "RMX3630", State = DeviceState.Unauthorized, Model = "RMX3630", Manufacturer = "Realme", AndroidVersion = "14", Sdk = 34 };
                _demoDiag = new List<DiagnosticItem>
                {
                    new("device", DiagnosticStatus.Ok, Loc.T("Diag_Device_Title"), Loc.T("Diag_Auth_Wait")),
                    new("auth", DiagnosticStatus.Warn, Loc.T("Diag_Auth_Title"), Loc.T("Diag_Auth_WaitDetail")),
                    new("internet", DiagnosticStatus.Ok, Loc.T("Diag_Internet_Title"), Loc.T("Diag_Internet_Ok")),
                    new("port", DiagnosticStatus.Ok, Loc.T("Diag_Port_Title"), Loc.F("Diag_Port_Ok", 31416)),
                    new("vpn", DiagnosticStatus.Info, Loc.T("Diag_Vpn_Title"), Loc.T("Diag_Vpn_Info")),
                };
                _demoEvents.Add(("14:21:47", Loc.T("Log_WaitFingerprint"), "warn"));
                _demoEvents.Add(("14:21:45", Loc.T("Log_DevicePlugged"), "info"));
                _demoEvents.Add(("14:21:45", Loc.T("Log_DiagAdbOk"), "info"));
            }
        }

        RebuildDiagnostics();
        RebuildLogs();
        var iface = NetworkProbe.GetActiveInterface();
        _ifaceName = iface.Name;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<string>? PageChanged;
    public event Action? LanguageChanged;

    public ConnectionManager Manager => _manager;
    public AppSettings Settings => _store.Settings;
    public string CurrentPage { get; private set; } = "home";
    public bool HasUpdateBadge => SettingsVM.HasUpdate;

    // ---------------------------------------------------------------- navigation

    public void Navigate(string page)
    {
        CurrentPage = page;
        PageChanged?.Invoke(page);
        if (page == "diagnostics") _ = _manager.RefreshDiagnosticsAsync(force: true);
        if (page == "settings") RaiseAll();
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentPage)));
    }

    public async Task StartAsync()
    {
        if (_demoState != null)
        {
            RaiseAll();
            return;
        }
        await _manager.InitializeAsync();
        if (Settings.AutoCheckUpdates)
        {
            var last = Settings.LastUpdateCheck;
            if (last == null || DateTime.UtcNow - last.Value > TimeSpan.FromHours(24))
            {
                Settings.LastUpdateCheck = DateTime.UtcNow;
                _store.Save();
                _ = SettingsVM.CheckForUpdatesAsync(userInitiated: false);
            }
        }
    }

    // ---------------------------------------------------------------- actions

    public async Task PrimaryActionAsync()
    {
        if (State is ConnectionState.Disconnected or ConnectionState.Error)
            await _manager.ConnectAsync();
        else
            await _manager.DisconnectAsync();
    }

    public async Task ConnectOnlyAsync() => await _manager.ConnectAsync();
    public async Task DisconnectAsync() => await _manager.DisconnectAsync();
    public async Task SelectDeviceAsync(string serial) => await _manager.SelectDeviceAsync(serial);
    public void RefreshDiagnostics() => _ = _manager.RefreshDiagnosticsAsync(force: true);

    public string ExportLog()
    {
        try
        {
            var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrWhiteSpace(docs) || !Directory.Exists(docs)) docs = SettingsStore.DefaultDataDir();
            var path = Path.Combine(docs, $"Anubis-log-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            _manager.ExportLogToFileAsync(path).GetAwaiter().GetResult();
            LogExportInfo = Loc.F("Logs_Exported", path);
            return path;
        }
        catch (Exception ex)
        {
            LogExportInfo = ex.Message;
            return "";
        }
    }

    private string _logExportInfo = "";
    public string LogExportInfo { get => _logExportInfo; private set { _logExportInfo = value; OnPropertyChanged(); } }
    public bool NoLogs => Logs.Count == 0;

    // ---------------------------------------------------------------- core state

    private ConnectionState State => _demoState ?? _manager.State;

    private string StateKey => State switch
    {
        ConnectionState.Connected => "Connected",
        ConnectionState.Preparing => "Preparing",
        ConnectionState.Installing => "Installing",
        ConnectionState.Connecting => "Connecting",
        ConnectionState.WaitingForDevice => "WaitingDevice",
        ConnectionState.WaitingForAuthorization => "WaitingAuth",
        ConnectionState.WaitingForVpn => "WaitingVpn",
        ConnectionState.Disconnecting => "Disconnecting",
        ConnectionState.Error => "Error",
        _ => "Disconnected"
    };

    public string StateTitle => Loc.T($"State_{StateKey}_Title");
    public string StateSubtitle => Loc.T($"State_{StateKey}_Sub");
    public bool IsConnected => State == ConnectionState.Connected;
    public bool IsError => State == ConnectionState.Error;
    public bool IsWaitingAuth => State == ConnectionState.WaitingForAuthorization;
    public bool ShowSteps => IsWaitingAuth;

    public string RingVariant => State switch
    {
        ConnectionState.Connected => "connected",
        ConnectionState.Preparing or ConnectionState.Installing or ConnectionState.Connecting or ConnectionState.Disconnecting => "busy",
        ConnectionState.WaitingForDevice or ConnectionState.WaitingForAuthorization or ConnectionState.WaitingForVpn => "waiting",
        ConnectionState.Error => "error",
        _ => "idle"
    };

    public IBrush StateTitleBrush => new SolidColorBrush(Color.Parse(RingVariant switch
    {
        "connected" => "#7DF0C4",
        "waiting" or "busy" => "#F7D48E",
        "error" => "#FFB4B4",
        _ => "#E8C27A"
    }));

    public bool TopIsOk => TopPillKind == "ok";
    public bool TopIsWarn => TopPillKind == "warn";
    public bool TopIsError => TopPillKind == "error";

    public bool IsPulseVisible => State is ConnectionState.WaitingForDevice or ConnectionState.WaitingForAuthorization or ConnectionState.WaitingForVpn
                                   or ConnectionState.Preparing or ConnectionState.Installing or ConnectionState.Connecting or ConnectionState.Disconnecting;

    public string PulseText => State switch
    {
        ConnectionState.WaitingForAuthorization => Loc.T("Pulse_WaitingAuth"),
        ConnectionState.WaitingForDevice => Loc.T("Pulse_WaitingDevice"),
        ConnectionState.WaitingForVpn => Loc.T("Pulse_WaitingVpn"),
        _ => Loc.T("Pulse_Busy")
    };

    public string TimerText
    {
        get
        {
            var at = _demoState == ConnectionState.Connected ? _demoConnectedAt : _manager.ConnectedAt;
            return Format.Duration(at is { } t ? DateTime.UtcNow - t : TimeSpan.Zero);
        }
    }
    public bool IsTimerVisible => State == ConnectionState.Connected;

    public string HeroNote => State switch
    {
        ConnectionState.Connected => Loc.T("Hero_ReadyNote"),
        ConnectionState.WaitingForAuthorization => Loc.T("Hero_WaitAuthNote"),
        ConnectionState.WaitingForVpn => Loc.T("Hero_WaitVpnNote"),
        ConnectionState.Error => Loc.T("Hero_ErrorNote"),
        ConnectionState.WaitingForDevice => Loc.T("Hero_DisconnectedNote"),
        ConnectionState.Preparing or ConnectionState.Installing or ConnectionState.Connecting or ConnectionState.Disconnecting => Loc.T("Hero_WaitingNote"),
        _ => Loc.T("Hero_DisconnectedNote")
    };

    // primary button
    public bool PrimaryIsDanger => State is ConnectionState.Connected or ConnectionState.WaitingForVpn or ConnectionState.Connecting or ConnectionState.Preparing or ConnectionState.Installing;
    public bool PrimaryIsConnect => State is ConnectionState.Disconnected or ConnectionState.Error or ConnectionState.WaitingForDevice or ConnectionState.WaitingForAuthorization;
    public string PrimaryText => State switch
    {
        ConnectionState.Disconnected or ConnectionState.Error => Loc.T("Btn_Connect"),
        ConnectionState.Connected => Loc.T("Btn_Disconnect"),
        ConnectionState.WaitingForDevice or ConnectionState.WaitingForAuthorization => Loc.T("Btn_Cancel"),
        ConnectionState.Preparing or ConnectionState.Installing or ConnectionState.Connecting or ConnectionState.WaitingForVpn or ConnectionState.Disconnecting => Loc.T("Btn_Disconnect"),
        _ => Loc.T("Btn_Connect")
    };

    // top pill
    public string TopPillText => State switch
    {
        ConnectionState.Connected => Loc.T("Top_Connected"),
        ConnectionState.WaitingForDevice => Loc.T("Top_NoDevice"),
        ConnectionState.WaitingForAuthorization or ConnectionState.WaitingForVpn => Loc.T("Top_Waiting"),
        ConnectionState.Error => Loc.T("Top_Error"),
        ConnectionState.Disconnected => Loc.T("Top_NoDevice"),
        _ => Loc.T("Top_Busy")
    };
    public string TopPillKind => State switch
    {
        ConnectionState.Connected => "ok",
        ConnectionState.WaitingForDevice or ConnectionState.WaitingForAuthorization or ConnectionState.WaitingForVpn => "warn",
        ConnectionState.Error => "error",
        ConnectionState.Disconnected => "idle",
        _ => "warn"
    };

    // device card
    private DeviceInfo? Dev => _demoDevice ?? _manager.CurrentDevice;
    public bool HasDevice => Dev != null;
    public bool ShowDevicePicker => _manager.NeedsDeviceSelection && DeviceChoices.Count > 0;
    public string DeviceName => Dev?.DisplayName ?? Loc.T("Card_NoDevice_Name");
    public string DeviceMeta => Dev == null
        ? Loc.T("Card_NoDevice_Meta")
        : (string.IsNullOrEmpty(Dev.AndroidVersion) ? (Dev.IsWireless ? "Wi-Fi ADB" : "USB") : $"Android {Dev.AndroidVersion} · {(Dev.IsWireless ? "Wi-Fi ADB" : "USB")}");
    public string DeviceMeta2 => Dev == null ? "" : $"{(string.IsNullOrWhiteSpace(Dev.Manufacturer) ? Dev.Serial : Dev.Manufacturer)} · {(Dev.IsWireless ? Dev.Serial : "USB")}";
    public string DeviceTagText => State switch
    {
        ConnectionState.Connected => Loc.T("Tag_Connected"),
        ConnectionState.WaitingForAuthorization => Loc.T("Tag_Awaiting"),
        ConnectionState.Connecting or ConnectionState.WaitingForVpn or ConnectionState.Preparing or ConnectionState.Installing => Loc.T("Tag_Connecting"),
        _ => Dev == null ? Loc.T("Tag_NoDevice") : Dev.State switch
        {
            DeviceState.Unauthorized => Loc.T("Tag_Awaiting"),
            DeviceState.Offline => Loc.T("Tag_Offline"),
            DeviceState.Device => Loc.T("Tag_Ready"),
            _ => Loc.T("Tag_Checking")
        }
    };
    public string DeviceTagKind => State switch
    {
        ConnectionState.Connected => "green",
        ConnectionState.WaitingForAuthorization or ConnectionState.WaitingForVpn => "amber",
        ConnectionState.Connecting or ConnectionState.Preparing or ConnectionState.Installing => "amber",
        _ => Dev == null ? "gray" : Dev.State switch
        {
            DeviceState.Unauthorized => "amber",
            DeviceState.Offline => "red",
            DeviceState.Device => "green",
            _ => "gray"
        }
    };
    public bool DevTagGreen => DeviceTagKind == "green";
    public bool DevTagAmber => DeviceTagKind == "amber";
    public bool DevTagRed => DeviceTagKind == "red";
    public bool DevTagGray => DeviceTagKind is "gray" or "red" ? DeviceTagKind == "gray" : false;
    public bool DeviceTagsVisible => Dev != null;
    public string Tag1Text => Dev != null && Dev.State == DeviceState.Unauthorized ? Loc.T("Tag_AwaitFingerprint") : Loc.T("Tag_AdbOk");
    public bool Tag1Warn => Dev != null && Dev.State == DeviceState.Unauthorized;
    public bool Tag1Ok => !Tag1Warn;
    public bool HasEvents => Events.Count > 0;
    public bool NoEvents => Events.Count == 0;
    public bool TagVpnVisible => State == ConnectionState.Connected;
    public bool TagWirelessVisible => Dev?.IsWireless == true;

    // PC card
    public bool PcOnline => _pcOnline || _demoState != null;
    public string PcName => $"{Loc.T("Card_PC")} · {_ifaceName}";
    public string PcMeta => _pcOnline ? Loc.T("Card_PC_Online") : Loc.T("Card_PC_Offline");
    public string PcTagText => _pcOnline ? Loc.T("Card_OK") : Loc.T("Card_PC_Offline");
    public string PcTagKind => _pcOnline ? "green" : "amber";

    // info card
    public string InfoDeviceName => Dev?.DisplayName ?? Loc.T("Info_None");
    public string InfoData => _demoState == ConnectionState.Connected ? "1.42 GB" : (_demoState != null ? "0 KB" : Format.Bytes(_manager.TotalRxBytes + _manager.TotalTxBytes));
    private int DisplayPort => _manager.ActivePort != 0 ? _manager.ActivePort : Settings.RelayPort;
    public string InfoPortValue => State == ConnectionState.Connected
        ? Loc.F("Info_Port_Live", DisplayPort)
        : Loc.F("Info_Port_Ready", DisplayPort);
    public string Row4Label => State == ConnectionState.WaitingForAuthorization ? Loc.T("Info_AuthState") : Loc.T("Info_Ipv6");
    public string Row4Value => State == ConnectionState.WaitingForAuthorization ? Loc.T("Info_Auth_Waiting") : Loc.T("Info_Ipv6_Value");
    public string Row4Kind => "warn";

    // speeds
    private double DownBps => _demoState == ConnectionState.Connected ? (_demoSamples.Count > 0 ? _demoSamples[^1].DownBytesPerSec : 0) : (_demoState != null ? 0 : _manager.DownBytesPerSec);
    private double UpBps => _demoState == ConnectionState.Connected ? (_demoSamples.Count > 0 ? _demoSamples[^1].UpBytesPerSec : 0) : (_demoState != null ? 0 : _manager.UpBytesPerSec);
    public string DownValue => Format.Speed(DownBps).Value;
    public string DownUnit => Format.Speed(DownBps).Unit;
    public string UpValue => Format.Speed(UpBps).Value;
    public string UpUnit => Format.Speed(UpBps).Unit;
    public IReadOnlyList<TrafficSample> Samples => _demoState != null ? _demoSamples.ToList() : _manager.Samples;
    public IReadOnlyList<double> DownSpark => Samples.TakeLast(36).Select(s => s.DownBytesPerSec).ToList();
    public IReadOnlyList<double> UpSpark => Samples.TakeLast(36).Select(s => s.UpBytesPerSec).ToList();
    public bool ChartEmpty => Samples.Count < 2;

    // checks / diagnostics summary
    public string DiagSummary
    {
        get
        {
            var total = Diagnostics.Count;
            var ok = Diagnostics.Count(d => d.StatusText == Loc.T("Diag_Status_Ok"));
            var issues = Diagnostics.Count(d => d.StatusText is not "OK" && (d.Glyph == "!" || d.Glyph == "×"));
            if (total == 0) return "";
            return Loc.F("Diag_AllGood", ok, total);
        }
    }

    // settings / version
    public string VersionText => Loc.F("Version_Label", AppInfo.VersionText);
    public string FooterLeft => Loc.T("About_Footer");
    public string FooterRight => Loc.T("Hero_DisconnectedNote");
    public string BrandTitle => Loc.T("App_Title");
    public string BrandSubtitle => Loc.T("App_Subtitle");
    public string DockTroubleshoot => Loc.T("Btn_Troubleshoot");
    public string DockLogs => Loc.T("Btn_Logs");
    public string DockSettings => Loc.T("Btn_Settings");
    public string DockHelp => Loc.T("Btn_Help");
    public string DockAbout => Loc.T("Btn_About");

    // ---------------------------------------------------------------- updates

    private void OnTick()
    {
        _tick++;
        if (_demoState == ConnectionState.Connected)
        {
            double dn = (480 + 130 * Math.Sin(_tick / 3.0) + 60 * Math.Sin(_tick / 1.4)) * 1024;
            double up = (230 + 50 * Math.Sin(_tick / 2.6 + 1) + 25 * Math.Sin(_tick / 1.1)) * 1024;
            lock (_demoSamples)
            {
                _demoSamples.Add(new TrafficSample(DateTime.UtcNow, Math.Max(20000, dn), Math.Max(10000, up)));
                if (_demoSamples.Count > 80) _demoSamples.RemoveAt(0);
            }
            RaiseTraffic();
            return;
        }
        OnPropertyChanged(nameof(TimerText));
        if (_tick % 4 == 0)
        {
            var iface = NetworkProbe.GetActiveInterface();
            if (iface.Name != _ifaceName) { _ifaceName = iface.Name; OnPropertyChanged(nameof(PcName)); }
            var internet = _manager.Diagnostics.FirstOrDefault(d => d.Key == "internet");
            bool online = internet == null || internet.Status == DiagnosticStatus.Ok;
            if (online != _pcOnline) { _pcOnline = online; OnPropertyChanged(nameof(PcOnline)); OnPropertyChanged(nameof(PcMeta)); OnPropertyChanged(nameof(PcTagText)); OnPropertyChanged(nameof(PcTagKind)); }
        }
    }

    private void RefreshIfChanged()
    {
        if (_demoState != null) { _pcOnline = true; return; }
        var internet = _manager.Diagnostics.FirstOrDefault(d => d.Key == "internet");
        if (internet != null) _pcOnline = internet.Status == DiagnosticStatus.Ok;
    }

    private void RaiseAll()
    {
        RefreshIfChanged();
        OnPropertyChanged(string.Empty);
    }

    private void RaiseTraffic()
    {
        OnPropertyChanged(nameof(DownValue));
        OnPropertyChanged(nameof(DownUnit));
        OnPropertyChanged(nameof(UpValue));
        OnPropertyChanged(nameof(UpUnit));
        OnPropertyChanged(nameof(Samples));
        OnPropertyChanged(nameof(DownSpark));
        OnPropertyChanged(nameof(UpSpark));
        OnPropertyChanged(nameof(ChartEmpty));
        OnPropertyChanged(nameof(InfoData));
        OnPropertyChanged(nameof(TimerText));
    }

    private void RebuildDeviceChoices()
    {
        DeviceChoices.Clear();
        if (_manager.Devices.Count < 2) return;
        foreach (var d in _manager.Devices.Where(d => d.State is DeviceState.Device or DeviceState.Unauthorized))
        {
            DeviceChoices.Add(new DeviceChoiceVM
            {
                Serial = d.Serial,
                Title = d.DisplayName,
                Subtitle = $"{(string.IsNullOrEmpty(d.AndroidVersion) ? "" : "Android " + d.AndroidVersion + " · ")}{(d.IsWireless ? "Wi-Fi ADB" : "USB")} · {(d.State == DeviceState.Unauthorized ? Loc.T("Tag_Awaiting") : Loc.T("Tag_Ready"))}"
            });
        }
    }

    private static (IBrush bg, IBrush border, IBrush fg, IBrush glyphBg) Palette(string kind)
    {
        Color c = kind switch
        {
            "ok" => Color.Parse("#34D399"),
            "wait" or "warn" => Color.Parse("#F4B740"),
            "fail" or "error" => Color.Parse("#F87171"),
            "info" or "auto" => Color.Parse("#8FA0B8"),
            _ => Color.Parse("#8FA0B8")
        };
        var bg = new SolidColorBrush(c, 0.09);
        var border = new SolidColorBrush(c, kind is "info" or "auto" ? 0.20 : 0.34);
        var fg = new SolidColorBrush(kind switch { "ok" => Color.Parse("#A9EED3"), "wait" or "warn" => Color.Parse("#F7D9A0"), "fail" or "error" => Color.Parse("#FFB8B8"), _ => Color.Parse("#B7C4D6") });
        var gb = new SolidColorBrush(c, 0.22);
        return (bg, border, fg, gb);
    }

    private void RebuildDiagnostics()
    {
        QuickChecks.Clear();
        Diagnostics.Clear();

        var source = _demoDiag ?? _manager.Diagnostics;
        DiagnosticItem? Get(string key) => source.FirstOrDefault(d => d.Key == key);

        string MapQuick(DiagnosticItem? item, bool autoOnInfo = true)
        {
            if (item == null) return "auto";
            return item.Status switch
            {
                DiagnosticStatus.Ok => "ok",
                DiagnosticStatus.Warn => "wait",
                DiagnosticStatus.Fail => "fail",
                _ => autoOnInfo ? "auto" : "wait"
            };
        }

        void AddQuick(string title, string state)
        {
            var glyph = state switch { "ok" => "✓", "wait" => "…", "fail" => "!", _ => "↻" };
            var (bg, border, fg, gb) = Palette(state);
            QuickChecks.Add(new QuickCheckVM { Title = title, State = state, Glyph = glyph, Bg = bg, Border = border, Fg = fg, GlyphBg = gb });
        }

        AddQuick(Loc.T("Check_Cable"), MapQuick(Get("device")));
        AddQuick(Loc.T("Check_UsbDebug"), MapQuick(Get("auth")));
        AddQuick(Loc.T("Check_Vpn"), MapQuick(Get("vpn")));
        var port = Get("port");
        var internet = Get("internet");
        string fw = port?.Status == DiagnosticStatus.Fail || internet?.Status == DiagnosticStatus.Fail ? "fail"
            : port?.Status == DiagnosticStatus.Warn ? "wait"
            : port?.Status == DiagnosticStatus.Ok && internet?.Status == DiagnosticStatus.Ok ? "ok" : "auto";
        AddQuick(Loc.T("Check_Firewall"), fw);

        foreach (var item in source)
        {
            var kind = item.Status switch
            {
                DiagnosticStatus.Ok => "ok",
                DiagnosticStatus.Warn => "warn",
                DiagnosticStatus.Fail => "fail",
                _ => "info"
            };
            var (bg, border, fg, gb) = Palette(kind);
            string glyph = kind switch { "ok" => "✓", "warn" => "…", "fail" => "!", _ => "i" };
            string statusText = Loc.T(kind switch { "ok" => "Diag_Status_Ok", "warn" => "Diag_Status_Warn", "fail" => "Diag_Status_Fail", _ => "Diag_Status_Info" });
            Diagnostics.Add(new DiagVM { Title = item.Title, Detail = item.Detail, StatusText = statusText, Glyph = glyph, Bg = bg, Border = border, Fg = fg, GlyphBg = gb });
        }
    }

    private static IBrush LevelBrush(string level) => level switch
    {
        "error" => new SolidColorBrush(Color.Parse("#F87171")),
        "warn" => new SolidColorBrush(Color.Parse("#F4B740")),
        "tunnel" => new SolidColorBrush(Color.Parse("#34D399")),
        _ => new SolidColorBrush(Color.Parse("#38BDF8"))
    };

    private void AddLog(LogEntry e)
    {
        Logs.Insert(0, new LogVM { Time = e.Time.ToString("HH:mm:ss"), Text = e.Message, Dot = LevelBrush(e.Level), TextBrush = e.Level == "error" ? new SolidColorBrush(Color.Parse("#FFC0C0")) : new SolidColorBrush(Color.Parse("#C9D5E6")) });
        while (Logs.Count > 300) Logs.RemoveAt(Logs.Count - 1);
        OnPropertyChanged(nameof(NoLogs));
        RebuildEvents();
    }

    private void RebuildEvents()
    {
        Events.Clear();
        if (_demoState != null)
        {
            foreach (var e in _demoEvents) Events.Add(new EventVM { Time = e.Time, Text = e.Text, Dot = LevelBrush(e.Level) });
            OnPropertyChanged(nameof(HasEvents));
            OnPropertyChanged(nameof(NoEvents));
            return;
        }
        foreach (var e in _manager.Logs.Reverse().Take(3))
            Events.Add(new EventVM { Time = e.Time.ToString("HH:mm:ss"), Text = e.Message, Dot = LevelBrush(e.Level) });
        OnPropertyChanged(nameof(HasEvents));
        OnPropertyChanged(nameof(NoEvents));
    }

    private void RebuildLogs()
    {
        if (_demoState != null) { RebuildEvents(); return; }
        Logs.Clear();
        foreach (var e in _manager.Logs.Reverse())
            Logs.Add(new LogVM { Time = e.Time.ToString("HH:mm:ss"), Text = e.Message, Dot = LevelBrush(e.Level), TextBrush = e.Level == "error" ? new SolidColorBrush(Color.Parse("#FFC0C0")) : new SolidColorBrush(Color.Parse("#C9D5E6")) });
        RebuildEvents();
    }

    private void OnLanguageChanged()
    {
        // The window rebuilds its views; rebuild cached lists too.
        RebuildDiagnostics();
        RebuildEvents();
        RebuildDeviceChoices();
        RaiseAll();
        LanguageChanged?.Invoke();
    }

    private static void OnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess()) action();
        else Dispatcher.UIThread.Post(action);
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
