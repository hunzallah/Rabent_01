# RABBENT Implementation Status

Updated: 2026-12-14 (final acceptance audit, post-factory/Web-auth/MAUI-auth updates)

## Scope

- Preserved the existing five-project solution and its inherited work. The original assignment checklist was not found in the repository or the previously checked Desktop handoff files; acceptance is therefore mapped to the documented project contract in `API_ENDPOINT_AUDIT.md`, with assignment-specific extras marked blocked in `FINAL_ACCEPTANCE_REPORT.md`.
- Customer/admin shared UI, REST API, SQL Server persistence, Web host, Windows MAUI client, and existing MVC storefront are retained.
- During browser acceptance, signed-in cart rendering exposed a runtime exception caused by binding `InputNumber` to a dictionary indexer. `Rabbent.UI/Components/Pages/Cart.razor` now uses an explicit numeric input/change handler. Web and MAUI were rebuilt after this fix.
- Post-audit code hardening completed: MAUI route-level Blazor authorization (`AuthorizeRouteView` + `RabbentMauiAuthenticationStateProvider`), application-level order factory (`IOrderFactory`/`OrderFactory` used by `OrderService`), and Web smoke script upgraded to real auth-flow checks.

## Implemented scope

- API: JWT authentication, password hashing/rehash, customer profile, catalog/products/variants/categories, inventory, cart, wishlist, customer/admin addresses, checkout/orders, coupons, reviews, banners, delivery locations, dashboard/revenue, health, centralized errors, and DTO validation.
- Authorization: customer operations are user-scoped; administrative APIs require Admin role. Checkout, inventory, address-default changes, and administrator-count mutations include transaction/concurrency safeguards as described in `API_ENDPOINT_AUDIT.md`.
- Admin shared UI: products, variants, categories, customers, orders, inventory, coupons, banners, reviews, addresses, and delivery locations. All eleven sections were rendered in the browser with the isolated audit administrator; exhaustive create/update/delete interaction for every module was not run.
- Customer UI: search/catalog, product details, cart, wishlist, checkout, coupon validation, COD order placement, confirmation/history, account/profile, saved addresses, and reviews. Google Maps is optional; checkout provides editable manual delivery fields and geolocation fallback.
- Hosts: all five projects are preserved. Web and Windows MAUI share `Rabbent.UI`. MAUI Windows build/startup was verified and its auth wiring is present (SecureStorage token store + `IAuthState`/`AuthenticationStateProvider` bridge + `[Authorize]` route protection); interactive sign-in/session-restore was not automated. Native mobile targets and packaged/MSIX deployment were not tested.
- Security and design: source contains JWT validation, origin allowlist CORS, auth rate limits, antiforgery-protected cookie endpoints, HttpOnly/SameSite cookies, PBKDF2 password hashes with upgrade, centralized redacted API errors, interfaces/DI, MVC controllers/views, an EF design-time context factory, and an HTTP-to-application API adapter. SOLID and OWASP conformity are code-review assessments, not certifications; see the final report.
- Factory/Adapter: `Data/DesignTimeDbContextFactory.cs` is the EF design-time factory; `Services/IOrderFactory.cs` and `Services/OrderFactory.cs` are the application-level order factory used by `Services/OrderService.cs`; `Rabbent.UI/Services/ApiClient.cs` is the shared UI HTTP adapter.

## Verification performed

- `dotnet test Rabbent.Api.Tests/Rabbent.Api.Tests.csproj -c Debug --no-restore`: 11 passed, 0 failed. Database-independent unit/security/domain tests, including `OrderFactoryTests`.
- `dotnet test Rabbent.Api.IntegrationTests/Rabbent.Api.IntegrationTests.csproj -c Debug --no-restore` with `RABBENT_TEST_CONNECTION=Server=.\SQLEXPRESS;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=15`: 1 passed, 0 failed. The suite creates/drops only its uniquely named test database.
- `dotnet build Rabbent.sln -c Debug --no-restore --disable-build-servers`: succeeded (0 errors; existing WindowsBase warning in `Rabbent.Desktop` remains).
- `scripts/Api-Acceptance.ps1 -SqlServer '.\SQLEXPRESS' -AdminPassword 'Admin@12345!Strong' -TimeoutSec 180`: `ALL_API_ACCEPTANCE_PASS` on isolated DB `Rabbent_FinalAcceptance_089d1226` (dropped after run).
- `scripts/Smoke-Web.ps1 -BaseUrl http://localhost:5070 -AdminEmail admin@rabbent.com -AdminPassword 'Admin@12345!Strong'`: `WEB_SMOKE_PASS` on 2026-12-14 against isolated DB `Rabbent_SmokeWeb_1` (dropped after run). Covered anonymous routes, SSR register, protected customer routes, role denial (`/admin` -> `/access-denied`), logout, customer login restore, and admin `/admin`, `/admin/products`, `/admin/orders`.
- Browser acceptance (prior audit, 2026-12-14): registration/login, account restore, product detail, add/update cart, manual-address checkout with Maps unavailable, `WELCOME10` validation, COD order placement/confirmation, order history, customer denial at `/admin/products`, admin dashboard, and rendering/list-loading of all eleven admin sections. No customer/admin operations were performed against an existing database.
- Live API probes (prior audit): public health/catalog/category/banner/delivery/review reads returned 200; anonymous cart/address/order/inventory/coupon-admin/user/admin dashboard/auth-me returned 401.
- Windows MAUI executable launched after build against isolated API `http://localhost:5151` and temporary DB `Rabbent_MauiValidation_7f9c21` (dropped after run); process responded and had a nonzero main-window handle. Interactive sign-in/session-restore was not automated.
- Source sweep found no TODO/FIXME/NotImplemented markers or dead `href="#"` links. No Google Maps key is configured; manual fallback was exercised. Production/third-party Maps calls were not tested.

## Remaining verification limits

- Assignment-specific requirements cannot be compared until the original RABBENT assignment document is supplied or found; exact scope is listed in `FINAL_ACCEPTANCE_REPORT.md`.
- Every admin module rendered and its source/API mappings were audited, but only the SQL integration suite's documented workflows and browser-read flows were executed; full create/update/delete acceptance for each admin resource remains partial.
- Google Maps JavaScript key/referrer configuration and map/geocoder service calls require an externally supplied restricted key.
- No production deployment, HTTPS reverse proxy, production CORS, persistent production Data Protection store, load/rate-limit test, penetration test, dependency/security scan, backup/restore rehearsal, or MSIX Store package was available.
- The browser and integration verification used disposable audit/test databases only. Do not treat this as a production database test.
