"""Exercise a stopped Enterprise SQLite pair in a private temporary directory."""

import argparse
from contextlib import closing, contextmanager
import json
from pathlib import Path
import sqlite3
import tempfile
from time import perf_counter


def copy_database(source, target):
    with closing(sqlite3.connect(source.resolve().as_uri() + "?mode=ro", uri=True)) as reader:
        with closing(sqlite3.connect(target)) as writer:
            reader.backup(writer)
            if writer.execute("PRAGMA integrity_check").fetchall() != [("ok",)]:
                raise RuntimeError("SQLite integrity check failed")
            if writer.execute("PRAGMA foreign_key_check").fetchone():
                raise RuntimeError("Broken foreign keys in restored database")
            tables = writer.execute("SELECT name FROM sqlite_schema WHERE type='table'").fetchall()
            counts = {}
            for name, in tables:
                quoted = '"' + name.replace('"', '""') + '"'
                counts[name] = writer.execute("SELECT count(*) FROM " + quoted).fetchone()[0]
            if not counts.get("__EFMigrationsHistory"):
                raise RuntimeError("Missing migration history")
            return counts


@contextmanager
def rehearse(accounts, records, max_seconds=None):
    with tempfile.TemporaryDirectory(prefix="craft-recovery-") as work:
        root = Path(work)
        sources = {"accounts": accounts, "records": records}
        expected = {key: copy_database(path, root / (key + ".backup")) for key, path in sources.items()}
        for name, table in (("accounts", "AspNetUsers"), ("records", "Records")):
            if table not in expected[name]:
                raise RuntimeError("Wrong database supplied for " + name)

        start = perf_counter()
        targets = {}
        for name in sources:
            target = root / (name + ".db")
            restored = copy_database(root / (name + ".backup"), target)
            if restored != expected[name]:
                raise RuntimeError("Schema inventory or row counts changed during recovery")
            targets[name] = target
        seconds = perf_counter() - start
        print(json.dumps({"restore_seconds": round(seconds, 4), "tables": {k: len(v) for k, v in expected.items()}}))
        if max_seconds is not None and seconds > max_seconds:
            raise RuntimeError("SQLite restore exceeded the configured duration")
        yield targets


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("accounts", type=Path)
    parser.add_argument("records", type=Path)
    parser.add_argument("--max-seconds", type=float)
    args = parser.parse_args()
    with rehearse(args.accounts, args.records, args.max_seconds):
        pass
