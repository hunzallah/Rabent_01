# RABBENT project status

Date: 18 December 2026. Where an older document disagrees with this one, use this one.

**All requested features are built and tested locally. The shop is not live:** it needs your accounts, business details and a hosting decision.

| Area | Status |
|---|---|
| Accounts, catalogue, cart, wishlist, coupons, orders | Working |
| Cash on delivery | Working |
| JazzCash and Easypaisa manual transfer | Working; hidden until you enter account details |
| WhatsApp support | Built; hidden until you set the number |
| Product image upload and gallery | Working with local storage; Azure tested on an emulator only |
| Delivery areas and charges | Working; enter your own prices |
| Delivery map | Built; hidden until you add Geoapify keys. Typed addresses always work |
| Security settings | Done in code; HTTPS depends on hosting |
| MAUI and Desktop apps | Build; not run |
| Deployment | Documented, not done |

## What is needed from you

1. The WhatsApp support number.
2. An Azure storage account, or a decision to use a server folder.
3. A Geoapify account with two keys, if you want the map.
4. Real JazzCash and Easypaisa holder names and numbers.
5. Your delivery areas and charges.
6. A hosting choice and domain names.
7. A backup of `RabbentDb` and your approval to upgrade it.
8. The real returns policy and shop wording to replace the placeholder text.

**Until `RabbentDb` is upgraded, the new API version will not start with it.** It stops with an explanation and changes nothing.

## Known limitations

- Payment settings and receipt review exist only in the Blazor administration, not in the MVC one.
- The MVC site keeps its login token in browser storage, which is weaker than the Blazor site's protected cookie. Prefer `Rabbent.Web` as the public shop.
- A delivery area is matched by city name. Nothing checks that the map pin lies inside it.
- Refunds are manual, and there is no "Refunded" status.
- Banner and category pictures still use web addresses, not uploads.
- Replacing an image in the list of a saved product takes effect when you save; deleting or choosing the main image takes effect at once.

## Documents

- [PRODUCTION_CONFIGURATION.md](PRODUCTION_CONFIGURATION.md): settings, accounts, refunds
- [DEPLOYMENT_GUIDE.md](DEPLOYMENT_GUIDE.md): hosting, first deployment, upgrades
- [DATABASE_BACKUP_AND_RESTORE.md](DATABASE_BACKUP_AND_RESTORE.md)
- [FINAL_TEST_REPORT.md](FINAL_TEST_REPORT.md)
- [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md): how each part is built
- History: `PAYMENT_CORRECTION_REPORT.md`, `PAYMENT_CORRECTION_TEST_REPORT.md`, `MIGRATION_DATA_PRESERVATION_REPORT.md`, `FINAL_ACCEPTANCE_REPORT.md`
