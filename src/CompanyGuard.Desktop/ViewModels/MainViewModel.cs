using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CompanyGuard.Desktop.Services;

namespace CompanyGuard.Desktop.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;

    [ObservableProperty] private object? _currentView;
    [ObservableProperty] private string _title = "COMPANY GUARD";

    public MainViewModel(CompanyGuardApiClient api)
    {
        _api = api;
        NavigateDashboardCommand = new RelayCommand(() => CurrentView = new Views.DashboardView { DataContext = new DashboardViewModel(api) });
        NavigateRemindersCommand = new RelayCommand(() => CurrentView = new Views.RemindersView { DataContext = new RemindersViewModel(api) });
        NavigateTasksCommand = new RelayCommand(() => CurrentView = new Views.TasksView { DataContext = new TasksViewModel(api) });
        NavigateContractsCommand = new RelayCommand(() => CurrentView = new Views.ContractsView { DataContext = new ContractsViewModel(api) });
        NavigateDocumentsCommand = new RelayCommand(() => CurrentView = new Views.DocumentsView { DataContext = new DocumentsViewModel(api) });
        NavigateAssetsCommand = new RelayCommand(() => CurrentView = new Views.AssetsView { DataContext = new AssetsViewModel(api) });
        NavigateSearchCommand = new RelayCommand(() => CurrentView = new Views.SearchView { DataContext = new SearchViewModel(api) });
        NavigateTrashCommand = new RelayCommand(() => CurrentView = new Views.TrashView { DataContext = new TrashViewModel(api) });
        NavigateBackupCommand = new RelayCommand(() => CurrentView = new Views.BackupView { DataContext = new BackupViewModel(api) });
        NavigateSettingsCommand = new RelayCommand(() => CurrentView = new Views.SettingsView { DataContext = new SettingsViewModel(api) });

        CurrentView = new Views.DashboardView { DataContext = new DashboardViewModel(api) };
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
