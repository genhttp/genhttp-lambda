-- What a lambda may use of the platform beyond its code, and what was
-- decided about it: the same as V36 of the SQLite migrations, where it says
-- more.

CREATE TABLE capability_grants
(
    lambda_id  bigint      NOT NULL REFERENCES lambdas (id) ON DELETE CASCADE,
    capability text        NOT NULL,
    status     smallint    NOT NULL,
    changed    timestamptz NOT NULL,
    purpose    text        NULL,
    note       text        NULL,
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

ALTER TABLE data_stores RENAME TO capability_activations;
ALTER TABLE capability_activations RENAME COLUMN kind TO capability;
ALTER TABLE capability_activations RENAME COLUMN enabled TO active;

-- no time: on as it came, written down as the lambda lost the right to use it
ALTER TABLE capability_activations ALTER COLUMN changed DROP NOT NULL;

ALTER TABLE lambdas ADD COLUMN data_bytes bigint NULL;

INSERT INTO settings (key, value)
SELECT 'capabilities.connectivity.' || CASE key WHEN 'limits.sandbox.connectivity' THEN 'sandbox' WHEN 'limits.production.connectivity' THEN 'production' ELSE 'system' END,
       CASE WHEN value = 'true' THEN 'Allow' WHEN key = 'limits.system.connectivity' THEN 'Deny' ELSE 'Ask' END
FROM settings
WHERE key IN ('limits.sandbox.connectivity', 'limits.production.connectivity', 'limits.system.connectivity');

DELETE FROM settings WHERE key IN ('limits.sandbox.connectivity', 'limits.production.connectivity', 'limits.system.connectivity');
