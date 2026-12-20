using System.Globalization;
using System.Text.Json;
using CompanyGuard.Contracts;
using CompanyGuard.Domain;
using CompanyGuard.Service.Records;
using CompanyGuard.Service.Scheduling;
using Microsoft.Data.Sqlite;

namespace CompanyGuard.Service.Sync;

/// <summary>
/// Applies a pushed sync operation to the business tables with the same rules as the online
/// endpoints: required fields, ownership, status defaults, revision bump through the store.
/// Validation runs before the change log row is written, so an invalid payload is refused
/// instead of stored.
/// </summary>
public sealed class SyncEntityApplier
{
    private static readonly HashSet<string> KnownTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "reminder", "contract", "task", "document", "asset", "employee", "vehicle",
    };

    private readonly ReminderStore _reminders;
    private readonly RecordStore _records;

    public SyncEntityApplier(ReminderStore reminders, RecordStore records)
    {
        _reminders = reminders ?? throw new ArgumentNullException(nameof(reminders));
        _records = records ?? throw new ArgumentNullException(nameof(records));
    }

    public bool Validate(string entityType, string operation, string? payloadJson, out string? error)
    {
        error = null;
        var type = entityType.ToLowerInvariant();
        if (!KnownTypes.Contains(type))
        {
            error = "Type d'entité non pris en charge pour la synchronisation.";
            return false;
        }
        if (operation.Equals("delete", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            error = "Charge utile manquante.";
            return false;
        }

        var valid = type switch
        {
            "reminder" => TryParseReminder(payloadJson, out _),
            "contract" => TryParseContract(payloadJson, out _),
            "task" => TryParseTask(payloadJson, out _),
            "document" => TryParseDocument(payloadJson, out _),
            "asset" => TryParseAsset(payloadJson, out _),
            "employee" => TryParseEmployee(payloadJson, out _),
            "vehicle" => TryParseVehicle(payloadJson, out _),
            _ => false,
        };
        if (!valid)
        {
            error = type switch
            {
                "reminder" => "Charge utile du rappel invalide.",
                "contract" => "Charge utile du contrat invalide.",
                "task" => "Charge utile de la tâche invalide.",
                "document" => "Charge utile du document invalide.",
                "asset" => "Charge utile du bien invalide.",
                "employee" => "Charge utile de l'employé invalide.",
                "vehicle" => "Charge utile du véhicule invalide.",
                _ => "Charge utile invalide.",
            };
        }
        return valid;
    }

    /// <summary>Returns false when the payload is invalid, the row is missing, or the owner differs.</summary>
    public bool Apply(SyncPushOperation op, string userId)
    {
        try
        {
            return op.EntityType.ToLowerInvariant() switch
            {
                "reminder" => ApplyReminder(op, userId),
                "contract" => ApplyContract(op, userId),
                "task" => ApplyTask(op, userId),
                "document" => ApplyDocument(op, userId),
                "asset" => ApplyAsset(op, userId),
                "employee" => ApplyEmployee(op, userId),
                "vehicle" => ApplyVehicle(op, userId),
                _ => false,
            };
        }
        catch (SqliteException)
        {
            return false;
        }
    }

    // ---------- reminder ----------

    private bool ApplyReminder(SyncPushOperation op, string userId)
    {
        var existing = _reminders.Get(op.EntityId);
        if (existing is not null && existing.UserId != userId) return false;
        if (op.Operation.Equals("delete", StringComparison.OrdinalIgnoreCase))
        {
            if (existing is not null) _reminders.Delete(op.EntityId);
            return true;
        }
        if (!TryParseReminder(op.PayloadJson, out var payload) || payload is null) return false;

        var now = DateTimeOffset.UtcNow;
        DateTimeOffset? completedAt = payload.Completed ? existing?.CompletedAtUtc ?? now : null;
        var reminder = new Reminder
        {
            Id = op.EntityId,
            UserId = existing?.UserId ?? userId,
            Title = payload.Title,
            Description = payload.Description,
            Category = payload.Category,
            Priority = (ReminderPriority)payload.Priority,
            DueAtUtc = payload.DueAtUtc,
            RecurrenceRule = payload.RecurrenceRule,
            AssignedUserId = payload.AssignedUserId,
            CreatedByUserId = existing?.CreatedByUserId ?? userId,
            CompletedAtUtc = completedAt,
            SnoozedUntilUtc = payload.SnoozedUntilUtc ?? existing?.SnoozedUntilUtc,
            CreatedAtUtc = existing?.CreatedAtUtc ?? now,
            UpdatedAtUtc = now,
            DeletedAtUtc = null,
            Revision = existing?.Revision ?? 1,
            OriginDeviceId = existing?.OriginDeviceId,
            ChangeSeq = existing?.ChangeSeq ?? 0,
        };

        if (existing is null) _reminders.Create(reminder);
        else _reminders.Update(reminder);
        return true;
    }

    private sealed record ReminderPayload(
        string Title,
        string? Description,
        string? Category,
        int Priority,
        DateTimeOffset DueAtUtc,
        string? RecurrenceRule,
        string? AssignedUserId,
        bool Completed,
        DateTimeOffset? SnoozedUntilUtc);

    private static bool TryParseReminder(string? payloadJson, out ReminderPayload? payload)
    {
        payload = null;
        if (!TryOpen(payloadJson, out var root)) return false;
        using var document = root.Document!;

        var title = ReadString(root.Element, "title", "Title");
        if (string.IsNullOrWhiteSpace(title)) return false;
        if (!TryReadDate(root.Element, out var due, "dueAtUtc", "due_at_utc")) return false;
        var priority = Math.Clamp(ReadInt(root.Element, "priority", "Priority") ?? 0, 0, 2);
        var completed = ReadBool(root.Element, "completed") ?? ReadString(root.Element, "completedAtUtc", "completed_at_utc") is not null;
        DateTimeOffset? snoozed = null;
        if (TryReadDate(root.Element, out var s, "snoozedUntilUtc", "snoozed_until_utc")) snoozed = s;

        payload = new ReminderPayload(
            title.Trim(),
            ReadString(root.Element, "description", "Description"),
            ReadString(root.Element, "category", "Category"),
            priority,
            due,
            ReadString(root.Element, "recurrenceRule", "recurrence_rule"),
            ReadString(root.Element, "assignedUserId", "assigned_user_id"),
            completed,
            snoozed);
        return true;
    }

    // ---------- contract ----------

    private bool ApplyContract(SyncPushOperation op, string userId)
    {
        var existing = _records.GetContract(op.EntityId);
        if (existing is not null && existing.UserId != userId) return false;
        if (op.Operation.Equals("delete", StringComparison.OrdinalIgnoreCase))
        {
            if (existing is not null) _records.DeleteContract(op.EntityId);
            return true;
        }
        if (!TryParseContract(op.PayloadJson, out var payload) || payload is null) return false;

        var now = DateTimeOffset.UtcNow;
        var contract = new Contract
        {
            Id = op.EntityId,
            UserId = existing?.UserId ?? userId,
            Reference = payload.Reference,
            Title = payload.Title,
            Parties = payload.Parties,
            ContactInfo = payload.ContactInfo,
            StartDateUtc = payload.StartDateUtc,
            EndDateUtc = payload.EndDateUtc,
            Status = payload.Status ?? existing?.Status ?? "draft",
            CreatedByUserId = existing?.CreatedByUserId ?? userId,
            CreatedAtUtc = existing?.CreatedAtUtc ?? now,
            UpdatedAtUtc = now,
            DeletedAtUtc = null,
            Revision = existing?.Revision ?? 1,
            OriginDeviceId = existing?.OriginDeviceId,
            ChangeSeq = existing?.ChangeSeq ?? 0,
        };
        if (existing is null) _records.CreateContract(contract);
        else _records.UpdateContract(contract);
        return true;
    }

    private sealed record ContractPayload(
        string Reference,
        string Title,
        string? Parties,
        string? ContactInfo,
        DateTimeOffset? StartDateUtc,
        DateTimeOffset? EndDateUtc,
        string? Status);

    private static bool TryParseContract(string? payloadJson, out ContractPayload? payload)
    {
        payload = null;
        if (!TryOpen(payloadJson, out var root)) return false;
        using var document = root.Document!;

        var reference = ReadString(root.Element, "reference", "Reference");
        var title = ReadString(root.Element, "title", "Title");
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(title)) return false;
        DateTimeOffset? start = TryReadDate(root.Element, out var s, "startDateUtc", "start_date_utc") ? s : null;
        DateTimeOffset? end = TryReadDate(root.Element, out var e, "endDateUtc", "end_date_utc") ? e : null;

        payload = new ContractPayload(
            reference.Trim(),
            title.Trim(),
            ReadString(root.Element, "parties", "Parties"),
            ReadString(root.Element, "contactInfo", "contact_info"),
            start,
            end,
            ReadString(root.Element, "status", "Status"));
        return true;
    }

    // ---------- task ----------

    private bool ApplyTask(SyncPushOperation op, string userId)
    {
        var existing = _records.GetTask(op.EntityId);
        if (existing is not null && existing.UserId != userId) return false;
        if (op.Operation.Equals("delete", StringComparison.OrdinalIgnoreCase))
        {
            if (existing is not null) _records.DeleteTask(op.EntityId);
            return true;
        }
        if (!TryParseTask(op.PayloadJson, out var payload) || payload is null) return false;

        var now = DateTimeOffset.UtcNow;
        var task = new TaskItem
        {
            Id = op.EntityId,
            UserId = existing?.UserId ?? userId,
            Title = payload.Title,
            Description = payload.Description,
            AssigneeUserId = payload.AssigneeUserId,
            DueAtUtc = payload.DueAtUtc,
            Priority = (ReminderPriority)payload.Priority,
            Status = payload.Status ?? existing?.Status ?? "todo",
            // A completed task carries its completion stamp, like the online complete endpoint.
            CompletedAtUtc = string.Equals(payload.Status, "done", StringComparison.OrdinalIgnoreCase)
                ? existing?.CompletedAtUtc ?? now
                : existing?.CompletedAtUtc,
            CompletedByUserId = string.Equals(payload.Status, "done", StringComparison.OrdinalIgnoreCase)
                ? existing?.CompletedByUserId ?? userId
                : existing?.CompletedByUserId,
            CreatedByUserId = existing?.CreatedByUserId ?? userId,
            CreatedAtUtc = existing?.CreatedAtUtc ?? now,
            UpdatedAtUtc = now,
            DeletedAtUtc = null,
            Revision = existing?.Revision ?? 1,
            OriginDeviceId = existing?.OriginDeviceId,
            ChangeSeq = existing?.ChangeSeq ?? 0,
        };
        if (existing is null) _records.CreateTask(task);
        else _records.UpdateTask(task);
        return true;
    }

    private sealed record TaskPayload(
        string Title,
        string? Description,
        string? AssigneeUserId,
        DateTimeOffset? DueAtUtc,
        int Priority,
        string? Status);

    private static bool TryParseTask(string? payloadJson, out TaskPayload? payload)
    {
        payload = null;
        if (!TryOpen(payloadJson, out var root)) return false;
        using var document = root.Document!;

        var title = ReadString(root.Element, "title", "Title");
        if (string.IsNullOrWhiteSpace(title)) return false;
        DateTimeOffset? due = TryReadDate(root.Element, out var d, "dueAtUtc", "due_at_utc") ? d : null;

        payload = new TaskPayload(
            title.Trim(),
            ReadString(root.Element, "description", "Description"),
            ReadString(root.Element, "assigneeUserId", "assignee_user_id"),
            due,
            Math.Clamp(ReadInt(root.Element, "priority", "Priority") ?? 0, 0, 2),
            ReadString(root.Element, "status", "Status"));
        return true;
    }

    // ---------- document ----------

    private bool ApplyDocument(SyncPushOperation op, string userId)
    {
        var existing = _records.GetDocument(op.EntityId);
        if (existing is not null && existing.UserId != userId) return false;
        if (op.Operation.Equals("delete", StringComparison.OrdinalIgnoreCase))
        {
            if (existing is not null) _records.DeleteDocument(op.EntityId);
            return true;
        }
        if (!TryParseDocument(op.PayloadJson, out var payload) || payload is null) return false;

        var now = DateTimeOffset.UtcNow;
        var document = new Document
        {
            Id = op.EntityId,
            UserId = existing?.UserId ?? userId,
            Title = payload.Title,
            Description = payload.Description,
            MimeType = payload.MimeType,
            Tags = payload.Tags,
            CurrentVersionId = existing?.CurrentVersionId,
            CreatedByUserId = existing?.CreatedByUserId ?? userId,
            CreatedAtUtc = existing?.CreatedAtUtc ?? now,
            UpdatedAtUtc = now,
            DeletedAtUtc = existing?.DeletedAtUtc,
            ArchivedAtUtc = existing?.ArchivedAtUtc,
            // Trash and restore travel as an update with an explicit flag. Both are idempotent:
            // a replay keeps the first trash timestamp and a restore clears it.
            TrashedAtUtc = payload.Trashed is bool trashed
                ? (trashed ? existing?.TrashedAtUtc ?? now : null)
                : existing?.TrashedAtUtc,
            Revision = existing?.Revision ?? 1,
            OriginDeviceId = existing?.OriginDeviceId,
            ChangeSeq = existing?.ChangeSeq ?? 0,
        };
        if (existing is null) _records.CreateDocument(document);
        else _records.UpdateDocument(document);
        return true;
    }

    private sealed record DocumentPayload(string Title, string? Description, string? MimeType, string? Tags, bool? Trashed);

    private static bool TryParseDocument(string? payloadJson, out DocumentPayload? payload)
    {
        payload = null;
        if (!TryOpen(payloadJson, out var root)) return false;
        using var document = root.Document!;

        var title = ReadString(root.Element, "title", "Title");
        if (string.IsNullOrWhiteSpace(title)) return false;

        payload = new DocumentPayload(
            title.Trim(),
            ReadString(root.Element, "description", "Description"),
            ReadString(root.Element, "mimeType", "mime_type"),
            ReadString(root.Element, "tags", "Tags"),
            ReadOptionalBool(root.Element, "trashed"));
        return true;
    }

    // ---------- asset ----------

    private bool ApplyAsset(SyncPushOperation op, string userId)
    {
        var existing = _records.GetAsset(op.EntityId);
        if (existing is not null && existing.UserId != userId) return false;
        if (op.Operation.Equals("delete", StringComparison.OrdinalIgnoreCase))
        {
            if (existing is not null) _records.DeleteAsset(op.EntityId);
            return true;
        }
        if (!TryParseAsset(op.PayloadJson, out var payload) || payload is null) return false;

        var now = DateTimeOffset.UtcNow;
        var asset = new Asset
        {
            Id = op.EntityId,
            UserId = existing?.UserId ?? userId,
            Name = payload.Name,
            Description = payload.Description,
            AssetType = payload.AssetType,
            Identifier = payload.Identifier,
            PurchaseDateUtc = payload.PurchaseDateUtc,
            RegistrationInfo = payload.RegistrationInfo,
            ResponsibleUserId = payload.ResponsibleUserId,
            Status = payload.Status ?? existing?.Status ?? "active",
            CreatedByUserId = existing?.CreatedByUserId ?? userId,
            CreatedAtUtc = existing?.CreatedAtUtc ?? now,
            UpdatedAtUtc = now,
            DeletedAtUtc = null,
            Revision = existing?.Revision ?? 1,
            OriginDeviceId = existing?.OriginDeviceId,
            ChangeSeq = existing?.ChangeSeq ?? 0,
        };
        if (existing is null) _records.CreateAsset(asset);
        else _records.UpdateAsset(asset);
        return true;
    }

    private sealed record AssetPayload(
        string Name,
        string? Description,
        string AssetType,
        string? Identifier,
        DateTimeOffset? PurchaseDateUtc,
        string? RegistrationInfo,
        string? ResponsibleUserId,
        string? Status);

    private static bool TryParseAsset(string? payloadJson, out AssetPayload? payload)
    {
        payload = null;
        if (!TryOpen(payloadJson, out var root)) return false;
        using var document = root.Document!;

        var name = ReadString(root.Element, "name", "Name");
        var assetType = ReadString(root.Element, "assetType", "asset_type");
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(assetType)) return false;
        DateTimeOffset? purchase = TryReadDate(root.Element, out var p, "purchaseDateUtc", "purchase_date_utc") ? p : null;

        payload = new AssetPayload(
            name.Trim(),
            ReadString(root.Element, "description", "Description"),
            assetType.Trim(),
            ReadString(root.Element, "identifier", "Identifier"),
            purchase,
            ReadString(root.Element, "registrationInfo", "registration_info"),
            ReadString(root.Element, "responsibleUserId", "responsible_user_id"),
            ReadString(root.Element, "status", "Status"));
        return true;
    }

    // ---------- employee ----------

    private bool ApplyEmployee(SyncPushOperation op, string userId)
    {
        var existing = _records.GetEmployee(op.EntityId);
        if (existing is not null && existing.UserId != userId) return false;
        if (op.Operation.Equals("delete", StringComparison.OrdinalIgnoreCase))
        {
            if (existing is not null) _records.DeleteEmployee(op.EntityId);
            return true;
        }
        if (!TryParseEmployee(op.PayloadJson, out var payload) || payload is null) return false;

        var now = DateTimeOffset.UtcNow;
        var employee = new Employee
        {
            Id = op.EntityId,
            UserId = existing?.UserId ?? userId,
            CreatedByUserId = existing?.CreatedByUserId ?? userId,
            FirstName = payload.FirstName,
            LastName = payload.LastName,
            Email = payload.Email,
            JobTitle = payload.JobTitle,
            Department = payload.Department,
            IsActive = payload.IsActive,
            CreatedAtUtc = existing?.CreatedAtUtc ?? now,
            UpdatedAtUtc = now,
            DeletedAtUtc = null,
            Revision = existing?.Revision ?? 1,
            OriginDeviceId = existing?.OriginDeviceId,
            ChangeSeq = existing?.ChangeSeq ?? 0,
        };
        if (existing is null) _records.CreateEmployee(employee);
        else _records.UpdateEmployee(employee);
        return true;
    }

    private sealed record EmployeePayload(
        string FirstName,
        string LastName,
        string Email,
        string? JobTitle,
        string? Department,
        bool IsActive);

    private static bool TryParseEmployee(string? payloadJson, out EmployeePayload? payload)
    {
        payload = null;
        if (!TryOpen(payloadJson, out var root)) return false;
        using var document = root.Document!;

        var firstName = ReadString(root.Element, "firstName", "first_name");
        var lastName = ReadString(root.Element, "lastName", "last_name");
        var email = ReadString(root.Element, "email", "Email");
        if (string.IsNullOrWhiteSpace(firstName) ||
            string.IsNullOrWhiteSpace(lastName) ||
            string.IsNullOrWhiteSpace(email)) return false;

        payload = new EmployeePayload(
            firstName.Trim(),
            lastName.Trim(),
            email.Trim(),
            ReadString(root.Element, "jobTitle", "job_title"),
            ReadString(root.Element, "department", "Department"),
            ReadOptionalBool(root.Element, "isActive") ?? true);
        return true;
    }

    // ---------- vehicle ----------

    private bool ApplyVehicle(SyncPushOperation op, string userId)
    {
        var existing = _records.GetVehicle(op.EntityId);
        if (existing is not null && existing.UserId != userId) return false;
        if (op.Operation.Equals("delete", StringComparison.OrdinalIgnoreCase))
        {
            if (existing is not null) _records.DeleteVehicle(op.EntityId);
            return true;
        }
        if (!TryParseVehicle(op.PayloadJson, out var payload) || payload is null) return false;

        var now = DateTimeOffset.UtcNow;
        var vehicle = new Vehicle
        {
            Id = op.EntityId,
            UserId = existing?.UserId ?? userId,
            CreatedByUserId = existing?.CreatedByUserId ?? userId,
            Name = payload.Name,
            Description = payload.Description,
            VehicleType = payload.VehicleType,
            Registration = payload.Registration,
            InsurancePolicy = payload.InsurancePolicy,
            InsuranceExpiryUtc = payload.InsuranceExpiryUtc,
            TechnicalInspectionExpiryUtc = payload.TechnicalInspectionExpiryUtc,
            Mileage = payload.Mileage,
            Identifier = payload.Identifier,
            ResponsibleUserId = payload.ResponsibleUserId,
            Status = payload.Status ?? existing?.Status ?? "active",
            CreatedAtUtc = existing?.CreatedAtUtc ?? now,
            UpdatedAtUtc = now,
            DeletedAtUtc = null,
            Revision = existing?.Revision ?? 1,
            OriginDeviceId = existing?.OriginDeviceId,
            ChangeSeq = existing?.ChangeSeq ?? 0,
        };
        if (existing is null) _records.CreateVehicle(vehicle);
        else _records.UpdateVehicle(vehicle);
        return true;
    }

    private sealed record VehiclePayload(
        string Name,
        string? Description,
        string VehicleType,
        string? Registration,
        string? InsurancePolicy,
        DateTimeOffset? InsuranceExpiryUtc,
        DateTimeOffset? TechnicalInspectionExpiryUtc,
        long Mileage,
        string? Identifier,
        string? ResponsibleUserId,
        string? Status);

    private static bool TryParseVehicle(string? payloadJson, out VehiclePayload? payload)
    {
        payload = null;
        if (!TryOpen(payloadJson, out var root)) return false;
        using var document = root.Document!;

        var name = ReadString(root.Element, "name", "Name");
        var vehicleType = ReadString(root.Element, "vehicleType", "vehicle_type");
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(vehicleType)) return false;

        long mileage = 0;
        if (root.Element.TryGetProperty("mileage", out var mileageValue))
        {
            if (mileageValue.ValueKind == JsonValueKind.Number)
                mileage = mileageValue.TryGetInt64(out var parsed) ? parsed : 0;
            else if (mileageValue.ValueKind == JsonValueKind.String &&
                long.TryParse(mileageValue.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedString))
                mileage = parsedString;
        }
        if (mileage < 0) return false;

        DateTimeOffset? insurance = TryReadDate(root.Element, out var insuranceDate, "insuranceExpiryUtc", "insurance_expiry_utc") ? insuranceDate : null;
        DateTimeOffset? inspection = TryReadDate(root.Element, out var inspectionDate, "technicalInspectionExpiryUtc", "technical_inspection_expiry_utc") ? inspectionDate : null;

        payload = new VehiclePayload(
            name.Trim(),
            ReadString(root.Element, "description", "Description"),
            vehicleType.Trim(),
            ReadString(root.Element, "registration", "Registration"),
            ReadString(root.Element, "insurancePolicy", "insurance_policy"),
            insurance,
            inspection,
            mileage,
            ReadString(root.Element, "identifier", "Identifier"),
            ReadString(root.Element, "responsibleUserId", "responsible_user_id"),
            ReadString(root.Element, "status", "Status"));
        return true;
    }

    // ---------- JSON helpers ----------

    private readonly record struct RootElement(JsonDocument? Document, JsonElement Element);

    private static bool TryOpen(string? payloadJson, out RootElement root)
    {
        root = default;
        if (string.IsNullOrWhiteSpace(payloadJson)) return false;
        try
        {
            var document = JsonDocument.Parse(payloadJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                document.Dispose();
                return false;
            }
            root = new RootElement(document, document.RootElement);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string? ReadString(JsonElement root, string camel, string snake)
    {
        foreach (var name in new[] { camel, snake })
        {
            if (root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }
        return null;
    }

    private static int? ReadInt(JsonElement root, string camel, string snake)
    {
        foreach (var name in new[] { camel, snake })
        {
            if (!root.TryGetProperty(name, out var value)) continue;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)) return number;
            if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)) return parsed;
        }
        return null;
    }

    private static bool? ReadOptionalBool(JsonElement root, string camel)
    {
        if (!root.TryGetProperty(camel, out var value)) return null;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };
    }

    private static bool? ReadBool(JsonElement root, string camel)
    {
        if (!root.TryGetProperty(camel, out var value)) return null;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        };
    }

    private static bool TryReadDate(JsonElement root, out DateTimeOffset value, string camel, string snake)
    {
        value = default;
        var raw = ReadString(root, camel, snake);
        return raw is not null && DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out value);
    }
}
