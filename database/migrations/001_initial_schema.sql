PRAGMA foreign_keys=ON;

CREATE TABLE IF NOT EXISTS blocked_attempts (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    timestamp_utc TEXT NOT NULL,
    domain TEXT NOT NULL,
    category TEXT NOT NULL,
    source TEXT NOT NULL,
    blocked INTEGER NOT NULL CHECK (blocked IN (0,1))
);

CREATE TABLE IF NOT EXISTS domain_daily_aggregates (
    day_utc TEXT NOT NULL,
    domain TEXT NOT NULL,
    category TEXT NOT NULL,
    access_count INTEGER NOT NULL,
    PRIMARY KEY (day_utc, domain, category)
);

CREATE TABLE IF NOT EXISTS category_monthly_aggregates (
    month_utc TEXT NOT NULL,
    category TEXT NOT NULL,
    access_count INTEGER NOT NULL,
    PRIMARY KEY (month_utc, category)
);
