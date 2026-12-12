# Fashion commerce API

ASP.NET Core Web API backed by Entity Framework Core and SQL Server.

## Run locally

Configure `ConnectionStrings:DefaultConnection` and the JWT settings through user-secrets or another local secret provider. Do not commit credentials.

```powershell
dotnet run --project .\ECommerce.API\ECommerce.API.csproj
```

The API applies idempotent additive schema updates when it connects to SQL Server. These updates add fashion product metadata, per-size/color inventory and order-line selections, and create the fashion category tree. Existing product and order records are retained; existing products default to unpublished in the fashion storefront until an administrator explicitly marks an appropriate product as fashion.

Fashion products require a fashion category and variant stock entries. Selected size and color are stored on cart and order lines; historical order lines keep null variant values.

The API also creates a singleton storefront-settings table. Public reads provide the brand and homepage presentation; administrator-only updates persist images, the storefront button color, and clearly labeled demo product/review content. Demo content is for presentation and is not part of the purchasable catalog.

The API adds a phone blacklist with soft deactivation. Active entries block authenticated order creation when the account phone matches; confirmatrices can only view entries when the administrator grants the `blacklist` page permission. Inventory is read-only for confirmatrices with the `inventory` permission; stock adjustments remain administrator-only.

## WhatsApp Business Cloud API

An administrator configures the Meta Phone Number ID, access token, app secret, and webhook verify token in the admin WhatsApp settings page. Secret values are encrypted with ASP.NET Core Data Protection and are never returned to the browser. Persist and protect the Data Protection key ring for the API identity, especially when deploying to another machine or multiple instances, or stored credentials will no longer decrypt.

Register the public HTTPS callback `https://<api-host>/api/WhatsAppWebhook` in the Meta app, use the configured verify token, and subscribe to the `messages` webhook field. The inbox receives new webhook messages; it cannot import historic messages. Confirmatrices need the `whatsapp` page permission to read and reply through the shared number. Replies currently support text messages during Meta's 24-hour service window; approved templates and media downloads are not implemented.
