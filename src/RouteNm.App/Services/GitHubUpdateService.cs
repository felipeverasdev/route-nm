using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace RouteNm.App.Services;

public sealed class GitHubUpdateService : IUpdateService, IDisposable
{
    private const string LatestReleaseUrl = "https://api.github.com/repos/felipeverasdev/route-nm/releases/latest";
    private const string PreferredAssetName = "RouteNm-win-x64.exe";

    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly string? _processPath;
    private readonly string _stagingDirectory;

    public GitHubUpdateService(
        HttpMessageHandler? messageHandler = null,
        Version? currentVersion = null,
        string? processPath = null,
        string? stagingDirectory = null)
    {
        CurrentVersion = NormalizeVersion(
            currentVersion
            ?? typeof(GitHubUpdateService).Assembly.GetName().Version
            ?? new Version(1, 0, 0));

        _processPath = processPath ?? Environment.ProcessPath;
        _stagingDirectory = stagingDirectory ?? Path.Combine(Path.GetTempPath(), "RouteNmUpdate");

        if (messageHandler is null)
        {
            _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            _ownsHttpClient = true;
        }
        else
        {
            _httpClient = new HttpClient(messageHandler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(30) };
            _ownsHttpClient = true;
        }

        _httpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("RouteNM", CurrentVersion.ToString(3)));
        _httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }

    public Version CurrentVersion { get; }

    public bool CanSelfInstall
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_processPath))
            {
                return false;
            }

            var fileName = Path.GetFileName(_processPath);
            return fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                   !string.Equals(fileName, "dotnet.exe", StringComparison.OrdinalIgnoreCase) &&
                   !string.Equals(fileName, "testhost.exe", StringComparison.OrdinalIgnoreCase);
        }
    }

    public static bool TryParseVersion(string? tag, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag))
        {
            return false;
        }

        var cleaned = tag.Trim();
        if (cleaned.StartsWith('v') || cleaned.StartsWith('V'))
        {
            cleaned = cleaned[1..];
        }

        var suffixIdx = cleaned.IndexOfAny(['-', '+']);
        if (suffixIdx >= 0)
        {
            cleaned = cleaned[..suffixIdx];
        }

        if (!Version.TryParse(cleaned, out var parsed))
        {
            return false;
        }

        version = NormalizeVersion(parsed);
        return true;
    }

    public async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _httpClient.GetAsync(LatestReleaseUrl, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return new UpdateCheckResult(false, CurrentVersion, null, null);
            }

            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult(
                    false,
                    CurrentVersion,
                    null,
                    $"Update server returned HTTP {(int)response.StatusCode}.");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var root = doc.RootElement;

            if (GetBool(root, "draft") || GetBool(root, "prerelease"))
            {
                return new UpdateCheckResult(false, CurrentVersion, null, null);
            }

            var tagName = GetString(root, "tag_name");
            if (!TryParseVersion(tagName, out var latestVersion))
            {
                return new UpdateCheckResult(false, CurrentVersion, null, "Could not parse latest release version.");
            }

            if (latestVersion <= CurrentVersion)
            {
                return new UpdateCheckResult(false, CurrentVersion, null, null);
            }

            if (!root.TryGetProperty("assets", out var assetsEl) || assetsEl.ValueKind != JsonValueKind.Array)
            {
                return new UpdateCheckResult(false, CurrentVersion, null, null);
            }

            string? exeName = null;
            string? exeUrl = null;
            long? exeSize = null;
            var sha256Urls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var asset in assetsEl.EnumerateArray())
            {
                var name = GetString(asset, "name");
                var url = GetString(asset, "browser_download_url");
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
                {
                    continue;
                }

                if (name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase))
                {
                    sha256Urls[name] = url;
                    continue;
                }

                if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var isPreferred = string.Equals(name, PreferredAssetName, StringComparison.OrdinalIgnoreCase);
                if (exeUrl is null || isPreferred)
                {
                    exeName = name;
                    exeUrl = url;
                    exeSize = asset.TryGetProperty("size", out var sizeEl) && sizeEl.TryGetInt64(out var s) ? s : null;
                }
            }

            if (exeName is null || exeUrl is null)
            {
                return new UpdateCheckResult(false, CurrentVersion, null, null);
            }

            sha256Urls.TryGetValue($"{exeName}.sha256", out var shaUrl);

            var release = new ReleaseUpdateInfo(
                Version: latestVersion,
                TagName: tagName!,
                ReleaseName: GetString(root, "name") ?? tagName!,
                ReleaseNotes: GetString(root, "body") ?? string.Empty,
                AssetName: exeName,
                DownloadUrl: exeUrl,
                AssetSizeBytes: exeSize,
                Sha256DownloadUrl: shaUrl,
                HtmlUrl: GetString(root, "html_url") ?? string.Empty);

            return new UpdateCheckResult(true, CurrentVersion, release, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult(false, CurrentVersion, null, ex.Message);
        }
    }

    public async Task<string> DownloadUpdateAsync(
        ReleaseUpdateInfo release,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(release);

        Directory.CreateDirectory(_stagingDirectory);
        var targetFileName = $"RouteNm-{release.Version.ToString(3)}-win-x64.exe";
        var finalPath = Path.Combine(_stagingDirectory, targetFileName);
        var partPath = finalPath + ".part";

        try
        {
            using var response = await _httpClient.GetAsync(
                release.DownloadUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? release.AssetSizeBytes;

            await using (var remoteStream = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var fileStream = File.Create(partPath))
            {
                var buffer = new byte[81920];
                long totalRead = 0;
                int bytesRead;

                while ((bytesRead = await remoteStream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
                    totalRead += bytesRead;

                    if (totalBytes is > 0)
                    {
                        var pct = Math.Clamp((double)totalRead * 100.0 / totalBytes.Value, 0.0, 100.0);
                        progress?.Report(pct);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(release.Sha256DownloadUrl))
            {
                var expectedHex = await FetchExpectedSha256Async(release.Sha256DownloadUrl, cancellationToken);
                if (!string.IsNullOrWhiteSpace(expectedHex))
                {
                    await using var verifyStream = File.OpenRead(partPath);
                    var actualHash = await SHA256.HashDataAsync(verifyStream, cancellationToken);
                    var actualHex = Convert.ToHexString(actualHash);

                    if (!string.Equals(actualHex, expectedHex, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException("Update integrity check (SHA-256) failed.");
                    }
                }
            }

            File.Move(partPath, finalPath, overwrite: true);
            progress?.Report(100.0);
            return finalPath;
        }
        catch
        {
            try
            {
                if (File.Exists(partPath))
                {
                    File.Delete(partPath);
                }
            }
            catch
            {
                // Best-effort cleanup of partial download.
            }

            throw;
        }
    }

    public void LaunchInstallerAndExit(string downloadedExePath, Action shutdownAction)
    {
        ArgumentNullException.ThrowIfNull(shutdownAction);

        if (!CanSelfInstall)
        {
            throw new InvalidOperationException("Self-update installation is only supported from the published executable.");
        }

        if (string.IsNullOrWhiteSpace(downloadedExePath) || !File.Exists(downloadedExePath))
        {
            throw new FileNotFoundException("Downloaded update file was not found.", downloadedExePath);
        }

        Directory.CreateDirectory(_stagingDirectory);
        var scriptPath = Path.Combine(_stagingDirectory, "apply-update.ps1");
        var currentExe = _processPath!;
        var currentPid = Environment.ProcessId;

        var script = $$"""
            $ErrorActionPreference = 'Stop'
            $targetPid = {{currentPid}}
            $sourceExe = '{{EscapeSingleQuotes(downloadedExePath)}}'
            $destExe = '{{EscapeSingleQuotes(currentExe)}}'
            $backupExe = $destExe + '.bak'

            for ($i = 0; $i -lt 60; $i++) {
                if (-not (Get-Process -Id $targetPid -ErrorAction SilentlyContinue)) { break }
                Start-Sleep -Milliseconds 500
            }

            $copied = $false
            for ($attempt = 0; $attempt -lt 10; $attempt++) {
                try {
                    if (Test-Path $destExe) {
                        Copy-Item -Path $destExe -Destination $backupExe -Force
                    }
                    Copy-Item -Path $sourceExe -Destination $destExe -Force
                    $copied = $true
                    break
                }
                catch {
                    Start-Sleep -Milliseconds 500
                }
            }

            if (-not $copied) {
                if (Test-Path $backupExe) {
                    Copy-Item -Path $backupExe -Destination $destExe -Force -ErrorAction SilentlyContinue
                }
                exit 1
            }

            Remove-Item -Path $backupExe -Force -ErrorAction SilentlyContinue
            Start-Process -FilePath $destExe
            Remove-Item -Path $sourceExe -Force -ErrorAction SilentlyContinue
            Remove-Item -Path $PSCommandPath -Force -ErrorAction SilentlyContinue
            """;

        File.WriteAllText(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        };

        Process.Start(psi);
        shutdownAction();
    }

    private async Task<string?> FetchExpectedSha256Async(string shaUrl, CancellationToken cancellationToken)
    {
        var text = await _httpClient.GetStringAsync(shaUrl, cancellationToken);
        var token = text.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return token is { Length: 64 } ? token : null;
    }

    private static string EscapeSingleQuotes(string path) => path.Replace("'", "''");

    private static Version NormalizeVersion(Version v) =>
        new(Math.Max(0, v.Major), Math.Max(0, v.Minor), Math.Max(0, v.Build));

    private static string? GetString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var val) && val.ValueKind == JsonValueKind.String
            ? val.GetString()
            : null;

    private static bool GetBool(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var val) &&
        (val.ValueKind == JsonValueKind.True || val.ValueKind == JsonValueKind.False) &&
        val.GetBoolean();

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }
}
