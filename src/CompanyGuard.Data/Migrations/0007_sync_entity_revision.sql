-- COMPANY GUARD — 0007_sync_entity_revision
-- Server-side per-entity revision counter for reliable offline conflict detection.
-- Revisions are tracked independently of the business tables, so an entity created only
-- through sync still gets a monotonically increasing revision. Forward-only.

CREATE TABLE sync_entity_revision (
    entity_type     TEXT    NOT NULL,
    entity_id       TEXT    NOT NULL,
    revision        INTEGER NOT NULL DEFAULT 0 CHECK (revision >= 0),
    updated_at_utc  TEXT    NOT NULL,
    PRIMARY KEY (entity_type, entity_id)
) STRICT;

CREATE INDEX ix_sync_entity_revision_entity ON sync_entity_revision (entity_type, entity_id);
