using System.Globalization;
using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Domain;
using Microsoft.Data.Sqlite;

namespace CompanyGuard.Service.Records;

public sealed partial class RecordStore
{
    private readonly SqliteConnectionFactory _factory;
    public RecordStore(SqliteConnectionFactory factory) => _factory = factory;

    /// <summary>
    /// Current synchronisation revision for a record. An offline client sends this value back as
    /// <c>baseRevision</c>; a mismatch is reported as a conflict instead of an overwrite.
    /// </summary>
    public long SyncRevision(string entityType, string id)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT revision FROM sync_entity_revision WHERE entity_type=$type AND entity_id=$id;";
        cmd.Parameters.AddWithValue("$type", entityType);
        cmd.Parameters.AddWithValue("$id", id);
        var value = cmd.ExecuteScalar();
        return value is null || value == DBNull.Value ? 0 : Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    /// <summary>Records a direct (non-sync) write so queued offline edits can conflict-check.</summary>
    public void BumpSyncRevision(string entityType, string id)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO sync_entity_revision (entity_type, entity_id, revision, updated_at_utc)
            VALUES ($type, $id, 1, $now)
            ON CONFLICT(entity_type, entity_id) DO UPDATE SET
                revision = revision + 1, updated_at_utc = excluded.updated_at_utc;
            """;
        cmd.Parameters.AddWithValue("$type", entityType);
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }

    // ---------- contracts ----------
    public Contract CreateContract(Contract c)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """INSERT INTO contract (id,user_id,reference,title,parties,contact_info,start_date_utc,end_date_utc,status,created_by_user_id,created_at_utc,updated_at_utc,deleted_at_utc,revision,origin_device_id,change_seq) VALUES ($id,$user,$ref,$title,$parties,$contact,$start,$end,$status,$creator,$created,$updated,$deleted,1,$origin,0);""";
        BindContract(cmd, c);
        cmd.ExecuteNonQuery();
        return c;
    }
    public Contract? GetContract(string id)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,user_id,reference,title,parties,contact_info,start_date_utc,end_date_utc,status,created_by_user_id,created_at_utc,updated_at_utc,deleted_at_utc,revision,origin_device_id,change_seq FROM contract WHERE id=$id;";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        return r.Read() ? ReadContract(r) : null;
    }
    public IReadOnlyList<Contract> ListContracts(string userId)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,user_id,reference,title,parties,contact_info,start_date_utc,end_date_utc,status,created_by_user_id,created_at_utc,updated_at_utc,deleted_at_utc,revision,origin_device_id,change_seq FROM contract WHERE user_id=$user AND deleted_at_utc IS NULL ORDER BY created_at_utc DESC;";
        cmd.Parameters.AddWithValue("$user", userId);
        using var r = cmd.ExecuteReader();
        var list = new List<Contract>();
        while (r.Read()) list.Add(ReadContract(r));
        return list;
    }
    public Contract UpdateContract(Contract c)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """UPDATE contract SET reference=$ref,title=$title,parties=$parties,contact_info=$contact,start_date_utc=$start,end_date_utc=$end,status=$status,updated_at_utc=$updated,deleted_at_utc=$deleted,revision=revision+1 WHERE id=$id;""";
        BindContract(cmd, c);
        cmd.ExecuteNonQuery();
        return c;
    }
    public void DeleteContract(string id)
    {
        var now = DateTimeOffset.UtcNow;
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE contract SET deleted_at_utc=$now,updated_at_utc=$now WHERE id=$id;";
        cmd.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    // ---------- documents ----------
    public Document CreateDocument(Document d)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """INSERT INTO document (id,user_id,title,description,mime_type,tags,current_version_id,created_by_user_id,created_at_utc,updated_at_utc,deleted_at_utc,archived_at_utc,trashed_at_utc,revision,origin_device_id,change_seq) VALUES ($id,$user,$title,$desc,$mime,$tags,$cv,$creator,$created,$updated,$deleted,$archived,$trashed,1,$origin,0);""";
        BindDocument(cmd, d);
        cmd.ExecuteNonQuery();
        return d;
    }
    public Document? GetDocument(string id)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,user_id,title,description,mime_type,tags,current_version_id,created_by_user_id,created_at_utc,updated_at_utc,deleted_at_utc,archived_at_utc,trashed_at_utc,revision,origin_device_id,change_seq FROM document WHERE id=$id;";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        return r.Read() ? ReadDocument(r) : null;
    }
    public IReadOnlyList<Document> ListDocuments(string userId)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,user_id,title,description,mime_type,tags,current_version_id,created_by_user_id,created_at_utc,updated_at_utc,deleted_at_utc,archived_at_utc,trashed_at_utc,revision,origin_device_id,change_seq FROM document WHERE user_id=$user AND deleted_at_utc IS NULL ORDER BY created_at_utc DESC;";
        cmd.Parameters.AddWithValue("$user", userId);
        using var r = cmd.ExecuteReader();
        var list = new List<Document>();
        while (r.Read()) list.Add(ReadDocument(r));
        return list;
    }
    public Document UpdateDocument(Document d)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """UPDATE document SET title=$title,description=$desc,mime_type=$mime,tags=$tags,current_version_id=$cv,updated_at_utc=$updated,deleted_at_utc=$deleted,archived_at_utc=$archived,trashed_at_utc=$trashed,revision=revision+1 WHERE id=$id;""";
        BindDocument(cmd, d);
        cmd.ExecuteNonQuery();
        return d;
    }
    public IReadOnlyList<Document> ListTrashedDocuments(string userId)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,user_id,title,description,mime_type,tags,current_version_id,created_by_user_id,created_at_utc,updated_at_utc,deleted_at_utc,archived_at_utc,trashed_at_utc,revision,origin_device_id,change_seq FROM document WHERE user_id=$user AND trashed_at_utc IS NOT NULL AND deleted_at_utc IS NULL ORDER BY trashed_at_utc DESC;";
        cmd.Parameters.AddWithValue("$user", userId);
        using var r = cmd.ExecuteReader();
        var list = new List<Document>();
        while (r.Read()) list.Add(ReadDocument(r));
        return list;
    }

    public void PurgeTrashedDocuments(TimeSpan olderThan)
    {
        var cutoff = DateTimeOffset.UtcNow - olderThan;
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE document SET deleted_at_utc=$now,updated_at_utc=$now WHERE trashed_at_utc IS NOT NULL AND deleted_at_utc IS NULL AND trashed_at_utc <= $cutoff;";
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$cutoff", cutoff.ToString("O", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }

    public void TrashDocument(string id)
    {
        var now = DateTimeOffset.UtcNow;
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE document SET trashed_at_utc=$now,updated_at_utc=$now WHERE id=$id;";
        cmd.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }
    public void RestoreDocument(string id, string? actorUserId = null)
    {
        var now = DateTimeOffset.UtcNow;
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE document SET trashed_at_utc=NULL,updated_at_utc=$now,revision=revision+1 WHERE id=$id;";
        cmd.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();

        // Append-only audit event for the restore action.
        try
        {
            using var auditCmd = conn.CreateCommand();
            auditCmd.CommandText = "INSERT INTO audit_event (id, occurred_at_utc, actor_user_id, action, entity_type, entity_id, outcome, detail_json) VALUES ($id,$now,$actor,'document.restore','document',$entity,'success',NULL);";
            auditCmd.Parameters.AddWithValue("$id", Ids.NewString());
            auditCmd.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
            auditCmd.Parameters.AddWithValue("$actor", (object?)actorUserId ?? DBNull.Value);
            auditCmd.Parameters.AddWithValue("$entity", id);
            auditCmd.ExecuteNonQuery();
        }
        catch
        {
            // Audit failure must not roll back the restore; the database is append-only.
        }
    }
    public void DeleteDocument(string id)
    {
        var now = DateTimeOffset.UtcNow;
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE document SET deleted_at_utc=$now,updated_at_utc=$now WHERE id=$id;";
        cmd.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    // ---------- document versions ----------
    public DocumentVersion CreateVersion(DocumentVersion v)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """INSERT INTO document_version (id,document_id,version_number,blob_id,key_version,size_bytes,sha256,mime_type,created_by_user_id,created_at_utc) VALUES ($id,$doc,$num,$blob,$kv,$size,$sha,$mime,$creator,$created);""";
        cmd.Parameters.AddWithValue("$id", v.Id);
        cmd.Parameters.AddWithValue("$doc", v.DocumentId);
        cmd.Parameters.AddWithValue("$num", v.VersionNumber);
        cmd.Parameters.AddWithValue("$blob", v.BlobId);
        cmd.Parameters.AddWithValue("$kv", v.KeyVersion);
        cmd.Parameters.AddWithValue("$size", v.SizeBytes);
        cmd.Parameters.AddWithValue("$sha", v.Sha256);
        cmd.Parameters.AddWithValue("$mime", (object?)v.MimeType ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$creator", v.CreatedByUserId);
        cmd.Parameters.AddWithValue("$created", v.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
        return v;
    }
    public IReadOnlyList<DocumentVersion> ListVersions(string documentId)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,document_id,version_number,blob_id,key_version,size_bytes,sha256,mime_type,created_by_user_id,created_at_utc FROM document_version WHERE document_id=$doc ORDER BY version_number;";
        cmd.Parameters.AddWithValue("$doc", documentId);
        using var r = cmd.ExecuteReader();
        var list = new List<DocumentVersion>();
        while (r.Read()) list.Add(ReadVersion(r));
        return list;
    }
    public int NextVersionNumber(string documentId)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(MAX(version_number),0)+1 FROM document_version WHERE document_id=$doc;";
        cmd.Parameters.AddWithValue("$doc", documentId);
        return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    // ---------- tasks ----------
    public TaskItem CreateTask(TaskItem t)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """INSERT INTO task (id,user_id,title,description,assignee_user_id,due_at_utc,priority,status,completed_at_utc,completed_by_user_id,created_by_user_id,created_at_utc,updated_at_utc,deleted_at_utc,revision,origin_device_id,change_seq) VALUES ($id,$user,$title,$desc,$assignee,$due,$prio,$status,$completed,$completedby,$creator,$created,$updated,$deleted,1,$origin,0);""";
        BindTask(cmd, t);
        cmd.ExecuteNonQuery();
        return t;
    }
    public TaskItem? GetTask(string id)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,user_id,title,description,assignee_user_id,due_at_utc,priority,status,completed_at_utc,completed_by_user_id,created_by_user_id,created_at_utc,updated_at_utc,deleted_at_utc,revision,origin_device_id,change_seq FROM task WHERE id=$id;";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        return r.Read() ? ReadTask(r) : null;
    }
    public IReadOnlyList<TaskItem> ListTasks(string userId)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,user_id,title,description,assignee_user_id,due_at_utc,priority,status,completed_at_utc,completed_by_user_id,created_by_user_id,created_at_utc,updated_at_utc,deleted_at_utc,revision,origin_device_id,change_seq FROM task WHERE user_id=$user AND deleted_at_utc IS NULL ORDER BY created_at_utc DESC;";
        cmd.Parameters.AddWithValue("$user", userId);
        using var r = cmd.ExecuteReader();
        var list = new List<TaskItem>();
        while (r.Read()) list.Add(ReadTask(r));
        return list;
    }
    public TaskItem UpdateTask(TaskItem t)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """UPDATE task SET title=$title,description=$desc,assignee_user_id=$assignee,due_at_utc=$due,priority=$prio,status=$status,completed_at_utc=$completed,completed_by_user_id=$completedby,updated_at_utc=$updated,deleted_at_utc=$deleted,revision=revision+1 WHERE id=$id;""";
        BindTask(cmd, t);
        cmd.ExecuteNonQuery();
        return t;
    }
    public void DeleteTask(string id)
    {
        var now = DateTimeOffset.UtcNow;
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE task SET deleted_at_utc=$now,updated_at_utc=$now WHERE id=$id;";
        cmd.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    // ---------- assets ----------
    public Asset CreateAsset(Asset a)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """INSERT INTO asset (id,user_id,name,description,asset_type,identifier,purchase_date_utc,registration_info,responsible_user_id,status,created_by_user_id,created_at_utc,updated_at_utc,deleted_at_utc,revision,origin_device_id,change_seq) VALUES ($id,$user,$name,$desc,$type,$ident,$purchase,$reg,$resp,$status,$creator,$created,$updated,$deleted,1,$origin,0);""";
        BindAsset(cmd, a);
        cmd.ExecuteNonQuery();
        return a;
    }
    public Asset? GetAsset(string id)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,user_id,name,description,asset_type,identifier,purchase_date_utc,registration_info,responsible_user_id,status,created_by_user_id,created_at_utc,updated_at_utc,deleted_at_utc,revision,origin_device_id,change_seq FROM asset WHERE id=$id;";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        return r.Read() ? ReadAsset(r) : null;
    }
    public IReadOnlyList<Asset> ListAssets(string userId)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,user_id,name,description,asset_type,identifier,purchase_date_utc,registration_info,responsible_user_id,status,created_by_user_id,created_at_utc,updated_at_utc,deleted_at_utc,revision,origin_device_id,change_seq FROM asset WHERE user_id=$user AND deleted_at_utc IS NULL ORDER BY created_at_utc DESC;";
        cmd.Parameters.AddWithValue("$user", userId);
        using var r = cmd.ExecuteReader();
        var list = new List<Asset>();
        while (r.Read()) list.Add(ReadAsset(r));
        return list;
    }
    public Asset UpdateAsset(Asset a)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """UPDATE asset SET name=$name,description=$desc,asset_type=$type,identifier=$ident,purchase_date_utc=$purchase,registration_info=$reg,responsible_user_id=$resp,status=$status,updated_at_utc=$updated,deleted_at_utc=$deleted,revision=revision+1 WHERE id=$id;""";
        BindAsset(cmd, a);
        cmd.ExecuteNonQuery();
        return a;
    }
    public void DeleteAsset(string id)
    {
        var now = DateTimeOffset.UtcNow;
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE asset SET deleted_at_utc=$now,updated_at_utc=$now WHERE id=$id;";
        cmd.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }
    public MaintenanceRecord AddMaintenance(MaintenanceRecord m)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """INSERT INTO maintenance_record (id,asset_id,performed_at_utc,description,performed_by_user_id,next_due_utc,created_at_utc) VALUES ($id,$asset,$perf,$desc,$by,$next,$created);""";
        cmd.Parameters.AddWithValue("$id", m.Id);
        cmd.Parameters.AddWithValue("$asset", m.AssetId);
        cmd.Parameters.AddWithValue("$perf", m.PerformedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$desc", m.Description);
        cmd.Parameters.AddWithValue("$by", (object?)m.PerformedByUserId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$next", m.NextDueUtc.HasValue ? m.NextDueUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$created", m.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
        return m;
    }
    public IReadOnlyList<MaintenanceRecord> ListMaintenance(string assetId)
    {
        using var conn = _factory.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,asset_id,performed_at_utc,description,performed_by_user_id,next_due_utc,created_at_utc FROM maintenance_record WHERE asset_id=$asset ORDER BY performed_at_utc DESC;";
        cmd.Parameters.AddWithValue("$asset", assetId);
        using var r = cmd.ExecuteReader();
        var list = new List<MaintenanceRecord>();
        while (r.Read()) list.Add(ReadMaintenance(r));
        return list;
    }

    // ---------- binders ----------
    private static void BindContract(SqliteCommand cmd, Contract c)
    {
        cmd.Parameters.AddWithValue("$id", c.Id);
        cmd.Parameters.AddWithValue("$user", c.UserId);
        cmd.Parameters.AddWithValue("$ref", c.Reference);
        cmd.Parameters.AddWithValue("$title", c.Title);
        cmd.Parameters.AddWithValue("$parties", (object?)c.Parties ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$contact", (object?)c.ContactInfo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$start", c.StartDateUtc.HasValue ? c.StartDateUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$end", c.EndDateUtc.HasValue ? c.EndDateUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$status", c.Status);
        cmd.Parameters.AddWithValue("$creator", c.CreatedByUserId);
        cmd.Parameters.AddWithValue("$created", c.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$updated", c.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$deleted", c.DeletedAtUtc.HasValue ? c.DeletedAtUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$origin", (object?)c.OriginDeviceId ?? DBNull.Value);
    }
    private static void BindDocument(SqliteCommand cmd, Document d)
    {
        cmd.Parameters.AddWithValue("$id", d.Id);
        cmd.Parameters.AddWithValue("$user", d.UserId);
        cmd.Parameters.AddWithValue("$title", d.Title);
        cmd.Parameters.AddWithValue("$desc", (object?)d.Description ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$mime", (object?)d.MimeType ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$tags", (object?)d.Tags ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$cv", (object?)d.CurrentVersionId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$creator", d.CreatedByUserId);
        cmd.Parameters.AddWithValue("$created", d.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$updated", d.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$deleted", d.DeletedAtUtc.HasValue ? d.DeletedAtUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$archived", d.ArchivedAtUtc.HasValue ? d.ArchivedAtUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$trashed", d.TrashedAtUtc.HasValue ? d.TrashedAtUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$origin", (object?)d.OriginDeviceId ?? DBNull.Value);
    }
    private static void BindTask(SqliteCommand cmd, TaskItem t)
    {
        cmd.Parameters.AddWithValue("$id", t.Id);
        cmd.Parameters.AddWithValue("$user", t.UserId);
        cmd.Parameters.AddWithValue("$title", t.Title);
        cmd.Parameters.AddWithValue("$desc", (object?)t.Description ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$assignee", (object?)t.AssigneeUserId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$due", t.DueAtUtc.HasValue ? t.DueAtUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$prio", (int)t.Priority);
        cmd.Parameters.AddWithValue("$status", t.Status);
        cmd.Parameters.AddWithValue("$completed", t.CompletedAtUtc.HasValue ? t.CompletedAtUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$completedby", (object?)t.CompletedByUserId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$creator", t.CreatedByUserId);
        cmd.Parameters.AddWithValue("$created", t.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$updated", t.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$deleted", t.DeletedAtUtc.HasValue ? t.DeletedAtUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$origin", (object?)t.OriginDeviceId ?? DBNull.Value);
    }
    private static void BindAsset(SqliteCommand cmd, Asset a)
    {
        cmd.Parameters.AddWithValue("$id", a.Id);
        cmd.Parameters.AddWithValue("$user", a.UserId);
        cmd.Parameters.AddWithValue("$name", a.Name);
        cmd.Parameters.AddWithValue("$desc", (object?)a.Description ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$type", a.AssetType);
        cmd.Parameters.AddWithValue("$ident", (object?)a.Identifier ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$purchase", a.PurchaseDateUtc.HasValue ? a.PurchaseDateUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$reg", (object?)a.RegistrationInfo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$resp", (object?)a.ResponsibleUserId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$status", a.Status);
        cmd.Parameters.AddWithValue("$creator", a.CreatedByUserId);
        cmd.Parameters.AddWithValue("$created", a.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$updated", a.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$deleted", a.DeletedAtUtc.HasValue ? a.DeletedAtUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$origin", (object?)a.OriginDeviceId ?? DBNull.Value);
    }

    // ---------- readers ----------
    private static Contract ReadContract(SqliteDataReader r)
    {
        return new Contract
        {
            Id = r.GetString(0), UserId = r.GetString(1), Reference = r.GetString(2), Title = r.GetString(3),
            Parties = r.IsDBNull(4) ? null : r.GetString(4), ContactInfo = r.IsDBNull(5) ? null : r.GetString(5),
            StartDateUtc = r.IsDBNull(6) ? null : DateTimeOffset.Parse(r.GetString(6), CultureInfo.InvariantCulture),
            EndDateUtc = r.IsDBNull(7) ? null : DateTimeOffset.Parse(r.GetString(7), CultureInfo.InvariantCulture),
            Status = r.GetString(8), CreatedByUserId = r.GetString(9),
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(10), CultureInfo.InvariantCulture),
            UpdatedAtUtc = DateTimeOffset.Parse(r.GetString(11), CultureInfo.InvariantCulture),
            DeletedAtUtc = r.IsDBNull(12) ? null : DateTimeOffset.Parse(r.GetString(12), CultureInfo.InvariantCulture),
            Revision = r.GetInt64(13), OriginDeviceId = r.IsDBNull(14) ? null : r.GetString(14), ChangeSeq = r.GetInt64(15),
        };
    }
    private static Document ReadDocument(SqliteDataReader r)
    {
        return new Document
        {
            Id = r.GetString(0), UserId = r.GetString(1), Title = r.GetString(2),
            Description = r.IsDBNull(3) ? null : r.GetString(3), MimeType = r.IsDBNull(4) ? null : r.GetString(4),
            Tags = r.IsDBNull(5) ? null : r.GetString(5), CurrentVersionId = r.IsDBNull(6) ? null : r.GetString(6),
            CreatedByUserId = r.GetString(7),
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(8), CultureInfo.InvariantCulture),
            UpdatedAtUtc = DateTimeOffset.Parse(r.GetString(9), CultureInfo.InvariantCulture),
            DeletedAtUtc = r.IsDBNull(10) ? null : DateTimeOffset.Parse(r.GetString(10), CultureInfo.InvariantCulture),
            ArchivedAtUtc = r.IsDBNull(11) ? null : DateTimeOffset.Parse(r.GetString(11), CultureInfo.InvariantCulture),
            TrashedAtUtc = r.IsDBNull(12) ? null : DateTimeOffset.Parse(r.GetString(12), CultureInfo.InvariantCulture),
            Revision = r.GetInt64(13), OriginDeviceId = r.IsDBNull(14) ? null : r.GetString(14), ChangeSeq = r.GetInt64(15),
        };
    }
    private static DocumentVersion ReadVersion(SqliteDataReader r)
    {
        return new DocumentVersion
        {
            Id = r.GetString(0), DocumentId = r.GetString(1), VersionNumber = r.GetInt32(2), BlobId = r.GetString(3),
            KeyVersion = r.GetInt32(4), SizeBytes = r.GetInt64(5), Sha256 = r.GetString(6),
            MimeType = r.IsDBNull(7) ? null : r.GetString(7), CreatedByUserId = r.GetString(8),
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(9), CultureInfo.InvariantCulture),
        };
    }
    private static TaskItem ReadTask(SqliteDataReader r)
    {
        return new TaskItem
        {
            Id = r.GetString(0), UserId = r.GetString(1), Title = r.GetString(2),
            Description = r.IsDBNull(3) ? null : r.GetString(3), AssigneeUserId = r.IsDBNull(4) ? null : r.GetString(4),
            DueAtUtc = r.IsDBNull(5) ? null : DateTimeOffset.Parse(r.GetString(5), CultureInfo.InvariantCulture),
            Priority = (ReminderPriority)r.GetInt32(6), Status = r.GetString(7),
            CompletedAtUtc = r.IsDBNull(8) ? null : DateTimeOffset.Parse(r.GetString(8), CultureInfo.InvariantCulture),
            CompletedByUserId = r.IsDBNull(9) ? null : r.GetString(9), CreatedByUserId = r.GetString(10),
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(11), CultureInfo.InvariantCulture),
            UpdatedAtUtc = DateTimeOffset.Parse(r.GetString(12), CultureInfo.InvariantCulture),
            DeletedAtUtc = r.IsDBNull(13) ? null : DateTimeOffset.Parse(r.GetString(13), CultureInfo.InvariantCulture),
            Revision = r.GetInt64(14), OriginDeviceId = r.IsDBNull(15) ? null : r.GetString(15), ChangeSeq = r.GetInt64(16),
        };
    }
    private static Asset ReadAsset(SqliteDataReader r)
    {
        return new Asset
        {
            Id = r.GetString(0), UserId = r.GetString(1), Name = r.GetString(2),
            Description = r.IsDBNull(3) ? null : r.GetString(3), AssetType = r.GetString(4),
            Identifier = r.IsDBNull(5) ? null : r.GetString(5),
            PurchaseDateUtc = r.IsDBNull(6) ? null : DateTimeOffset.Parse(r.GetString(6), CultureInfo.InvariantCulture),
            RegistrationInfo = r.IsDBNull(7) ? null : r.GetString(7), ResponsibleUserId = r.IsDBNull(8) ? null : r.GetString(8),
            Status = r.GetString(9), CreatedByUserId = r.GetString(10),
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(11), CultureInfo.InvariantCulture),
            UpdatedAtUtc = DateTimeOffset.Parse(r.GetString(12), CultureInfo.InvariantCulture),
            DeletedAtUtc = r.IsDBNull(13) ? null : DateTimeOffset.Parse(r.GetString(13), CultureInfo.InvariantCulture),
            Revision = r.GetInt64(14), OriginDeviceId = r.IsDBNull(15) ? null : r.GetString(15), ChangeSeq = r.GetInt64(16),
        };
    }
    private static MaintenanceRecord ReadMaintenance(SqliteDataReader r)
    {
        return new MaintenanceRecord
        {
            Id = r.GetString(0), AssetId = r.GetString(1),
            PerformedAtUtc = DateTimeOffset.Parse(r.GetString(2), CultureInfo.InvariantCulture),
            Description = r.GetString(3), PerformedByUserId = r.IsDBNull(4) ? null : r.GetString(4),
            NextDueUtc = r.IsDBNull(5) ? null : DateTimeOffset.Parse(r.GetString(5), CultureInfo.InvariantCulture),
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(6), CultureInfo.InvariantCulture),
        };
    }
}