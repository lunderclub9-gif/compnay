using System.Globalization;
using CompanyGuard.Contracts;
using CompanyGuard.Data;
using CompanyGuard.Domain;
using Microsoft.Data.Sqlite;

namespace CompanyGuard.Service.Scheduling;

public sealed class ReminderStore
{
    private readonly SqliteConnectionFactory _factory;

    public ReminderStore(SqliteConnectionFactory factory)
    {
        _factory = factory;
    }

    public Reminder Create(Reminder r)
    {
        using var connection = _factory.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO reminder (id, user_id, title, description, category, priority, due_at_utc,
                recurrence_rule, assigned_user_id, created_by_user_id, completed_at_utc, snoozed_until_utc,
                created_at_utc, updated_at_utc, deleted_at_utc, revision, origin_device_id, change_seq)
            VALUES ($id,$user,$title,$desc,$cat,$prio,$due,$rule,$assigned,$creator,$completed,$snoozed,
                $created,$updated,$deleted,1,$origin,0);
            """;
        BindReminder(cmd, r);
        cmd.ExecuteNonQuery();

        // Generate occurrences for the 60-day window.
        GenerateOccurrences(r, connection);
        return r;
    }

    /// <summary>
    /// Current synchronisation revision of a reminder. This is the value an offline client must
    /// send back as <c>baseRevision</c> so a stale edit is detected as a conflict.
    /// </summary>
    public long SyncRevision(string id)
    {
        using var connection = _factory.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT revision FROM sync_entity_revision WHERE entity_type='reminder' AND entity_id=$id;";
        cmd.Parameters.AddWithValue("$id", id);
        var value = cmd.ExecuteScalar();
        return value is null || value == DBNull.Value ? 0 : Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Records a direct (non-sync) write in the sync revision table, so an offline update queued
    /// by a client can use the revision it saw and conflict detection stays meaningful.
    /// </summary>
    public void BumpSyncRevision(string id)
    {
        using var connection = _factory.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO sync_entity_revision (entity_type, entity_id, revision, updated_at_utc)
            VALUES ('reminder', $id, 1, $now)
            ON CONFLICT(entity_type, entity_id) DO UPDATE SET
                revision = revision + 1, updated_at_utc = excluded.updated_at_utc;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        cmd.ExecuteNonQuery();
    }

    public Reminder? Get(string id)
    {
        using var connection = _factory.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = SelectReminder + " WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        return r.Read() ? ReadReminder(r) : null;
    }

    public IReadOnlyList<Reminder> List(string userId, DateTimeOffset? from, DateTimeOffset? to)
    {
        using var connection = _factory.Open();
        using var cmd = connection.CreateCommand();
        var sql = SelectReminder + " WHERE user_id = $user AND deleted_at_utc IS NULL";
        if (from is not null) sql += " AND due_at_utc >= $from";
        if (to is not null) sql += " AND due_at_utc <= $to";
        sql += " ORDER BY due_at_utc;";
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$user", userId);
        if (from is not null) cmd.Parameters.AddWithValue("$from", from.Value.ToString("O", CultureInfo.InvariantCulture));
        if (to is not null) cmd.Parameters.AddWithValue("$to", to.Value.ToString("O", CultureInfo.InvariantCulture));
        using var r = cmd.ExecuteReader();
        var list = new List<Reminder>();
        while (r.Read()) list.Add(ReadReminder(r));
        return list;
    }

    public Reminder Update(Reminder r)
    {
        using var connection = _factory.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE reminder SET title=$title, description=$desc, category=$cat, priority=$prio,
                due_at_utc=$due, recurrence_rule=$rule, assigned_user_id=$assigned,
                completed_at_utc=$completed, snoozed_until_utc=$snoozed, updated_at_utc=$updated,
                deleted_at_utc=$deleted, revision=revision+1
            WHERE id=$id;
            """;
        // BindReminder already binds $id. Binding it twice made every update fail at runtime.
        BindReminder(cmd, r);
        cmd.ExecuteNonQuery();

        // Regenerate occurrences: delete future uncompleted, regenerate.
        using var del = connection.CreateCommand();
        del.CommandText = "DELETE FROM reminder_occurrence WHERE reminder_id=$id AND completed_at_utc IS NULL;";
        del.Parameters.AddWithValue("$id", r.Id);
        del.ExecuteNonQuery();
        GenerateOccurrences(r, connection);
        return r;
    }

