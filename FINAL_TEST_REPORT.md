# Final test report

Date: 18 December 2026. Windows 11, .NET 10, SQL Server Express. Every test used a disposable database, deleted afterwards. `RabbentDb`, `FixItHubDb` and `ShoppingMallPos` were not connected to.

## Results

| Test | Result |
|---|---|
| Unit tests | 27 of 27 passed |
| Integration tests on SQL Server | 43 of 43 passed |
| Existing API acceptance script | All 10 groups passed |
| Blazor site in Edge (customer and administrator) | 46 checks passed |
| MVC site in Edge (customer and administrator) | 37 checks passed |
| Migration scripts on empty databases | Plain passed; idempotent passed twice in a row |
| Upgrade of a database holding orders | Every old value kept in all 16 tables |
| API start against an un-upgraded database | Refused; nothing changed |
| Backup, verify and restore | Passed |
| Known vulnerable packages | None reported for the API, Web, MAUI and Desktop projects |
| API and Web release builds | Succeeded |
| MAUI (Windows) and Desktop builds | Succeeded; Desktop shows one existing WebView2 version warning |

Browser tests ran the published release builds in Production mode over local HTTP. The final label-colour change to one stylesheet was made after that run.

## What the browser tests covered

- **Shop:** registration, login, search, gallery, wishlist, cart, coupons, order history, cancellation, phone-size layout
- **Images:** preview before saving, several at once, replace, delete, choose main, disguised file refused
- **Delivery:** create, deactivate and activate areas; choice forced when a city has several; totals with coupon and charge
- **Map:** click, drag, search, current location, typed address kept, pin saved with the order, checkout with the map broken
- **Payments:** cash on delivery, JazzCash, Easypaisa, exact transfer amount, rejection, resubmission, approval
- **WhatsApp:** icon on customer pages only, link and message text, order number in the message
- **Access:** customers and visitors kept out of the administration

## Defects found and fixed

- New coupons could not be saved in the Blazor administration, because the preselected type was not sent.
- Validation problems showed only "Bad Request"; the actual reason now appears.
- Editing a product erased its description, and the Variants section acted on products instead of variants.
- Coupon dates used the server's time zone instead of the administrator's.
- The login page could send a customer to another website through a crafted link.
- The missing-image picture was broken in the Web app, and the home page scrolled sideways on phones.
- Shop pages advertised free delivery over Rs 5,000, which the checkout never applied.
- The API upgraded whichever database it found at startup.

## Not tested

- **Real services:** Geoapify (a local stand-in was used), a real Azure account (the official Azurite emulator was used), WhatsApp delivery, real wallet transfers
- **MAUI and Desktop at run time:** built only
- **Hosting:** HTTPS, a reverse proxy, several servers, load
- **Security:** reviewed and covered by targeted tests, but no penetration test; uploads are not virus-scanned
- **Upgrade of your real data:** `RabbentDb` was not opened
- **Browsers** other than Edge
- **Every edit and delete action** in the categories, customers, banners and reviews sections

## Running the tests again

```powershell
dotnet test Rabbent.Api.Tests
```

The integration tests create and delete their own databases:

```powershell
$env:RABBENT_TEST_CONNECTION = "Server=.\SQLEXPRESS;Integrated Security=True;TrustServerCertificate=True"
```

```powershell
dotnet test Rabbent.Api.IntegrationTests
```

One test is skipped unless `RABBENT_TEST_AZURE_STORAGE` holds a storage connection string. Use Azurite or an empty test account.
