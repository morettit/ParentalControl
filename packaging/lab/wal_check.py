#!/usr/bin/env python3
"""F0.3: can an administrator who is not root read the history while the service writes it?

writer <db> <seconds>   as root: WAL database kept open and written to, as the service does
reader <db> [immutable] as another account: read-only open, as the interface would do

The reader prints "rows=<n>" on success or "error=<message>" on failure.
"""
import os
import sqlite3
import sys
import time


def writer(path, seconds):
    connection = sqlite3.connect(path, isolation_level=None)
    connection.execute("PRAGMA journal_mode=WAL")
    connection.execute("CREATE TABLE IF NOT EXISTS dns_queries (id INTEGER PRIMARY KEY, domain TEXT, at REAL)")
    connection.execute("INSERT INTO dns_queries (domain, at) VALUES ('example.com', ?)", (time.time(),))
    print(f"ready sqlite={sqlite3.sqlite_version} journal={connection.execute('PRAGMA journal_mode').fetchone()[0]}", flush=True)
    deadline = time.time() + seconds
    while time.time() < deadline:
        connection.execute("INSERT INTO dns_queries (domain, at) VALUES ('example.org', ?)", (time.time(),))
        time.sleep(0.5)
    connection.close()
    print("closed", flush=True)


def reader(path, immutable):
    options = "mode=ro&immutable=1" if immutable else "mode=ro"
    try:
        connection = sqlite3.connect(f"file:{path}?{options}", uri=True)
        count = connection.execute("SELECT COUNT(*) FROM dns_queries").fetchone()[0]
        connection.close()
        print(f"rows={count} uid={os.getuid()} sqlite={sqlite3.sqlite_version}")
    except sqlite3.Error as error:
        print(f"error={error} uid={os.getuid()}")


if __name__ == "__main__":
    if sys.argv[1] == "writer":
        writer(sys.argv[2], float(sys.argv[3]))
    else:
        reader(sys.argv[2], len(sys.argv) > 3 and sys.argv[3] == "immutable")
