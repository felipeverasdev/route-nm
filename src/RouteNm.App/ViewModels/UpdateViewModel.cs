using System.Globalization;
using RouteNm.App.Services;

namespace RouteNm.App.ViewModels;

public enum UpdateFlowStage
{
    PromptDownload,
    Downloading,
    PromptInstall,
    CompletedDevMode,
    Error
}

public sealed class UpdateViewModel : ObservableObject
{
    private readonly ReleaseUpdateInfo _release;
    private readonly IUpdateService _updateService;
    private readonly IAccessibilityAnnouncer _announcer;
    private readonly Action _shutdownAction;

    private CancellationTokenSource? _downloadCts;
    private UpdateFlowStage _stage = UpdateFlowStage.PromptDownload;
    private double _downloadProgress;
    private string? _downloadedFilePath;
    private string _errorMessage = string.Empty;

    public UpdateViewModel(
        ReleaseUpdateInfo release,
        IUpdateService updateService,
        IAccessibilityAnnouncer announcer,
        Action shutdownAction)
    {
        _release = release ?? throw new ArgumentNullException(nameof(release));
        _updateService = updateService ?? throw new ArgumentNullException(nameof(updateService));
        _announcer = announcer ?? throw new ArgumentNullException(nameof(announcer));
        _shutdownAction = shutdownAction ?? throw new ArgumentNullException(nameof(shutdownAction));

        DownloadCommand = new RelayCommand(() => _ = StartDownloadAsync(), () => Stage is UpdateFlowStage.PromptDownload or UpdateFlowStage.Error);
        CancelDownloadCommand = new RelayCommand(CancelDownload, () => Stage == UpdateFlowStage.Downloading);
        InstallAndRestartCommand = new RelayCommand(InstallAndRestart, () => Stage == UpdateFlowStage.PromptInstall);
    }

    public event EventHandler? RequestClose;

    public RelayCommand DownloadCommand { get; }
    public RelayCommand CancelDownloadCommand { get; }
    public RelayCommand InstallAndRestartCommand { get; }

    public string CurrentVersionDisplay => $"v{_updateService.CurrentVersion.ToString(3)}";
    public string LatestVersionDisplay => $"v{_release.Version.ToString(3)}";
    public string ReleaseNotesText => string.IsNullOrWhiteSpace(_release.ReleaseNotes)
        ? "No release notes provided."
        : _release.ReleaseNotes;

    public string PromptDownloadMessage =>
        $"A new version of RouteNM ({LatestVersionDisplay}) is available. You are currently running {CurrentVersionDisplay}. Do you want to download it now?";

    public string PromptInstallMessage =>
        $"Download complete for RouteNM {LatestVersionDisplay}. Do you want to install the update and restart RouteNM now?";

    public string DevModeCompletedMessage =>
        $"Update {LatestVersionDisplay} was downloaded to:\n{_downloadedFilePath}\n\nAutomatic in-place replacement is only active when running the published executable.";

    public string? DownloadedFilePath => _downloadedFilePath;

    public UpdateFlowStage Stage
    {
        get => _stage;
        private set
        {
            if (SetProperty(ref _stage, value))
            {
                OnPropertyChanged(nameof(IsPromptDownload));
                OnPropertyChanged(nameof(IsDownloading));
                OnPropertyChanged(nameof(IsPromptInstall));
                OnPropertyChanged(nameof(IsCompletedDevMode));
                OnPropertyChanged(nameof(IsError));
                DownloadCommand.RaiseCanExecuteChanged();
                CancelDownloadCommand.RaiseCanExecuteChanged();
                InstallAndRestartCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsPromptDownload => Stage == UpdateFlowStage.PromptDownload;
    public bool IsDownloading => Stage == UpdateFlowStage.Downloading;
    public bool IsPromptInstall => Stage == UpdateFlowStage.PromptInstall;
    public bool IsCompletedDevMode => Stage == UpdateFlowStage.CompletedDevMode;
    public bool IsError => Stage == UpdateFlowStage.Error;

    public double DownloadProgress
    {
        get => _downloadProgress;
        private set
        {
            if (SetProperty(ref _downloadProgress, value))
            {
                OnPropertyChanged(nameof(ProgressPercentText));
            }
        }
    }

    public string ProgressPercentText =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(DownloadProgress):0}%");

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public async Task StartDownloadAsync()
    {
        _downloadCts?.Dispose();
        _downloadCts = new CancellationTokenSource();

        ErrorMessage = string.Empty;
        DownloadProgress = 0;
        Stage = UpdateFlowStage.Downloading;
        _announcer.AnnouncePolite($"Downloading RouteNM {LatestVersionDisplay}.");

        var progress = new Progress<double>(pct => DownloadProgress = pct);

        try
        {
            _downloadedFilePath = await _updateService.DownloadUpdateAsync(_release, progress, _downloadCts.Token);
            if (_updateService.CanSelfInstall)
            {
                Stage = UpdateFlowStage.PromptInstall;
                _announcer.AnnouncePolite($"Download complete. Ready to install RouteNM {LatestVersionDisplay}.");
            }
            else
            {
                OnPropertyChanged(nameof(DevModeCompletedMessage));
                Stage = UpdateFlowStage.CompletedDevMode;
                _announcer.AnnouncePolite($"Update {LatestVersionDisplay} downloaded.");
            }
        }
        catch (OperationCanceledException)
        {
            Stage = UpdateFlowStage.PromptDownload;
            _announcer.AnnouncePolite("Update download cancelled.");
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Update failed: {ex.Message}";
            Stage = UpdateFlowStage.Error;
            _announcer.AnnounceAssertive(ErrorMessage);
        }
    }

    public void CancelDownload()
    {
        _downloadCts?.Cancel();
    }

    public void InstallAndRestart()
    {
        if (string.IsNullOrWhiteSpace(_downloadedFilePath))
        {
            return;
        }

        try
        {
            _updateService.LaunchInstallerAndExit(_downloadedFilePath, _shutdownAction);
            RequestClose?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not start installer: {ex.Message}";
            Stage = UpdateFlowStage.Error;
            _announcer.AnnounceAssertive(ErrorMessage);
        }
    }
}
