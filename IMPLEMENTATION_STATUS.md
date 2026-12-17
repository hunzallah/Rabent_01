# RABBENT implementation status

Date: 18 December 2026. Overall status: [FINAL_PROJECT_STATUS.md](FINAL_PROJECT_STATUS.md). Test evidence: [FINAL_TEST_REPORT.md](FINAL_TEST_REPORT.md).

| Feature | Where it is built |
|---|---|
| Public shop settings (WhatsApp, map) | `Configuration/StoreOptions.cs`, `GET /api/store/settings` |
| WhatsApp links | `Helpers/WhatsAppNumber.cs`, `Rabbent.UI/Components/WhatsAppSupport.razor`, `wwwroot/js/app.js` |
| File storage | `Services/Storage/`: `IFileStorage` with local and Azure versions, used for images and receipts |
| Upload checks | `Helpers/UploadFileValidator.cs`: extension, type, file signature, size |
| Product images | `Services/ProductImageService.cs`, `/api/products/{id}/images`, `Rabbent.UI/Components/ProductImageManager.razor`, `Views/Admin/Products.cshtml` |
| Delivery areas | `/api/delivery-locations`, Blazor admin module, `Views/Admin/DeliveryAreas.cshtml` |
| Order totals | `Services/OrderService.cs`: one calculation for the quote and the order |
| Map | `js/maps.js` (identical copy in the API and shared UI), `Rabbent.UI/Components/DeliveryMap.razor`, `Views/Checkout/Index.cshtml` |
| Address lookup | `Services/GeocodingService.cs`, for signed-in customers only |
| Payments | `Services/PaymentService.cs`, `Helpers/PaymentRules.cs` |
| Database startup | `Data/DatabaseStartup.cs` |

## Rules worth knowing

- An uploaded image is deleted from storage only when no product, category or banner still uses it.
- The server recalculates every price, discount, charge and total. The browser sends only what it displayed, and a mismatch stops the order.
- Orders store the delivery area's name and charge, so later changes do not alter them.
- Changing the street or city of a saved address removes its old map pin unless a new one is set.
- Each request checks that the account is still active and keeps its role, so blocking a user or removing administrator rights takes effect at once.
- New passwords need at least 8 characters. Existing passwords keep working.

## Security review

Checked: access rules on endpoints, ownership of orders, addresses and receipts, password hashing, parameterised queries, upload checks, rate limits, redacted errors, security headers, CORS, login redirects, secrets in source, vulnerable packages. This was a code review with targeted tests, not an independent security audit.

Still open: uploads are not virus-scanned, and the MVC site stores its login token in browser storage.
