-- Runs the operator asks for in the administration panel, the same as V39 of
-- the SQLite migrations: what holds them together is a conversation, the id of
-- the run that began it, with one run at a time.

ALTER TABLE agent_runs ADD COLUMN conversation text NULL;

CREATE INDEX ix_agent_runs_conversation ON agent_runs (conversation, created) WHERE conversation IS NOT NULL;

CREATE UNIQUE INDEX agent_runs_one_of_a_conversation ON agent_runs (conversation) WHERE state <> 4 AND conversation IS NOT NULL;
