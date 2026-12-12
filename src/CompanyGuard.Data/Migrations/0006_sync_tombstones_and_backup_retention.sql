-- COMPANY GUARD — 0006_sync_tombstones_and_backup_retention
-- Tombstones for deleted entities (sync baseline V1.0), device revocation,
-- backup retention metadata. Forward-only.

CREATE TABLE tombstone (
    id              TEXT    NOT NULL PRIMARY KEY,
    entity_type     TEXT    NOT NULL,
    entity_id       TEXT    NOT NULL,
    deleted_at_utc  TEXT    NOT NULL,
    origin_device_id TEXT   NULL,
    change_seq      INTEGER NOT NULL,
    UNIQUE (entity_type, entity_id)
) STRICT;

CREATE INDEX ix_tombstone_seq ON tombstone (change_seq);
CREATE INDEX ix_tombstone_entity ON tombstone (entity_type, entity_id);

CREATE TABLE device_revocation (
    id              TEXT    NOT NULL PRIMARY KEY,
    device_id       TEXT    NOT NULL,
    revoked_at_utc  TEXT    NOT NULL,
    reason          TEXT    NULL,
    revoked_by_user_id TEXT NULL REFERENCES app_user (id) ON DELETE SET NULL ON UPDATE CASCADE
) STRICT;

CREATE INDEX ix_device_revocation_device ON device_revocation (device_id, revoked_at_utc);

CREATE TABLE sync_watermark (
    device_id       TEXT    NOT NULL PRIMARY KEY,
    last_pulled_seq INTEGER NOT NULL DEFAULT 0,
    last_pushed_seq INTEGER NOT NULL DEFAULT 0,
    updated_at_utc  TEXT    NOT NULL
) STRICT;

ALTER TABLE backup_record ADD COLUMN encrypted INTEGER NOT NULL DEFAULT 0;
ALTER TABLE backup_record ADD COLUMN destination TEXT NOT NULL DEFAULT 'local';
ALTER TABLE backup_record ADD COLUMN retention_class TEXT NOT NULL DEFAULT 'daily';
