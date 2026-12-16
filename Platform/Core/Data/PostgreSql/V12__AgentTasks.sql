-- Per-lambda daily quota override, UTC-day usage counters, and multi-host
-- active concurrency slots for the built-in 'agent' capability: the same as
-- V37 of the SQLite migrations.

ALTER TABLE lambdas ADD COLUMN agent_queries_per_day integer NULL;

CREATE TABLE agent_task_usage
(
    lambda_id   bigint  NOT NULL REFERENCES lambdas (id) ON DELETE CASCADE,
    day         text    NOT NULL,
    used        integer NOT NULL DEFAULT 0,
    completed   integer NOT NULL DEFAULT 0,
    failed      integer NOT NULL DEFAULT 0,
    duration_ms bigint  NOT NULL DEFAULT 0,
    PRIMARY KEY (lambda_id, day)
);

CREATE INDEX idx_agent_task_usage_day ON agent_task_usage (day);

CREATE TABLE agent_task_slots
(
    lambda_id bigint      NOT NULL PRIMARY KEY REFERENCES lambdas (id) ON DELETE CASCADE,
    task_id   text        NOT NULL,
    owner     text        NOT NULL,
    started   timestamptz NOT NULL,
    expires   timestamptz NOT NULL
);
