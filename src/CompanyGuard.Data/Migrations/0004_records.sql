-- COMPANY GUARD — 0004_records
-- M4 business records: contracts, documents, tasks, assets, tags, sync/change logs.
-- Forward-only.

ALTER TABLE reminder ADD COLUMN notification_offsets TEXT NULL;

CREATE TABLE contract (
    id                  TEXT    NOT NULL PRIMARY KEY,
    user_id             TEXT    NOT NULL REFERENCES app_user (id) ON DELETE CASCADE ON UPDATE CASCADE,
    reference           TEXT    NOT NULL,
    title               TEXT    NOT NULL,
    parties             TEXT    NULL,
    contact_info        TEXT    NULL,
    start_date_utc      TEXT    NULL,
    end_date_utc        TEXT    NULL,
    status              TEXT    NOT NULL DEFAULT 'draft',
    created_by_user_id  TEXT    NOT NULL REFERENCES app_user (id) ON DELETE RESTRICT ON UPDATE CASCADE,
    created_at_utc      TEXT    NOT NULL,
    updated_at_utc      TEXT    NOT NULL,
    deleted_at_utc      TEXT    NULL,
    revision            INTEGER NOT NULL DEFAULT 1 CHECK (revision >= 1),
    origin_device_id    TEXT    NULL,
    change_seq          INTEGER NOT NULL DEFAULT 0
) STRICT;

CREATE INDEX ix_contract_user ON contract (user_id, status);
CREATE INDEX ix_contract_end ON contract (end_date_utc);

CREATE TABLE document (
    id                  TEXT    NOT NULL PRIMARY KEY,
    user_id             TEXT    NOT NULL REFERENCES app_user (id) ON DELETE CASCADE ON UPDATE CASCADE,
    title               TEXT    NOT NULL,
    description         TEXT    NULL,
    mime_type           TEXT    NULL,
    tags                TEXT    NULL,
    current_version_id  TEXT    NULL,
    created_by_user_id  TEXT    NOT NULL REFERENCES app_user (id) ON DELETE RESTRICT ON UPDATE CASCADE,
    created_at_utc      TEXT    NOT NULL,
    updated_at_utc      TEXT    NOT NULL,
    deleted_at_utc      TEXT    NULL,
    archived_at_utc     TEXT    NULL,
    trashed_at_utc      TEXT    NULL,
    revision            INTEGER NOT NULL DEFAULT 1 CHECK (revision >= 1),
    origin_device_id    TEXT    NULL,
    change_seq          INTEGER NOT NULL DEFAULT 0
) STRICT;

CREATE INDEX ix_document_user ON document (user_id, deleted_at_utc);
CREATE INDEX ix_document_trashed ON document (trashed_at_utc);

CREATE TABLE document_version (
    id                  TEXT    NOT NULL PRIMARY KEY,
    document_id         TEXT    NOT NULL REFERENCES document (id) ON DELETE CASCADE ON UPDATE CASCADE,
    version_number      INTEGER NOT NULL CHECK (version_number >= 1),
    blob_id             TEXT    NOT NULL,
    key_version         INTEGER NOT NULL DEFAULT 1,
    size_bytes          INTEGER NOT NULL DEFAULT 0 CHECK (size_bytes >= 0),
    sha256              TEXT    NOT NULL,
    mime_type           TEXT    NULL,
    created_by_user_id  TEXT    NOT NULL REFERENCES app_user (id) ON DELETE RESTRICT ON UPDATE CASCADE,
    created_at_utc      TEXT    NOT NULL,
    UNIQUE (document_id, version_number)
) STRICT;

CREATE INDEX ix_document_version_doc ON document_version (document_id, version_number);

CREATE TABLE blob (
    id                  TEXT    NOT NULL PRIMARY KEY,
    sha256              TEXT    NOT NULL,
    size_bytes          INTEGER NOT NULL DEFAULT 0 CHECK (size_bytes >= 0),
    key_version         INTEGER NOT NULL DEFAULT 1,
    storage_path        TEXT    NOT NULL,
    created_at_utc      TEXT    NOT NULL
) STRICT;

CREATE INDEX ix_blob_sha ON blob (sha256);

CREATE TABLE task (
    id                  TEXT    NOT NULL PRIMARY KEY,
    user_id             TEXT    NOT NULL REFERENCES app_user (id) ON DELETE CASCADE ON UPDATE CASCADE,
    title               TEXT    NOT NULL,
    description         TEXT    NULL,
    assignee_user_id    TEXT    NULL REFERENCES app_user (id) ON DELETE SET NULL ON UPDATE CASCADE,
    due_at_utc          TEXT    NULL,
    priority            INTEGER NOT NULL DEFAULT 1 CHECK (priority IN (0,1,2)),
    status              TEXT    NOT NULL DEFAULT 'todo',
    completed_at_utc    TEXT    NULL,
    completed_by_user_id TEXT   NULL REFERENCES app_user (id) ON DELETE SET NULL ON UPDATE CASCADE,
    created_by_user_id  TEXT    NOT NULL REFERENCES app_user (id) ON DELETE RESTRICT ON UPDATE CASCADE,
    created_at_utc      TEXT    NOT NULL,
    updated_at_utc      TEXT    NOT NULL,
    deleted_at_utc      TEXT    NULL,
    revision            INTEGER NOT NULL DEFAULT 1 CHECK (revision >= 1),
    origin_device_id    TEXT    NULL,
    change_seq          INTEGER NOT NULL DEFAULT 0
) STRICT;

