namespace Anubis.Core.Models;

public enum DeviceState
{
    Device,
    Unauthorized,
    Offline,
    NoPermissions,
    Recovery,
    Sideload,
    Bootloader,
    Unknown
}

public sealed class DeviceInfo
{
    public string Serial { get; set; } = "";
    public DeviceState State { get; set; } = DeviceState.Unknown;
    public string Model { get; set; } = "";
    public string Manufacturer { get; set; } = "";
    public string AndroidVersion { get; set; } = "";
    public int Sdk { get; set; }
    public string? Product { get; set; }

    public bool IsWireless => Serial.Contains(':');
    public string DisplayName => string.IsNullOrWhiteSpace(Model) ? Serial : Model;
}

public enum ConnectionState
{
    Disconnected,
    Preparing,
    WaitingForDevice,
    WaitingForAuthorization,
    Installing,
    Connecting,
    WaitingForVpn,
    Connected,
    Disconnecting,
    Error
}

public enum DiagnosticStatus
{
    Ok,
    Warn,
    Fail,
    Info
}

public sealed record DiagnosticItem(
    string Key,
    DiagnosticStatus Status,
    string Title,
    string Detail);

public sealed record LogEntry(DateTime Time, string Level, string Message);

public sealed record TrafficSample(DateTime Time, double DownBytesPerSec, double UpBytesPerSec);

public sealed class AppSettings
{
    public string Language { get; set; } = "ar";
    public bool AutoConnect { get; set; } = true;
    public bool AutoCheckUpdates { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public bool MinimizeToTray { get; set; } = true;
    public int RelayPort { get; set; } = 31416;
    public string? Dns { get; set; }
    public string? LastDeviceSerial { get; set; }
    public DateTime? LastUpdateCheck { get; set; }
}

public sealed record ToolPaths(string ToolsDir, string AdbPath, string GnirehtetPath, string ApkPath);

public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr, bool TimedOut = false)
{
    public string Combined => string.IsNullOrEmpty(StdErr) ? StdOut : (string.IsNullOrEmpty(StdOut) ? StdErr : StdOut + "\n" + StdErr);
}

public sealed class ReleaseInfo
{
    public required Version Version { get; init; }
    public required string Tag { get; init; }
    public string Name { get; init; } = "";
    public string Notes { get; init; } = "";
    public DateTime PublishedAt { get; init; }
    public string HtmlUrl { get; init; } = "";
    public long SizeBytes { get; init; }
    public string? DownloadUrl { get; init; }
    public string? ChecksumsUrl { get; init; }
    public string? ReleaseDigest { get; init; }
}
