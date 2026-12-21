-- COMPANY GUARD — 0009_employee
-- Employee records linked to application users. Forward-only.
-- Employees are soft-deleted so existing data stays readable and restorable.

CREATE TABLE employee (
    id            TEXT    NOT NULL PRIMARY KEY,
    user_id       TEXT    NOT NULL REFERENCES app_user (id) ON DELETE RESTRICT ON UPDATE CASCADE,
    first_name    TEXT    NOT NULL,
    last_name     TEXT    NOT NULL,
    email         TEXT    NOT NULL,
    job_title     TEXT    NULL,
    department    TEXT    NULL,
    is_active     INTEGER NOT NULL DEFAULT 1 CHECK (is_active IN (0, 1)),
    created_at_utc TEXT  NOT NULL,
    updated_at_utc TEXT  NOT NULL,
    revision      INTEGER NOT NULL DEFAULT 1 CHECK (revision >= 1),
    origin_device_id TEXT  NULL,
    change_seq    INTEGER NOT NULL DEFAULT 0,
    deleted_at_utc TEXT  NULL
) STRICT;

CREATE INDEX ix_employee_user ON employee (user_id);
CREATE INDEX ix_employee_active ON employee (is_active, deleted_at_utc);
CREATE INDEX ix_employee_name ON employee (last_name, first_name);
CREATE INDEX ix_employee_email ON employee (email);
