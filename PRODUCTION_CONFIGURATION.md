# Production configuration

Every setting can be an environment variable: replace `:` with `__` (`Map:TileApiKey` → `Map__TileApiKey`). [.env.example](.env.example) lists the names. Keep real values in your host's secret settings, never in source control.

The API logs a warning at startup for each optional feature that is off, without printing secrets.

## API

| Setting | Needed | Purpose |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | Yes | SQL Server database |
| `Jwt:Key` | Yes | Signs logins; random, 32 characters or more |
| `AdminSeed:Email`, `AdminSeed:Password` | First start | Creates the first administrator when none exists; remove afterwards |
| `AllowedHosts` | Recommended | Your API host name(s); the default `*` accepts any |
| `Cors:AllowedOrigins` | If used | Browser apps on other addresses. `Rabbent.Web` does not need it, because its server makes the calls |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | Behind a proxy | Needed for correct HTTPS and customer IP addresses. Use only if the API can be reached solely through that proxy |
| `Storage:*` | Yes | See below |
| `WhatsApp:SupportNumber` | Optional | See below |
| `Map:*` | Optional | See below |
| `RateLimits:Authentication`, `Uploads`, `Orders`, `Coupons`, `Geocoding` | Optional | Requests per minute (10, 30, 30, 20, 30) |
| `Swagger:Enabled` | Optional | Off in production unless `true` |
| `Database:MigrateOnStartup` | Optional | See [DEPLOYMENT_GUIDE.md](DEPLOYMENT_GUIDE.md) |
| `Seed:SampleData` | Optional | Sample products, coupons and delivery prices; off in production |

`RateLimits:Authentication` counts by IP address. Sign-ins through `Rabbent.Web` all arrive from that one server, which already limits each customer to 10 a minute, so raise the API value (for example to 300).

## Web

| Setting | Purpose |
|---|---|
| `Api:BaseUrl` | Where the Web server reaches the API |
| `Api:PublicBaseUrl` | Where browsers load product images, if different |
| `RABBENT_DATA_PROTECTION_PATH` | Persistent private folder for the keys that protect login cookies. Without it, a restart can sign everyone out |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | As for the API |

The Windows MAUI app reads `RABBENT_API_URL`.

## WhatsApp support

1. Set `WhatsApp:SupportNumber` in international format, starting with the country code and without the local leading zero. Spaces, dashes and a leading `+` are accepted.
2. Restart the API. The icon appears on customer pages, and order pages get a button that mentions the order number.
3. Click it and send yourself a message from a phone. Nothing in this project can confirm delivery.

Until a valid number is set, the icon stays hidden. `WhatsApp:SupportMessage` and `WhatsApp:OrderMessage` change the prefilled text; keep `{orderNumber}` in the second. This uses WhatsApp's free `wa.me` links, not the Business API.

## Product images and receipts

JPG, PNG and WEBP images up to 5 MB, 10 per product. Receipts may also be PDF. The database stores addresses and file names, never the files.

**Azure Blob Storage (recommended):**

1. Create an Azure account and a general-purpose v2 storage account (locally redundant is enough to start). This is a paid service.
2. Leave "Allow Blob anonymous access" **off**. The API serves product images publicly and receipts only to their owner and administrators.
3. Turn on soft delete for blobs.
4. Copy a connection string from Access keys into `Storage:AzureConnectionString` and set `Storage:Provider=AzureBlob`.
5. Upload and view one product image and one receipt. Private containers `product-images` and `payment-receipts` are created on first use.

**Local folder:** set `Storage:LocalPath` to a folder that survives redeployment and is backed up. The default is `App_Data` inside the application folder, which many hosts erase. Use this only with a single API server.

**Switching to Azure:** file names stay the same. Copy the contents of `product-images` and `payment-receipts` into the two containers, change the settings, check an old receipt, and only then retire the folder.

## Delivery map

The map uses the bundled open-source Leaflet library with Geoapify for map pictures and address lookup. Geoapify's [pricing page](https://geoapify.com/pricing) describes a free plan that allows commercial use with attribution, which the map displays. Check its current limits and terms before launch.

1. Create a Geoapify account and **two** API keys.
2. `Map:TileApiKey` is visible to browsers. Restrict it to your website addresses in the Geoapify dashboard.
3. `Map:GeocodingApiKey` stays on the server. Do not reuse the tile key.

Either can be left empty: without the first there is no map, without the second there is no address lookup. Typing an address always works.

To use another provider for map pictures, change `Map:TileUrl` and `Map:Attribution`. Address lookup is written for Geoapify; another provider needs a new `IGeocodingService` class. The API refuses to start in production with the public openstreetmap.org servers. `Map:CountryCode` (default `pk`) limits address search.

## Delivery areas

Set these in either administration site under **Delivery areas**. A new production database has none, and **customers cannot order until you add one**. Each area has a name, city, charge and estimated days.

- One active area in a city: chosen automatically from the address.
- Several: the customer must choose.
- None: the order is refused.

The city must match what customers type. The server works out every total as subtotal − discount + delivery charge. Existing orders keep the area name and charge they were placed with.

## Payments

Cash on delivery works immediately. For JazzCash and Easypaisa, open **Payment settings** in the Blazor administration and enter the real account holder and number. Each method stays hidden until it is complete and enabled. Make one small real transfer per method before launch.

Review receipts in the Blazor administration under **Orders**. Confirm the money in your own wallet app first; a receipt image is not proof.

### Manual refunds

The application does not move money. For a paid order that must be refunded:

1. Open the order and confirm the payment is Verified and its reference matches your wallet history.
2. Agree the amount with the customer. The order total includes delivery.
3. Send the refund from your JazzCash or Easypaisa app to the account that paid. Confirm the number with the customer by phone.
4. Record the refund reference, amount, date and order number in your accounts.
5. Cancel the order if it has not shipped. Its payment stays **Verified**, because the money was received; the application has no "Refunded" status.
