# Payment correction report

> Historical record. Current status: [FINAL_PROJECT_STATUS.md](FINAL_PROJECT_STATUS.md). Since then the API no longer upgrades an existing database at startup, and Swagger is off in production.

Date: 18 December 2026. Baseline commit: `75afe5e`.

The changes below are **committed** on `master`:

- Commit: `2b69af1ea166bebb133508a17f74495a4d939ac4`
- Message: `Complete payment correction and migration preservation`
- The working tree was clean after the commit.

## Before you start the API

**`RabbentDb` has not yet been migrated and must be backed up before any normal API start.**

The API applies pending migrations when it starts. Your development configuration points at `RabbentDb`, so **the next normal API start will migrate `RabbentDb`**. Nothing in this phase ran against it.

## Payment statuses

| Status | Meaning |
|---|---|
| AwaitingCollection | COD, cash due on delivery |
| Collected (new) | COD, order delivered and cash collected |
| AwaitingReceipt (new) | Transfer order saved, no receipt stored |
| AwaitingVerification | Receipt stored, waiting for an administrator |
| Verified | Administrator approved the transfer |
| Rejected | Administrator rejected it; the customer can resubmit |
| Cancelled (new) | Order cancelled before payment was confirmed |

## Backend fixes

| Defect | Correction |
|---|---|
| Same reference accepted twice | Unique database index on a normalized method + reference. Case, spaces and punctuation are ignored. Checkout retries deadlocks and returns 409 for duplicates. |
| Rejected payment approved after its reference was reused | Rejection releases the reference; approval must claim it again and fails with 409 if another order has it. |
| Competing changes overwrote each other | Row version on orders; each payment action checks the current status. The losing change gets 409. |
| Only the MIME type was checked | File signature (JPG, PNG, WEBP, PDF), extension and declared type must agree. |
| Weak limits | 5 MB file, 160-character name, 80-character reference. |
| Old receipt deleted too early | The old file is deleted only after the new file and database change are saved. |
| Failed upload stranded the order | The order stays in AwaitingReceipt and accepts another upload. |
| COD never became paid | Delivered sets Collected, with time and administrator in the payment history. |
| Revenue counted unpaid orders | Only Verified and Collected, non-cancelled orders count, dated by when the money was received. |
| Swagger failed to generate | The upload uses one form model. Field names are unchanged. |
| Timestamps shifted | Stored times are returned as UTC with `Z`. |
| Deleting an administrator with payment history failed | The account link is cleared; the recorded name stays. |

### Found during browser testing

Checkout failed with a database conflict whenever **Save this address** was ticked for a new address. It is ticked by default on the MVC checkout. The defect was already in the baseline. The address is now saved first, in the same transaction.

### Behaviour changes to know about

- An order with a verified payment can no longer be deleted.
- Cancelling an unpaid order releases its reference for use on another order.
- `POST /api/orders/quote` is new. Checkout accepts an optional `expectedTotal` and refuses the order if the real total differs.
- Orders start in `AwaitingReceipt` instead of `AwaitingVerification`. Any other API client must handle the new statuses.

## Customer screens (Blazor and MVC)

- Subtotal, delivery, discount, total and transfer amount come from the server. No total is shown until the city is known.
- The account holder, number, instructions and exact amount are shown together.
- If the upload fails after the order is saved, the customer goes to the order page, which says the receipt was not received and offers the form again.
- Order history and confirmation show the payment status and rejection reason.
- Garbled characters are fixed on four pages: Checkout, Order Confirmation, Cart and MAUI Account.

## Admin payment settings

Open **Payment settings** in the Blazor administration menu (`/admin/payment-settings`). JazzCash and Easypaisa start off and empty. Enabling one requires both a holder name and an account number. The API enforces the Admin role, and account details are public only while the method is enabled.

## Migration requirements

Two migrations are not yet applied to `RabbentDb`, according to the earlier audit: `20261216193714_ManualPaymentPhase1` and `20261217185744_PaymentCorrectionPhase2`.

