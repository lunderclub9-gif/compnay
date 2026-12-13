using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CompanyGuard.Desktop.Services;
using CompanyGuard.OfflineSync;

namespace CompanyGuard.Desktop.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    private readonly OfflineSyncService? _sync;
    private readonly PendingUploadStore? _pendingUploads;
    private readonly DispatcherTimer? _syncTimer;

    [ObservableProperty] private object? _currentView;
    [ObservableProperty] private string _title = "COMPANY GUARD";
    [ObservableProperty] private string _syncStatusMessage = string.Empty;

    public MainViewModel(CompanyGuardApiClient api, OfflineSyncService? sync = null)
    {
        _api = api;
        _sync = sync;
        _pendingUploads = sync is null ? null : new PendingUploadStore(PendingUploadStore.DefaultDirectory);
        NavigateDashboardCommand = new RelayCommand(() => CurrentView = new Views.DashboardView { DataContext = new DashboardViewModel(api) });
        NavigateRemindersCommand = new RelayCommand(() => CurrentView = new Views.RemindersView { DataContext = new RemindersViewModel(api, sync) });
        NavigateTasksCommand = new RelayCommand(() => CurrentView = new Views.TasksView { DataContext = new TasksViewModel(api, sync) });
        NavigateContractsCommand = new RelayCommand(() => CurrentView = new Views.ContractsView { DataContext = new ContractsViewModel(api, sync) });
        NavigateDocumentsCommand = new RelayCommand(() => CurrentView = new Views.DocumentsView { DataContext = new DocumentsViewModel(api, sync) });
        NavigateAssetsCommand = new RelayCommand(() => CurrentView = new Views.AssetsView { DataContext = new AssetsViewModel(api, sync) });
        NavigateSearchCommand = new RelayCommand(() => CurrentView = new Views.SearchView { DataContext = new SearchViewModel(api) });
        NavigateTrashCommand = new RelayCommand(() => CurrentView = new Views.TrashView { DataContext = new TrashViewModel(api, sync) });
        NavigateBackupCommand = new RelayCommand(() => CurrentView = new Views.BackupView { DataContext = new BackupViewModel(api) });
        NavigateSettingsCommand = new RelayCommand(() => CurrentView = new Views.SettingsView { DataContext = new SettingsViewModel(api) });

        CurrentView = new Views.DashboardView { DataContext = new DashboardViewModel(api) };

        if (_sync is not null)
        {
            _syncTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
            _syncTimer.Tick += async (_, _) => await DrainOutboxAsync();
            _syncTimer.Start();
            _ = DrainOutboxAsync();
        }
    }

    /// <summary>
    /// Drains the durable outbox. A failure is shown as a status text, never as a dialog or an
    /// exception that could interrupt the user's work.
    /// </summary>
    public async Task DrainOutboxAsync()
    {
        if (_sync is null) return;
        try
        {
            var status = await _sync.SyncAsync();
            await DrainPendingUploadsAsync();
            SyncStatusMessage = status.Message
                ?? (status.HasPendingChanges
                    ? $"{status.Remaining} modification(s) en attente de synchronisation."
                    : "Modifications synchronisées.");
        }
        catch (Exception exception)
        {
            SyncStatusMessage = $"Synchronisation en attente : {exception.Message}";
        }
    }

    /// <summary>
    /// Sends document versions whose bytes were saved locally while the service was unreachable.
    /// A version whose SHA-256 is already on the server is treated as uploaded, so a retry after
    /// an unclear outcome does not create a duplicate version. A failure keeps the item.
    /// </summary>
    private async Task DrainPendingUploadsAsync()
    {
        if (_pendingUploads is null) return;
        IReadOnlyList<PendingUploadItem> items;
        try
        {
            items = await _pendingUploads.ListAsync();
        }
        catch
        {
            return;
        }

        foreach (var item in items)
        {
            try
            {
                var versions = await _api.ListDocumentVersionsAsync(item.DocumentId);
                if (versions is null) continue;
                if (versions.Any(v => string.Equals(v.Sha256, item.Sha256, StringComparison.OrdinalIgnoreCase)))
                {
                    await _pendingUploads.RemoveAsync(item.Id);
                    continue;
                }
                if (!System.IO.File.Exists(item.StoredPath)) continue;
                await using var stream = System.IO.File.OpenRead(item.StoredPath);
                var uploaded = await _api.UploadDocumentVersionAsync(item.DocumentId, item.FileName, item.MimeType, stream);
                if (uploaded is not null) await _pendingUploads.RemoveAsync(item.Id);
            }
            catch
            {
                // Keep the item for the next drain; the status text still shows the pending queue.
            }
        }
    }

    public ICommand NavigateDashboardCommand { get; }
    public ICommand NavigateRemindersCommand { get; }
    public ICommand NavigateTasksCommand { get; }
    public ICommand NavigateContractsCommand { get; }
    public ICommand NavigateDocumentsCommand { get; }
    public ICommand NavigateAssetsCommand { get; }
    public ICommand NavigateSearchCommand { get; }
    public ICommand NavigateTrashCommand { get; }
    public ICommand NavigateBackupCommand { get; }
    public ICommand NavigateSettingsCommand { get; }
}
