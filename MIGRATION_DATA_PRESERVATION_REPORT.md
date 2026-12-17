# Migration data-preservation report

> Historical record. Current status: [FINAL_PROJECT_STATUS.md](FINAL_PROJECT_STATUS.md). The results below remain valid. One further, purely additive migration was added later; see FINAL_TEST_REPORT.md.

Date: 18 December 2026

## Result

**Passed, after two defects in Phase 2 were corrected.** All original data survived every run, including the runs before the correction. The defects were in the payment information the migration adds.

`RabbentDb`, `FixItHubDb` and `ShoppingMallPos` were not connected to, queried or changed.

## Databases used

All were created for this test on `.\SQLEXPRESS`. The runner refuses any other database name, refuses a name that already exists, and checks `DB_NAME()` before every migration and query.

| Database | Purpose |
|---|---|
| `Rabbent_MigrationPreservation_Test_AsFound` | Migrations as they were; found the defects |
| `Rabbent_MigrationPreservation_Test` | Repeat of the same; showed the effect in the application |
| `Rabbent_MigrationPreservation_Test_Corrected` | Interrupted migration, then retry |
| `Rabbent_MigrationPreservation_Test_Final` | **Final full run of the corrected migration** |

## Commands

The connection was given explicitly and also set in `ConnectionStrings__DefaultConnection`, because the project's design-time default is `RabbentDb`. The API was not started.

```text
Server=.\SQLEXPRESS;Database=Rabbent_MigrationPreservation_Test_Final;Trusted_Connection=True;TrustServerCertificate=True
```

```text
dotnet ef database update 20261212170644_InitialCreate          --no-build --project Rabbent.Api.csproj --connection "<above>"
dotnet ef database update 20261216193714_ManualPaymentPhase1    --no-build --project Rabbent.Api.csproj --connection "<above>"
dotnet ef database update 20261217185744_PaymentCorrectionPhase2 --no-build --project Rabbent.Api.csproj --connection "<above>"
```

## Test data

- **After InitialCreate:** 2 customers, 1 administrator, 3 products (one retired), 4 variants, stock, 2 addresses, 2 delivery areas, 1 coupon, 7 COD orders with 8 items, and cart, wishlist, review and banner rows. It includes Urdu and Turkish text, an apostrophe, empty values, coordinates, precise timestamps, and an order whose customer, address and product no longer exist.
- **After Phase 1:** 10 JazzCash and Easypaisa orders, stored the way the Phase 1 version stored them. Phase 1 introduced these methods, so they could not exist earlier.

## Before and after

Every column of every record was compared, not only row counts.

| Comparison | Values compared | Differences |
|---|---|---|
| InitialCreate to Phase 1 | 484 | 0 |
| InitialCreate to Phase 2 | 484 | 0 |
| Phase 1 to Phase 2, except the payment status that is meant to change | 986 | 0 |

| Table | Before | After Phase 2 | Content |
|---|---|---|---|
| Users | 3 | 3 | Identical |
| Products / variants / stock | 3 / 4 / 4 | 3 / 4 / 4 | Identical |
| Addresses / delivery areas | 2 / 2 | 2 / 2 | Identical |
| Orders | 7, then 17 with Phase 1 orders | 17 | Identical |
| Order items | 8 | 8 | Identical, all links valid |
| Categories, coupons, cart, wishlist, reviews, banners | 2, 1, 1, 1, 1, 1 | Same | Identical |

### Order amounts and COD status conversion

Subtotal, delivery, discount and total are the same before and after.

| Order | Order status | Subtotal | Delivery | Discount | Total | Payment status after | Collected at |
|---|---|---|---|---|---|---|---|
| RBN-OLD-0001 | Delivered | 5,199.99 | 250 | 500 | 4,949.99 | Collected | 14 Mar 2026 16:20:15.5 |
| RBN-OLD-0002 | Pending | 3,999.98 | 200 | 0 | 4,199.98 | AwaitingCollection | - |
| RBN-OLD-0003 | Cancelled | 3,200.00 | 250 | 0 | 3,450.00 | Cancelled | - |
| RBN-OLD-0004 | Confirmed | 1,999.99 | 200 | 0 | 2,199.99 | AwaitingCollection | - |
| RBN-OLD-0005 | Processing | 3,200.00 | 250 | 320 | 3,130.00 | AwaitingCollection | - |
| RBN-OLD-0006 | Shipped | 1,999.99 | 250 | 0 | 2,249.99 | AwaitingCollection | - |
| RBN-OLD-0007 | Delivered | 0.01 | 0 | 0 | 0.01 | Collected | 20 Jan 2026 11:11:11.1 |

Phase 1 first gives every COD order AwaitingCollection; Phase 2 makes the conversions above. The original system did not record when cash was collected, so the order's last update is used. Each converted order has one payment history entry by "System upgrade" that says so.

## Duplicate references

Rule: case, spaces and punctuation are ignored. If several old orders share a reference for one method, the verified order keeps it, otherwise the oldest. No order is removed and the reference text is unchanged.

