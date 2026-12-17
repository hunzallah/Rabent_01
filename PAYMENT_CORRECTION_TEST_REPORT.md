# Payment correction test report

> Historical record. Current status: [FINAL_PROJECT_STATUS.md](FINAL_PROJECT_STATUS.md). Since then the API no longer upgrades an existing database at startup, and Swagger is off in production.

Date: 18 December 2026

## Results

| Check | Result |
|---|---|
| Full solution build | 0 errors, 1 existing `WindowsBase` version warning |
| Unit tests | 12 of 12 passed |
| Integration tests (SQL Server) | 23 of 23 passed, in two consecutive runs |
| Blazor browser flow (headless Edge) | 19 of 19 checks passed, no page errors |
| MVC browser flow (headless Edge) | 8 of 8 checks passed, no page errors |
| Pending model changes | None |
| Plain and idempotent migration scripts, empty databases | Both ran; the idempotent script also ran twice |

After the last integration run, only the rejection message punctuation and receipt form spacing changed. The solution was rebuilt and both browser flows rerun after that.

## Isolation

- Each test run creates and drops its own `Rabbent_PaymentTests_*` or `Rabbent_AgentTests_*` database.
- HTTP tests run the real API in a `Testing` environment, which does not load user secrets, with a temporary folder for receipts.
- `RabbentDb` was not queried, migrated or changed in this phase. The disposable databases were removed.

## Coverage of the requested cases

| Requested case | Test |
|---|---|
| Duplicate references, simultaneous | 8 customers submit one reference at once, in two spellings: 1 order, 7 conflicts |
| Simultaneous valid orders | 6 customers with different references all succeed |
| Database-level protection | A duplicate saved directly, without the service checks, is refused |
| Approving a rejected payment | Refused once the reference is used elsewhere; allowed if it is still free |
| Competing reviews | Two approvals and a rejection at once, 5 rounds; plus a stale approval after cancellation |
| JazzCash and Easypaisa | Full flow for each |
| COD transitions | Collected only on delivery |
| Invalid content | HTML as PNG, mismatched extension, mismatched type, `.exe`, empty and missing file, long name, long reference |
| Oversized files | 5 MB accepted; one byte more refused |
| Failed upload and retry | Order kept, status honest, later upload accepted |
| Receipt replacement | Old receipt survives a validation failure and a simulated database failure; replaced after success |
| Unauthorized receipt access | Anonymous 401, other customer 403, owner and administrator allowed |
| Settings authorization | Anonymous 401, customer 403, incomplete details 400 |
| Revenue | Unchanged by pending and rejected payments; rises on approval and COD delivery |
| Server amount with delivery | Quote equals order total; stale total refused |
| Other | UTC times do not drift, Swagger generates, reviewer deletion keeps history, new address is saved or rolled back |

## Problems found by testing, now fixed

1. Checkout failed when saving a new address (already in the baseline).
2. The plain migration script failed when creating the new index.

## Not tested

- Migrating a database that already contains orders. This was tested later; see `MIGRATION_DATA_PRESERVATION_REPORT.md`.
- MAUI and Desktop apps were built, not run.
- Easypaisa in the browser; it was tested through the API.
- Other browsers, phones, load, and production hosting.

## Run the tests again

```powershell
$env:RABBENT_TEST_CONNECTION = 'Server=.\SQLEXPRESS;Integrated Security=True;TrustServerCertificate=True'
```

```powershell
dotnet test Rabbent.Api.IntegrationTests
```

```powershell
dotnet test Rabbent.Api.Tests
```
