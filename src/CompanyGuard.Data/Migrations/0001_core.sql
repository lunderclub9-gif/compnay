-- COMPANY GUARD — 0001_core
-- M1 core schema (V1.2 §17): identity, settings, audit, backup records.
-- Forward-only. Never edit this file after it has run; add 0002_* instead.

CREATE TABLE schema_migrations (
    version        INTEGER NOT NULL PRIMARY KEY,
    name           TEXT    NOT NULL,
    applied_at_utc TEXT    NOT NULL,
    checksum       TEXT    NOT NULL
) STRICT;

CREATE TABLE role (
    id              TEXT    NOT NULL PRIMARY KEY,
    name            TEXT    NOT NULL UNIQUE,
    display_name_fr TEXT    NOT NULL,
    is_system       INTEGER NOT NULL DEFAULT 0 CHECK (is_system IN (0, 1)),
    created_at_utc  TEXT    NOT NULL
) STRICT;

CREATE TABLE permission (
    id             TEXT NOT NULL PRIMARY KEY,
    code           TEXT NOT NULL UNIQUE,
    description_fr TEXT NOT NULL
) STRICT;

CREATE TABLE role_permission (
    role_id       TEXT NOT NULL REFERENCES role (id) ON DELETE CASCADE ON UPDATE CASCADE,
    permission_id TEXT NOT NULL REFERENCES permission (id) ON DELETE CASCADE ON UPDATE CASCADE,
    PRIMARY KEY (role_id, permission_id)
) STRICT, WITHOUT ROWID;

CREATE TABLE app_user (
    id                     TEXT    NOT NULL PRIMARY KEY,
    user_name              TEXT    NOT NULL UNIQUE COLLATE NOCASE,
    display_name           TEXT    NOT NULL,
    password_hash          TEXT    NOT NULL,
    role_id                TEXT    NOT NULL REFERENCES role (id) ON DELETE RESTRICT ON UPDATE CASCADE,
    email                  TEXT    NULL,
    is_active              INTEGER NOT NULL DEFAULT 1 CHECK (is_active IN (0, 1)),
    failed_attempt_count   INTEGER NOT NULL DEFAULT 0 CHECK (failed_attempt_count >= 0),
    locked_until_utc       TEXT    NULL,
    created_at_utc         TEXT    NOT NULL,
    updated_at_utc         TEXT    NOT NULL,
    deleted_at_utc         TEXT    NULL,
    revision               INTEGER NOT NULL DEFAULT 1 CHECK (revision >= 1)
) STRICT;

CREATE INDEX ix_app_user_role ON app_user (role_id);
CREATE INDEX ix_app_user_active ON app_user (is_active, deleted_at_utc);

CREATE TABLE recovery_code (
    id             TEXT NOT NULL PRIMARY KEY,
    user_id        TEXT NOT NULL REFERENCES app_user (id) ON DELETE CASCADE ON UPDATE CASCADE,
    code_hash      TEXT NOT NULL,
    created_at_utc TEXT NOT NULL,
    used_at_utc    TEXT NULL,
    revoked_at_utc TEXT NULL
) STRICT;

CREATE INDEX ix_recovery_code_user ON recovery_code (user_id);

CREATE TABLE app_setting (
    key            TEXT NOT NULL PRIMARY KEY,
    value          TEXT NOT NULL,
    updated_at_utc TEXT NOT NULL
) STRICT;

CREATE TABLE audit_event (
    id            TEXT NOT NULL PRIMARY KEY,
    occurred_at_utc TEXT NOT NULL,
    actor_user_id TEXT NULL REFERENCES app_user (id) ON DELETE SET NULL ON UPDATE CASCADE,
    action        TEXT NOT NULL,
    entity_type   TEXT NULL,
    entity_id     TEXT NULL,
    outcome       TEXT NOT NULL,
    detail_json   TEXT NULL
) STRICT;

CREATE INDEX ix_audit_event_occurred ON audit_event (occurred_at_utc);
CREATE INDEX ix_audit_event_entity ON audit_event (entity_type, entity_id);

CREATE TABLE auth_event (
    id              TEXT NOT NULL PRIMARY KEY,
    occurred_at_utc TEXT NOT NULL,
    user_id         TEXT NULL REFERENCES app_user (id) ON DELETE SET NULL ON UPDATE CASCADE,
    event_type      TEXT NOT NULL,
    outcome         TEXT NOT NULL,
    detail_json     TEXT NULL
) STRICT;

CREATE INDEX ix_auth_event_occurred ON auth_event (occurred_at_utc);
CREATE INDEX ix_auth_event_user ON auth_event (user_id, occurred_at_utc);

CREATE TABLE backup_record (
    id               TEXT    NOT NULL PRIMARY KEY,
    created_at_utc   TEXT    NOT NULL,
    completed_at_utc TEXT    NULL,
    path             TEXT    NOT NULL,
    size_bytes       INTEGER NOT NULL DEFAULT 0 CHECK (size_bytes >= 0),
    sha256           TEXT    NOT NULL,
    schema_version   INTEGER NOT NULL CHECK (schema_version >= 0),
    status           INTEGER NOT NULL CHECK (status IN (0, 1, 2, 3)),
    verified_at_utc  TEXT    NULL,
    detail           TEXT    NULL
) STRICT;

CREATE INDEX ix_backup_record_created ON backup_record (created_at_utc);

-- Audit rows are append-only (V1.2 §10.9). The database refuses any update or delete.
CREATE TRIGGER trg_audit_event_no_update
BEFORE UPDATE ON audit_event
BEGIN
    SELECT RAISE(ABORT, 'audit_event is append-only');
END;

CREATE TRIGGER trg_audit_event_no_delete
BEFORE DELETE ON audit_event
BEGIN
    SELECT RAISE(ABORT, 'audit_event is append-only');
END;

-- Built-in roles are data. Permissions and their links are seeded by CatalogSeeder,
-- so the permission list has one source of truth in code.
INSERT INTO role (id, name, display_name_fr, is_system, created_at_utc) VALUES
    ('role-administrator', 'administrator', 'Propriétaire / Administrateur', 1, '2026-12-12T00:00:00Z'),
    ('role-manager',       'manager',       'Responsable',                   1, '2026-12-12T00:00:00Z'),
    ('role-staff',         'staff',         'Collaborateur',                 1, '2026-12-12T00:00:00Z'),
    ('role-read-only',     'read_only',     'Lecture seule',                 1, '2026-12-12T00:00:00Z');
