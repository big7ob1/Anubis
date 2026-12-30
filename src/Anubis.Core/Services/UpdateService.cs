using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Anubis.Core.Models;

namespace Anubis.Core.Services;

public sealed class UpdateService
{
    private readonly HttpClient _http;
    private readonly string _owner;
    private readonly string _repo;

    public UpdateService(string owner = "big7ob1", string repo = "Anubis", HttpMessageHandler? handler = null)
    {
        _owner = owner;
        _repo = repo;
        _http = handler != null ? new HttpClient(handler) : new HttpClient();
        _http.Timeout = TimeSpan.FromSeconds(30);
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Anubis-Updater", "1.0"));
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }

    public string ReleasesPageUrl => $"https://github.com/{_owner}/{_repo}/releases";

    public static Version ParseVersion(string tag)
    {
        var s = (tag ?? "").Trim().TrimStart('v', 'V');
        var dash = s.IndexOf('-');
        if (dash >= 0) s = s[..dash];
        var parts = s.Split('.', StringSplitOptions.RemoveEmptyEntries);
        int Get(int i) => i < parts.Length && int.TryParse(parts[i], out var n) ? n : 0;
        return new Version(Math.Max(Get(0), 0), Math.Max(Get(1), 0), Math.Max(Get(2), 0), Math.Max(Get(3), 0));
    }

    public async Task<(ReleaseInfo? Release, string? Error)> FetchLatestAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.GetAsync($"https://api.github.com/repos/{_owner}/{_repo}/releases/latest", ct).ConfigureAwait(false);
            if (resp.StatusCode == System.Net.HttpStatusCode.NotFound)
                return (null, "no-releases");

            var body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var msg = resp.StatusCode == System.Net.HttpStatusCode.Forbidden
                    ? "rate-limited"
                    : $"HTTP {(int)resp.StatusCode}";
                return (null, msg);
            }

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";

            string? exeUrl = null, sumUrl = null, digest = null;
            long size = 0;
            if (root.TryGetProperty("assets", out var assets))
            {
                foreach (var a in assets.EnumerateArray())
                {
                    var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                    var url = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                    if (name.Equals("Anubis.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        exeUrl = url;
                        if (a.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var val)) size = val;
                        if (a.TryGetProperty("digest", out var d)) digest = d.GetString();
                    }
                    else if (name.Contains("SHA256", StringComparison.OrdinalIgnoreCase))
                    {
                        sumUrl = url;
                    }
                }
            }

            var release = new ReleaseInfo
            {
                Version = ParseVersion(tag),
                Tag = tag,
                Name = root.TryGetProperty("name", out var nm) ? nm.GetString() ?? tag : tag,
                Notes = root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "",
                PublishedAt = root.TryGetProperty("published_at", out var p) && DateTime.TryParse(p.GetString(), out var dt) ? dt.ToUniversalTime() : DateTime.MinValue,
                HtmlUrl = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "",
                SizeBytes = size,
                DownloadUrl = exeUrl,
                ChecksumsUrl = sumUrl,
                ReleaseDigest = digest
            };
            return (release, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (null, ex.Message);
        }
    }

    public async Task DownloadAsync(string url, string destinationPath, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var total = resp.Content.Headers.ContentLength ?? 0;
        await using var input = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var output = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        var buffer = new byte[81920];
        long readTotal = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            readTotal += read;
            if (total > 0) progress?.Report((double)readTotal / total);
        }
    }

    public async Task<string?> FetchExpectedShaAsync(ReleaseInfo release, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(release.ChecksumsUrl))
        {
            try
            {
                var text = await _http.GetStringAsync(release.ChecksumsUrl, ct).ConfigureAwait(false);
                var first = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
                if (!string.IsNullOrEmpty(first))
                {
                    var token = first.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)[0];
                    if (token.Length == 64 && token.All(Uri.IsHexDigit)) return token.ToLowerInvariant();
                }
            }
            catch { }
        }

        if (!string.IsNullOrWhiteSpace(release.ReleaseDigest) && release.ReleaseDigest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            return release.ReleaseDigest["sha256:".Length..].Trim().ToLowerInvariant();

        return null;
    }

    public static string ComputeSha256(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
    }

    /// <summary>
    /// Writes a tiny cmd script that waits for this process to exit, swaps the exe, and relaunches it.
    /// </summary>
    public static bool LaunchUpdaterWindows(string newExePath, string targetExePath, int currentPid, out string error)
    {
        error = "";
        try
        {
            var scriptPath = Path.Combine(Path.GetDirectoryName(newExePath)!, "apply-update.cmd");
            var script = $"""
                @echo off
                chcp 65001 >nul
                :wait
                tasklist /FI "PID eq {currentPid}" 2>nul | find /I "{currentPid}" >nul
                if not errorlevel 1 (
                  ping -n 2 127.0.0.1 >nul
                  goto wait
                )
                move /Y "{newExePath}" "{targetExePath}" >nul
                if errorlevel 1 (
                  copy /Y "{newExePath}" "{targetExePath}" >nul
                )
                start "" "{targetExePath}"
                del "%~f0"
                """;
            File.WriteAllText(scriptPath, script, new System.Text.UTF8Encoding(false));

            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "cmd.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(scriptPath)!
            };
            psi.ArgumentList.Add("/c");
            psi.ArgumentList.Add(scriptPath);
            System.Diagnostics.Process.Start(psi);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
