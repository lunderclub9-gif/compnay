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
    private readonly DispatcherTimer? _syncTimer;

    [ObservableProperty] private object? _currentView;
    [ObservableProperty] private string _title = "COMPANY GUARD";
    [ObservableProperty] private string _syncStatusMessage = string.Empty;

    public MainViewModel(CompanyGuardApiClient api, OfflineSyncService? sync = null)
    {
        _api = api;
        _sync = sync;
        NavigateDashboardCommand = new RelayCommand(() => CurrentView = new Views.DashboardView { DataContext = new DashboardViewModel(api) });
        NavigateRemindersCommand = new RelayCommand(() => CurrentView = new Views.RemindersView { DataContext = new RemindersViewModel(api, sync) });
        NavigateTasksCommand = new RelayCommand(() => CurrentView = new Views.TasksView { DataContext = new TasksViewModel(api, sync) });
        NavigateContractsCommand = new RelayCommand(() => CurrentView = new Views.ContractsView { DataContext = new ContractsViewModel(api, sync) });
        NavigateDocumentsCommand = new RelayCommand(() => CurrentView = new Views.DocumentsView { DataContext = new DocumentsViewModel(api, sync) });
        NavigateAssetsCommand = new RelayCommand(() => CurrentView = new Views.AssetsView { DataContext = new AssetsViewModel(api, sync) });
        NavigateSearchCommand = new RelayCommand(() => CurrentView = new Views.SearchView { DataContext = new SearchViewModel(api) });
        NavigateTrashCommand = new RelayCommand(() => CurrentView = new Views.TrashView { DataContext = new TrashViewModel(api) });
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
