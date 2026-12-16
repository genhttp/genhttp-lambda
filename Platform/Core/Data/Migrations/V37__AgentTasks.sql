-- Per-lambda daily quota override, UTC-day usage counters, and multi-host
-- active concurrency slots for the built-in 'agent' capability.
--
-- Never stores prompts, system prompts, attachments, or outputs: only
-- aggregate counts and durations per lambda and UTC day.

ALTER TABLE lambdas ADD COLUMN agent_queries_per_day INTEGER NULL;

CREATE TABLE agent_task_usage
(
    lambda_id   INTEGER NOT NULL REFERENCES lambdas (id) ON DELETE CASCADE,
    day         TEXT    NOT NULL,
    used        INTEGER NOT NULL DEFAULT 0,
    completed   INTEGER NOT NULL DEFAULT 0,
    failed      INTEGER NOT NULL DEFAULT 0,
    duration_ms INTEGER NOT NULL DEFAULT 0,
    PRIMARY KEY (lambda_id, day)
);

CREATE INDEX idx_agent_task_usage_day ON agent_task_usage (day);

CREATE TABLE agent_task_slots
(
    lambda_id INTEGER NOT NULL PRIMARY KEY REFERENCES lambdas (id) ON DELETE CASCADE,
    task_id   TEXT    NOT NULL,
    owner     TEXT    NOT NULL,
    started   TEXT    NOT NULL,
    expires   TEXT    NOT NULL
);
