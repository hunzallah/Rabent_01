# REST API Endpoint Audit

Audit date: 2026-12-14. This maps the existing `api/*` controller actions to their access rules and commerce behavior. No original assignment/master checklist file was present in the repository, so this audit covers the implemented repository contract; any external assignment details must be checked separately.

| Resource and routes | Access | Ownership / business rule |
|---|---|---|
| `POST /api/auth/register`, `POST /api/auth/login` | Anonymous; API IP rate limit | Registration assigns Customer role; duplicate email conflicts; inactive accounts cannot sign in. Passwords use salted PBKDF2. |
| `GET /api/auth/me`, `PUT /api/auth/profile`, `PUT /api/auth/change-password` | Authenticated | User id comes from the JWT; password change checks the current password. |
| `GET /api/health` | Anonymous | Health response only. |
| `GET /api/products`, `GET /api/products/{id}`, `GET /api/products/{id}/availability` | Anonymous; inactive products/categories hidden, except an authenticated Admin may inspect inactive data | Price, variant, stock, and review aggregates are read from the database. |
| `POST/PUT/DELETE /api/products[/{id}]` | Admin | Category must exist; discount price and SKU rules validated; delete preserves order snapshots by nulling historical product references. |
| `GET /api/products/{productId}/variants` | Anonymous; inactive product/category hidden; inactive variants hidden from non-admin | Only variants of the requested visible product are returned. |
| `POST /api/products/{productId}/variants`, `PUT/DELETE /api/variants/{id}` | Admin | SKU uniqueness; variant inventory is created/updated with the variant; historical order references are retained as snapshots. |
| `GET /api/categories[/{id}]` | Anonymous | Only active categories visible unless the caller is Admin and asks for inactive records. |
| `POST/PUT/DELETE /api/categories[/{id}]` | Admin | Duplicate names conflict; categories containing products cannot be deleted. |
| `GET/POST/PUT/DELETE /api/cart[/{items...}]` | Authenticated | Every cart query and mutation is scoped to the JWT user. Add/update checks current availability and stock. |
| `GET/POST/DELETE /api/wishlist` | Authenticated | Wishlist reads/mutations are scoped to the JWT user; adding hidden/inactive products is rejected. |
| `GET/POST/PUT/DELETE /api/addresses/{id}` and `PUT /api/addresses/{id}/set-default` | Authenticated customer | Every operation filters by owner id; default-address changes are transactional and deleting a default selects a replacement when present. Coordinates must be a valid pair. |
| `GET /api/addresses/admin/all`, `GET /api/addresses/admin/{id}`, `POST /api/addresses/admin`, `PUT/DELETE /api/addresses/admin/{id}` | Admin | Admin create chooses an active owner; update cannot transfer ownership; writes preserve one default per customer and detach historical order address references on delete. |
| `POST /api/orders/checkout`, `GET /api/orders`, `GET /api/orders/{id}`, `POST /api/orders/{id}/cancel` | Authenticated | Customer list/detail/cancel are user-scoped. Checkout recalculates prices/coupon server-side, checks active products/variants, validates saved-address ownership, updates stock and coupon use in one serializable transaction, and uses conditional stock decrement. Customer cancellation is limited to Pending/Confirmed. |
| `GET /api/orders/statuses` | Anonymous | Enumerates supported statuses. |
| `GET /api/orders/admin/all`, `GET /api/orders/admin/{id}`, `PUT /api/orders/admin/{id}/status`, `DELETE /api/orders/admin/{id}` | Admin | Admin list/detail unrestricted by owner; status transitions reject reopening/cancelling shipped or delivered orders; only cancelled orders may be deleted. Inventory/coupon adjustments are transactional. |
| `GET /api/coupons/active` | Anonymous | Only active, current, non-exhausted coupon summaries are returned. |
| `POST /api/coupons/validate` | Authenticated | Validation is informational; checkout independently recomputes against the server cart. |
| `GET/POST/PUT/DELETE /api/coupons[/{id}]` | Admin | Discount type, date order, usage cap, minimum, percentage maximum and code uniqueness are validated. |
| `GET /api/inventory[?lowStockOnly=...]`, `GET /api/inventory/variant/{id}`, `PUT /api/inventory/variant/{id}`, `POST /api/inventory/variant/{id}/adjust` | Admin | Inventory records are one-to-one with variants and created/deleted with them; standalone inventory create/delete is intentionally not exposed. Adjustment is an atomic conditional update that rejects negative stock. Absolute updates and variant stock edits use serializable transactions. |
| `GET /api/reviews/product/{id}` | Anonymous | Approved reviews only. |
| `GET /api/reviews/my`, `PUT/DELETE /api/reviews/{id}` | Authenticated | Reads and writes enforce owner id; edits reset approval; delete also permits Admin. |
| `POST /api/reviews` | Customer role | Requires a completed non-cancelled purchase and one review per customer/product. |
| `GET /api/reviews/admin/all`, `PUT /api/reviews/admin/{id}/moderate`, `DELETE /api/reviews/admin/{id}` | Admin | Admin search, paging, moderation, and removal. Admin does not create customer reviews. |
| `GET /api/banners[/{id}]` | Anonymous | Only active banners visible unless Admin requests inactive data. |
| `POST/PUT/DELETE /api/banners[/{id}]` | Admin | Full banner CRUD. |
| `GET /api/delivery-locations[/{id}]` | Anonymous | Only active delivery areas visible unless Admin requests inactive data. |
| `POST/PUT/DELETE /api/delivery-locations[/{id}]` | Admin | Full CRUD; order snapshots are detached safely on delete. Checkout verifies the selected area matches the shipping city and rejects cities outside configured coverage. |
| `GET /api/store/settings` | Anonymous | WhatsApp and map settings for the shop; contains no server-side key. |
| `GET /api/store/geocode/reverse`, `GET /api/store/geocode/search` | Authenticated | Address lookup through the server; rate limited. |
| `POST /api/products/{id}/images`, `PUT/DELETE /api/products/{id}/images/{imageId}`, `PUT .../primary` | Admin | Up to 10 images; type, signature and size checked. |
| `GET /media/products/{name}` | Anonymous | Serves uploaded product images. |
| `GET /api/variants` | Admin | Variant list with search and paging. |
| `GET /api/admin/dashboard`, `GET /api/admin/revenue` | Admin | Aggregate-only reporting. |
| `GET/POST/PUT/DELETE /api/users[/{id}]` | Admin | Customer CRUD; self-deletion/self-demotion are blocked, and serializable checks prevent deactivating or deleting the last active administrator. |

## Error and concurrency behavior

- `[ApiController]` applies DTO data-annotation validation and returns 400 for invalid models.
- Explicit domain failures use JSON API errors. Unique/FK/check-constraint conflicts and EF concurrency conflicts map to 409; unexpected database errors map to a generic 500 without SQL details.
- Checkout, address-default mutations, user administrator-count changes, inventory absolute updates, and variant stock edits use serializable transactions. Checkout decrement and inventory adjustment use atomic quantity predicates to prevent overselling/negative stock.
- API integration tests in `Rabbent.Api.IntegrationTests` exercise SQL behavior only when a separate disposable test database can be created. In the final audit, the sandboxed SQL Express connection failed with SSPI authentication; running with the available elevated local Windows identity passed 1/1 against the suite's generated disposable database. No existing database was modified.
