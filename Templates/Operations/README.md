# Release and recovery exercises

The kit includes optional operational examples. Keep backups, secrets and database
credentials outside the kit, source control and deployment logs.

## Rehearse a paired Enterprise restore

1. Pick recovery time and data loss limits, an incident owner and a rollback build.
   Freeze writes and pause workers. Capture account and records databases at one
   boundary with tenant file partitions and protection keys. Store encrypted copies
   separately. Retain the migration list and the last acknowledged operation IDs.
2. Use **offline copies** of the two SQLite databases on a trusted workstation
   with Python 3.11+ and protected temporary storage. Run
   `python3 Operations/rehearse_restore.py accounts.db records.db --max-seconds 60`.
   Replace 60 with your local restore budget. The script backs up and restores
   both stores into a fresh temporary directory. It checks database integrity,
   foreign keys, migration history, expected tables and row counts, then discards
   the copies. The reported duration includes restore and checks only. It cannot
   prove a shared snapshot across independently changing databases.
3. The template verifier also starts the recovered API and UI, checks readiness
   and opens login. In staging, restore the matching key ring and objects. Verify
   tenant access, revoked grants, held files, last acknowledged records, operation
   receipts and pending deliveries. Record recovery time through successful reads
   and the gap between the restored and last acknowledged write.
4. For a failed upgrade keep writes paused, route to the previous compatible build
   with the pre-upgrade store copies, then repeat checks. Reconcile later writes
   and external deliveries before resuming. Never blindly replay a queue or roll
   back one database alone. Preserve failed copies for investigation.
5. Run provider-native backup and restore drills for SQL Server or PostgreSQL.
   Verify migrations, extensions and module reads after recovery. Rebuild derived
   indexes from current authorized revisions before opening search.

## Measure and monitor

Set CRAFT_INVENTORY_BENCHMARK=10000 for the repository starter verifier.
Set CRAFT_INVENTORY_P95_MS and CRAFT_INVENTORY_P99_MS to your own positive
millisecond budgets. The four-reader sample exercises authenticated SQLite reads
and prints JSON. Repeat with realistic tenant sizes and sustained writes in staging.
Record latency, failures, queue age, orphan reports, indexing lag and quota failures
with host metrics. Assign alert owners and document escalation before traffic moves.

## Optional shared AI budget

Copy PostgreSqlAiLedger.cs to the server and reference Craft.AI and Npgsql 11.
Apply SchemaSql once, use an independent writer data source with Enlist=false
and register PostgreSqlAiLedger as IAiLedger. Keep limits identical across replicas.
Schedule PruneAsync only for closed UTC days beyond audit retention and the longest
provider request. The sample counts calls and reported tokens, not monetary cost.
