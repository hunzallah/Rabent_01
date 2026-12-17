# Deployment guide

**Nothing has been deployed.** The published builds were run locally in Production mode over HTTP. HTTPS, a real host and real cloud accounts have not been tested.

## Recommended hosting

| Part | Recommendation | Why |
|---|---|---|
| API (and its MVC site) | Azure App Service | Runs .NET 10, provides HTTPS and secret settings |
| `Rabbent.Web` | A second App Service app with **WebSockets and session affinity on** | Blazor Server keeps a live connection to one server |
| Database | Azure SQL Database | Managed, with automatic backups |
| Images and receipts | Azure Blob Storage | Already supported; survives redeployment |

These are paid services; check current prices first. A single Windows server with IIS, SQL Server and a persistent folder also works and costs less to start, but you maintain updates and backups yourself.

Run **one** API instance at first. Rate limits are counted per instance.

Two storefronts exist: `Rabbent.Web`, and the MVC pages inside the API. Choose one as the public shop. Payment settings and receipt review exist only in the `Rabbent.Web` administration.

## First deployment

1. Create the hosting, database and storage, and enter the settings from [PRODUCTION_CONFIGURATION.md](PRODUCTION_CONFIGURATION.md).
2. Publish both applications (run from the repository folder):

   ```powershell
   dotnet publish Rabbent.Api.csproj -c Release -o "<output>\api"
   ```

   ```powershell
   dotnet publish Rabbent.Web/Rabbent.Web.csproj -c Release -o "<output>\web"
   ```

3. Give both sites HTTPS, with HTTP redirected. Login cookies are sent only over HTTPS in production.
4. Start the API. With a **new, empty** database it creates the tables and the first administrator. Production adds no sample products, coupons or delivery prices.
5. Check `https://<api>/api/health` reports `healthy` and `https://<api>/swagger` returns 404.
6. Start the Web app. Sign in, change the administrator password, then remove `AdminSeed__Password`.
7. Add categories, products, delivery areas and wallet details.
8. Place a cash order and a small real transfer order. Check images and the receipt after restarting both applications.

## Upgrading an existing database

The API **does not migrate a database that already holds tables**. It stops with a message naming the pending migrations and changes nothing. This replaces the earlier behaviour of upgrading at every start.

1. Back up and rehearse as described in [DATABASE_BACKUP_AND_RESTORE.md](DATABASE_BACKUP_AND_RESTORE.md).
2. Create the script. The placeholder connection makes sure no database is contacted:

   ```powershell
   $env:ConnectionStrings__DefaultConnection = "Server=invalid.localhost;Database=none"
   ```

   ```powershell
   dotnet ef migrations script --idempotent --project Rabbent.Api.csproj -o upgrade.sql
   ```

3. Stop the API and apply the script. `-I` is required:

   ```powershell
   sqlcmd -S "<server>" -d "<database>" -E -C -b -I -i upgrade.sql
   ```

4. Start the new version and check `/api/health`, an old order and an old receipt.

Alternatively, set `Database__MigrateOnStartup=true` for one start after the backup, then remove it.

According to the earlier audit `RabbentDb` still needs three migrations: `ManualPaymentPhase1`, `PaymentCorrectionPhase2` and `ProductGalleryAndDeliveryAreaName`. The last only adds a table and an empty column.

## Monitoring

- Errors are logged to the console with a trace ID; customers see the ID but no technical detail. Send console output to your host's log service.
- Point an uptime check at `/api/health`.
- Watch disk or storage use, failed sign-ins and HTTP 5xx responses.

## Before opening to customers

- [ ] HTTPS on both sites, and `AllowedHosts` set
- [ ] New `Jwt:Key`; old demo passwords changed wherever those accounts exist
- [ ] Forwarded headers enabled if behind a proxy; sign-in limit raised
- [ ] Backup taken **and restored** once
- [ ] Image and receipt survive a restart
- [ ] WhatsApp message received on your phone
- [ ] Map keys restricted; a real address pinned
- [ ] One real transfer per wallet method
- [ ] Shop wording checked: "14-day returns", "2–5 business days", "Demo store" and the footer links are placeholder text