- Phase 2 adds `PaymentReferenceKey`, `PaymentCollectedAt`, `RowVersion` and the unique index, then updates existing rows to the new statuses.
- If old orders share a reference, one keeps it (verified first, then oldest). The others cannot be approved without a new reference.
- One statement in Phase 1 was rewritten so generated SQL scripts are valid. Its effect is the same.
- The upgrade was later tested with existing orders, and two defects in Phase 2 were corrected. See `MIGRATION_DATA_PRESERVATION_REPORT.md`.

## Known limitations

- No refund tracking. A cancelled order with a verified payment stays Verified and must be refunded by hand; it is not counted as revenue.
- Payments are checked by a person. The system cannot confirm a transfer with JazzCash or Easypaisa.
- Receipts are not virus scanned. A valid file header does not prove the whole file is safe.
- Receipt files are in the API's `App_Data` folder and need their own backup. Deleting a cancelled order leaves its file behind.
- The MVC admin pages show payment status but cannot approve or reject. Use the Blazor administration.
- Review times in the Blazor administration use the web server's time zone.
- The quote does not reserve stock or price; checkout checks both again.

## Files changed

**Baseline:** `.gitignore` extended. `Views/Account/Login.cshtml` had a public box listing demo customer and admin passwords, which was removed. If those accounts exist in `RabbentDb`, change their passwords.

**New**

- `Data/UtcDateTimeConverter.cs`
- `Helpers/PaymentRules.cs`, `Helpers/ReceiptFileValidator.cs`, `Helpers/SqlErrors.cs`
- `Migrations/20261217185744_PaymentCorrectionPhase2.cs` and `.Designer.cs`
- `Rabbent.Api.IntegrationTests/PaymentApiFactory.cs`, `PaymentCorrectionTests.cs`
- `Rabbent.UI/Components/Pages/PaymentSettings.razor`
- `Rabbent.UI/Components/ReceiptForm.razor`, `TransferAccount.razor`
- `Rabbent.UI/Models/PaymentDisplay.cs`, `Rabbent.UI/Services/ReceiptUpload.cs`
- `PAYMENT_CORRECTION_REPORT.md`, `PAYMENT_CORRECTION_TEST_REPORT.md`, `MIGRATION_DATA_PRESERVATION_REPORT.md`, `FINAL_PROJECT_STATUS.md`

**Modified**

- `Controllers/`: `AdminController.cs`, `OrdersController.cs`, `UsersController.cs`
- `DTOs/OrderDtos.cs`, `Data/AppDbContext.cs`, `Helpers/DtoMapper.cs`, `Middleware/ErrorHandlingMiddleware.cs`
- `Migrations/20261216193714_ManualPaymentPhase1.cs`, `Migrations/AppDbContextModelSnapshot.cs`
- `Models/Enums.cs`, `Models/Order.cs`
- `Services/`: `IPaymentService.cs`, `OrderFactory.cs`, `OrderService.cs`, `PaymentService.cs`
- `Rabbent.Api.IntegrationTests/`: `ManualPaymentWorkflowTests.cs`, `Rabbent.Api.IntegrationTests.csproj`
- `Rabbent.Maui/Components/Pages/Account.razor`
- `Rabbent.UI/Components/AdminOverview.razor`
- `Rabbent.UI/Components/Pages/`: `AdminModule.razor`, `Cart.razor`, `Checkout.razor`, `OrderConfirmation.razor`, `Orders.razor`
- `Rabbent.UI/Layout/AdminLayout.razor`, `Rabbent.UI/Models/StoreModels.cs`
- `Rabbent.UI/wwwroot/css/rabbent.css`, `Rabbent.UI/wwwroot/js/rabbent.js`
- `Views/`: `Admin/Dashboard.cshtml`, `Admin/Orders.cshtml`, `Checkout/Index.cshtml`, `Order/Confirmation.cshtml`, `Profile/Index.cshtml`
- `wwwroot/js/app.js`
