namespace RouteNm.App.Services;

public sealed record ReleaseUpdateInfo(
    Version Version,
    string TagName,
    string ReleaseName,
    string ReleaseNotes,
    string AssetName,
    string DownloadUrl,
    long? AssetSizeBytes,
    string? Sha256DownloadUrl,
    string HtmlUrl);

public sealed record UpdateCheckResult(
    bool IsUpdateAvailable,
    Version CurrentVersion,
    ReleaseUpdateInfo? LatestRelease,
    string? ErrorMessage);
