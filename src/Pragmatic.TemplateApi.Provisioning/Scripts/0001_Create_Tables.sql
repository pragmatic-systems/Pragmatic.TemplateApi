-- Load Extensions
CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

-- Create Tables

CREATE TABLE todo_list ( 
  item_id uuid NOT NULL DEFAULT gen_random_uuid (),
  user_id VARCHAR(255) NOT NULL,
  title VARCHAR(128) NOT NULL,
  description VARCHAR(512) NOT NULL,
  due_date TIMESTAMPTZ NOT NULL,
  open boolean default true,
  closed_date TIMESTAMPTZ default NULL,
  PRIMARY KEY(item_id)
  );

CREATE INDEX idx_todo_list_user_open ON todo_list (user_id, open);

-- Day overview cache: one row per (user, day, hash of open task ids).
-- status: Pending | Ready | Failed | Superseded. The unique key doubles as the
-- de-dupe token: winning the insert (ON CONFLICT) wins the right to enqueue the job.
CREATE TABLE day_overview_cache (
  id             UUID PRIMARY KEY DEFAULT gen_random_uuid(),
  user_id        VARCHAR(255) NOT NULL,
  day_key        DATE NOT NULL,
  task_list_hash CHAR(64)   NOT NULL,
  status         VARCHAR(16) NOT NULL DEFAULT 'Pending',
  overview       TEXT,
  attempts       INTEGER NOT NULL DEFAULT 0,
  created_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
  updated_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
  UNIQUE (user_id, day_key, task_list_hash)
);

CREATE INDEX idx_day_overview_cache_user_day ON day_overview_cache (user_id, day_key);