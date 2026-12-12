using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CompanyGuard.Contracts;
using CompanyGuard.Desktop.Services;

namespace CompanyGuard.Desktop.ViewModels;

public partial class DashboardViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    [ObservableProperty] private string _status = "Tableau de bord";
    public DashboardViewModel(CompanyGuardApiClient api) { _api = api; }
}

public partial class RemindersViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    public RemindersViewModel(CompanyGuardApiClient api) { _api = api; }
}

public partial class TasksViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    public ObservableCollection<TaskDto> Tasks { get; } = new();
    [RelayCommand]
    private async Task LoadAsync()
    {
        foreach (var t in await _api.ListTasksAsync()) Tasks.Add(t);
    }
    public TasksViewModel(CompanyGuardApiClient api) { _api = api; }
}

public partial class ContractsViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    public ObservableCollection<ContractDto> Contracts { get; } = new();
    [RelayCommand]
    private async Task LoadAsync()
    {
        foreach (var c in await _api.ListContractsAsync()) Contracts.Add(c);
    }
    public ContractsViewModel(CompanyGuardApiClient api) { _api = api; }
}

public partial class DocumentsViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    public ObservableCollection<DocumentDto> Documents { get; } = new();
    [RelayCommand]
    private async Task LoadAsync()
    {
        foreach (var d in await _api.ListDocumentsAsync()) Documents.Add(d);
    }
    public DocumentsViewModel(CompanyGuardApiClient api) { _api = api; }
}

public partial class AssetsViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    public ObservableCollection<AssetDto> Assets { get; } = new();
    [RelayCommand]
    private async Task LoadAsync()
    {
        foreach (var a in await _api.ListAssetsAsync()) Assets.Add(a);
    }
    public AssetsViewModel(CompanyGuardApiClient api) { _api = api; }
}

public partial class SearchViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    [ObservableProperty] private string _query = string.Empty;
    [ObservableProperty] private string _result = string.Empty;
    [RelayCommand]
    private async Task SearchAsync()
    {
        var r = await _api.SearchAsync(Query);
        Result = r?.ToString() ?? "Aucun résultat.";
    }
    public SearchViewModel(CompanyGuardApiClient api) { _api = api; }
}

public partial class TrashViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    public ObservableCollection<DocumentDto> Items { get; } = new();
    [RelayCommand]
    private async Task LoadAsync()
    {
        foreach (var d in await _api.ListTrashedDocumentsAsync()) Items.Add(d);
    }
    public TrashViewModel(CompanyGuardApiClient api) { _api = api; }
}

public partial class BackupViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    public ObservableCollection<BackupListItem> Backups { get; } = new();
    [ObservableProperty] private string _passphrase = string.Empty;
    [RelayCommand]
    private async Task LoadAsync()
    {
        foreach (var b in await _api.ListBackupsAsync()) Backups.Add(b);
    }
    [RelayCommand]
    private async Task RunAsync()
    {
        await _api.RunBackupAsync(string.IsNullOrWhiteSpace(Passphrase) ? null : Passphrase);
        await LoadAsync();
    }
    public BackupViewModel(CompanyGuardApiClient api) { _api = api; }
}

public partial class SettingsViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    public SettingsViewModel(CompanyGuardApiClient api) { _api = api; }
}
