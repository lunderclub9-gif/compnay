-- A single-row counter serializes change sequence allocation inside the caller transaction.
CREATE TABLE sync_sequence (
    id         INTEGER PRIMARY KEY CHECK (id = 1),
    next_seq   INTEGER NOT NULL
) STRICT;

INSERT INTO sync_sequence (id, next_seq)
SELECT 1, COALESCE(MAX(change_seq), 0)
FROM change_log;
