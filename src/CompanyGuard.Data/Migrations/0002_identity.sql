-- COMPANY GUARD — 0002_identity
-- M2 identity: devices, sessions, pairing keys, notification queue and preferences.
-- Forward-only. Never edit this file after it has run; add 0003_* instead.

CREATE TABLE device (
    id                 TEXT    NOT NULL PRIMARY KEY,
    user_id            TEXT    NOT NULL REFERENCES app_user (id) ON DELETE CASCADE ON UPDATE CASCADE,
    device_name        TEXT    NOT NULL,
    platform           TEXT    NOT NULL,
    public_key         TEXT    NOT NULL,
    wrapped_dek        TEXT    NULL,
    paired_at_utc      TEXT    NOT NULL,
    last_seen_at_utc   TEXT    NULL,
    revoked_at_utc     TEXT    NULL,
    revoked_reason     TEXT    NULL,
    created_at_utc     TEXT    NOT NULL,
    updated_at_utc     TEXT    NOT NULL,
    deleted_at_utc     TEXT    NULL,
    revision           INTEGER NOT NULL DEFAULT 1 CHECK (revision >= 1),
    origin_device_id   TEXT    NULL,
    change_seq         INTEGER NOT NULL DEFAULT 0
) STRICT;

CREATE INDEX ix_device_user ON device (user_id, revoked_at_utc);
CREATE INDEX ix_device_revoked ON device (revoked_at_utc);

CREATE TABLE device_session (
    id                 TEXT    NOT NULL PRIMARY KEY,
    device_id          TEXT    NOT NULL REFERENCES device (id) ON DELETE CASCADE ON UPDATE CASCADE,
    user_id            TEXT    NOT NULL REFERENCES app_user (id) ON DELETE CASCADE ON UPDATE CASCADE,
    refresh_token_hash TEXT    NOT NULL,
    family_id          TEXT    NOT NULL,
    issued_at_utc      TEXT    NOT NULL,
    expires_at_utc     TEXT    NOT NULL,
    rotated_at_utc     TEXT    NULL,
    revoked_at_utc     TEXT    NULL,
    revoked_reason     TEXT    NULL,
    created_at_utc     TEXT    NOT NULL,
    updated_at_utc     TEXT    NOT NULL
) STRICT;

CREATE INDEX ix_device_session_device ON device_session (device_id);
CREATE INDEX ix_device_session_family ON device_session (family_id);
CREATE INDEX ix_device_session_expires ON device_session (expires_at_utc);

CREATE TABLE pairing_key (
    id                  TEXT    NOT NULL PRIMARY KEY,
    code_hash           TEXT    NOT NULL,
    target_user_id      TEXT    NULL REFERENCES app_user (id) ON DELETE CASCADE ON UPDATE CASCADE,
    created_by_user_id  TEXT    NOT NULL REFERENCES app_user (id) ON DELETE RESTRICT ON UPDATE CASCADE,
    expires_at_utc      TEXT    NOT NULL,
    used_at_utc         TEXT    NULL,
    used_by_device_id   TEXT    NULL REFERENCES device (id) ON DELETE SET NULL ON UPDATE CASCADE,
    attempt_count       INTEGER NOT NULL DEFAULT 0 CHECK (attempt_count >= 0),
    created_at_utc      TEXT    NOT NULL
) STRICT;

CREATE INDEX ix_pairing_key_expires ON pairing_key (expires_at_utc);
CREATE INDEX ix_pairing_key_used ON pairing_key (used_at_utc);

CREATE TABLE notification_queue (
    id                TEXT    NOT NULL PRIMARY KEY,
    user_id           TEXT    NOT NULL REFERENCES app_user (id) ON DELETE CASCADE ON UPDATE CASCADE,
    device_id         TEXT    NULL REFERENCES device (id) ON DELETE SET NULL ON UPDATE CASCADE,
    title             TEXT    NOT NULL,
    body              TEXT    NOT NULL,
    route             TEXT    NULL,
    payload_json      TEXT    NULL,
    priority          INTEGER NOT NULL DEFAULT 1 CHECK (priority IN (0, 1, 2)),
    state             INTEGER NOT NULL DEFAULT 0 CHECK (state IN (0, 1, 2, 3)),
    created_at_utc    TEXT    NOT NULL,
    delivered_at_utc  TEXT    NULL,
    acknowledged_at_utc TEXT  NULL,
    failed_reason     TEXT    NULL
) STRICT;

CREATE INDEX ix_notification_queue_user_state ON notification_queue (user_id, state, created_at_utc);
CREATE INDEX ix_notification_queue_created ON notification_queue (created_at_utc);

CREATE TABLE notification_preference (
    user_id                 TEXT    NOT NULL PRIMARY KEY REFERENCES app_user (id) ON DELETE CASCADE ON UPDATE CASCADE,
    quiet_hours_start       TEXT    NULL,
    quiet_hours_end         TEXT    NULL,
    allow_critical_override INTEGER NOT NULL DEFAULT 1 CHECK (allow_critical_override IN (0, 1)),
    batch_threshold         INTEGER NOT NULL DEFAULT 5 CHECK (batch_threshold >= 0),
    updated_at_utc          TEXT    NOT NULL
) STRICT;
