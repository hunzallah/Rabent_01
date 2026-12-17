# RABBENT

RABBENT is a fashion e-commerce solution with an ASP.NET Core REST API, SQL Server persistence, a shared Blazor UI, a Web host, a Windows MAUI client, and a Windows desktop WebView host. The API project also contains the existing MVC storefront and admin pages.

## Projects

- `Rabbent.Api.csproj`: REST API, Swagger, MVC pages, EF Core SQL Server migrations and seed data.
- `Rabbent.UI`: shared customer and administration Razor components, API client, and authentication abstractions.
- `Rabbent.Web`: interactive server-rendered Blazor host.
- `Rabbent.Maui`: Windows MAUI Blazor WebView host.
- `Rabbent.Desktop`: Windows desktop WebView host.

## Local configuration

The API requires a SQL Server connection string and a JWT signing key of at least 32 bytes. Keep secrets out of source control. Configure them with user secrets or environment variables:

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<SQL Server connection string>" --project Rabbent.Api.csproj
dotnet user-secrets set "Jwt:Key" "<random secret of at least 32 bytes>" --project Rabbent.Api.csproj
dotnet user-secrets set "AdminSeed:Password" "<unique password of at least 12 characters>" --project Rabbent.Api.csproj
dotnet user-secrets set "AdminSeed:Email" "admin@example.com" --project Rabbent.Api.csproj
```

The development API listens on `http://localhost:5151`. The Web host listens on `http://localhost:5070`; configure `Api:BaseUrl` in `Rabbent.Web/appsettings.json` for another API address. MAUI reads `RABBENT_API_URL` and defaults to `http://localhost:5151`.

Development CORS origins are listed in `appsettings.Development.json`. Set `Cors:AllowedOrigins` explicitly for deployed browser clients. An empty list disables cross-origin browser access.

Google Maps is optional. To enable the MVC checkout map, set `GoogleMaps:ApiKey` through API user-secrets. The shared Web/MAUI checkout reads `GoogleMaps:ApiKey` or `RABBENT_GOOGLE_MAPS_KEY`. The key is necessarily visible to browser/WebView clients; restrict it to the Maps JavaScript API, allowed Web referrers, MAUI WebView origins, and appropriate quotas. Checkout keeps editable street/city fields and browser geolocation as fallbacks when Maps or its key is unavailable.

For a host that cannot use the default ASP.NET Data Protection key-ring directory, set `RABBENT_DATA_PROTECTION_PATH` to a persistent, access-controlled directory. Use a protected shared key store for multi-instance production deployments.

## Run

With SQL Server and API secrets configured, run the API and Web host in separate terminals:

```powershell
dotnet run --project Rabbent.Api.csproj
dotnet run --project Rabbent.Web/Rabbent.Web.csproj
```

API startup applies EF migrations and seeds initial records. A first administrator is created only when no active administrator exists and `AdminSeed:Password` is configured. The default email is `admin@rabbent.com`, or set `AdminSeed:Email` to choose another. There are no source-controlled default administrator or demo-customer passwords. Existing administrator credentials are never reset by startup; change any pre-existing development defaults before deployment. Swagger is at `/swagger`.

Build the full solution with:

```powershell
dotnet build Rabbent.sln
```

Windows MAUI stores the API token in SecureStorage and restores auth state through `RabbentMauiAuthenticationStateProvider`. Interactive MAUI sign-in/session-restore was not automated in this audit; only build/startup against an isolated API was verified.

See [IMPLEMENTATION_STATUS.md](IMPLEMENTATION_STATUS.md) for verified scope and [NEXT_STEPS.md](NEXT_STEPS.md) for remaining implementation work.

## Automated tests

Run database-independent API unit tests with:

```powershell
dotnet test Rabbent.Api.Tests/Rabbent.Api.Tests.csproj
```

These tests cover password hashing, JWT claims, coupon calculations, checkout/address validation, REST endpoint authorization metadata, order-state transitions, and error response redaction. They use no test database.

The SQL Server integration suite is separate. Set `RABBENT_TEST_CONNECTION` to a SQL Server root connection that can create and drop databases, then run:

```powershell
dotnet test Rabbent.Api.IntegrationTests/Rabbent.Api.IntegrationTests.csproj
```

The suite creates a fresh database named `Rabbent_AgentTests_<random-id>`, applies the real migrations, runs registration/login, address ownership/admin CRUD, cart/checkout/coupon/order/cancellation workflows, and drops only that generated database in `finally`. Never point it at production. In the final audit, the sandboxed run failed because its identity could not establish SSPI; the same test passed (1/1) outside the sandbox with the available local Windows identity. No existing database was changed.

## Route smoke check

With the Web host running, check shared page rendering and authentication redirects with:

```powershell
.\scripts\Smoke-Web.ps1 -BaseUrl http://localhost:5070
```

The script also exercises real SSR registration, login, logout, protected customer routes, role denial, and admin routes when the API and SQL Server are configured. To include the admin flow, pass `-AdminPassword <configured admin password>` (or set `RABBENT_WEB_ADMIN_PASSWORD`). Last verified on 2026-12-14 against an isolated SQL Server test DB (`WEB_SMOKE_PASS`); rerun after auth/UI changes. This script is not a full browser E2E suite.