    public void Delete(string id)
    {
        var now = DateTimeOffset.UtcNow;
        using var connection = _factory.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE reminder SET deleted_at_utc=$now, updated_at_utc=$now WHERE id=$id;";
        cmd.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public void Complete(string id)
    {
        var now = DateTimeOffset.UtcNow;
        using var connection = _factory.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE reminder SET completed_at_utc=$now, updated_at_utc=$now WHERE id=$id;";
        cmd.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public void Snooze(string id, DateTimeOffset until)
    {
        var now = DateTimeOffset.UtcNow;
        using var connection = _factory.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE reminder SET snoozed_until_utc=$until, updated_at_utc=$now WHERE id=$id;";
        cmd.Parameters.AddWithValue("$until", until.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<ReminderOccurrence> Occurrences(string userId, DateTimeOffset from, DateTimeOffset to)
    {
        using var connection = _factory.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT o.id, o.reminder_id, o.due_at_utc, o.completed_at_utc, o.snoozed_until_utc,
                   o.created_at_utc, o.updated_at_utc
            FROM reminder_occurrence o
            JOIN reminder r ON r.id = o.reminder_id
            WHERE r.user_id = $user AND r.deleted_at_utc IS NULL
              AND o.due_at_utc >= $from AND o.due_at_utc <= $to
            ORDER BY o.due_at_utc;
            """;
        cmd.Parameters.AddWithValue("$user", userId);
        cmd.Parameters.AddWithValue("$from", from.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$to", to.ToString("O", CultureInfo.InvariantCulture));
        using var r = cmd.ExecuteReader();
        var list = new List<ReminderOccurrence>();
        while (r.Read()) list.Add(ReadOccurrence(r));
        return list;
    }

    public IReadOnlyList<Reminder> Calendar(string userId, DateTimeOffset from, DateTimeOffset to)
    {
        return List(userId, from, to);
    }

    private const string SelectReminder = """
        SELECT id, user_id, title, description, category, priority, due_at_utc, recurrence_rule,
               assigned_user_id, created_by_user_id, completed_at_utc, snoozed_until_utc,
               created_at_utc, updated_at_utc, deleted_at_utc, revision, origin_device_id, change_seq
        FROM reminder
        """;

    private static void BindReminder(SqliteCommand cmd, Reminder r)
    {
        cmd.Parameters.AddWithValue("$id", r.Id);
        cmd.Parameters.AddWithValue("$user", r.UserId);
        cmd.Parameters.AddWithValue("$title", r.Title);
        cmd.Parameters.AddWithValue("$desc", (object?)r.Description ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$cat", (object?)r.Category ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$prio", (int)r.Priority);
        cmd.Parameters.AddWithValue("$due", r.DueAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$rule", (object?)r.RecurrenceRule ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$assigned", (object?)r.AssignedUserId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$creator", r.CreatedByUserId);
        cmd.Parameters.AddWithValue("$completed", r.CompletedAtUtc.HasValue ? r.CompletedAtUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$snoozed", r.SnoozedUntilUtc.HasValue ? r.SnoozedUntilUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$created", r.CreatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$updated", r.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("$deleted", r.DeletedAtUtc.HasValue ? r.DeletedAtUtc.Value.ToString("O", CultureInfo.InvariantCulture) : (object)DBNull.Value);
        cmd.Parameters.AddWithValue("$origin", (object?)r.OriginDeviceId ?? DBNull.Value);
    }

    private static Reminder ReadReminder(SqliteDataReader r)
    {
        return new Reminder
        {
            Id = r.GetString(0),
            UserId = r.GetString(1),
            Title = r.GetString(2),
            Description = r.IsDBNull(3) ? null : r.GetString(3),
            Category = r.IsDBNull(4) ? null : r.GetString(4),
            Priority = (ReminderPriority)r.GetInt32(5),
            DueAtUtc = DateTimeOffset.Parse(r.GetString(6), CultureInfo.InvariantCulture),
            RecurrenceRule = r.IsDBNull(7) ? null : r.GetString(7),
            AssignedUserId = r.IsDBNull(8) ? null : r.GetString(8),
            CreatedByUserId = r.GetString(9),
            CompletedAtUtc = r.IsDBNull(10) ? null : DateTimeOffset.Parse(r.GetString(10), CultureInfo.InvariantCulture),
            SnoozedUntilUtc = r.IsDBNull(11) ? null : DateTimeOffset.Parse(r.GetString(11), CultureInfo.InvariantCulture),
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(12), CultureInfo.InvariantCulture),
            UpdatedAtUtc = DateTimeOffset.Parse(r.GetString(13), CultureInfo.InvariantCulture),
            DeletedAtUtc = r.IsDBNull(14) ? null : DateTimeOffset.Parse(r.GetString(14), CultureInfo.InvariantCulture),
            Revision = r.GetInt64(15),
            OriginDeviceId = r.IsDBNull(16) ? null : r.GetString(16),
            ChangeSeq = r.GetInt64(17),
        };
    }

    private static ReminderOccurrence ReadOccurrence(SqliteDataReader r)
    {
        return new ReminderOccurrence
        {
            Id = r.GetString(0),
            ReminderId = r.GetString(1),
            DueAtUtc = DateTimeOffset.Parse(r.GetString(2), CultureInfo.InvariantCulture),
            CompletedAtUtc = r.IsDBNull(3) ? null : DateTimeOffset.Parse(r.GetString(3), CultureInfo.InvariantCulture),
            SnoozedUntilUtc = r.IsDBNull(4) ? null : DateTimeOffset.Parse(r.GetString(4), CultureInfo.InvariantCulture),
            CreatedAtUtc = DateTimeOffset.Parse(r.GetString(5), CultureInfo.InvariantCulture),
            UpdatedAtUtc = DateTimeOffset.Parse(r.GetString(6), CultureInfo.InvariantCulture),
        };
    }

    private void GenerateOccurrences(Reminder r, SqliteConnection connection)
    {
        var horizon = r.DueAtUtc.AddDays(60);
        var dates = Expand(r.DueAtUtc, r.RecurrenceRule, horizon);
        var now = DateTimeOffset.UtcNow;
        foreach (var d in dates)
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                INSERT INTO reminder_occurrence (id, reminder_id, due_at_utc, created_at_utc, updated_at_utc)
                VALUES ($id, $reminder, $due, $created, $updated)
                ON CONFLICT (reminder_id, due_at_utc) DO NOTHING;
                """;
            cmd.Parameters.AddWithValue("$id", Ids.NewString());
            cmd.Parameters.AddWithValue("$reminder", r.Id);
            cmd.Parameters.AddWithValue("$due", d.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$created", now.ToString("O", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("$updated", now.ToString("O", CultureInfo.InvariantCulture));
            cmd.ExecuteNonQuery();
        }
    }

    private static DateTimeOffset? NthWeekdayOfMonth(int year, int month, int nth, DayOfWeek dow, int hour, int minute, int second, TimeSpan offset)
    {
        var first = new DateTime(year, month, 1);
        var firstDow = (int)first.DayOfWeek;
        var targetDow = (int)dow;
        var firstOccurrenceDay = 1 + ((targetDow - firstDow + 7) % 7);
        var day = firstOccurrenceDay + (nth - 1) * 7;
        if (day > DateTime.DaysInMonth(year, month)) return null;
        var dt = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified);
        return new DateTimeOffset(dt, offset);
    }

    private static IEnumerable<DateTimeOffset> Expand(DateTimeOffset start, string? rule, DateTimeOffset horizon)
    {
        var result = new List<DateTimeOffset>();
        if (string.IsNullOrWhiteSpace(rule) || rule == "none")
        {
            if (start <= horizon) result.Add(start);
            return result;
        }
        var lower = rule.ToLowerInvariant();
        if (lower == "daily")
        {
            var cur = start;
            while (cur <= horizon)
            {
                result.Add(cur);
                cur = cur.AddDays(1);
            }
            return result;
        }
        if (lower.StartsWith("weekly:"))
        {
            var days = lower["weekly:".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.TryParse(s, out var d) ? d : -1).Where(d => d >= 0 && d <= 6).ToHashSet();
            var cur = start.Date;
            // align to start
            var end = horizon.Date;
            for (var d = cur; d <= end; d = d.AddDays(1))
            {
                if (days.Contains((int)d.DayOfWeek) && d >= start.Date)
                {
                    var dt = new DateTimeOffset(d, start.Offset);
                    if (dt >= start && dt <= horizon) result.Add(dt);
                }
            }
            if (result.Count == 0) result.Add(start);
            return result;
        }
        if (lower.StartsWith("monthly:"))
        {
            var payload = lower["monthly:".Length..];
            if (payload.StartsWith("nth:"))
            {
                // monthly:nth:<n>:<dow>  e.g. monthly:nth:1:1  (first Monday)
                var parts = payload["nth:".Length..].Split(':', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 2 && int.TryParse(parts[0], out var nth) && int.TryParse(parts[1], out var dow) && nth >= 1 && nth <= 5 && dow >= 0 && dow <= 6)
                {
                    var cur = new DateTimeOffset(start.Year, start.Month, 1, start.Hour, start.Minute, start.Second, start.Offset);
                    while (cur <= horizon)
                    {
                        var dt = NthWeekdayOfMonth(cur.Year, cur.Month, nth, (DayOfWeek)dow, start.Hour, start.Minute, start.Second, start.Offset);
                        if (dt.HasValue && dt.Value >= start && dt.Value <= horizon) result.Add(dt.Value);
                        cur = cur.AddMonths(1);
                    }
                }
            }
            else if (int.TryParse(payload, out var day))
            {
                var cur = new DateTimeOffset(start.Year, start.Month, 1, start.Hour, start.Minute, start.Second, start.Offset);
                while (cur <= horizon)
                {
                    var targetDay = Math.Min(day, DateTime.DaysInMonth(cur.Year, cur.Month));
                    var dt = new DateTimeOffset(cur.Year, cur.Month, targetDay, start.Hour, start.Minute, start.Second, start.Offset);
                    if (dt >= start && dt <= horizon) result.Add(dt);
                    cur = cur.AddMonths(1);
                }
            }
            if (result.Count == 0) result.Add(start);
            return result;
        }
        if (lower == "yearly" || lower.StartsWith("yearly:"))
        {
            int month = start.Month, day = start.Day;
            if (lower.StartsWith("yearly:") && lower["yearly:".Length..].Contains('-'))
            {
                var md = lower["yearly:".Length..].Split('-');
                if (md.Length == 2 && int.TryParse(md[0], out var m) && int.TryParse(md[1], out var d)) { month = m; day = d; }
            }
            var curYear = start.Year;
            while (true)
            {
                var targetDay = Math.Min(day, DateTime.DaysInMonth(curYear, month));
                var dt = new DateTimeOffset(curYear, month, targetDay, start.Hour, start.Minute, start.Second, start.Offset);
                if (dt > horizon) break;
                if (dt >= start) result.Add(dt);
                curYear++;
                if (curYear > horizon.Year + 1) break;
            }
            if (result.Count == 0) result.Add(start);
            return result;
        }
        // default: single
        if (start <= horizon) result.Add(start);
        return result;
    }
}
