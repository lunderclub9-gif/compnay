-- COMPANY GUARD — 0003_schedule
-- M3 reminders and occurrences.
-- Forward-only. Never edit this file after it has run; add 0004_* instead.

CREATE TABLE reminder (
    id                TEXT    NOT NULL PRIMARY KEY,
    user_id           TEXT    NOT NULL REFERENCES app_user (id) ON DELETE CASCADE ON UPDATE CASCADE,
    title             TEXT    NOT NULL,
    description       TEXT    NULL,
    category          TEXT    NULL,
    priority          INTEGER NOT NULL DEFAULT 1 CHECK (priority IN (0, 1, 2)),
    due_at_utc        TEXT    NOT NULL,
    recurrence_rule   TEXT    NULL,
    assigned_user_id  TEXT    NULL REFERENCES app_user (id) ON DELETE SET NULL ON UPDATE CASCADE,
    created_by_user_id TEXT   NOT NULL REFERENCES app_user (id) ON DELETE RESTRICT ON UPDATE CASCADE,
    completed_at_utc  TEXT    NULL,
    snoozed_until_utc TEXT    NULL,
    created_at_utc    TEXT    NOT NULL,
    updated_at_utc    TEXT    NOT NULL,
    deleted_at_utc    TEXT    NULL,
    revision          INTEGER NOT NULL DEFAULT 1 CHECK (revision >= 1),
    origin_device_id  TEXT    NULL,
    change_seq        INTEGER NOT NULL DEFAULT 0
) STRICT;

CREATE INDEX ix_reminder_user_due ON reminder (user_id, due_at_utc);
CREATE INDEX ix_reminder_assigned ON reminder (assigned_user_id, due_at_utc);
CREATE INDEX ix_reminder_deleted ON reminder (deleted_at_utc);

CREATE TABLE reminder_occurrence (
    id                TEXT    NOT NULL PRIMARY KEY,
    reminder_id       TEXT    NOT NULL REFERENCES reminder (id) ON DELETE CASCADE ON UPDATE CASCADE,
    due_at_utc        TEXT    NOT NULL,
    completed_at_utc  TEXT    NULL,
    snoozed_until_utc TEXT    NULL,
    created_at_utc    TEXT    NOT NULL,
    updated_at_utc    TEXT    NOT NULL,
    UNIQUE (reminder_id, due_at_utc)
) STRICT;

CREATE INDEX ix_occurrence_reminder ON reminder_occurrence (reminder_id, due_at_utc);
CREATE INDEX ix_occurrence_due ON reminder_occurrence (due_at_utc);
