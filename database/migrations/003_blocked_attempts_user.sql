ALTER TABLE blocked_attempts ADD COLUMN user_sid TEXT NOT NULL DEFAULT '';
ALTER TABLE blocked_attempts ADD COLUMN user_name TEXT NOT NULL DEFAULT '';
CREATE INDEX IF NOT EXISTS ix_blocked_attempts_user
    ON blocked_attempts(user_sid, timestamp_utc);
