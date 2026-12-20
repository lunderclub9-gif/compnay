using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CompanyGuard.Contracts;
using CompanyGuard.Desktop.Services;

namespace CompanyGuard.Desktop.ViewModels;

/// <summary>Shared helper for the durable offline queue used by every record screen.</summary>
internal static class OfflineQueueHelper
{
    public static async Task<bool> TryQueueAsync(
        CompanyGuard.OfflineSync.OfflineSyncService? sync,
        string entityType,
        string operation,
        string entityId,
        string? payloadJson,
        long baseRevision)
    {
        if (sync is null) return false;
        try
        {
            await sync.EnqueueAndSyncAsync(entityType, entityId, operation, payloadJson, baseRevision);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string Serialize(object payload) => System.Text.Json.JsonSerializer.Serialize(payload);

    public const string QueuedMessage = "Serveur injoignable. La modification est enregistrée localement et sera synchronisée automatiquement.";
}

public partial class DashboardViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    [ObservableProperty] private string _status = "Tableau de bord";
    [ObservableProperty] private int _tasksCount;
    [ObservableProperty] private int _contractsCount;
    [ObservableProperty] private int _documentsCount;
    [ObservableProperty] private int _assetsCount;
    [ObservableProperty] private int _remindersCount;
    [ObservableProperty] private int _backupsCount;
    [ObservableProperty] private bool _isBusy;

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        Status = "Chargement…";
        try
        {
            TasksCount = (await _api.ListTasksAsync()).Count;
            ContractsCount = (await _api.ListContractsAsync()).Count;
            DocumentsCount = (await _api.ListDocumentsAsync()).Count;
            AssetsCount = (await _api.ListVehiclesAsync()).Count;
            RemindersCount = (await _api.ListRemindersAsync()).Count;
            BackupsCount = (await _api.ListBackupsAsync()).Count;
            Status = "Tableau de bord";
        }
        catch (Exception ex)
        {
            Status = $"Chargement impossible : {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public DashboardViewModel(CompanyGuardApiClient api) { _api = api; }
}

public partial class RemindersViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    private readonly CompanyGuard.OfflineSync.OfflineSyncService? _sync;
    public ObservableCollection<ReminderDto> Reminders { get; } = new();
    [ObservableProperty] private ReminderDto? _selectedReminder;
    [ObservableProperty] private string _title = string.Empty;
    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private string _category = string.Empty;
    [ObservableProperty] private string _priority = "0";
    [ObservableProperty] private string _dueAt = string.Empty;
    [ObservableProperty] private string _recurrenceRule = string.Empty;
    [ObservableProperty] private string _assignedUserId = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;

    partial void OnSelectedReminderChanged(ReminderDto? value)
    {
        if (value is null) return;
        Title = value.Title;
        Description = value.Description ?? string.Empty;
        Category = value.Category ?? string.Empty;
        Priority = value.Priority.ToString();
        DueAt = value.DueAtUtc.ToString("O");
        RecurrenceRule = value.RecurrenceRule ?? string.Empty;
        AssignedUserId = value.AssignedUserId ?? string.Empty;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            Reminders.Clear();
            foreach (var r in await _api.ListRemindersAsync()) Reminders.Add(r);
        }
        catch (Exception ex)
        {
            StatusMessage = $"Chargement impossible : {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        if (!TryParse(out var priority, out var dueAt, out var error)) { StatusMessage = error; return; }
        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            var created = await _api.CreateReminderAsync(new ReminderCreateRequest(Title, string.IsNullOrWhiteSpace(Description) ? null : Description, string.IsNullOrWhiteSpace(Category) ? null : Category, priority, dueAt, string.IsNullOrWhiteSpace(RecurrenceRule) ? null : RecurrenceRule, string.IsNullOrWhiteSpace(AssignedUserId) ? null : AssignedUserId));
            if (created is null) { StatusMessage = "Création refusée par le service."; return; }
            await LoadAsync();
            SelectedReminder = Reminders.FirstOrDefault(r => r.Id == created.Id);
            StatusMessage = "Rappel créé.";
        }
        catch (Exception ex)
        {
            // The service is unreachable: keep the new reminder in the durable outbox instead of
            // losing it. It is replayed exactly once when the server answers again.
            if (_sync is null)
            {
                StatusMessage = $"Création impossible : {ex.Message}";
            }
            else
            {
                try
                {
                    var payload = System.Text.Json.JsonSerializer.Serialize(new
                    {
                        title = Title,
                        description = string.IsNullOrWhiteSpace(Description) ? null : Description,
                        category = string.IsNullOrWhiteSpace(Category) ? null : Category,
                        priority,
                        dueAtUtc = dueAt.ToString("O"),
                        recurrenceRule = string.IsNullOrWhiteSpace(RecurrenceRule) ? null : RecurrenceRule,
                        assignedUserId = string.IsNullOrWhiteSpace(AssignedUserId) ? null : AssignedUserId,
                        completed = false,
                    });
                    await _sync.EnqueueAndSyncAsync("reminder", CompanyGuard.OfflineSync.SyncOutbox.NewEntityId(), "create", payload, 0);
                    StatusMessage = "Serveur injoignable. Le rappel est enregistré localement et sera synchronisé automatiquement.";
                }
                catch (Exception queueException)
                {
                    StatusMessage = $"Création impossible : {ex.Message} (journal local : {queueException.Message})";
                }
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task UpdateAsync()
    {
        var selected = SelectedReminder;
        if (selected is null) { StatusMessage = "Sélectionnez un rappel."; return; }
        if (!TryParse(out var priority, out var dueAt, out var error)) { StatusMessage = error; return; }
        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            var updated = await _api.UpdateReminderAsync(selected.Id, new ReminderUpdateRequest(Title, string.IsNullOrWhiteSpace(Description) ? null : Description, string.IsNullOrWhiteSpace(Category) ? null : Category, priority, dueAt, string.IsNullOrWhiteSpace(RecurrenceRule) ? null : RecurrenceRule, string.IsNullOrWhiteSpace(AssignedUserId) ? null : AssignedUserId));
            if (updated is null) { StatusMessage = "Mise à jour refusée par le service."; return; }
            await LoadAsync();
            SelectedReminder = Reminders.FirstOrDefault(r => r.Id == updated.Id);
            StatusMessage = "Rappel mis à jour.";
        }
        catch (Exception ex)
        {
            // Offline edit: queue the update with the revision the user saw, so a stale edit
            // becomes a conflict instead of silently overwriting another device.
            if (await TryQueueAsync("update", selected.Id, BuildPayload(priority, dueAt, selected.CompletedAtUtc is not null), selected.Revision))
            {
                StatusMessage = "Serveur injoignable. La modification est enregistrée localement et sera synchronisée automatiquement.";
            }
            else
            {
                StatusMessage = $"Mise à jour impossible : {ex.Message}";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        var selected = SelectedReminder;
        if (selected is null) { StatusMessage = "Sélectionnez un rappel."; return; }
        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            if (!await _api.DeleteReminderAsync(selected.Id)) { StatusMessage = "Suppression refusée par le service."; return; }
            SelectedReminder = null;
            ClearForm();
            await LoadAsync();
            StatusMessage = "Rappel supprimé.";
        }
        catch (Exception ex)
        {
            if (await TryQueueAsync("delete", selected.Id, null, selected.Revision))
            {
                SelectedReminder = null;
                ClearForm();
                StatusMessage = "Serveur injoignable. La suppression est enregistrée localement et sera synchronisée automatiquement.";
            }
            else
            {
                StatusMessage = $"Suppression impossible : {ex.Message}";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task CompleteAsync()
    {
        if (SelectedReminder is null) { StatusMessage = "Sélectionnez un rappel."; return; }
        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            var done = await _api.CompleteReminderAsync(SelectedReminder.Id);
            if (done is null) { StatusMessage = "Action refusée par le service."; return; }
            await LoadAsync();
            SelectedReminder = Reminders.FirstOrDefault(r => r.Id == done.Id);
            StatusMessage = "Rappel marqué terminé.";
        }
        catch (Exception ex)
        {
            var selected = SelectedReminder;
            var priority = int.TryParse(Priority, out var parsed) ? parsed : selected?.Priority ?? 0;
            var due = selected?.DueAtUtc ?? DateTimeOffset.UtcNow;
            if (selected is not null && await TryQueueAsync("update", selected.Id, BuildPayload(priority, due, true), selected.Revision))
            {
                StatusMessage = OfflineQueueHelper.QueuedMessage;
            }
            else
            {
                StatusMessage = $"Action impossible : {ex.Message}";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SnoozeAsync()
    {
        if (SelectedReminder is null) { StatusMessage = "Sélectionnez un rappel."; return; }
        if (!DateTimeOffset.TryParse(DueAt, out var until)) { StatusMessage = "Date de report invalide."; return; }
        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            var done = await _api.SnoozeReminderAsync(SelectedReminder.Id, new SnoozeRequest(until));
            if (done is null) { StatusMessage = "Action refusée par le service."; return; }
            await LoadAsync();
            SelectedReminder = Reminders.FirstOrDefault(r => r.Id == done.Id);
            StatusMessage = "Rappel reporté.";
        }
        catch (Exception ex)
        {
            var selected = SelectedReminder;
            var priority = int.TryParse(Priority, out var parsed) ? parsed : selected?.Priority ?? 0;
            if (selected is not null && await TryQueueAsync("update", selected.Id, BuildPayload(priority, selected.DueAtUtc, selected.CompletedAtUtc is not null, until), selected.Revision))
            {
                StatusMessage = OfflineQueueHelper.QueuedMessage;
            }
            else
            {
                StatusMessage = $"Action impossible : {ex.Message}";
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool TryParse(out int priority, out DateTimeOffset dueAt, out string error)
    {
        priority = 0;
        dueAt = DateTimeOffset.UtcNow;
        if (string.IsNullOrWhiteSpace(Title)) { error = "Le titre est obligatoire."; return false; }
        if (!int.TryParse(Priority, out priority)) { error = "Priorité invalide."; return false; }
        if (!DateTimeOffset.TryParse(DueAt, out dueAt)) { error = "Date d'échéance invalide."; return false; }
        error = string.Empty;
        return true;
    }

    private Task<bool> TryQueueAsync(string operation, string entityId, string? payloadJson, long baseRevision)
        => OfflineQueueHelper.TryQueueAsync(_sync, "reminder", operation, entityId, payloadJson, baseRevision);

    private string BuildPayload(int priority, DateTimeOffset dueAt, bool completed, DateTimeOffset? snoozedUntil = null) => System.Text.Json.JsonSerializer.Serialize(new
    {
        title = Title,
        description = string.IsNullOrWhiteSpace(Description) ? null : Description,
        category = string.IsNullOrWhiteSpace(Category) ? null : Category,
        priority,
        dueAtUtc = dueAt.ToString("O"),
        recurrenceRule = string.IsNullOrWhiteSpace(RecurrenceRule) ? null : RecurrenceRule,
        assignedUserId = string.IsNullOrWhiteSpace(AssignedUserId) ? null : AssignedUserId,
        completed,
        snoozedUntilUtc = snoozedUntil?.ToString("O"),
    });

    private void ClearForm()
    {
        Title = string.Empty;
        Description = string.Empty;
        Category = string.Empty;
        Priority = "0";
        DueAt = string.Empty;
        RecurrenceRule = string.Empty;
        AssignedUserId = string.Empty;
    }

    public RemindersViewModel(CompanyGuardApiClient api, CompanyGuard.OfflineSync.OfflineSyncService? sync = null)
    {
        _api = api;
        _sync = sync;
    }
}

public partial class TasksViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    private readonly CompanyGuard.OfflineSync.OfflineSyncService? _sync;
    public ObservableCollection<TaskDto> Tasks { get; } = new();
    [ObservableProperty] private TaskDto? _selectedTask;
    [ObservableProperty] private string _title = string.Empty;
    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private string _assigneeUserId = string.Empty;
    [ObservableProperty] private string _dueAt = string.Empty;
    [ObservableProperty] private string _priority = "0";
    [ObservableProperty] private string _status = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;

    partial void OnSelectedTaskChanged(TaskDto? value)
    {
        if (value is null) return;
        Title = value.Title;
        Description = value.Description ?? string.Empty;
        AssigneeUserId = value.AssigneeUserId ?? string.Empty;
        DueAt = value.DueAtUtc?.ToString("O") ?? string.Empty;
        Priority = value.Priority.ToString();
        Status = value.Status;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true; StatusMessage = string.Empty;
        try { Tasks.Clear(); foreach (var t in await _api.ListTasksAsync()) Tasks.Add(t); }
        catch (Exception ex) { StatusMessage = $"Chargement impossible : {ex.Message}"; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        if (string.IsNullOrWhiteSpace(Title)) { StatusMessage = "Le titre est obligatoire."; return; }
        if (!int.TryParse(Priority, out var priority)) { StatusMessage = "Priorité invalide."; return; }
        DateTimeOffset? due = null;
        if (!string.IsNullOrWhiteSpace(DueAt)) { if (!DateTimeOffset.TryParse(DueAt, out var d)) { StatusMessage = "Date d'échéance invalide."; return; } due = d; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var created = await _api.CreateTaskAsync(new TaskCreateRequest(Title, string.IsNullOrWhiteSpace(Description) ? null : Description, string.IsNullOrWhiteSpace(AssigneeUserId) ? null : AssigneeUserId, due, priority));
            if (created is null) { StatusMessage = "Création refusée par le service."; return; }
            await LoadAsync(); SelectedTask = Tasks.FirstOrDefault(t => t.Id == created.Id); StatusMessage = "Tâche créée.";
        }
        catch (Exception ex)
        {
            var payload = BuildPayload(priority, due, "todo");
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "task", "create", CompanyGuard.OfflineSync.SyncOutbox.NewEntityId(), payload, 0)
                ? OfflineQueueHelper.QueuedMessage
                : $"Création impossible : {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task UpdateAsync()
    {
        var selected = SelectedTask;
        if (selected is null) { StatusMessage = "Sélectionnez une tâche."; return; }
        if (string.IsNullOrWhiteSpace(Title)) { StatusMessage = "Le titre est obligatoire."; return; }
        if (!int.TryParse(Priority, out var priority)) { StatusMessage = "Priorité invalide."; return; }
        DateTimeOffset? due = null;
        if (!string.IsNullOrWhiteSpace(DueAt)) { if (!DateTimeOffset.TryParse(DueAt, out var d)) { StatusMessage = "Date d'échéance invalide."; return; } due = d; }
        var st = string.IsNullOrWhiteSpace(Status) ? selected.Status : Status;
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var updated = await _api.UpdateTaskAsync(selected.Id, new TaskUpdateRequest(Title, string.IsNullOrWhiteSpace(Description) ? null : Description, string.IsNullOrWhiteSpace(AssigneeUserId) ? null : AssigneeUserId, due, priority, st));
            if (updated is null) { StatusMessage = "Mise à jour refusée par le service."; return; }
            await LoadAsync(); SelectedTask = Tasks.FirstOrDefault(t => t.Id == updated.Id); StatusMessage = "Tâche mise à jour.";
        }
        catch (Exception ex)
        {
            var payload = BuildPayload(priority, due, st);
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "task", "update", selected.Id, payload, selected.Revision)
                ? OfflineQueueHelper.QueuedMessage
                : $"Mise à jour impossible : {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        var selected = SelectedTask;
        if (selected is null) { StatusMessage = "Sélectionnez une tâche."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            if (!await _api.DeleteTaskAsync(selected.Id)) { StatusMessage = "Suppression refusée par le service."; return; }
            SelectedTask = null; Title = Description = AssigneeUserId = DueAt = Status = string.Empty; Priority = "0";
            await LoadAsync(); StatusMessage = "Tâche supprimée.";
        }
        catch (Exception ex)
        {
            if (await OfflineQueueHelper.TryQueueAsync(_sync, "task", "delete", selected.Id, null, selected.Revision))
            {
                SelectedTask = null; Title = Description = AssigneeUserId = DueAt = Status = string.Empty; Priority = "0";
                StatusMessage = OfflineQueueHelper.QueuedMessage;
            }
            else
            {
                StatusMessage = $"Suppression impossible : {ex.Message}";
            }
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task CompleteAsync()
    {
        var selected = SelectedTask;
        if (selected is null) { StatusMessage = "Sélectionnez une tâche."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var done = await _api.CompleteTaskAsync(selected.Id);
            if (done is null) { StatusMessage = "Action refusée par le service."; return; }
            await LoadAsync(); SelectedTask = Tasks.FirstOrDefault(t => t.Id == done.Id); StatusMessage = "Tâche terminée.";
        }
        catch (Exception ex)
        {
            // Completion is an update to status "done"; the server stamps the completion date.
            var payload = OfflineQueueHelper.Serialize(new
            {
                title = selected.Title,
                description = selected.Description,
                assigneeUserId = selected.AssigneeUserId,
                dueAtUtc = selected.DueAtUtc?.ToString("O"),
                priority = selected.Priority,
                status = "done",
            });
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "task", "update", selected.Id, payload, selected.Revision)
                ? OfflineQueueHelper.QueuedMessage
                : $"Action impossible : {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    private string BuildPayload(int priority, DateTimeOffset? due, string status) => OfflineQueueHelper.Serialize(new
    {
        title = Title,
        description = string.IsNullOrWhiteSpace(Description) ? null : Description,
        assigneeUserId = string.IsNullOrWhiteSpace(AssigneeUserId) ? null : AssigneeUserId,
        dueAtUtc = due?.ToString("O"),
        priority,
        status,
    });

    public TasksViewModel(CompanyGuardApiClient api, CompanyGuard.OfflineSync.OfflineSyncService? sync = null)
    {
        _api = api;
        _sync = sync;
    }
}

public partial class ContractsViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    private readonly CompanyGuard.OfflineSync.OfflineSyncService? _sync;
    public ObservableCollection<ContractDto> Contracts { get; } = new();
    [ObservableProperty] private ContractDto? _selectedContract;
    [ObservableProperty] private string _reference = string.Empty;
    [ObservableProperty] private string _title = string.Empty;
    [ObservableProperty] private string _parties = string.Empty;
    [ObservableProperty] private string _contactInfo = string.Empty;
    [ObservableProperty] private string _startDate = string.Empty;
    [ObservableProperty] private string _endDate = string.Empty;
    [ObservableProperty] private string _status = "draft";
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;

    partial void OnSelectedContractChanged(ContractDto? value)
    {
        if (value is null) return;
        Reference = value.Reference;
        Title = value.Title;
        Parties = value.Parties ?? string.Empty;
        ContactInfo = value.ContactInfo ?? string.Empty;
        StartDate = value.StartDateUtc?.ToString("O") ?? string.Empty;
        EndDate = value.EndDateUtc?.ToString("O") ?? string.Empty;
        Status = value.Status;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true; StatusMessage = string.Empty;
        try { Contracts.Clear(); foreach (var c in await _api.ListContractsAsync()) Contracts.Add(c); }
        catch (Exception ex) { StatusMessage = $"Chargement impossible : {ex.Message}"; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        if (string.IsNullOrWhiteSpace(Reference) || string.IsNullOrWhiteSpace(Title)) { StatusMessage = "Référence et titre sont obligatoires."; return; }
        DateTimeOffset? start = null, end = null;
        if (!string.IsNullOrWhiteSpace(StartDate)) { if (!DateTimeOffset.TryParse(StartDate, out var s)) { StatusMessage = "Date de début invalide."; return; } start = s; }
        if (!string.IsNullOrWhiteSpace(EndDate)) { if (!DateTimeOffset.TryParse(EndDate, out var e)) { StatusMessage = "Date de fin invalide."; return; } end = e; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var created = await _api.CreateContractAsync(new ContractCreateRequest(Reference, Title, string.IsNullOrWhiteSpace(Parties) ? null : Parties, string.IsNullOrWhiteSpace(ContactInfo) ? null : ContactInfo, start, end, null));
            if (created is null) { StatusMessage = "Création refusée par le service."; return; }
            await LoadAsync(); SelectedContract = Contracts.FirstOrDefault(c => c.Id == created.Id); StatusMessage = "Contrat créé.";
        }
        catch (Exception ex)
        {
            var payload = BuildPayload(start, end, null);
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "contract", "create", CompanyGuard.OfflineSync.SyncOutbox.NewEntityId(), payload, 0)
                ? OfflineQueueHelper.QueuedMessage
                : $"Création impossible : {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task UpdateAsync()
    {
        var selected = SelectedContract;
        if (selected is null) { StatusMessage = "Sélectionnez un contrat."; return; }
        if (string.IsNullOrWhiteSpace(Reference) || string.IsNullOrWhiteSpace(Title)) { StatusMessage = "Référence et titre sont obligatoires."; return; }
        DateTimeOffset? start = null, end = null;
        if (!string.IsNullOrWhiteSpace(StartDate)) { if (!DateTimeOffset.TryParse(StartDate, out var s)) { StatusMessage = "Date de début invalide."; return; } start = s; }
        if (!string.IsNullOrWhiteSpace(EndDate)) { if (!DateTimeOffset.TryParse(EndDate, out var e)) { StatusMessage = "Date de fin invalide."; return; } end = e; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var updated = await _api.UpdateContractAsync(selected.Id, new ContractUpdateRequest(Reference, Title, string.IsNullOrWhiteSpace(Parties) ? null : Parties, string.IsNullOrWhiteSpace(ContactInfo) ? null : ContactInfo, start, end, null));
            if (updated is null) { StatusMessage = "Mise à jour refusée par le service."; return; }
            await LoadAsync(); SelectedContract = Contracts.FirstOrDefault(c => c.Id == updated.Id); StatusMessage = "Contrat mis à jour.";
        }
        catch (Exception ex)
        {
            var payload = BuildPayload(start, end, string.IsNullOrWhiteSpace(Status) ? selected.Status : Status);
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "contract", "update", selected.Id, payload, selected.Revision)
                ? OfflineQueueHelper.QueuedMessage
                : $"Mise à jour impossible : {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        var selected = SelectedContract;
        if (selected is null) { StatusMessage = "Sélectionnez un contrat."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            if (!await _api.DeleteContractAsync(selected.Id)) { StatusMessage = "Suppression refusée par le service."; return; }
            SelectedContract = null; Reference = Title = Parties = ContactInfo = StartDate = EndDate = Status = string.Empty;
            await LoadAsync(); StatusMessage = "Contrat supprimé.";
        }
        catch (Exception ex)
        {
            if (await OfflineQueueHelper.TryQueueAsync(_sync, "contract", "delete", selected.Id, null, selected.Revision))
            {
                SelectedContract = null; Reference = Title = Parties = ContactInfo = StartDate = EndDate = Status = string.Empty;
                StatusMessage = OfflineQueueHelper.QueuedMessage;
            }
            else
            {
                StatusMessage = $"Suppression impossible : {ex.Message}";
            }
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task RenewAsync()
    {
        var selected = SelectedContract;
        if (selected is null) { StatusMessage = "Sélectionnez un contrat."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var renewed = await _api.RenewContractAsync(selected.Id);
            if (renewed is null) { StatusMessage = "Renouvellement refusé par le service."; return; }
            await LoadAsync(); SelectedContract = Contracts.FirstOrDefault(c => c.Id == renewed.Id); StatusMessage = "Contrat renouvelé.";
        }
        catch (Exception ex)
        {
            // Same rule as the server renew endpoint: one more year, status active.
            var now = DateTimeOffset.UtcNow;
            var payload = OfflineQueueHelper.Serialize(new
            {
                reference = selected.Reference,
                title = selected.Title,
                parties = selected.Parties,
                contactInfo = selected.ContactInfo,
                startDateUtc = (selected.StartDateUtc ?? now).ToString("O"),
                endDateUtc = (selected.EndDateUtc ?? now).AddYears(1).ToString("O"),
                status = "active",
            });
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "contract", "update", selected.Id, payload, selected.Revision)
                ? OfflineQueueHelper.QueuedMessage
                : $"Renouvellement impossible : {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    private string BuildPayload(DateTimeOffset? start, DateTimeOffset? end, string? status) => OfflineQueueHelper.Serialize(new
    {
        reference = Reference,
        title = Title,
        parties = string.IsNullOrWhiteSpace(Parties) ? null : Parties,
        contactInfo = string.IsNullOrWhiteSpace(ContactInfo) ? null : ContactInfo,
        startDateUtc = start?.ToString("O"),
        endDateUtc = end?.ToString("O"),
        status,
    });

    public ContractsViewModel(CompanyGuardApiClient api, CompanyGuard.OfflineSync.OfflineSyncService? sync = null)
    {
        _api = api;
        _sync = sync;
    }
}

public partial class DocumentsViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    private readonly CompanyGuard.OfflineSync.OfflineSyncService? _sync;
    public ObservableCollection<DocumentDto> Documents { get; } = new();
    [ObservableProperty] private DocumentDto? _selectedDocument;
    [ObservableProperty] private string _title = string.Empty;
    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private string _mimeType = string.Empty;
    [ObservableProperty] private string _tags = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;

    partial void OnSelectedDocumentChanged(DocumentDto? value)
    {
        if (value is null) return;
        Title = value.Title;
        Description = value.Description ?? string.Empty;
        MimeType = value.MimeType ?? string.Empty;
        Tags = value.Tags ?? string.Empty;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true; StatusMessage = string.Empty;
        try { Documents.Clear(); foreach (var d in await _api.ListDocumentsAsync()) Documents.Add(d); }
        catch (Exception ex) { StatusMessage = $"Chargement impossible : {ex.Message}"; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        if (string.IsNullOrWhiteSpace(Title)) { StatusMessage = "Le titre est obligatoire."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var created = await _api.CreateDocumentAsync(new DocumentCreateRequest(Title, string.IsNullOrWhiteSpace(Description) ? null : Description, string.IsNullOrWhiteSpace(MimeType) ? null : MimeType, string.IsNullOrWhiteSpace(Tags) ? null : Tags));
            if (created is null) { StatusMessage = "Création refusée par le service."; return; }
            await LoadAsync(); SelectedDocument = Documents.FirstOrDefault(d => d.Id == created.Id); StatusMessage = "Document créé.";
        }
        catch (Exception ex)
        {
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "document", "create", CompanyGuard.OfflineSync.SyncOutbox.NewEntityId(), BuildPayload(), 0)
                ? OfflineQueueHelper.QueuedMessage
                : $"Création impossible : {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task UpdateAsync()
    {
        var selected = SelectedDocument;
        if (selected is null) { StatusMessage = "Sélectionnez un document."; return; }
        if (string.IsNullOrWhiteSpace(Title)) { StatusMessage = "Le titre est obligatoire."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var updated = await _api.UpdateDocumentAsync(selected.Id, new DocumentUpdateRequest(Title, string.IsNullOrWhiteSpace(Description) ? null : Description, string.IsNullOrWhiteSpace(MimeType) ? null : MimeType, string.IsNullOrWhiteSpace(Tags) ? null : Tags));
            if (updated is null) { StatusMessage = "Mise à jour refusée par le service."; return; }
            await LoadAsync(); SelectedDocument = Documents.FirstOrDefault(d => d.Id == updated.Id); StatusMessage = "Document mis à jour.";
        }
        catch (Exception ex)
        {
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "document", "update", selected.Id, BuildPayload(), selected.Revision)
                ? OfflineQueueHelper.QueuedMessage
                : $"Mise à jour impossible : {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        var selected = SelectedDocument;
        if (selected is null) { StatusMessage = "Sélectionnez un document."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            if (!await _api.DeleteDocumentAsync(selected.Id)) { StatusMessage = "Suppression refusée par le service."; return; }
            SelectedDocument = null; Title = Description = MimeType = Tags = string.Empty;
            await LoadAsync(); StatusMessage = "Document supprimé.";
        }
        catch (Exception ex)
        {
            if (await OfflineQueueHelper.TryQueueAsync(_sync, "document", "delete", selected.Id, null, selected.Revision))
            {
                SelectedDocument = null; Title = Description = MimeType = Tags = string.Empty;
                StatusMessage = OfflineQueueHelper.QueuedMessage;
            }
            else
            {
                StatusMessage = $"Suppression impossible : {ex.Message}";
            }
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task TrashAsync()
    {
        var selected = SelectedDocument;
        if (selected is null) { StatusMessage = "Sélectionnez un document."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            if (!await _api.TrashDocumentAsync(selected.Id)) { StatusMessage = "Mise à la corbeille refusée par le service."; return; }
            SelectedDocument = null; Title = Description = MimeType = Tags = string.Empty;
            await LoadAsync(); StatusMessage = "Document déplacé dans la corbeille.";
        }
        catch (Exception ex)
        {
            var payload = PayloadFor(selected, trashed: true);
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "document", "update", selected.Id, payload, selected.Revision)
                ? OfflineQueueHelper.QueuedMessage
                : $"Action impossible : {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task UploadAsync()
    {
        var selected = SelectedDocument;
        if (selected is null) { StatusMessage = "Sélectionnez un document."; return; }
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Choisir un fichier", Filter = "Tous les fichiers (*.*)|*.*" };
        if (dialog.ShowDialog() != true) return;
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            await using var fileStream = System.IO.File.OpenRead(dialog.FileName);
            var version = await _api.UploadDocumentVersionAsync(selected.Id, System.IO.Path.GetFileName(dialog.FileName), string.IsNullOrWhiteSpace(MimeType) ? null : MimeType, fileStream);
            if (version is null) { StatusMessage = "Téléversement refusé par le service."; return; }
            await LoadAsync(); SelectedDocument = Documents.FirstOrDefault(d => d.Id == selected.Id);
            StatusMessage = "Version téléversée.";
        }
        catch (Exception ex)
        {
            // The bytes cannot travel through the JSON sync channel. Copy them into the durable
            // pending-upload folder so the version upload completes after reconnection.
            try
            {
                var pending = new CompanyGuard.OfflineSync.PendingUploadStore(CompanyGuard.OfflineSync.PendingUploadStore.DefaultDirectory);
                var item = await pending.AddAsync(selected.Id, dialog.FileName, string.IsNullOrWhiteSpace(MimeType) ? null : MimeType);
                StatusMessage = $"Serveur injoignable. Le fichier « {item.FileName} » est enregistré localement et sera téléversé automatiquement.";
            }
            catch (Exception storeError)
            {
                StatusMessage = $"Téléversement impossible : {ex.Message} ({storeError.Message})";
            }
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task DownloadAsync()
    {
        if (SelectedDocument is null) { StatusMessage = "Sélectionnez un document."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Title = "Enregistrer le fichier", FileName = SelectedDocument.Title };
            if (dialog.ShowDialog() != true) return;
            var tempPath = dialog.FileName + ".part";
            try
            {
                await using (var outStream = System.IO.File.Create(tempPath))
                {
                    if (!await _api.DownloadDocumentBlobToFileAsync(SelectedDocument.Id, outStream)) { StatusMessage = "Téléchargement refusé par le service."; try { System.IO.File.Delete(tempPath); } catch { } return; }
                }
                if (System.IO.File.Exists(dialog.FileName)) System.IO.File.Delete(dialog.FileName);
                System.IO.File.Move(tempPath, dialog.FileName);
                StatusMessage = "Fichier téléchargé.";
            }
            catch
            {
                try { System.IO.File.Delete(tempPath); } catch { }
                throw;
            }
        }
        catch (Exception ex) { StatusMessage = $"Téléchargement impossible : le serveur doit être joignable. {ex.Message}"; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task OpenAsync()
    {
        if (SelectedDocument is null) { StatusMessage = "Sélectionnez un document."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var extension = string.IsNullOrWhiteSpace(SelectedDocument.MimeType) ? string.Empty : MimeToExtension(SelectedDocument.MimeType);
            var tempPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"companyguard-{SelectedDocument.Id}{extension}");
            await using (var outStream = System.IO.File.Create(tempPath))
            {
                if (!await _api.DownloadDocumentBlobToFileAsync(SelectedDocument.Id, outStream)) { StatusMessage = "Téléchargement refusé par le service."; return; }
            }
            var psi = new System.Diagnostics.ProcessStartInfo(tempPath) { UseShellExecute = true };
            System.Diagnostics.Process.Start(psi);
            StatusMessage = "Document ouvert.";
        }
        catch (Exception ex) { StatusMessage = $"Ouverture impossible : le fichier doit être téléchargé depuis le serveur joignable. {ex.Message}"; }
        finally { IsBusy = false; }
    }

    private static string MimeToExtension(string mime) => mime.ToLowerInvariant() switch
    {
        "application/pdf" => ".pdf",
        "text/plain" => ".txt",
        "image/png" => ".png",
        "image/jpeg" => ".jpg",
        _ => string.Empty,
    };

    private string BuildPayload() => OfflineQueueHelper.Serialize(new
    {
        title = Title,
        description = string.IsNullOrWhiteSpace(Description) ? null : Description,
        mimeType = string.IsNullOrWhiteSpace(MimeType) ? null : MimeType,
        tags = string.IsNullOrWhiteSpace(Tags) ? null : Tags,
    });

    private static string PayloadFor(DocumentDto source, bool? trashed) => OfflineQueueHelper.Serialize(new
    {
        title = source.Title,
        description = source.Description,
        mimeType = source.MimeType,
        tags = source.Tags,
        trashed,
    });

    public DocumentsViewModel(CompanyGuardApiClient api, CompanyGuard.OfflineSync.OfflineSyncService? sync = null)
    {
        _api = api;
        _sync = sync;
    }
}

public partial class EmployeesViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    public ObservableCollection<EmployeeDto> Employees { get; } = new();
    [ObservableProperty] private EmployeeDto? _selectedEmployee;
    [ObservableProperty] private string _firstName = string.Empty;
    [ObservableProperty] private string _lastName = string.Empty;
    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string _jobTitle = string.Empty;
    [ObservableProperty] private string _department = string.Empty;
    [ObservableProperty] private bool _isActive = true;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;

    partial void OnSelectedEmployeeChanged(EmployeeDto? value)
    {
        if (value is null) return;
        FirstName = value.FirstName;
        LastName = value.LastName;
        Email = value.Email;
        JobTitle = value.JobTitle ?? string.Empty;
        Department = value.Department ?? string.Empty;
        IsActive = value.IsActive;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            Employees.Clear();
            foreach (var employee in await _api.ListEmployeesAsync()) Employees.Add(employee);
        }
        catch (Exception exception)
        {
            StatusMessage = $"Chargement impossible : {exception.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        if (string.IsNullOrWhiteSpace(FirstName) || string.IsNullOrWhiteSpace(LastName) || string.IsNullOrWhiteSpace(Email))
        {
            StatusMessage = "Prénom, nom et e-mail sont obligatoires.";
            return;
        }

        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            var created = await _api.CreateEmployeeAsync(new EmployeeCreateRequest(
                FirstName.Trim(), LastName.Trim(), Email.Trim(),
                string.IsNullOrWhiteSpace(JobTitle) ? null : JobTitle.Trim(),
                string.IsNullOrWhiteSpace(Department) ? null : Department.Trim()));
            if (created is null)
            {
                StatusMessage = "Création refusée par le service.";
                return;
            }
            await LoadAsync();
            SelectedEmployee = Employees.FirstOrDefault(employee => employee.Id == created.Id);
            StatusMessage = "Employé créé.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Création impossible : {exception.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task UpdateAsync()
    {
        var selected = SelectedEmployee;
        if (selected is null) { StatusMessage = "Sélectionnez un employé."; return; }
        if (string.IsNullOrWhiteSpace(FirstName) || string.IsNullOrWhiteSpace(LastName) || string.IsNullOrWhiteSpace(Email))
        {
            StatusMessage = "Prénom, nom et e-mail sont obligatoires.";
            return;
        }

        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            var updated = await _api.UpdateEmployeeAsync(selected.Id, new EmployeeUpdateRequest(
                FirstName.Trim(), LastName.Trim(), Email.Trim(),
                string.IsNullOrWhiteSpace(JobTitle) ? null : JobTitle.Trim(),
                string.IsNullOrWhiteSpace(Department) ? null : Department.Trim(),
                IsActive));
            if (updated is null) { StatusMessage = "Mise à jour refusée par le service."; return; }
            await LoadAsync();
            SelectedEmployee = Employees.FirstOrDefault(employee => employee.Id == updated.Id);
            StatusMessage = "Employé mis à jour.";
        }
        catch (Exception exception)
        {
            StatusMessage = $"Mise à jour impossible : {exception.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task DeactivateAsync()
    {
        if (SelectedEmployee is null) { StatusMessage = "Sélectionnez un employé."; return; }
        IsBusy = true;
        try
        {
            if (!await _api.DeactivateEmployeeAsync(SelectedEmployee.Id)) { StatusMessage = "Désactivation refusée."; return; }
            IsActive = false;
            await LoadAsync();
            StatusMessage = "Employé désactivé.";
        }
        catch (Exception exception) { StatusMessage = $"Désactivation impossible : {exception.Message}"; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (SelectedEmployee is null) { StatusMessage = "Sélectionnez un employé."; return; }
        IsBusy = true;
        try
        {
            if (!await _api.DeleteEmployeeAsync(SelectedEmployee.Id)) { StatusMessage = "Suppression refusée."; return; }
            SelectedEmployee = null;
            await LoadAsync();
            StatusMessage = "Employé supprimé.";
        }
        catch (Exception exception) { StatusMessage = $"Suppression impossible : {exception.Message}"; }
        finally { IsBusy = false; }
    }

    public EmployeesViewModel(CompanyGuardApiClient api) => _api = api;
}

public partial class VehiclesViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    private readonly CompanyGuard.OfflineSync.OfflineSyncService? _sync;
    public ObservableCollection<VehicleDto> Vehicles { get; } = new();
    [ObservableProperty] private VehicleDto? _selectedVehicle;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private string _vehicleType = string.Empty;
    [ObservableProperty] private string _registration = string.Empty;
    [ObservableProperty] private string _insurancePolicy = string.Empty;
    [ObservableProperty] private string _insuranceExpiry = string.Empty;
    [ObservableProperty] private string _technicalInspectionExpiry = string.Empty;
    [ObservableProperty] private string _mileage = "0";
    [ObservableProperty] private string _identifier = string.Empty;
    [ObservableProperty] private string _responsibleUserId = string.Empty;
    [ObservableProperty] private string _status = "active";
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;

    partial void OnSelectedVehicleChanged(VehicleDto? value)
    {
        if (value is null) return;
        Name = value.Name;
        Description = value.Description ?? string.Empty;
        VehicleType = value.VehicleType;
        Registration = value.Registration ?? string.Empty;
        InsurancePolicy = value.InsurancePolicy ?? string.Empty;
        InsuranceExpiry = value.InsuranceExpiryUtc?.ToString("O") ?? string.Empty;
        TechnicalInspectionExpiry = value.TechnicalInspectionExpiryUtc?.ToString("O") ?? string.Empty;
        Mileage = value.Mileage.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Identifier = value.Identifier ?? string.Empty;
        ResponsibleUserId = value.ResponsibleUserId ?? string.Empty;
        Status = value.Status;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        StatusMessage = string.Empty;
        try
        {
            Vehicles.Clear();
            foreach (var vehicle in await _api.ListVehiclesAsync()) Vehicles.Add(vehicle);
        }
        catch (Exception exception) { StatusMessage = $"Chargement impossible : {exception.Message}"; }
        finally { IsBusy = false; }
    }

    private bool TryParse(out long mileage, out DateTimeOffset? insuranceExpiry, out DateTimeOffset? inspectionExpiry)
    {
        mileage = 0;
        insuranceExpiry = null;
        inspectionExpiry = null;
        if (!long.TryParse(Mileage, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out mileage) || mileage < 0)
        {
            StatusMessage = "Le kilométrage doit être un entier positif.";
            return false;
        }
        if (!string.IsNullOrWhiteSpace(InsuranceExpiry) && !DateTimeOffset.TryParse(InsuranceExpiry, out var insurance))
        {
            StatusMessage = "Date d'assurance invalide.";
            return false;
        }
        else if (!string.IsNullOrWhiteSpace(InsuranceExpiry)) insuranceExpiry = DateTimeOffset.Parse(InsuranceExpiry);
        if (!string.IsNullOrWhiteSpace(TechnicalInspectionExpiry) && !DateTimeOffset.TryParse(TechnicalInspectionExpiry, out var inspection))
        {
            StatusMessage = "Date de contrôle technique invalide.";
            return false;
        }
        else if (!string.IsNullOrWhiteSpace(TechnicalInspectionExpiry)) inspectionExpiry = DateTimeOffset.Parse(TechnicalInspectionExpiry);
        return true;
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(VehicleType))
        {
            StatusMessage = "Nom et type sont obligatoires.";
            return;
        }
        if (!TryParse(out var mileage, out var insuranceExpiry, out var inspectionExpiry)) return;
        IsBusy = true;
        try
        {
            var created = await _api.CreateVehicleAsync(new VehicleCreateRequest(
                Name.Trim(), string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
                VehicleType.Trim(), string.IsNullOrWhiteSpace(Registration) ? null : Registration.Trim(),
                string.IsNullOrWhiteSpace(InsurancePolicy) ? null : InsurancePolicy.Trim(),
                insuranceExpiry, inspectionExpiry, mileage,
                string.IsNullOrWhiteSpace(Identifier) ? null : Identifier.Trim(),
                string.IsNullOrWhiteSpace(ResponsibleUserId) ? null : ResponsibleUserId.Trim()));
            if (created is null) { StatusMessage = "Création refusée par le service."; return; }
            await LoadAsync();
            SelectedVehicle = Vehicles.FirstOrDefault(vehicle => vehicle.Id == created.Id);
            StatusMessage = "Véhicule créé.";
        }
        catch (Exception exception)
        {
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "vehicle", "create", CompanyGuard.OfflineSync.SyncOutbox.NewEntityId(), OfflineQueueHelper.Serialize(new
            {
                name = Name,
                description = string.IsNullOrWhiteSpace(Description) ? null : Description,
                vehicleType = VehicleType,
                registration = string.IsNullOrWhiteSpace(Registration) ? null : Registration,
                insurancePolicy = string.IsNullOrWhiteSpace(InsurancePolicy) ? null : InsurancePolicy,
                insuranceExpiryUtc = insuranceExpiry?.ToString("O"),
                technicalInspectionExpiryUtc = inspectionExpiry?.ToString("O"),
                mileage,
                identifier = string.IsNullOrWhiteSpace(Identifier) ? null : Identifier,
                responsibleUserId = string.IsNullOrWhiteSpace(ResponsibleUserId) ? null : ResponsibleUserId,
            }), 0)
                ? OfflineQueueHelper.QueuedMessage
                : $"Création impossible : {exception.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task UpdateAsync()
    {
        var selected = SelectedVehicle;
        if (selected is null) { StatusMessage = "Sélectionnez un véhicule."; return; }
        if (!TryParse(out var mileage, out var insuranceExpiry, out var inspectionExpiry)) return;
        IsBusy = true;
        try
        {
            var updated = await _api.UpdateVehicleAsync(selected.Id, new VehicleUpdateRequest(
                Name.Trim(), string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
                VehicleType.Trim(), string.IsNullOrWhiteSpace(Registration) ? null : Registration.Trim(),
                string.IsNullOrWhiteSpace(InsurancePolicy) ? null : InsurancePolicy.Trim(),
                insuranceExpiry, inspectionExpiry, mileage,
                string.IsNullOrWhiteSpace(Identifier) ? null : Identifier.Trim(),
                string.IsNullOrWhiteSpace(ResponsibleUserId) ? null : ResponsibleUserId.Trim(),
                string.IsNullOrWhiteSpace(Status) ? "active" : Status));
            if (updated is null) { StatusMessage = "Mise à jour refusée par le service."; return; }
            await LoadAsync();
            SelectedVehicle = Vehicles.FirstOrDefault(vehicle => vehicle.Id == updated.Id);
            StatusMessage = "Véhicule mis à jour.";
        }
        catch (Exception exception)
        {
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "vehicle", "update", selected.Id, OfflineQueueHelper.Serialize(new
            {
                name = Name,
                description = string.IsNullOrWhiteSpace(Description) ? null : Description,
                vehicleType = VehicleType,
                registration = string.IsNullOrWhiteSpace(Registration) ? null : Registration,
                insurancePolicy = string.IsNullOrWhiteSpace(InsurancePolicy) ? null : InsurancePolicy,
                insuranceExpiryUtc = insuranceExpiry?.ToString("O"),
                technicalInspectionExpiryUtc = inspectionExpiry?.ToString("O"),
                mileage,
                identifier = string.IsNullOrWhiteSpace(Identifier) ? null : Identifier,
                responsibleUserId = string.IsNullOrWhiteSpace(ResponsibleUserId) ? null : ResponsibleUserId,
                status = Status,
            }), selected.Revision)
                ? OfflineQueueHelper.QueuedMessage
                : $"Mise à jour impossible : {exception.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        var selected = SelectedVehicle;
        if (selected is null) { StatusMessage = "Sélectionnez un véhicule."; return; }
        IsBusy = true;
        try
        {
            if (!await _api.DeleteVehicleAsync(selected.Id)) { StatusMessage = "Suppression refusée par le service."; return; }
            await LoadAsync();
            StatusMessage = "Véhicule supprimé.";
        }
        catch (Exception exception)
        {
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "vehicle", "delete", selected.Id, null, selected.Revision)
                ? OfflineQueueHelper.QueuedMessage
                : $"Suppression impossible : {exception.Message}";
        }
        finally { IsBusy = false; }
    }

    public VehiclesViewModel(CompanyGuardApiClient api, CompanyGuard.OfflineSync.OfflineSyncService? sync = null)
    {
        _api = api;
        _sync = sync;
    }
}

public partial class AssetsViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    private readonly CompanyGuard.OfflineSync.OfflineSyncService? _sync;
    public ObservableCollection<AssetDto> Assets { get; } = new();
    [ObservableProperty] private AssetDto? _selectedAsset;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private string _assetType = string.Empty;
    [ObservableProperty] private string _identifier = string.Empty;
    [ObservableProperty] private string _purchaseDate = string.Empty;
    [ObservableProperty] private string _registrationInfo = string.Empty;
    [ObservableProperty] private string _responsibleUserId = string.Empty;
    [ObservableProperty] private string _status = "active";
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;

    partial void OnSelectedAssetChanged(AssetDto? value)
    {
        if (value is null) return;
        Name = value.Name;
        Description = value.Description ?? string.Empty;
        AssetType = value.AssetType;
        Identifier = value.Identifier ?? string.Empty;
        PurchaseDate = value.PurchaseDateUtc?.ToString("O") ?? string.Empty;
        RegistrationInfo = value.RegistrationInfo ?? string.Empty;
        ResponsibleUserId = value.ResponsibleUserId ?? string.Empty;
        Status = value.Status;
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true; StatusMessage = string.Empty;
        try { Assets.Clear(); foreach (var a in await _api.ListAssetsAsync()) Assets.Add(a); }
        catch (Exception ex) { StatusMessage = $"Chargement impossible : {ex.Message}"; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task CreateAsync()
    {
                if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(AssetType)) { StatusMessage = "Nom et type sont obligatoires."; return; }
        DateTimeOffset? purchase = null;
        if (!string.IsNullOrWhiteSpace(PurchaseDate)) { if (!DateTimeOffset.TryParse(PurchaseDate, out var d)) { StatusMessage = "Date d'achat invalide."; return; } purchase = d; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var created = await _api.CreateAssetAsync(new AssetCreateRequest(Name, string.IsNullOrWhiteSpace(Description) ? null : Description, AssetType, string.IsNullOrWhiteSpace(Identifier) ? null : Identifier, purchase, string.IsNullOrWhiteSpace(RegistrationInfo) ? null : RegistrationInfo, string.IsNullOrWhiteSpace(ResponsibleUserId) ? null : ResponsibleUserId));
            if (created is null) { StatusMessage = "Création refusée par le service."; return; }
            await LoadAsync(); SelectedAsset = Assets.FirstOrDefault(a => a.Id == created.Id); StatusMessage = "Bien créé.";
        }
        catch (Exception ex)
        {
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "asset", "create", CompanyGuard.OfflineSync.SyncOutbox.NewEntityId(), BuildPayload(purchase, null), 0)
                ? OfflineQueueHelper.QueuedMessage
                : $"Création impossible : {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task UpdateAsync()
    {
        var selected = SelectedAsset;
        if (selected is null) { StatusMessage = "Sélectionnez un bien."; return; }
        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(AssetType)) { StatusMessage = "Nom et type sont obligatoires."; return; }
        DateTimeOffset? purchase = null;
        if (!string.IsNullOrWhiteSpace(PurchaseDate)) { if (!DateTimeOffset.TryParse(PurchaseDate, out var d)) { StatusMessage = "Date d'achat invalide."; return; } purchase = d; }
        var st = string.IsNullOrWhiteSpace(Status) ? selected.Status : Status;
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var updated = await _api.UpdateAssetAsync(selected.Id, new AssetUpdateRequest(Name, string.IsNullOrWhiteSpace(Description) ? null : Description, AssetType, string.IsNullOrWhiteSpace(Identifier) ? null : Identifier, purchase, string.IsNullOrWhiteSpace(RegistrationInfo) ? null : RegistrationInfo, string.IsNullOrWhiteSpace(ResponsibleUserId) ? null : ResponsibleUserId, st));
            if (updated is null) { StatusMessage = "Mise à jour refusée par le service."; return; }
            await LoadAsync(); SelectedAsset = Assets.FirstOrDefault(a => a.Id == updated.Id); StatusMessage = "Bien mis à jour.";
        }
        catch (Exception ex)
        {
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "asset", "update", selected.Id, BuildPayload(purchase, st), selected.Revision)
                ? OfflineQueueHelper.QueuedMessage
                : $"Mise à jour impossible : {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        var selected = SelectedAsset;
        if (selected is null) { StatusMessage = "Sélectionnez un bien."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            if (!await _api.DeleteAssetAsync(selected.Id)) { StatusMessage = "Suppression refusée par le service."; return; }
            SelectedAsset = null; Name = Description = AssetType = Identifier = PurchaseDate = RegistrationInfo = ResponsibleUserId = Status = string.Empty;
            await LoadAsync(); StatusMessage = "Bien supprimé.";
        }
        catch (Exception ex)
        {
            if (await OfflineQueueHelper.TryQueueAsync(_sync, "asset", "delete", selected.Id, null, selected.Revision))
            {
                SelectedAsset = null; Name = Description = AssetType = Identifier = PurchaseDate = RegistrationInfo = ResponsibleUserId = Status = string.Empty;
                StatusMessage = OfflineQueueHelper.QueuedMessage;
            }
            else
            {
                StatusMessage = $"Suppression impossible : {ex.Message}";
            }
        }
        finally { IsBusy = false; }
    }

    private string BuildPayload(DateTimeOffset? purchase, string? status) => OfflineQueueHelper.Serialize(new
    {
        name = Name,
        description = string.IsNullOrWhiteSpace(Description) ? null : Description,
        assetType = AssetType,
        identifier = string.IsNullOrWhiteSpace(Identifier) ? null : Identifier,
        purchaseDateUtc = purchase?.ToString("O"),
        registrationInfo = string.IsNullOrWhiteSpace(RegistrationInfo) ? null : RegistrationInfo,
        responsibleUserId = string.IsNullOrWhiteSpace(ResponsibleUserId) ? null : ResponsibleUserId,
        status = status ?? "active",
    });

    public AssetsViewModel(CompanyGuardApiClient api, CompanyGuard.OfflineSync.OfflineSyncService? sync = null)
    {
        _api = api;
        _sync = sync;
    }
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
    private readonly CompanyGuard.OfflineSync.OfflineSyncService? _sync;
    public ObservableCollection<DocumentDto> Items { get; } = new();
    [ObservableProperty] private DocumentDto? _selectedItem;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true; StatusMessage = string.Empty;
        try { Items.Clear(); foreach (var d in await _api.ListTrashedDocumentsAsync()) Items.Add(d); }
        catch (Exception ex) { StatusMessage = $"Chargement impossible : {ex.Message}"; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        var selected = SelectedItem;
        if (selected is null) { StatusMessage = "Sélectionnez un document."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            if (!await _api.DeleteDocumentAsync(selected.Id)) { StatusMessage = "Suppression définitive refusée par le service."; return; }
            SelectedItem = null;
            await LoadAsync(); StatusMessage = "Document supprimé définitivement.";
        }
        catch (Exception ex)
        {
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "document", "delete", selected.Id, null, selected.Revision)
                ? OfflineQueueHelper.QueuedMessage
                : $"Suppression impossible : {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task RestoreAsync()
    {
        var selected = SelectedItem;
        if (selected is null) { StatusMessage = "Sélectionnez un document."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            if (!await _api.RestoreDocumentAsync(selected.Id)) { StatusMessage = "Restauration refusée par le service."; return; }
            SelectedItem = null;
            await LoadAsync(); StatusMessage = "Document restauré.";
        }
        catch (Exception ex)
        {
            var payload = OfflineQueueHelper.Serialize(new
            {
                title = selected.Title,
                description = selected.Description,
                mimeType = selected.MimeType,
                tags = selected.Tags,
                trashed = false,
            });
            StatusMessage = await OfflineQueueHelper.TryQueueAsync(_sync, "document", "update", selected.Id, payload, selected.Revision)
                ? OfflineQueueHelper.QueuedMessage
                : $"Restauration impossible : {ex.Message}";
        }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task PurgeAsync()
    {
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            if (!await _api.PurgeTrashedDocumentsAsync()) { StatusMessage = "Purge refusée par le service."; return; }
            await LoadAsync(); StatusMessage = "Corbeille purgée.";
        }
        catch (Exception ex) { StatusMessage = $"Purge impossible : la purge globale de la corbeille doit être lancée quand le serveur est joignable. {ex.Message}"; }
        finally { IsBusy = false; }
    }

    public TrashViewModel(CompanyGuardApiClient api, CompanyGuard.OfflineSync.OfflineSyncService? sync = null)
    {
        _api = api;
        _sync = sync;
    }
}

public partial class BackupViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    public ObservableCollection<BackupListItem> Backups { get; } = new();
    [ObservableProperty] private BackupListItem? _selectedBackup;
    [ObservableProperty] private string _passphrase = string.Empty;
    [ObservableProperty] private string _targetDirectory = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true; StatusMessage = string.Empty;
        try { Backups.Clear(); foreach (var b in await _api.ListBackupsAsync()) Backups.Add(b); }
        catch (Exception ex) { StatusMessage = $"Chargement impossible : {ex.Message}"; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task RunAsync()
    {
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var res = await _api.RunBackupAsync(string.IsNullOrWhiteSpace(Passphrase) ? null : Passphrase);
            if (res is null) { StatusMessage = "Sauvegarde refusée par le service."; return; }
            await LoadAsync(); StatusMessage = "Sauvegarde terminée.";
        }
        catch (Exception ex) { StatusMessage = $"Sauvegarde impossible : {ex.Message}"; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task VerifyAsync()
    {
        if (SelectedBackup is null) { StatusMessage = "Sélectionnez une sauvegarde."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var res = await _api.VerifyBackupAsync(new BackupVerifyRequest(SelectedBackup.Id, string.IsNullOrWhiteSpace(Passphrase) ? null : Passphrase));
            if (res is null) { StatusMessage = "Vérification refusée par le service."; return; }
            StatusMessage = res.IntegrityOk && res.DecryptionOk ? "Sauvegarde valide." : (res.Detail ?? "Sauvegarde invalide.");
        }
        catch (Exception ex) { StatusMessage = $"Vérification impossible : {ex.Message}"; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task RestoreAsync()
    {
        if (SelectedBackup is null) { StatusMessage = "Sélectionnez une sauvegarde."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var res = await _api.RestoreBackupAsync(new BackupRestoreRequest(SelectedBackup.Id, string.IsNullOrWhiteSpace(Passphrase) ? null : Passphrase, string.IsNullOrWhiteSpace(TargetDirectory) ? null : TargetDirectory));
            if (res is null) { StatusMessage = "Restauration refusée par le service."; return; }
            StatusMessage = res.Restored ? $"Restauration préparée : {res.TargetDirectory}" : (res.Detail ?? "Restauration échouée.");
        }
        catch (Exception ex) { StatusMessage = $"Restauration impossible : {ex.Message}"; }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task PruneAsync()
    {
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            var res = await _api.PruneBackupsAsync();
            if (res is null) { StatusMessage = "Purge refusée par le service."; return; }
            await LoadAsync(); StatusMessage = $"{res.DeletedCount} sauvegarde(s) supprimée(s).";
        }
        catch (Exception ex) { StatusMessage = $"Purge impossible : {ex.Message}"; }
        finally { IsBusy = false; }
    }

    public BackupViewModel(CompanyGuardApiClient api) { _api = api; }
}

public partial class SettingsViewModel : ObservableObject
{
    private readonly CompanyGuardApiClient _api;
    public ObservableCollection<DeviceSummary> Devices { get; } = new();
    [ObservableProperty] private DeviceSummary? _selectedDevice;
    [ObservableProperty] private string _status = "Paramètres";
    [ObservableProperty] private string _userName = string.Empty;
    [ObservableProperty] private string _displayName = string.Empty;
    [ObservableProperty] private string _role = string.Empty;
    [ObservableProperty] private string _permissions = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isBusy;

    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        Status = "Chargement…";
        try
        {
            var me = await _api.MeAsync();
            if (me is null) { Status = "Impossible de charger le profil."; return; }
            UserName = me.UserName;
            DisplayName = me.DisplayName;
            Role = me.Role;
            Permissions = string.Join(", ", me.Permissions);

            Devices.Clear();
            foreach (var d in await _api.ListDevicesAsync()) Devices.Add(d);
            Status = "Paramètres";
        }
        catch (Exception ex)
        {
            Status = $"Chargement impossible : {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RevokeAsync()
    {
        if (SelectedDevice is null) { StatusMessage = "Sélectionnez un appareil."; return; }
        IsBusy = true; StatusMessage = string.Empty;
        try
        {
            if (!await _api.RevokeDeviceAsync(SelectedDevice.Id, "revoked")) { StatusMessage = "Révocation refusée par le service."; return; }
            SelectedDevice = null;
            await LoadAsync();
            StatusMessage = "Appareil révoqué.";
        }
        catch (Exception ex) { StatusMessage = $"Révocation impossible : {ex.Message}"; }
        finally { IsBusy = false; }
    }

    public SettingsViewModel(CompanyGuardApiClient api) { _api = api; }
}
