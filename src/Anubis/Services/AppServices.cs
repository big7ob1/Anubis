using System.Reflection;
using Anubis.Core.Models;
using Anubis.Core.Services;

namespace Anubis.Services;

public static class AppInfo
{
    public static Version Version { get; } = ReadVersion();
    public static string VersionText => $"{Version.Major}.{Version.Minor}.{Version.Build}";
    public const string ToolsVersion = "gnirehtet-2.5.1";
    public const string RepoUrl = "https://github.com/big7ob1/Anubis";

    private static Version ReadVersion()
    {
        try
        {
            var asm = typeof(AppInfo).Assembly;
            var info = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(info))
            {
                var clean = info.Split('+')[0];
                if (System.Version.TryParse(clean, out var v)) return new Version(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
            }
            var av = asm.GetName().Version;
            if (av != null) return new Version(av.Major, av.Minor, Math.Max(av.Build, 0), Math.Max(av.Revision, 0));
        }
        catch { }
        return new Version(1, 0, 0, 0);
    }
}

public static class ToolResolver
{
    private static readonly string[] EmbeddedNames = { "adb.exe", "AdbWinApi.dll", "AdbWinUsbApi.dll", "gnirehtet.exe", "gnirehtet.apk" };

    public static ToolPaths Empty { get; } = new("", "adb", "gnirehtet", "gnirehtet.apk");

    public static ToolPaths? Resolve(out string? error)
    {
        error = null;
        var exeName = OperatingSystem.IsWindows() ? ".exe" : "";
        try
        {
            // 1) Explicit tools directory (development / custom installs).
            var env = Environment.GetEnvironmentVariable("ANUBIS_TOOLS_DIR");
            if (!string.IsNullOrWhiteSpace(env))
            {
                var p = BuildFromDir(env, exeName);
                if (p != null) return p;
            }

            // 2) Extract binaries embedded in this EXE (Windows build).
            var dir = Path.Combine(SettingsStore.DefaultDataDir(), "tools", AppInfo.ToolsVersion);
            Directory.CreateDirectory(dir);
            var asm = typeof(ToolResolver).Assembly;
            var names = asm.GetManifestResourceNames();
            bool extractedAny = false;
            foreach (var file in EmbeddedNames)
            {
                var resName = "Anubis.Embedded." + file;
                if (!names.Contains(resName)) continue;
                var dest = Path.Combine(dir, file);
                var resInfo = asm.GetManifestResourceInfo(resName);
                bool needExtract = !File.Exists(dest) || new FileInfo(dest).Length == 0;
                if (!needExtract && resInfo != null)
                {
                    using var rs = asm.GetManifestResourceStream(resName);
                    if (rs != null && rs.CanSeek && new FileInfo(dest).Length != rs.Length) needExtract = true;
                }
                if (needExtract)
                {
                    using var stream = asm.GetManifestResourceStream(resName);
                    if (stream == null) continue;
                    using var fs = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None);
                    stream.CopyTo(fs);
                }
                extractedAny = true;
            }
            if (extractedAny)
            {
                var p = BuildFromDir(dir, exeName);
                if (p != null) return p;
            }

            // 3) Last resort: tools sitting next to the executable (portable layout).
            var baseDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
            var beside = Path.Combine(baseDir, "tools");
            var bp = BuildFromDir(beside, exeName);
            if (bp != null) return bp;

            error = Loc.T("Err_NoTools");
            return null;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return null;
        }
    }

    private static ToolPaths? BuildFromDir(string dir, string exeName)
    {
        if (!Directory.Exists(dir)) return null;
        var adb = Path.Combine(dir, "adb" + exeName);
        var gn = Path.Combine(dir, "gnirehtet" + exeName);
        var apk = Path.Combine(dir, "gnirehtet.apk");
        if (File.Exists(adb) && File.Exists(gn) && File.Exists(apk))
            return new ToolPaths(dir, adb, gn, apk);
        return null;
    }
}

public static class StartupService
{
    private const string RunKey = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Anubis";

    public static void Apply(bool enabled, string? exePath = null)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            exePath ??= Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath)) return;
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "reg.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            if (enabled)
            {
                psi.ArgumentList.Add("add");
                psi.ArgumentList.Add(RunKey);
                psi.ArgumentList.Add("/v");
                psi.ArgumentList.Add(ValueName);
                psi.ArgumentList.Add("/t");
                psi.ArgumentList.Add("REG_SZ");
                psi.ArgumentList.Add("/d");
                psi.ArgumentList.Add($"\"{exePath}\" --minimized");
                psi.ArgumentList.Add("/f");
            }
            else
            {
                psi.ArgumentList.Add("delete");
                psi.ArgumentList.Add(RunKey);
                psi.ArgumentList.Add("/v");
                psi.ArgumentList.Add(ValueName);
                psi.ArgumentList.Add("/f");
            }
            using var p = System.Diagnostics.Process.Start(psi);
            p?.WaitForExit(3000);
        }
        catch { }
    }
}

public static class Format
{
    public static string Bytes(long bytes)
    {
        if (bytes < 1024) return "0 KB";
        if (bytes < 1024L * 1024) return $"{bytes / 1024.0:0} KB";
        if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024):0.0} MB";
        return $"{bytes / (1024.0 * 1024 * 1024):0.00} GB";
    }

    public static (string Value, string Unit) Speed(double bytesPerSecond)
    {
        if (bytesPerSecond >= 1024 * 1024)
            return ($"{bytesPerSecond / (1024 * 1024):0.0#}", "MB/s");
        return ($"{(int)Math.Round(bytesPerSecond / 1024.0)}", "KB/s");
    }

    public static string Duration(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";
    }

    public static string ReleaseSize(long bytes) => bytes <= 0 ? "-" : Bytes(bytes);
}
