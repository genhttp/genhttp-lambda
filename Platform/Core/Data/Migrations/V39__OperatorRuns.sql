-- Runs the operator asks for in the administration panel, kept with the other
-- runs of the agent (kind 2). They work on no lambda in particular, so what
-- holds them together is a conversation: the id of the run that began it. A
-- run of any other kind has none.
--
-- One run of a conversation at a time, whichever server is asked, as
-- agent_runs_one_at_a_time does it for the runs of a lambda.

ALTER TABLE agent_runs ADD COLUMN conversation TEXT NULL;

CREATE INDEX ix_agent_runs_conversation ON agent_runs (conversation, created) WHERE conversation IS NOT NULL;

CREATE UNIQUE INDEX agent_runs_one_of_a_conversation ON agent_runs (conversation) WHERE state <> 4 AND conversation IS NOT NULL;
