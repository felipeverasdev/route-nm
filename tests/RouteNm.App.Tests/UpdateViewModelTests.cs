using RouteNm.App.Services;
using RouteNm.App.ViewModels;

namespace RouteNm.App.Tests;

public sealed class UpdateViewModelTests
{
    private sealed class FakeAnnouncer : IAccessibilityAnnouncer
    {
        public List<string> Polite { get; } = [];
        public List<string> Assertive { get; } = [];
        public void AnnouncePolite(string message) => Polite.Add(message);
        public void AnnounceAssertive(string message) => Assertive.Add(message);
    }

    private sealed class FakeUpdateService : IUpdateService
    {
        public Version CurrentVersion => new(1, 0, 0);
        public bool CanSelfInstall { get; set; } = true;
        public bool ShouldFailDownload { get; set; }
        public string? LaunchedPath { get; private set; }
        public bool ShutdownCalled { get; private set; }

        public Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new UpdateCheckResult(false, CurrentVersion, null, null));

        public Task<string> DownloadUpdateAsync(
            ReleaseUpdateInfo release,
            IProgress<double>? progress = null,
            CancellationToken cancellationToken = default)
        {
            if (ShouldFailDownload)
            {
                throw new InvalidOperationException("Simulated network error.");
            }

            progress?.Report(50);
            progress?.Report(100);
            return Task.FromResult(@"C:\temp\RouteNm-1.1.0-win-x64.exe");
        }

        public void LaunchInstallerAndExit(string downloadedExePath, Action shutdownAction)
        {
            LaunchedPath = downloadedExePath;
            shutdownAction();
            ShutdownCalled = true;
        }
    }

    private static ReleaseUpdateInfo SampleRelease() => new(
        new Version(1, 1, 0),
        "v1.1.0",
        "RouteNM v1.1.0",
        "Bug fixes",
        "RouteNm-win-x64.exe",
        "https://example.test/RouteNm-win-x64.exe",
        1024,
        null,
        "https://example.test/release");

    [Fact]
    public async Task TwoStepConfirmationFlow_DownloadsThenWaitsForInstallConfirmation()
    {
        var svc = new FakeUpdateService();
        var announcer = new FakeAnnouncer();
        var shutdownInvoked = false;
        var vm = new UpdateViewModel(SampleRelease(), svc, announcer, () => shutdownInvoked = true);

        Assert.Equal(UpdateFlowStage.PromptDownload, vm.Stage);

        await vm.StartDownloadAsync();

        Assert.Equal(UpdateFlowStage.PromptInstall, vm.Stage);
        Assert.Null(svc.LaunchedPath);
        Assert.False(shutdownInvoked);

        vm.InstallAndRestart();

        Assert.Equal(@"C:\temp\RouteNm-1.1.0-win-x64.exe", svc.LaunchedPath);
        Assert.True(svc.ShutdownCalled);
        Assert.True(shutdownInvoked);
    }

    [Fact]
    public async Task DownloadFailure_TransitionsToErrorAndAnnouncesAssertive()
    {
        var svc = new FakeUpdateService { ShouldFailDownload = true };
        var announcer = new FakeAnnouncer();
        var vm = new UpdateViewModel(SampleRelease(), svc, announcer, () => { });

        await vm.StartDownloadAsync();

        Assert.Equal(UpdateFlowStage.Error, vm.Stage);
        Assert.NotEmpty(announcer.Assertive);
        Assert.Contains("Simulated network error.", vm.ErrorMessage);
    }
}
