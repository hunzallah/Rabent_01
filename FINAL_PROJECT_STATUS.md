# RABBENT project status

Date: 18 December 2026. Where older status documents disagree with this one, use this one.

## Summary

The payment correction phase is complete, tested on disposable databases and committed. **The project is not ready for production**; the blockers are below.

- Commit: `2b69af1ea166bebb133508a17f74495a4d939ac4` on `master`
- Message: `Complete payment correction and migration preservation`
- The working tree was clean after the commit.
- The work includes garbled-character fixes on four pages: Checkout, Order Confirmation, Cart and MAUI Account.

**`RabbentDb` has not yet been migrated.** Back it up before any normal API start, because the API applies both payment migrations at startup.

| Area | Status |
|---|---|
| Accounts, catalogue, cart, checkout | Implemented; registration, cart and checkout tested |
| Cash on delivery | Implemented and tested |
| JazzCash / Easypaisa manual transfer | Implemented and tested; off until you enter account details |
| Receipt upload, replacement, review | Implemented and tested |
| Admin payment settings | Implemented and tested in Blazor |
| Revenue figures | Corrected and tested |
| Swagger | Generates correctly |
| MVC admin payment review | Not available; use the Blazor administration |
| MAUI and Desktop apps | Build; not run in this phase |
| Order slips and other roadmap features | Not started |

## Production blockers

1. **The migration has not been rehearsed on your real data.** It passed with representative test data; rehearse it on a restored copy before upgrading.
2. **The API migrates its database at startup.** Back up first, and decide whether production should apply migrations as a separate step.
3. **Real account details are not entered.** Add them in Payment settings and make one small real transfer per method.
4. **Old demo passwords were shown on the login page.** The box is gone; change those passwords wherever the accounts exist.
5. **Production hosting is not set up or tested:** HTTPS, secrets, allowed origins, and backups of both the database and receipt folder.
6. **Swagger is public in every environment.** Restrict it in production.

## Recommended before launch

- Virus scanning for receipts.
- A refund process for cancelled orders with verified payments.
- Run the MAUI app end to end.
- Update the older README and API documents.

## Next step

Back up `RabbentDb`, then rehearse the upgrade on a restored copy using `MIGRATION_DATA_PRESERVATION_REPORT.md`. Do not start the API normally before the backup exists.

Details: `PAYMENT_CORRECTION_REPORT.md` and `PAYMENT_CORRECTION_TEST_REPORT.md`.