CREATE INDEX ix_task_user ON task (user_id, status);
CREATE INDEX ix_task_assignee ON task (assignee_user_id, due_at_utc);

CREATE TABLE asset (
    id                  TEXT    NOT NULL PRIMARY KEY,
    user_id             TEXT    NOT NULL REFERENCES app_user (id) ON DELETE CASCADE ON UPDATE CASCADE,
    name                TEXT    NOT NULL,
    description         TEXT    NULL,
    asset_type          TEXT    NOT NULL DEFAULT 'equipment',
    identifier          TEXT    NULL,
    purchase_date_utc   TEXT    NULL,
    registration_info   TEXT    NULL,
    responsible_user_id TEXT    NULL REFERENCES app_user (id) ON DELETE SET NULL ON UPDATE CASCADE,
    status              TEXT    NOT NULL DEFAULT 'active',
    created_by_user_id  TEXT    NOT NULL REFERENCES app_user (id) ON DELETE RESTRICT ON UPDATE CASCADE,
    created_at_utc      TEXT    NOT NULL,
    updated_at_utc      TEXT    NOT NULL,
    deleted_at_utc      TEXT    NULL,
    revision            INTEGER NOT NULL DEFAULT 1 CHECK (revision >= 1),
    origin_device_id    TEXT    NULL,
    change_seq          INTEGER NOT NULL DEFAULT 0
) STRICT;

CREATE INDEX ix_asset_user ON asset (user_id, status);

CREATE TABLE maintenance_record (
    id                  TEXT    NOT NULL PRIMARY KEY,
    asset_id            TEXT    NOT NULL REFERENCES asset (id) ON DELETE CASCADE ON UPDATE CASCADE,
    performed_at_utc    TEXT    NOT NULL,
    description         TEXT    NOT NULL,
    performed_by_user_id TEXT   NULL REFERENCES app_user (id) ON DELETE SET NULL ON UPDATE CASCADE,
    next_due_utc        TEXT    NULL,
    created_at_utc      TEXT    NOT NULL
) STRICT;

CREATE INDEX ix_maintenance_asset ON maintenance_record (asset_id, performed_at_utc);

CREATE TABLE tag (
    id                  TEXT    NOT NULL PRIMARY KEY,
    user_id             TEXT    NOT NULL REFERENCES app_user (id) ON DELETE CASCADE ON UPDATE CASCADE,
    name                TEXT    NOT NULL,
    color               TEXT    NULL,
    created_at_utc      TEXT    NOT NULL,
    UNIQUE (user_id, name)
) STRICT;

CREATE TABLE entity_tag (
    entity_type         TEXT    NOT NULL,
    entity_id           TEXT    NOT NULL,
    tag_id              TEXT    NOT NULL REFERENCES tag (id) ON DELETE CASCADE ON UPDATE CASCADE,
    PRIMARY KEY (entity_type, entity_id, tag_id)
) STRICT, WITHOUT ROWID;

CREATE TABLE change_log (
    id                  TEXT    NOT NULL PRIMARY KEY,
    entity_type         TEXT    NOT NULL,
    entity_id           TEXT    NOT NULL,
    operation           TEXT    NOT NULL,
    change_seq          INTEGER NOT NULL,
    origin_device_id    TEXT    NULL,
    payload_json        TEXT    NULL,
    created_at_utc      TEXT    NOT NULL
) STRICT;

CREATE INDEX ix_change_log_seq ON change_log (change_seq);
CREATE INDEX ix_change_log_entity ON change_log (entity_type, entity_id);

CREATE TABLE sync_log (
    id                  TEXT    NOT NULL PRIMARY KEY,
    device_id           TEXT    NULL,
    direction           TEXT    NOT NULL,
    started_at_utc      TEXT    NOT NULL,
    completed_at_utc    TEXT    NULL,
    status              TEXT    NOT NULL DEFAULT 'running',
    item_count          INTEGER NOT NULL DEFAULT 0,
    detail              TEXT    NULL
) STRICT;

CREATE INDEX ix_sync_log_device ON sync_log (device_id, started_at_utc);

-- Full-text-ish search index (simple LIKE-friendly indexes).
CREATE INDEX ix_contract_title ON contract (title);
CREATE INDEX ix_document_title ON document (title);
CREATE INDEX ix_task_title ON task (title);
CREATE INDEX ix_asset_name ON asset (name);