| Order | Method | Reference | Before | After | Holds the reference |
|---|---|---|---|---|---|
| PH1-01 | JazzCash | `TXN-1001` | AwaitingVerification, no receipt | AwaitingReceipt | No, PH1-03 is verified |
| PH1-02 | JazzCash | `txn 1001` | AwaitingVerification | AwaitingVerification | No, PH1-03 is verified |
| PH1-03 | JazzCash | `TXN1001` | Verified | Verified | **Yes** |
| PH1-04 | Easypaisa | `TXN-1001` | AwaitingVerification | AwaitingVerification | **Yes**, different method |
| PH1-05 | Easypaisa | `EP+(2002)` | AwaitingVerification | AwaitingVerification | **Yes**, oldest |
| PH1-06 | Easypaisa | `EP2002` | AwaitingVerification | AwaitingVerification | No, same as PH1-05 |
| PH1-07 | JazzCash | `R-3003` | Rejected | Rejected | No, rejected |
| PH1-08 | JazzCash | `C-4004` | AwaitingVerification, cancelled order | Cancelled | No, released |
| PH1-09 | JazzCash | `V-5005` | Verified, cancelled order | Verified | **Yes**, money was received |
| PH1-10 | JazzCash | `***` | AwaitingVerification | AwaitingVerification | No, not a usable reference |

The application's own services were then used on the migrated database:

- Approving PH1-02 or PH1-06 was refused (409). After PH1-02 was resubmitted with its own reference, it was approved.
- New orders using `txn/1001` or `V 5005` were refused (409).
- New orders using a new reference, or the released `C-4004`, were accepted.
- A duplicate written straight to the table was refused by the index (error 2601).

## Schema

- All three migration IDs are in the EF history, in order, with none pending.
- `OrderPaymentAudits` and `PaymentSettings` exist. Rows in both from Phase 1 were preserved.
- `IX_Orders_PaymentReferenceKey` is unique and filtered to non-empty values. The other five payment indexes exist.
- Every order has a distinct `RowVersion`.
- All foreign keys are enabled and trusted, with no constraint violations.

## Defects found and corrected

Only `Migrations/20261217185744_PaymentCorrectionPhase2.cs` was changed. The schema is the same.

| Defect | Effect | Correction |
|---|---|---|
| No payment history for converted orders | Delivered COD orders became Collected with no record of why | One entry per converted order |
| References were cleaned differently from the application | `EP+(2002)` and `EP2002` both held a reference, and the application **approved** the duplicate | The migration now keeps only letters and digits, like the application |

My first version of the second correction contained invalid SQL and stopped Phase 2 partway. That tested a failed upgrade: everything in Phase 2 was rolled back, and the corrected migration then succeeded on the same database.

## Test results

| Check | Result |
|---|---|
| Migrations as found | 116 passed, 8 failed (the two defects) |
| Corrected migration, full run | **124 of 124 passed** |
| Application checks on the migrated database | **15 of 15 passed** |
| Rollback after a failure / retry | 4 of 4 / 17 of 17 passed |
| Plain and idempotent scripts, empty databases | Passed |
| Integration / unit tests | 23 of 23 / 12 of 12 passed |

Not covered: a large database, upgrading while customers are ordering, and your real data. The backup procedure below was **not** executed.

## Backup and restore procedure for production

Replace names and paths with your own. Practise on a restored copy first.

1. Stop the API and websites, so no orders arrive. Do not deploy the new version yet: **it migrates its database when it starts.**
2. Back up the database and verify the backup:

   ```sql
   BACKUP DATABASE [YourDatabase] TO DISK = N'D:\Backups\YourDatabase_before_payment.bak' WITH COPY_ONLY, CHECKSUM, INIT;
   RESTORE VERIFYONLY FROM DISK = N'D:\Backups\YourDatabase_before_payment.bak' WITH CHECKSUM;
   ```

3. Copy the API's `App_Data` folder too. Receipts are stored there, not in the database.
4. Restore the backup under a **new** name. `RESTORE FILELISTONLY` shows the logical file names:

   ```sql
   RESTORE DATABASE [YourDatabase_Rehearsal] FROM DISK = N'D:\Backups\YourDatabase_before_payment.bak'
   WITH MOVE N'<data name>' TO N'D:\Data\YourDatabase_Rehearsal.mdf', MOVE N'<log name>' TO N'D:\Data\YourDatabase_Rehearsal.ldf', CHECKSUM;
   ```

5. Generate a script with `dotnet ef migrations script --idempotent`, with `ConnectionStrings__DefaultConnection` set to the rehearsal database. Review it, then run it there:

   ```text
   sqlcmd -S <server> -d YourDatabase_Rehearsal -E -b -I -i upgrade.sql
   ```

   `-I` is required because the new index needs quoted identifiers. `-b` stops on the first error.
6. Compare order counts, totals and payment statuses with the original.
7. Repeat step 5 on production, check the result, then deploy and start the new version.

### If something goes wrong

- **The migration fails:** that migration is rolled back. Keep the old version running, fix the cause and retry.
- **A problem appears later:** stop the applications, back up the current state, then restore the backup from step 2 and the old application version together. Orders placed since the upgrade will be missing from the restored database and must be re-entered from the second backup.
- **Do not use the migration's Down step in production.** It deletes payment columns and converts the new statuses back to less precise ones.

### Recommendations

- Apply production migrations as a separate, reviewed step instead of at API startup.
- After the upgrade, look for transfer orders still waiting whose `PaymentReferenceKey` is empty. These are duplicates or unusable references, and a person should contact the customer.
- SQL Server 2017 or newer is required.

## Cleanup

The four databases listed above were dropped after this report was written. No other database was removed.
