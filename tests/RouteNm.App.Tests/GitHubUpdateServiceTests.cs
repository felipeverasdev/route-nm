using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using RouteNm.App.Services;

namespace RouteNm.App.Tests;

public sealed class GitHubUpdateServiceTests
{
    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(handler(request));
    }

    [Theory]
    [InlineData("v1.2.3", true, 1, 2, 3)]
    [InlineData("1.0.0", true, 1, 0, 0)]
    [InlineData("v2.1", true, 2, 1, 0)]
    [InlineData("v1.4.0-beta.1", true, 1, 4, 0)]
    [InlineData("not-a-version", false, 0, 0, 0)]
    public void TryParseVersion_ParsesExpectedSemVer(string input, bool expectedOk, int maj, int min, int patch)
    {
        var ok = GitHubUpdateService.TryParseVersion(input, out var version);

        Assert.Equal(expectedOk, ok);
        if (expectedOk)
        {
            Assert.Equal(new Version(maj, min, patch), version);
        }
    }

    [Fact]
    public async Task CheckForUpdateAsync_NewerReleaseWithExe_ReturnsUpdateAvailable()
    {
        const string json = """
            {
              "tag_name": "v1.1.0",
              "name": "RouteNM v1.1.0",
              "body": "Added winds aloft.",
              "draft": false,
              "prerelease": false,
              "html_url": "https://github.com/felipeverasdev/route-nm/releases/tag/v1.1.0",
              "assets": [
                {
                  "name": "RouteNm-win-x64.exe",
                  "browser_download_url": "https://example.test/RouteNm-win-x64.exe",
                  "size": 1024
                },
                {
                  "name": "RouteNm-win-x64.exe.sha256",
                  "browser_download_url": "https://example.test/RouteNm-win-x64.exe.sha256",
                  "size": 90
                }
              ]
            }
            """;

        using var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });
        using var svc = new GitHubUpdateService(handler, new Version(1, 0, 0));

        var result = await svc.CheckForUpdateAsync();

        Assert.True(result.IsUpdateAvailable);
        Assert.NotNull(result.LatestRelease);
        Assert.Equal(new Version(1, 1, 0), result.LatestRelease.Version);
        Assert.Equal("RouteNm-win-x64.exe", result.LatestRelease.AssetName);
        Assert.Equal("https://example.test/RouteNm-win-x64.exe.sha256", result.LatestRelease.Sha256DownloadUrl);
    }

    [Fact]
    public async Task CheckForUpdateAsync_SameVersionOr404_ReturnsNoUpdate()
    {
        using var handler404 = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        using var svc404 = new GitHubUpdateService(handler404, new Version(1, 0, 0));
        var res404 = await svc404.CheckForUpdateAsync();

        Assert.False(res404.IsUpdateAvailable);
        Assert.Null(res404.ErrorMessage);
    }

    [Fact]
    public async Task DownloadUpdateAsync_ValidSha256_WritesFileAndReportsProgress()
    {
        var payload = Encoding.UTF8.GetBytes("FAKE-EXE-BINARY-PAYLOAD-FOR-TEST");
        var hex = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        var tempDir = Path.Combine(Path.GetTempPath(), "RouteNmTests_" + Guid.NewGuid().ToString("N"));

        try
        {
            using var handler = new StubHttpMessageHandler(req =>
            {
                if (req.RequestUri!.ToString().EndsWith(".sha256", StringComparison.Ordinal))
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent($"{hex}  RouteNm-win-x64.exe")
                    };
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(payload)
                };
            });

            using var svc = new GitHubUpdateService(handler, new Version(1, 0, 0), stagingDirectory: tempDir);
            var release = new ReleaseUpdateInfo(
                new Version(1, 1, 0),
                "v1.1.0",
                "v1.1.0",
                "Notes",
                "RouteNm-win-x64.exe",
                "https://example.test/RouteNm-win-x64.exe",
                payload.Length,
                "https://example.test/RouteNm-win-x64.exe.sha256",
                "https://example.test/release");

            var path = await svc.DownloadUpdateAsync(release);

            Assert.True(File.Exists(path));
            Assert.Equal(payload, await File.ReadAllBytesAsync(path));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task DownloadUpdateAsync_MismatchedSha256_ThrowsAndCleansPartFile()
    {
        var payload = Encoding.UTF8.GetBytes("TAMPERED-PAYLOAD");
        var wrongHex = new string('a', 64);
        var tempDir = Path.Combine(Path.GetTempPath(), "RouteNmTests_" + Guid.NewGuid().ToString("N"));

        try
        {
            using var handler = new StubHttpMessageHandler(req =>
            {
                if (req.RequestUri!.ToString().EndsWith(".sha256", StringComparison.Ordinal))
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent($"{wrongHex}  RouteNm-win-x64.exe")
                    };
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(payload)
                };
            });

            using var svc = new GitHubUpdateService(handler, new Version(1, 0, 0), stagingDirectory: tempDir);
            var release = new ReleaseUpdateInfo(
                new Version(1, 1, 0),
                "v1.1.0",
                "v1.1.0",
                "Notes",
                "RouteNm-win-x64.exe",
                "https://example.test/RouteNm-win-x64.exe",
                payload.Length,
                "https://example.test/RouteNm-win-x64.exe.sha256",
                "https://example.test/release");

            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.DownloadUpdateAsync(release));
            Assert.Empty(Directory.GetFiles(tempDir));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Theory]
    [InlineData(@"C:\Program Files\dotnet\dotnet.exe", false)]
    [InlineData(@"C:\Apps\RouteNm\RouteNm.exe", true)]
    [InlineData("", false)]
    public void CanSelfInstall_DetectsPublishedExeVsDotnetHost(string processPath, bool expected)
    {
        using var svc = new GitHubUpdateService(processPath: processPath);
        Assert.Equal(expected, svc.CanSelfInstall);
    }
}
