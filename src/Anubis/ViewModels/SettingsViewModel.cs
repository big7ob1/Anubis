using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Anubis.Core.Models;
using Anubis.Core.Services;
using Anubis.Services;

namespace Anubis.ViewModels;

public sealed class SettingsViewModel : INotifyPropertyChanged
{
    private readonly SettingsStore _store;
    private readonly UpdateService _updates;
    private readonly Action _refreshAll;
    private readonly Action _languageChanged;

    private ReleaseInfo? _latest;
    private bool _busy;
    private bool _hasUpdate;
    private double _progress;
    private bool _progressVisible;
    private string _statusText = "";
    private string _statusKind = "idle";
    private string _notesText = "";
    private string _metaText = "";
    private string _latestTag = "";
    private string _releaseUrl = "";

    public SettingsViewModel(SettingsStore store, UpdateService updates, Action refreshAll, Action languageChanged)
    {
        _store = store;
        _updates = updates;
        _refreshAll = refreshAll;
        _languageChanged = languageChanged;
        _statusText = Loc.T("Set_Update_Idle");
        _releaseUrl = _updates.ReleasesPageUrl;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? UpdateReadyToApply;

    private AppSettings S => _store.Settings;

    // ---------------------------------------------------------------- general

    public bool IsArabic
    {
        get => S.Language != "en";
        set { if (value) SetLanguage("ar"); }
    }

    public bool IsEnglish
    {
        get => S.Language == "en";
        set { if (value) SetLanguage("en"); }
    }

    private void SetLanguage(string lang)
    {
        if (S.Language == lang) return;
        S.Language = lang;
        Loc.SetLanguage(lang);
        _store.Save();
        OnPropertyChanged(nameof(IsArabic));
        OnPropertyChanged(nameof(IsEnglish));
        _languageChanged();
    }

    public bool AutoConnect
    {
        get => S.AutoConnect;
        set { if (S.AutoConnect == value) return; S.AutoConnect = value; _store.Save(); OnPropertyChanged(); }
    }

    public bool AutoCheckUpdates
    {
        get => S.AutoCheckUpdates;
        set { if (S.AutoCheckUpdates == value) return; S.AutoCheckUpdates = value; _store.Save(); OnPropertyChanged(); }
    }

    public bool StartWithWindows
    {
        get => S.StartWithWindows;
        set
        {
            if (S.StartWithWindows == value) return;
            S.StartWithWindows = value;
            _store.Save();
            StartupService.Apply(value);
            OnPropertyChanged();
        }
    }

    public bool MinimizeToTray
    {
        get => S.MinimizeToTray;
        set { if (S.MinimizeToTray == value) return; S.MinimizeToTray = value; _store.Save(); OnPropertyChanged(); }
    }

    public string PortText
    {
        get => S.RelayPort.ToString();
        set
        {
            if (int.TryParse(value?.Trim(), out var p) && p is >= 1024 and <= 65535)
            {
                if (S.RelayPort != p) { S.RelayPort = p; _store.Save(); }
            }
            OnPropertyChanged();
        }
    }

    public string DnsText
    {
        get => S.Dns ?? "";
        set
        {
            var v = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (S.Dns == v) return;
            S.Dns = v;
            _store.Save();
            OnPropertyChanged();
        }
    }

    public string CurrentVersionText => AppInfo.VersionText;

    // ---------------------------------------------------------------- updates

    public string LabelLanguage => Loc.T("Set_Language");
    public string DescLanguage => Loc.T("Set_Language_Desc");
    public string LabelAutoConnect => Loc.T("Set_AutoConnect");
    public string DescAutoConnect => Loc.T("Set_AutoConnect_Desc");
    public string LabelAutoUpdate => Loc.T("Set_AutoUpdate");
    public string DescAutoUpdate => Loc.T("Set_AutoUpdate_Desc");
    public string LabelStartup => Loc.T("Set_Startup");
    public string DescStartup => Loc.T("Set_Startup_Desc");
    public string LabelTray => Loc.T("Set_Tray");
    public string DescTray => Loc.T("Set_Tray_Desc");
    public string LabelPort => Loc.T("Set_Port");
    public string DescPort => Loc.T("Set_Port_Desc");
    public string LabelDns => Loc.T("Set_Dns");
    public string DescDns => Loc.T("Set_Dns_Desc");
    public string LabelUpdateCurrent => Loc.T("Set_Update_Current");
    public string LabelUpdateNotes => Loc.T("Set_Update_Notes");
    public string LabelUpdatePortable => Loc.T("Set_Update_PortableNote");
    public string ButtonCheckUpdates => Loc.T("Btn_CheckUpdates");
    public string ButtonInstallUpdate => Loc.T("Btn_InstallUpdate");
    public string ButtonOpenRelease => Loc.T("Btn_OpenRelease");

    public string StatusText { get => _statusText; private set { _statusText = value; OnPropertyChanged(); } }
    public string StatusKind
    {
        get => _statusKind;
        private set
        {
            _statusKind = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(StatusIsOk));
            OnPropertyChanged(nameof(StatusIsError));
            OnPropertyChanged(nameof(StatusIsAvailable));
        }
    }
    public bool StatusIsOk => _statusKind == "ok";
    public bool StatusIsError => _statusKind == "error";
    public bool StatusIsAvailable => _statusKind == "available";
    public bool HasUpdate { get => _hasUpdate; private set { _hasUpdate = value; OnPropertyChanged(); OnPropertyChanged(nameof(UpdateBadge)); } }
    public string UpdateBadge => HasUpdate ? "1" : "";
    public string LatestTag { get => _latestTag; private set { _latestTag = value; OnPropertyChanged(); } }
    public string NotesText { get => _notesText; private set { _notesText = value; OnPropertyChanged(); } }
    public string MetaText { get => _metaText; private set { _metaText = value; OnPropertyChanged(); } }
    public string ReleaseUrl { get => _releaseUrl; private set { _releaseUrl = value; OnPropertyChanged(); } }
    public bool Busy { get => _busy; private set { _busy = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanCheck)); OnPropertyChanged(nameof(CanInstall)); } }
    public bool CanCheck => !_busy;
    public bool CanInstall => _hasUpdate && !_busy && _latest?.DownloadUrl != null;
    public double Progress { get => _progress; private set { _progress = value; OnPropertyChanged(); OnPropertyChanged(nameof(ProgressText)); } }
    public string ProgressText => $"{(int)_progress}%";
    public bool ProgressVisible { get => _progressVisible; private set { _progressVisible = value; OnPropertyChanged(); } }

    public async Task CheckForUpdatesAsync(bool userInitiated)
    {
        if (Busy) return;
        Busy = true;
        ProgressVisible = false;
        StatusKind = "busy";
        StatusText = Loc.T("Set_Update_Checking");
        try
        {
            var (rel, err) = await _updates.FetchLatestAsync();
            if (rel == null)
            {
                if (!userInitiated)
                {
                    StatusKind = "idle";
                    StatusText = Loc.T("Set_Update_Idle");
                    return;
                }
                StatusKind = "error";
                StatusText = err switch
                {
                    "no-releases" => Loc.T("Set_Update_NoReleases"),
                    "rate-limited" => Loc.T("Set_Update_RateLimited"),
                    _ => Loc.F("Set_Update_Error", err ?? "unknown")
                };
                return;
            }

            _latest = rel;
            ReleaseUrl = string.IsNullOrWhiteSpace(rel.HtmlUrl) ? _updates.ReleasesPageUrl : rel.HtmlUrl;
            if (rel.Version > AppInfo.Version)
            {
                LatestTag = rel.Tag;
                NotesText = CleanNotes(rel.Notes);
                MetaText = $"{Loc.T("Set_Update_Published")}: {rel.PublishedAt.ToLocalTime():yyyy-MM-dd}  ·  {Loc.T("Set_Update_Size")}: {Format.ReleaseSize(rel.SizeBytes)}";
                HasUpdate = true;
                StatusKind = "available";
                StatusText = Loc.F("Set_Update_Available", rel.Tag);
            }
            else
            {
                HasUpdate = false;
                StatusKind = "ok";
                StatusText = Loc.T("Set_Update_UpToDate");
            }
        }
        catch (Exception ex)
        {
            if (userInitiated)
            {
                StatusKind = "error";
                StatusText = Loc.F("Set_Update_Error", ex.Message);
            }
            else
            {
                StatusKind = "idle";
                StatusText = Loc.T("Set_Update_Idle");
            }
        }
        finally
        {
            Busy = false;
            OnPropertyChanged(nameof(CanInstall));
        }
    }

    public async Task InstallUpdateAsync()
    {
        if (_latest == null || Busy || _latest.DownloadUrl == null) return;
        if (!OperatingSystem.IsWindows())
        {
            StatusKind = "idle";
            StatusText = Loc.T("Set_Update_Dev");
            return;
        }
        Busy = true;
        ProgressVisible = true;
        Progress = 0;
        StatusKind = "busy";
        StatusText = Loc.F("Set_Update_Downloading", 0);
        try
        {
            var newPath = Path.Combine(SettingsStore.DefaultDataDir(), "updates", $"Anubis-{_latest.Tag}.exe");
            var progress = new Progress<double>(p =>
            {
                Progress = p * 100;
                StatusText = Loc.F("Set_Update_Downloading", (int)(p * 100));
            });
            await _updates.DownloadAsync(_latest.DownloadUrl, newPath, progress);

            StatusText = Loc.T("Set_Update_Verifying");
            var expected = await _updates.FetchExpectedShaAsync(_latest);
            if (!string.IsNullOrEmpty(expected))
            {
                var actual = UpdateService.ComputeSha256(newPath);
                if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(newPath); } catch { }
                    throw new InvalidOperationException("checksum mismatch");
                }
            }

            var target = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(target)) throw new InvalidOperationException("executable path not found");
            var pid = Environment.ProcessId;
            if (!UpdateService.LaunchUpdaterWindows(newPath, target, pid, out var err))
                throw new InvalidOperationException(err);

            StatusKind = "ok";
            StatusText = Loc.T("Set_Update_Ready");
            UpdateReadyToApply?.Invoke();
        }
        catch (Exception ex)
        {
            StatusKind = "error";
            StatusText = Loc.F("Set_Update_Error", ex.Message);
        }
        finally
        {
            Busy = false;
            ProgressVisible = false;
        }
    }

    public void OpenReleasePage()
    {
        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo(ReleaseUrl) { UseShellExecute = true });
        }
        catch { }
    }

    private static string CleanNotes(string notes)
    {
        if (string.IsNullOrWhiteSpace(notes)) return "";
        var text = notes.Replace("\r\n", "\n").Replace("\r", "\n");
        text = Regex.Replace(text, @"^#{1,6}\s*", "", RegexOptions.Multiline);
        text = Regex.Replace(text, @"\*\*(.+?)\*\*", "$1");
        text = Regex.Replace(text, @"`(.+?)`", "$1");
        text = Regex.Replace(text, @"^\s*[-*]\s+", "• ", RegexOptions.Multiline);
        text = Regex.Replace(text, @"\n{3,}", "\n\n");
        if (text.Length > 1500) text = text[..1500] + "…";
        return text.Trim();
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
