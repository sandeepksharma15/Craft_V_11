# FieldDesk

FieldDesk tracks maintenance at a facility. One Blazor Web App serves HTML, processes
forms and persists work in SQLite. It uses Craft.Blazor.CSS, Craft.Workflow,
Craft.Idempotency and Craft.Reporting. It requires no Node, containers or external
services. The repository builds from source. The standalone download includes the
matching Craft packages in CraftPackages.

## Run locally

Install the .NET 11 SDK and allow NuGet restore. Open a terminal in the directory
containing Craft.FieldDesk.csproj. Use a temporary development password of at least
12 characters with lowercase, uppercase, a number and a symbol. The seed creates
three example users sharing that password and five orders. Run it only once.

### Bash

```bash
export DOTNET_ENVIRONMENT=Development
dotnet build
read -rs -p 'Temporary password: ' desk_password
printf '%s\n' "$desk_password" | dotnet run --no-build -- --seed
unset desk_password
dotnet run --no-build --urls http://127.0.0.1:5288
```

### PowerShell 7

```powershell
$env:DOTNET_ENVIRONMENT = "Development"
dotnet build
Read-Host "Temporary password" -MaskInput | dotnet run --no-build -- --seed
dotnet run --no-build --urls http://127.0.0.1:5288
```

Open <http://127.0.0.1:5288>. Sign out between users or use separate browser profiles.

| Username | Role | Try it |
|---|---|---|
| maya | Requester | Create an urgent repair, select alex and submit. Note the order number. |
| alex | Dispatcher | Open the order. Choose sam and write a work note. Save the assignment. |
| sam | Technician | Check the assignment, describe the repair and mark it resolved. |
| maya | Requester | Refresh, inspect the activity history, filter by Resolved and export Excel. |

All work notes are visible to the requester. To decline an order, alex can select
Decline request and supply a reason. Test concurrency by opening the same submitted
order in two dispatcher tabs. Only the first decision should succeed.

## Application design

* **Components** uses static server rendering with cookie authentication, antiforgery
  and ordinary form posts. The queue and its filtered links work without JavaScript.
  Each request resolves the current member from Identity. Roles and sites are never
  accepted from a work order form.
* **Data/WorkOrders.cs** applies the same visibility rules to queue, detail and export.
  Requesters see their own work. Dispatchers see their site but act only on requests
  assigned to them. Technicians see their assignments, including completed repairs.
  Each member belongs to one site and has one role. Usernames are globally unique.
* **Persistence** stores the current ticket and a separate ordered workflow history.
  The revision is an EF concurrency token. One SaveChanges commits a decision and its
  event. Request submission uses a seven-day receipt keyed by site, user and form.
  Resubmitting the same form returns the existing order. A fresh form starts new work.
* **Search** filters titles and locations in SQLite, with SQLite's default case folding.
  Counts cover the visible queue before filters. Urgent work sorts first, followed by
  update time and order number. Pages contain 12 rows. Excel includes at most 500
  matching orders, regardless of the current page. Times are UTC.

## Operate your own instance

Use a separate empty database and skip the development seed. Configure
`ConnectionStrings__FieldDesk` with a private SQLite location or use the default
`App_Data/desk.db`. Keep that directory outside public assets and back it up.
Run these commands in the publish directory after `dotnet publish -c Release`.

```bash
dotnet Craft.FieldDesk.dll --migrate
read -rs -p 'New user password: ' desk_password
printf '%s\n' "$desk_password" | dotnet Craft.FieldDesk.dll --create-user "North site" jordan Dispatcher
unset desk_password
dotnet Craft.FieldDesk.dll
```

Provision Requester and Technician accounts the same way with distinct passwords.
Schedule `--purge-receipts` to remove up to 500 expired receipts per invocation.
Check /health/live for process availability and /health/ready for migrations and
readable tables. Use HTTPS, restrict administrative shell access, persist the ASP.NET
Core protection keys and test restore before deployment. This is a single-host
reference. Account recovery, MFA, offboarding, reassignment, notifications and
multi-node database operations need host-specific work.

## Verify in the repository

Run `dotnet test --project Tests/Samples/Craft.FieldDesk.Tests -c Release` from the
repository root. With Python Playwright, Chromium and a local axe-core script,
run `python3 .github/scripts/verify-fielddesk.py /path/to/axe.min.js`. It publishes
a disposable host, creates isolated sessions, checks a stale decision, reads the
downloaded workbook and restarts the host. CI also publishes the standalone copy.
