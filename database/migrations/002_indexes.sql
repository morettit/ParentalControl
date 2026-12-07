CREATE INDEX IF NOT EXISTS ix_blocked_attempts_timestamp
    ON blocked_attempts(timestamp_utc);
CREATE INDEX IF NOT EXISTS ix_blocked_attempts_domain
    ON blocked_attempts(domain);
CREATE INDEX IF NOT EXISTS ix_domain_daily_aggregates_day
    ON domain_daily_aggregates(day_utc);
CREATE INDEX IF NOT EXISTS ix_category_monthly_aggregates_month
    ON category_monthly_aggregates(month_utc);
