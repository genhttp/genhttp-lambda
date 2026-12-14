-- What a lambda may use of the platform beyond its code is a capability:
-- its database, its workspace, its secrets, connecting to other servers, and
-- whatever the host of the installation adds. Two things are decided about
-- each, and kept apart.
--
-- Whether the lambda may use it at all is the operator's: a rule per tier,
-- kept in the settings (capabilities.{id}.{tier}: Allow, Ask or Deny), and a
-- decision about the lambda itself, which comes first - capability_grants.
-- status is where that stands: 0 requested by its owner, 1 allowed, 2
-- declined; purpose is what the owner said it is for, note what the operator
-- said deciding it. A capability is named by its id, as the host registered
-- it, so what was decided about one that is no longer installed is kept for
-- when it is back.
--
-- Connectivity was the first: what was decided about it moves here, and a
-- number no status has is left behind as nothing decided.

CREATE TABLE capability_grants
(
    lambda_id  INTEGER NOT NULL REFERENCES lambdas (id) ON DELETE CASCADE,
    capability TEXT    NOT NULL,
    status     INTEGER NOT NULL,
    changed    TEXT    NOT NULL,
    purpose    TEXT    NULL,
    note       TEXT    NULL,
    PRIMARY KEY (lambda_id, capability)
);

INSERT INTO capability_grants (lambda_id, capability, status, changed, purpose, note)
SELECT id, 'connectivity', connectivity, COALESCE(connectivity_changed, modified), connectivity_purpose, connectivity_note
FROM lambdas
WHERE connectivity IN (0, 1, 2);

ALTER TABLE lambdas DROP COLUMN connectivity;
ALTER TABLE lambdas DROP COLUMN connectivity_changed;
ALTER TABLE lambdas DROP COLUMN connectivity_purpose;
ALTER TABLE lambdas DROP COLUMN connectivity_note;

-- Whether a capability that keeps data is switched on is its owner's (or an
-- agent's): what the kinds of data were, under the same names. A row without
-- a time is one nobody switched: on as it came, written down as the lambda
-- lost the right to use it, so what it kept stays its owner's to delete -
-- which takes a table of its own, SQLite changing no column's NOT NULL.

CREATE TABLE capability_activations
(
    lambda_id  INTEGER NOT NULL REFERENCES lambdas (id) ON DELETE CASCADE,
    capability TEXT    NOT NULL,
    active     INTEGER NOT NULL,
    changed    TEXT    NULL,
    PRIMARY KEY (lambda_id, capability)
);

INSERT INTO capability_activations (lambda_id, capability, active, changed)
SELECT lambda_id, kind, enabled, changed
FROM data_stores;

DROP TABLE data_stores;

-- The room the data of a lambda may take where the operator gave it other
-- than its tier does - its database and its workspace together, in bytes.

ALTER TABLE lambdas ADD COLUMN data_bytes INTEGER NULL;

-- What the operator saved of whether a tier connects: a tier that did not
-- asks now, but for the installation's own, where nobody could ask. Where
-- nothing was saved, the host's options still say.

INSERT INTO settings (key, value)
SELECT 'capabilities.connectivity.' || CASE key WHEN 'limits.sandbox.connectivity' THEN 'sandbox' WHEN 'limits.production.connectivity' THEN 'production' ELSE 'system' END,
       CASE WHEN value = 'true' THEN 'Allow' WHEN key = 'limits.system.connectivity' THEN 'Deny' ELSE 'Ask' END
FROM settings
WHERE key IN ('limits.sandbox.connectivity', 'limits.production.connectivity', 'limits.system.connectivity');

DELETE FROM settings WHERE key IN ('limits.sandbox.connectivity', 'limits.production.connectivity', 'limits.system.connectivity');
