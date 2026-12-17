-- What keeps going wrong on the installation, for its operator: a lambda
-- whose version online does not build, a demo that does not prepare, a job
-- failing again and again, the usage report not arriving, secrets that do not
-- open, data of a deleted lambda or draft that could not be removed.
--
-- Every server of the installation writes here, so what one notices and
-- another notices too is one row: found by its kind and subject while it is
-- open (state 0) or dismissed (1), which the unique index keeps to one. A
-- resolved one (2) is history and never changed again; what breaks again is
-- a row of its own. The kinds, states and resolutions are numbers, named by
-- the platform's mappers.
--
-- The lambda is no reference: a problem outlives it, let go of as it is
-- deleted, with its public key kept to read it by. What only the operator is
-- shown - the servers and releases that saw it, the notes - is apart from
-- what it says about the lambda. revision counts the writes, so two servers
-- changing a row at once do not undo each other's change.

CREATE TABLE problems
(
    id             INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    kind           INTEGER NOT NULL,
    subject        TEXT    NOT NULL,
    state          INTEGER NOT NULL,
    lambda_id      INTEGER NULL,
    lambda_key     TEXT    NULL,
    version        INTEGER NULL,
    summary        TEXT    NOT NULL,
    details        TEXT    NULL,
    first_seen     TEXT    NOT NULL,
    last_seen      TEXT    NOT NULL,
    occurrences    INTEGER NOT NULL,
    newest_release TEXT    NOT NULL,
    releases       TEXT    NOT NULL,
    nodes          TEXT    NOT NULL,
    dismissed      TEXT    NULL,
    dismissed_note TEXT    NULL,
    resolved       TEXT    NULL,
    resolution     INTEGER NULL,
    resolved_note  TEXT    NULL,
    revision       INTEGER NOT NULL DEFAULT 0
);

CREATE UNIQUE INDEX ux_problems_active ON problems (kind, subject) WHERE state < 2;

CREATE INDEX ix_problems_lambda ON problems (lambda_id) WHERE lambda_id IS NOT NULL;

CREATE INDEX ix_problems_state ON problems (state, last_seen);
