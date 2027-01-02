"""Measure the generated Identity API in verify.py's disposable workspace."""

from concurrent.futures import ThreadPoolExecutor
from contextlib import closing
import json
import os
import sqlite3
from statistics import median
from time import perf_counter
from uuid import UUID


def benchmark(browser, origin, root, owner, count):
    from verify_modules import api

    if not 1000 <= count <= 1_000_000:
        raise ValueError("Use 1000 to 1000000 synthetic stock movements")
    with closing(sqlite3.connect(root / "App_Data/accounts.db")) as database, database:
        scope, source = database.execute("""
            SELECT Scope,Document FROM Module_Inventory WHERE Account=? AND Kind='StockTransaction'
                AND Caption='IN1'""", (owner,)).fetchone()
        movement = json.loads(source)
        movement["Values"]["Quantity"] = "1"
        movement["Revision"] = 1
        movement["Deleted"] = None

        def batch():
            for index in range(count):
                movement["Id"] = str(UUID(int=index + 1))
                movement["Values"]["Reference"] = f"Bench-{index:07}"
                movement["Label"] = movement["Values"]["Reference"]
                yield scope, owner, movement["Id"], json.dumps(movement)

        database.executemany("""
            INSERT INTO Module_Inventory(Scope,Account,Id,Revision,Document) VALUES (?,?,?,1,?)""", batch())
        for field in ("Product", "Warehouse"):
            database.execute("""
                INSERT INTO Module_Inventory_Links(Scope,Account,Source,Field,Target)
                SELECT Scope,Account,Id,?,? FROM Module_Inventory
                WHERE Scope=? AND Account=? AND Kind='StockTransaction' AND Caption LIKE 'Bench-%'""",
                (field, movement["Values"][field], scope, owner))

    for path in ("?table=StockTransaction&size=20",
                 f"?table=StockTransaction&size=20&page={count // 20}",
                 "/lookup?table=StockTransaction&search=Bench-00000",
                 "/balances?table=StockTransaction"):
        timings = []
        for _ in range(6):
            started = perf_counter()
            result = api(browser, origin, "GET", path, module="inventory")
            timings.append(1000 * (perf_counter() - started))
            if path.startswith("/balances"):
                assert result["items"][0]["total"] == count
            else:
                assert len(result["items"]) == 20
        print(f"Inventory benchmark {count} rows {path} median {median(timings[1:]):.1f} ms", flush=True)

    def browse(index):
        started = perf_counter()
        page = 1 + index * 97 % (count // 20)
        result = api(browser, origin, "GET", f"?table=StockTransaction&size=20&page={page}", module="inventory")
        assert len(result["items"]) == 20
        return 1000 * (perf_counter() - started)

    with ThreadPoolExecutor(max_workers=4) as pool:
        durations = sorted(pool.map(browse, range(100)))
    print(f"Inventory {count} rows, 4 readers, 100 requests: p95 {durations[94]:.1f} ms, p99 {durations[98]:.1f} ms", flush=True)

    metrics = {"rows": count, "readers": 4, "requests": len(durations),
               "p95_ms": durations[94], "p99_ms": durations[98]}
    print(json.dumps(metrics), flush=True)
    for percentile in ("p95", "p99"):
        limit = os.getenv(f"CRAFT_INVENTORY_{percentile.upper()}_MS")
        if limit and metrics[percentile + "_ms"] > float(limit):
            raise RuntimeError(f"{percentile} exceeded the configured {limit} ms inventory budget")
