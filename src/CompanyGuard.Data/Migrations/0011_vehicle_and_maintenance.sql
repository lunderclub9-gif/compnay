-- COMPANY GUARD — 0011_vehicle_and_maintenance
-- Vehicles, machines, tools and equipment, with richer fields and maintenance history.
-- Forward-only.

CREATE TABLE vehicle (
    id                          TEXT    NOT NULL PRIMARY KEY,
    user_id                     TEXT    NOT NULL REFERENCES app_user (id) ON DELETE RESTRICT ON UPDATE CASCADE,
    name                        TEXT    NOT NULL,
    description                 TEXT    NULL,
    vehicle_type                TEXT    NOT NULL,
    registration                TEXT    NULL,
    insurance_policy            TEXT    NULL,
    insurance_expiry_utc        TEXT    NULL,
    technical_inspection_expiry_utc TEXT NULL,
    mileage                     INTEGER NOT NULL DEFAULT 0 CHECK (mileage >= 0),
    identifier                  TEXT    NULL,
    responsible_user_id         TEXT    NULL REFERENCES app_user (id) ON DELETE SET NULL ON UPDATE CASCADE,
    status                      TEXT    NOT NULL DEFAULT 'active',
    created_at_utc              TEXT    NOT NULL,
    updated_at_utc              TEXT    NOT NULL,
    revision                    INTEGER NOT NULL DEFAULT 1 CHECK (revision >= 1),
    deleted_at_utc              TEXT    NULL
) STRICT;

CREATE INDEX ix_vehicle_user ON vehicle (user_id);
CREATE INDEX ix_vehicle_active ON vehicle (status, deleted_at_utc);
CREATE INDEX ix_vehicle_type ON vehicle (vehicle_type);
CREATE INDEX ix_vehicle_registration ON vehicle (registration);

CREATE TABLE maintenance_record (
    id                  TEXT    NOT NULL PRIMARY KEY,
    vehicle_id          TEXT    NOT NULL REFERENCES vehicle (id) ON DELETE CASCADE ON UPDATE CASCADE,
    performed_at_utc    TEXT    NOT NULL,
    description         TEXT    NOT NULL,
    performed_by_user_id TEXT  NULL REFERENCES app_user (id) ON DELETE SET NULL ON UPDATE CASCADE,
    next_due_utc        TEXT    NULL,
    created_at_utc      TEXT    NOT NULL,
    revision            INTEGER NOT NULL DEFAULT 1 CHECK (revision >= 1),
    deleted_at_utc      TEXT    NULL
) STRICT;

CREATE INDEX ix_maintenance_vehicle ON maintenance_record (vehicle_id);
CREATE INDEX ix_maintenance_next_due ON maintenance_record (next_due_utc);
