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