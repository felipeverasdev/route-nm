namespace RouteNm.App.Services;

public interface IUpdateService
{
    Version CurrentVersion { get; }
    bool CanSelfInstall { get; }

    Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default);
    Task<string> DownloadUpdateAsync(
        ReleaseUpdateInfo release,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
    void LaunchInstallerAndExit(string downloadedExePath, Action shutdownAction);
}
