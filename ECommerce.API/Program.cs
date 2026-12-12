
using System.Text;
using System.Text.Json.Serialization;
using ECommerce.API.Data;
using ECommerce.API.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

// ==========================================
// 1. CONTROLLERS + JSON
// ==========================================

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.ReferenceHandler =
            ReferenceHandler.IgnoreCycles;
    });
builder.Services.AddDataProtection().SetApplicationName("ECommerce.API");
builder.Services.AddHttpClient();
builder.Services.AddSingleton<WhatsAppCredentialProtector>();

// ==========================================
// 2. SQL SERVER
// ==========================================

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")
    )
);

// ==========================================
// 3. JWT AUTHENTICATION
// ==========================================

var jwtSettings = builder.Configuration.GetSection("Jwt");

var jwtKey = jwtSettings["Key"];

if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32)
{
    throw new InvalidOperationException(
        "Jwt:Key must be configured with at least 32 characters."
    );
}

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme =
            JwtBearerDefaults.AuthenticationScheme;

        options.DefaultChallengeScheme =
            JwtBearerDefaults.AuthenticationScheme;

        options.DefaultScheme =
            JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters =
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,

                ValidIssuer = jwtSettings["Issuer"],
                ValidAudience = jwtSettings["Audience"],

                IssuerSigningKey = new SymmetricSecurityKey(
                    Encoding.UTF8.GetBytes(jwtKey)
                ),

                ClockSkew = TimeSpan.Zero
            };
    });

// ==========================================
// 4. AUTHORIZATION
// ==========================================

builder.Services.AddAuthorization();

// ==========================================
// 5. SWAGGER + JWT AUTHORIZE BUTTON
// ==========================================

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "ECommerce API",
        Version = "v1",
        Description = "ECommerce API with JWT Authentication"
    });

    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste your JWT token here."
    });

    options.AddSecurityRequirement(document =>
        new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", document)] = []
        });
});


// ==========================================
// 6. CORS - REACT FRONTEND
// ==========================================

builder.Services.AddCors(options =>
{
    options.AddPolicy("ReactFrontend", policy =>
    {
        var origins = builder.Configuration
            .GetSection("Cors:AllowedOrigins")
            .Get<string[]>() ?? ["http://localhost:5173"];

        policy.WithOrigins(origins.Where(origin => !string.IsNullOrWhiteSpace(origin)).ToArray())
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

// ==========================================
// 7. BUILD APPLICATION
// ==========================================

var app = builder.Build();

app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new
        {
            message = "An unexpected error occurred."
        });
    });
});

// ==========================================
// 8. SWAGGER
// ==========================================

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();

    app.UseSwaggerUI(options =>
    {
        options.RoutePrefix = string.Empty;

        options.SwaggerEndpoint(
            "/swagger/v1/swagger.json",
            "ECommerce API v1"
        );
    });
}

// ==========================================
// 9. MIDDLEWARE
// ==========================================

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseCors("ReactFrontend");

// IMPORTANT: Authentication before Authorization
app.UseAuthentication();

app.UseAuthorization();

// ==========================================
// 10. MAP CONTROLLERS
// ==========================================

app.MapControllers();

// ==========================================
// 11. SQL SERVER CONNECTION CHECK
// ==========================================

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider
        .GetRequiredService<ApplicationDbContext>();

    var connected = false;
    try
    {
        connected = await db.Database.CanConnectAsync();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"DATABASE ERROR: {ex.Message}");
    }

    if (connected)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            IF COL_LENGTH('dbo.SubCategories', 'ImageUrl') IS NULL
                ALTER TABLE dbo.SubCategories ADD ImageUrl nvarchar(500) NULL;

            IF COL_LENGTH('dbo.Products', 'Fit') IS NULL
                ALTER TABLE dbo.Products ADD Fit nvarchar(100) NULL;
            IF COL_LENGTH('dbo.Products', 'CareInstructions') IS NULL
                ALTER TABLE dbo.Products ADD CareInstructions nvarchar(1000) NULL;
            IF COL_LENGTH('dbo.Products', 'SizeGuide') IS NULL
                ALTER TABLE dbo.Products ADD SizeGuide nvarchar(1000) NULL;
            IF COL_LENGTH('dbo.Products', 'IsFashionProduct') IS NULL
                ALTER TABLE dbo.Products ADD IsFashionProduct bit NOT NULL
                    CONSTRAINT DF_Products_IsFashionProduct DEFAULT (0) WITH VALUES;

            IF COL_LENGTH('dbo.CartItems', 'Size') IS NULL
                ALTER TABLE dbo.CartItems ADD Size nvarchar(50) NULL;
            IF COL_LENGTH('dbo.CartItems', 'Color') IS NULL
                ALTER TABLE dbo.CartItems ADD Color nvarchar(100) NULL;
            IF COL_LENGTH('dbo.OrderItems', 'Size') IS NULL
                ALTER TABLE dbo.OrderItems ADD Size nvarchar(50) NULL;
            IF COL_LENGTH('dbo.OrderItems', 'Color') IS NULL
                ALTER TABLE dbo.OrderItems ADD Color nvarchar(100) NULL;
            IF COL_LENGTH('dbo.Orders', 'AssignedConfirmatriceId') IS NULL
                ALTER TABLE dbo.Orders ADD AssignedConfirmatriceId int NULL;
            IF COL_LENGTH('dbo.Orders', 'CallbackAt') IS NULL
                ALTER TABLE dbo.Orders ADD CallbackAt datetime2(0) NULL;
            IF COL_LENGTH('dbo.Orders', 'ConfirmationNotes') IS NULL
                ALTER TABLE dbo.Orders ADD ConfirmationNotes nvarchar(500) NULL;

            IF OBJECT_ID(N'dbo.Orders', N'U') IS NOT NULL
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM sys.check_constraints
                    WHERE parent_object_id = OBJECT_ID(N'dbo.Orders')
                        AND name = N'CK_Orders_Status'
                        AND (
                            definition NOT LIKE N'%NO_ANSWER%'
                            OR definition NOT LIKE N'%CALLBACK%'
                            OR is_disabled = 1
                            OR is_not_trusted = 1
                        )
                )
                    ALTER TABLE dbo.Orders
                        DROP CONSTRAINT CK_Orders_Status;

                IF NOT EXISTS (
                    SELECT 1 FROM sys.check_constraints
                    WHERE parent_object_id = OBJECT_ID(N'dbo.Orders')
                        AND name = N'CK_Orders_Status'
                        AND definition LIKE N'%NO_ANSWER%'
                        AND definition LIKE N'%CALLBACK%'
                        AND is_disabled = 0
                        AND is_not_trusted = 0
                )
                    ALTER TABLE dbo.Orders WITH CHECK
                        ADD CONSTRAINT CK_Orders_Status
                        CHECK (Status IN (
                            N'PENDING',
                            N'CONFIRMED',
                            N'PAID',
                            N'PROCESSING',
                            N'SHIPPED',
                            N'DELIVERED',
                            N'CANCELLED',
                            N'NO_ANSWER',
                            N'CALLBACK'
                        ));
            END;

            IF OBJECT_ID(N'dbo.OrderStatusHistory', N'U') IS NOT NULL
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM sys.check_constraints
                    WHERE parent_object_id = OBJECT_ID(N'dbo.OrderStatusHistory')
                        AND name = N'CK_OrderStatusHistory_NewStatus'
                        AND (
                            definition NOT LIKE N'%NO_ANSWER%'
                            OR definition NOT LIKE N'%CALLBACK%'
                            OR is_disabled = 1
                            OR is_not_trusted = 1
                        )
                )
                    ALTER TABLE dbo.OrderStatusHistory
                        DROP CONSTRAINT CK_OrderStatusHistory_NewStatus;

                IF NOT EXISTS (
                    SELECT 1 FROM sys.check_constraints
                    WHERE parent_object_id = OBJECT_ID(N'dbo.OrderStatusHistory')
                        AND name = N'CK_OrderStatusHistory_NewStatus'
                        AND definition LIKE N'%NO_ANSWER%'
                        AND definition LIKE N'%CALLBACK%'
                        AND is_disabled = 0
                        AND is_not_trusted = 0
                )
                    ALTER TABLE dbo.OrderStatusHistory WITH CHECK
                        ADD CONSTRAINT CK_OrderStatusHistory_NewStatus
                        CHECK (NewStatus IN (
                            N'PENDING',
                            N'CONFIRMED',
                            N'PAID',
                            N'PROCESSING',
                            N'SHIPPED',
                            N'DELIVERED',
                            N'CANCELLED',
                            N'NO_ANSWER',
                            N'CALLBACK'
                        ));
            END;

            IF NOT EXISTS (
                SELECT 1 FROM sys.foreign_keys
                WHERE name = N'FK_Orders_AssignedConfirmatrice'
                    AND parent_object_id = OBJECT_ID(N'dbo.Orders')
            )
                ALTER TABLE dbo.Orders
                    ADD CONSTRAINT FK_Orders_AssignedConfirmatrice
                    FOREIGN KEY (AssignedConfirmatriceId) REFERENCES dbo.Users(UserId);

            IF EXISTS (
                SELECT 1 FROM sys.check_constraints
                WHERE parent_object_id = OBJECT_ID(N'dbo.Users')
                    AND name = N'CK_Users_RoleId'
                    AND (definition NOT LIKE N'%3%' OR is_disabled = 1 OR is_not_trusted = 1)
            )
                ALTER TABLE dbo.Users DROP CONSTRAINT CK_Users_RoleId;

            IF NOT EXISTS (
                SELECT 1 FROM sys.check_constraints
                WHERE parent_object_id = OBJECT_ID(N'dbo.Users')
                    AND name = N'CK_Users_RoleId'
                    AND definition LIKE N'%3%'
                    AND is_disabled = 0
                    AND is_not_trusted = 0
            )
                ALTER TABLE dbo.Users WITH CHECK
                    ADD CONSTRAINT CK_Users_RoleId CHECK (RoleId IN (1, 2, 3));

            IF COL_LENGTH('dbo.Users', 'ConfirmatricePermissions') IS NULL
                ALTER TABLE dbo.Users ADD ConfirmatricePermissions nvarchar(max) NULL;

            INSERT INTO dbo.Categories (Name, Description, IsActive)
            SELECT categories.Name, categories.Description, 1
            FROM (VALUES
                (N'Women', N'Womens fashion collections'),
                (N'Men', N'Mens fashion collections'),
                (N'Shoes', N'Fashion footwear'),
                (N'Bags', N'Fashion bags'),
                (N'Accessories', N'Fashion accessories'),
                (N'Collections', N'Seasonal and curated collections')
            ) AS categories(Name, Description)
            WHERE NOT EXISTS (
                SELECT 1 FROM dbo.Categories existing
                WHERE existing.Name = categories.Name
            );

            INSERT INTO dbo.SubCategories (CategoryId, Name, Description, IsActive)
            SELECT category.CategoryId, subcategories.Name, subcategories.Description, 1
            FROM (VALUES
                (N'Women', N'Dresses', N'Womens dresses'),
                (N'Women', N'Tops', N'Womens tops'),
                (N'Women', N'Shirts', N'Womens shirts'),
                (N'Women', N'Jeans', N'Womens jeans'),
                (N'Women', N'Trousers', N'Womens trousers'),
                (N'Women', N'Skirts', N'Womens skirts'),
                (N'Women', N'Jackets', N'Womens jackets'),
                (N'Women', N'Coats', N'Womens coats'),
                (N'Women', N'Knitwear', N'Womens knitwear'),
                (N'Men', N'T-Shirts', N'Mens t-shirts'),
                (N'Men', N'Shirts', N'Mens shirts'),
                (N'Men', N'Jeans', N'Mens jeans'),
                (N'Men', N'Trousers', N'Mens trousers'),
                (N'Men', N'Hoodies', N'Mens hoodies'),
                (N'Men', N'Jackets', N'Mens jackets'),
                (N'Men', N'Coats', N'Mens coats'),
                (N'Men', N'Sneakers', N'Mens sneakers'),
                (N'Men', N'Shoes', N'Mens shoes'),
                (N'Shoes', N'Women Shoes', N'Womens footwear'),
                (N'Shoes', N'Men Shoes', N'Mens footwear'),
                (N'Shoes', N'Sneakers', N'Fashion sneakers'),
                (N'Shoes', N'Boots', N'Fashion boots'),
                (N'Bags', N'Handbags', N'Handbags'),
                (N'Bags', N'Crossbody Bags', N'Crossbody bags'),
                (N'Bags', N'Totes', N'Tote bags'),
                (N'Accessories', N'Watches', N'Fashion watches'),
                (N'Accessories', N'Jewelry', N'Fashion jewelry'),
                (N'Accessories', N'Belts', N'Fashion belts'),
                (N'Accessories', N'Scarves', N'Fashion scarves'),
                (N'Collections', N'New Arrivals', N'New arrivals'),
                (N'Collections', N'Best Sellers', N'Best sellers'),
                (N'Collections', N'Sale', N'Sale collection'),
                (N'Collections', N'Seasonal Collections', N'Seasonal collections')
            ) AS subcategories(CategoryName, Name, Description)
            INNER JOIN dbo.Categories category ON category.Name = subcategories.CategoryName
            WHERE NOT EXISTS (
                SELECT 1 FROM dbo.SubCategories existing
                WHERE existing.CategoryId = category.CategoryId
                    AND existing.Name = subcategories.Name
            );

            IF OBJECT_ID('dbo.ProductVariants', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.ProductVariants
                (
                    ProductVariantId int IDENTITY(1,1) NOT NULL
                        CONSTRAINT PK_ProductVariants PRIMARY KEY,
                    ProductId int NOT NULL,
                    Size nvarchar(50) NOT NULL
                        CONSTRAINT DF_ProductVariants_Size DEFAULT (N''),
                    Color nvarchar(100) NOT NULL
                        CONSTRAINT DF_ProductVariants_Color DEFAULT (N''),
                    Quantity int NOT NULL,
                    CONSTRAINT FK_ProductVariants_Products
                        FOREIGN KEY (ProductId) REFERENCES dbo.Products(ProductId)
                        ON DELETE CASCADE,
                    CONSTRAINT CK_ProductVariants_Quantity_NonNegative
                        CHECK (Quantity >= 0)
                );
            END;

            IF OBJECT_ID('dbo.StorefrontSettings', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.StorefrontSettings
                (
                    Id int NOT NULL
                        CONSTRAINT PK_StorefrontSettings PRIMARY KEY
                        CONSTRAINT CK_StorefrontSettings_SingleRow CHECK (Id = 1),
                    SettingsJson nvarchar(max) NOT NULL
                );
            END;

            IF OBJECT_ID('dbo.BlacklistedContacts', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.BlacklistedContacts
                (
                    BlacklistedContactId int IDENTITY(1,1) NOT NULL
                        CONSTRAINT PK_BlacklistedContacts PRIMARY KEY,
                    PhoneNumber nvarchar(30) NOT NULL,
                    NormalizedPhone nvarchar(15) NOT NULL,
                    CustomerName nvarchar(150) NULL,
                    Reason nvarchar(500) NOT NULL,
                    IsActive bit NOT NULL
                        CONSTRAINT DF_BlacklistedContacts_IsActive DEFAULT (1),
                    CreatedByUserId int NOT NULL,
                    CreatedAt datetime2(0) NOT NULL
                        CONSTRAINT DF_BlacklistedContacts_CreatedAt DEFAULT (sysutcdatetime()),
                    UpdatedAt datetime2(0) NULL,
                    CONSTRAINT FK_BlacklistedContacts_Users
                        FOREIGN KEY (CreatedByUserId) REFERENCES dbo.Users(UserId)
                );
                CREATE UNIQUE INDEX IX_BlacklistedContacts_NormalizedPhone
                    ON dbo.BlacklistedContacts(NormalizedPhone);
            END;

            IF OBJECT_ID('dbo.WhatsAppSettings', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.WhatsAppSettings
                (
                    Id int NOT NULL
                        CONSTRAINT PK_WhatsAppSettings PRIMARY KEY
                        CONSTRAINT CK_WhatsAppSettings_SingleRow CHECK (Id = 1),
                    PhoneNumberId nvarchar(100) NULL,
                    DisplayPhoneNumber nvarchar(30) NULL,
                    AccessTokenProtected nvarchar(max) NULL,
                    AppSecretProtected nvarchar(max) NULL,
                    VerifyTokenProtected nvarchar(max) NULL,
                    UpdatedAt datetime2(0) NULL
                );
            END;

            IF OBJECT_ID('dbo.WhatsAppConversations', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.WhatsAppConversations
                (
                    WhatsAppConversationId int IDENTITY(1,1) NOT NULL
                        CONSTRAINT PK_WhatsAppConversations PRIMARY KEY,
                    PhoneNumber nvarchar(30) NOT NULL,
                    CustomerName nvarchar(150) NULL,
                    UnreadCount int NOT NULL
                        CONSTRAINT DF_WhatsAppConversations_UnreadCount DEFAULT (0),
                    LastMessagePreview nvarchar(1000) NULL,
                    LastMessageAt datetime2(0) NOT NULL
                        CONSTRAINT DF_WhatsAppConversations_LastMessageAt DEFAULT (sysutcdatetime()),
                    LastInboundAt datetime2(0) NULL
                );
                CREATE UNIQUE INDEX IX_WhatsAppConversations_PhoneNumber
                    ON dbo.WhatsAppConversations(PhoneNumber);
                CREATE INDEX IX_WhatsAppConversations_LastMessageAt
                    ON dbo.WhatsAppConversations(LastMessageAt);
            END;

            IF OBJECT_ID('dbo.WhatsAppMessages', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.WhatsAppMessages
                (
                    Id int IDENTITY(1,1) NOT NULL
                        CONSTRAINT PK_WhatsAppMessages PRIMARY KEY,
                    WhatsAppConversationId int NOT NULL,
                    WhatsAppMessageIdFromProvider nvarchar(255) NULL,
                    Direction nvarchar(20) NOT NULL,
                    MessageType nvarchar(30) NOT NULL
                        CONSTRAINT DF_WhatsAppMessages_MessageType DEFAULT (N'text'),
                    Body nvarchar(4000) NOT NULL,
                    Status nvarchar(30) NOT NULL,
                    SentByUserId int NULL,
                    CreatedAt datetime2(0) NOT NULL
                        CONSTRAINT DF_WhatsAppMessages_CreatedAt DEFAULT (sysutcdatetime()),
                    CONSTRAINT FK_WhatsAppMessages_Conversations
                        FOREIGN KEY (WhatsAppConversationId)
                        REFERENCES dbo.WhatsAppConversations(WhatsAppConversationId)
                        ON DELETE CASCADE,
                    CONSTRAINT FK_WhatsAppMessages_SentByUser
                        FOREIGN KEY (SentByUserId) REFERENCES dbo.Users(UserId)
                );
                CREATE UNIQUE INDEX IX_WhatsAppMessages_ProviderMessageId
                    ON dbo.WhatsAppMessages(WhatsAppMessageIdFromProvider)
                    WHERE WhatsAppMessageIdFromProvider IS NOT NULL;
                CREATE INDEX IX_WhatsAppMessages_Conversation_CreatedAt
                    ON dbo.WhatsAppMessages(WhatsAppConversationId, CreatedAt);
            END;

            IF EXISTS (
                SELECT 1 FROM sys.key_constraints
                WHERE parent_object_id = OBJECT_ID(N'dbo.CartItems')
                    AND name = N'UQ_CartItems_Cart_Product'
            )
                ALTER TABLE dbo.CartItems
                    DROP CONSTRAINT UQ_CartItems_Cart_Product;
            ELSE IF EXISTS (
                SELECT 1 FROM sys.indexes
                WHERE object_id = OBJECT_ID(N'dbo.CartItems')
                    AND name = N'UQ_CartItems_Cart_Product'
            )
                DROP INDEX UQ_CartItems_Cart_Product ON dbo.CartItems;

            IF NOT EXISTS (
                SELECT 1 FROM sys.indexes
                WHERE object_id = OBJECT_ID(N'dbo.CartItems')
                    AND name = N'UQ_CartItems_Cart_Product_Variant'
            )
                CREATE UNIQUE INDEX UQ_CartItems_Cart_Product_Variant
                    ON dbo.CartItems(CartId, ProductId, Size, Color);

            IF NOT EXISTS (
                SELECT 1 FROM sys.indexes
                WHERE object_id = OBJECT_ID(N'dbo.ProductVariants')
                    AND name = N'UQ_ProductVariants_Product_Size_Color'
            )
                CREATE UNIQUE INDEX UQ_ProductVariants_Product_Size_Color
                    ON dbo.ProductVariants(ProductId, Size, Color);

            DECLARE @FashionDemoProducts TABLE
            (
                Sku nvarchar(100) NOT NULL,
                CategoryName nvarchar(150) NOT NULL,
                SubCategoryName nvarchar(150) NOT NULL,
                Name nvarchar(200) NOT NULL,
                Description nvarchar(1000) NOT NULL,
                Price decimal(18,2) NOT NULL,
                OriginalPrice decimal(18,2) NULL,
                ImageUrl nvarchar(500) NOT NULL,
                Colors nvarchar(500) NOT NULL,
                Sizes nvarchar(500) NOT NULL,
                Material nvarchar(200) NOT NULL,
                Fit nvarchar(100) NOT NULL,
                Quantity int NOT NULL
            );

            INSERT INTO @FashionDemoProducts
                (Sku, CategoryName, SubCategoryName, Name, Description, Price, OriginalPrice, ImageUrl,
                 Colors, Sizes, Material, Fit, Quantity)
            VALUES
                (N'LUX-DEMO-WOM-DRESS-01', N'Women', N'Dresses', N'Robe midi satinée',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 920, 1150, N'https://images.unsplash.com/photo-1595777457583-95e059d581b8?w=900&q=85',
                 N'Noir,Bordeaux', N'S,M,L', N'Satin', N'Coupe régulière', 24),
                (N'LUX-DEMO-WOM-TOP-01', N'Women', N'Tops', N'Blouse en coton texturé',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 390, NULL, N'https://images.unsplash.com/photo-1598033129183-c4f50c736f10?w=900&q=85',
                 N'Ivoire,Bleu ciel', N'S,M,L', N'Coton', N'Coupe fluide', 24),
                (N'LUX-DEMO-WOM-JACKET-01', N'Women', N'Jackets', N'Blazer oversize structuré',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 1190, 1490, N'https://images.unsplash.com/photo-1591047139829-d91aecb6caea?w=900&q=85',
                 N'Noir,Sable', N'S,M,L', N'Mélange de laine', N'Oversize', 24),
                (N'LUX-DEMO-WOM-JEANS-01', N'Women', N'Jeans', N'Jean droit taille haute',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 590, NULL, N'https://images.unsplash.com/photo-1541099649105-f69ad21f3246?w=900&q=85',
                 N'Bleu,Noir', N'36,38,40,42', N'Denim', N'Coupe droite', 32),
                (N'LUX-DEMO-WOM-KNIT-01', N'Women', N'Knitwear', N'Pull doux col rond',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 520, NULL, N'https://images.unsplash.com/photo-1576566588028-4147f3842f27?w=900&q=85',
                 N'Ivoire,Noir', N'S,M,L', N'maille douce', N'Coupe décontractée', 24),
                (N'LUX-DEMO-WOM-SKIRT-01', N'Women', N'Skirts', N'Jupe plissée mi-longue',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 460, 590, N'https://images.unsplash.com/photo-1583496661160-fb5886a0aaaa?w=900&q=85',
                 N'Noir,Bordeaux', N'S,M,L', N'Viscose', N'Coupe évasée', 24),
                (N'LUX-DEMO-MEN-SHIRT-01', N'Men', N'Shirts', N'Chemise en lin',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 560, NULL, N'https://images.unsplash.com/photo-1596755094514-f87e34085b2c?w=900&q=85',
                 N'Blanc,Bleu ciel', N'S,M,L,XL', N'Lin', N'Coupe régulière', 32),
                (N'LUX-DEMO-MEN-TEE-01', N'Men', N'T-Shirts', N'T-shirt essentiel premium',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 260, NULL, N'https://images.unsplash.com/photo-1521572163474-6864f9cf17ab?w=900&q=85',
                 N'Blanc,Noir', N'S,M,L,XL', N'Coton biologique', N'Coupe classique', 32),
                (N'LUX-DEMO-MEN-JEANS-01', N'Men', N'Jeans', N'Jean denim coupe droite',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 590, 720, N'https://images.unsplash.com/photo-1542272604-787c3835535d?w=900&q=85',
                 N'Bleu,Noir', N'30,32,34,36', N'Denim', N'Coupe droite', 32),
                (N'LUX-DEMO-MEN-HOODIE-01', N'Men', N'Hoodies', N'Sweat à capuche minimaliste',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 490, NULL, N'https://images.unsplash.com/photo-1556821840-3a63f95609a7?w=900&q=85',
                 N'Gris,Noir', N'S,M,L,XL', N'Coton molletonné', N'Coupe décontractée', 32),
                (N'LUX-DEMO-MEN-JACKET-01', N'Men', N'Jackets', N'Veste légère de mi-saison',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 890, 1090, N'https://images.unsplash.com/photo-1591047139829-d91aecb6caea?w=900&q=85',
                 N'Kaki,Noir', N'S,M,L', N'Coton et nylon', N'Coupe régulière', 24),
                (N'LUX-DEMO-MEN-SNEAKER-01', N'Men', N'Sneakers', N'Sneakers urbaines',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 790, NULL, N'https://images.unsplash.com/photo-1542291026-7eec264c27ff?w=900&q=85',
                 N'Blanc,Noir', N'40,41,42,43', N'Cuir et textile', N'Forme standard', 32),
                (N'LUX-DEMO-BAG-SHOULDER-01', N'Bags', N'Handbags', N'Sac porté épaule',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 890, 1090, N'https://images.unsplash.com/photo-1584917865442-de89df76afd3?w=900&q=85',
                 N'Cognac,Noir', N'Unique', N'Cuir végétal', N'Format quotidien', 8),
                (N'LUX-DEMO-BAG-TOTE-01', N'Bags', N'Totes', N'Tote bag structuré',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 690, NULL, N'https://images.unsplash.com/photo-1590874103328-eac38a683ce7?w=900&q=85',
                 N'Ivoire,Noir', N'Unique', N'Coton épais', N'Format spacieux', 8),
                (N'LUX-DEMO-BAG-CROSSBODY-01', N'Bags', N'Crossbody Bags', N'Sac bandoulière compact',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 720, NULL, N'https://images.unsplash.com/photo-1548036328-c9fa89d128fa?w=900&q=85',
                 N'Noir,Cognac', N'Unique', N'Cuir végétal', N'Format compact', 8),
                (N'LUX-DEMO-SHOE-WOM-01', N'Shoes', N'Women Shoes', N'Sneakers femme essentielles',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 690, NULL, N'https://images.unsplash.com/photo-1543163521-1bf539c55dd2?w=900&q=85',
                 N'Blanc,Sable', N'36,37,38,39', N'Cuir et textile', N'Forme standard', 32),
                (N'LUX-DEMO-ACC-SCARF-01', N'Accessories', N'Scarves', N'Foulard imprimé léger',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 290, NULL, N'https://images.unsplash.com/photo-1601924994987-69e26d50dc26?w=900&q=85',
                 N'Ivoire,Bordeaux', N'Unique', N'Viscose', N'Format carré', 8),
                (N'LUX-DEMO-ACC-JEWELRY-01', N'Accessories', N'Jewelry', N'Boucles d’oreilles dorées',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 350, NULL, N'https://images.unsplash.com/photo-1535632066927-ab7c9ab60908?w=900&q=85',
                 N'Or,Argent', N'Unique', N'Acier inoxydable', N'Fermoir sécurisé', 8),
                (N'LUX-DEMO-WOM-SHIRT-02', N'Women', N'Shirts', N'Chemise fluide en popeline',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 490, NULL, N'https://images.unsplash.com/photo-1598033129183-c4f50c736f10?w=900&q=85',
                 N'Ivoire,Bleu ciel', N'S,M,L', N'Coton', N'Coupe fluide', 24),
                (N'LUX-DEMO-WOM-TROUSER-02', N'Women', N'Trousers', N'Pantalon tailleur droit',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 650, NULL, N'https://images.unsplash.com/photo-1594633312681-425c7b97ccd1?w=900&q=85',
                 N'Noir,Sable', N'36,38,40,42', N'Mélange de viscose', N'Coupe droite', 32),
                (N'LUX-DEMO-WOM-COAT-01', N'Women', N'Coats', N'Manteau long ceinturé',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 1290, 1590, N'https://images.unsplash.com/photo-1539109136881-3be0616acf4b?w=900&q=85',
                 N'Noir,Camel', N'S,M,L', N'Mélange de laine', N'Coupe longue', 24),
                (N'LUX-DEMO-WOM-DRESS-02', N'Women', N'Dresses', N'Robe portefeuille imprimée',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 790, NULL, N'https://images.unsplash.com/photo-1539008835657-9e8e9680c956?w=900&q=85',
                 N'Bleu,Noir', N'S,M,L', N'Viscose', N'Coupe portefeuille', 24),
                (N'LUX-DEMO-WOM-SKIRT-02', N'Women', N'Skirts', N'Jupe satinée mi-longue',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 520, NULL, N'https://images.unsplash.com/photo-1583496661160-fb5886a0aaaa?w=900&q=85',
                 N'Noir,Bordeaux', N'S,M,L', N'Satin', N'Coupe évasée', 24),
                (N'LUX-DEMO-WOM-TOP-02', N'Women', N'Tops', N'Top côtelé sans manches',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 320, NULL, N'https://images.unsplash.com/photo-1551488831-00ddcb6c6bd3?w=900&q=85',
                 N'Ivoire,Noir', N'S,M,L', N'Coton côtelé', N'Coupe ajustée', 24),
                (N'LUX-DEMO-MEN-COAT-01', N'Men', N'Coats', N'Manteau classique en laine',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 1390, 1690, N'https://images.unsplash.com/photo-1617137968427-85924c800a22?w=900&q=85',
                 N'Noir,Camel', N'S,M,L,XL', N'Mélange de laine', N'Coupe régulière', 32),
                (N'LUX-DEMO-MEN-TROUSER-01', N'Men', N'Trousers', N'Pantalon chino coupe droite',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 560, NULL, N'https://images.unsplash.com/photo-1473966968600-fa801b869a1a?w=900&q=85',
                 N'Beige,Bleu marine', N'30,32,34,36', N'Coton', N'Coupe droite', 32),
                (N'LUX-DEMO-MEN-SHOE-01', N'Men', N'Shoes', N'Derbies en cuir à lacets',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 990, 1190, N'https://images.unsplash.com/photo-1614252369475-531eba835eb1?w=900&q=85',
                 N'Noir,Marron', N'40,41,42,43', N'Cuir', N'Forme standard', 32),
                (N'LUX-DEMO-MEN-SHIRT-02', N'Men', N'Shirts', N'Chemise Oxford classique',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 520, NULL, N'https://images.unsplash.com/photo-1602810318383-e386cc2a3ccf?w=900&q=85',
                 N'Blanc,Bleu ciel', N'S,M,L,XL', N'Coton Oxford', N'Coupe régulière', 32),
                (N'LUX-DEMO-MEN-POLO-01', N'Men', N'T-Shirts', N'Polo piqué manches courtes',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 390, NULL, N'https://images.unsplash.com/photo-1625910513413-5fc45ca4b9d1?w=900&q=85',
                 N'Blanc,Noir', N'S,M,L,XL', N'Coton piqué', N'Coupe classique', 32),
                (N'LUX-DEMO-MEN-HOODIE-02', N'Men', N'Hoodies', N'Sweat à capuche zippé',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 620, NULL, N'https://images.unsplash.com/photo-1556821840-3a63f95609a7?w=900&q=85',
                 N'Gris,Noir', N'S,M,L,XL', N'Coton molletonné', N'Coupe décontractée', 32),
                (N'LUX-DEMO-BAG-HANDBAG-02', N'Bags', N'Handbags', N'Sac à main structuré',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 890, 1090, N'https://images.unsplash.com/photo-1584917865442-de89df76afd3?w=900&q=85',
                 N'Cognac,Noir', N'Unique', N'Cuir végétal', N'Format quotidien', 8),
                (N'LUX-DEMO-BAG-TOTE-02', N'Bags', N'Totes', N'Cabas en toile épaisse',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 490, NULL, N'https://images.unsplash.com/photo-1590874103328-eac38a683ce7?w=900&q=85',
                 N'Ivoire,Noir', N'Unique', N'Coton épais', N'Format spacieux', 8),
                (N'LUX-DEMO-SHOE-BOOT-WOM-01', N'Shoes', N'Boots', N'Bottines en cuir à talon bas',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 950, 1190, N'https://images.unsplash.com/photo-1543163521-1bf539c55dd2?w=900&q=85',
                 N'Noir,Camel', N'36,37,38,39', N'Cuir', N'Forme standard', 32),
                (N'LUX-DEMO-SHOE-SANDAL-WOM-01', N'Shoes', N'Women Shoes', N'Sandales à brides',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 640, NULL, N'https://images.unsplash.com/photo-1543163521-1bf539c55dd2?w=900&q=85',
                 N'Noir,Sable', N'36,37,38,39', N'Cuir et textile', N'Forme standard', 32),
                (N'LUX-DEMO-SHOE-SNEAKER-WOM-02', N'Shoes', N'Sneakers', N'Sneakers en toile',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 690, NULL, N'https://images.unsplash.com/photo-1542291026-7eec264c27ff?w=900&q=85',
                 N'Blanc,Sable', N'36,37,38,39', N'Toile et caoutchouc', N'Forme standard', 32),
                (N'LUX-DEMO-SHOE-BOOT-MEN-01', N'Shoes', N'Men Shoes', N'Bottines homme à lacets',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 1190, 1390, N'https://images.unsplash.com/photo-1614252369475-531eba835eb1?w=900&q=85',
                 N'Noir,Marron', N'40,41,42,43', N'Cuir', N'Forme standard', 32),
                (N'LUX-DEMO-ACC-WATCH-01', N'Accessories', N'Watches', N'Montre minimaliste en acier',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 1190, NULL, N'https://images.unsplash.com/photo-1524805444758-089113d48a6d?w=900&q=85',
                 N'Argent,Or', N'Unique', N'Acier inoxydable', N'Taille ajustable', 8),
                (N'LUX-DEMO-ACC-BELT-01', N'Accessories', N'Belts', N'Ceinture réversible en cuir',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 390, NULL, N'https://images.unsplash.com/photo-1624222247344-550fb8b8694f?w=900&q=85',
                 N'Noir,Marron', N'Unique', N'Cuir', N'Taille ajustable', 8),
                (N'LUX-DEMO-ACC-SCARF-02', N'Accessories', N'Scarves', N'Écharpe douce à franges',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 320, NULL, N'https://images.unsplash.com/photo-1601924994987-69e26d50dc26?w=900&q=85',
                 N'Ivoire,Camel', N'Unique', N'Viscose', N'Format rectangulaire', 8),
                (N'LUX-DEMO-ACC-NECKLACE-01', N'Accessories', N'Jewelry', N'Collier fin doré',
                 N'Article de démonstration : vérifiez le prix et le stock avant toute vente réelle.',
                 420, NULL, N'https://images.unsplash.com/photo-1611652022419-a9419f74343d?w=900&q=85',
                 N'Or,Argent', N'Unique', N'Acier inoxydable', N'Taille ajustable', 8);

            BEGIN TRY
                BEGIN TRANSACTION;

                INSERT INTO dbo.Products
                    (SubCategoryId, Name, Description, Brand, SKU, Price, OriginalPrice,
                     ImageUrl, Colors, Sizes, Material, Fit, CareInstructions, SizeGuide,
                     IsFashionProduct, Quantity, MinStockThreshold, IsActive, IsAvailable, CreatedAt)
                SELECT
                    subcategory.SubCategoryId,
                    seed.Name,
                    seed.Description,
                    N'LUX FASHION DEMO',
                    seed.Sku,
                    seed.Price,
                    seed.OriginalPrice,
                    seed.ImageUrl,
                    seed.Colors,
                    seed.Sizes,
                    seed.Material,
                    seed.Fit,
                    N'Lavage délicat selon les instructions de l’étiquette.',
                    N'Sélectionnez la taille habituelle. Consultez la fiche produit pour les détails.',
                    1,
                    seed.Quantity,
                    2,
                    1,
                    1,
                    SYSUTCDATETIME()
                FROM @FashionDemoProducts seed
                INNER JOIN dbo.Categories category
                    ON category.Name = seed.CategoryName
                INNER JOIN dbo.SubCategories subcategory
                    ON subcategory.CategoryId = category.CategoryId
                    AND subcategory.Name = seed.SubCategoryName
                WHERE category.IsActive = 1
                    AND subcategory.IsActive = 1
                    AND NOT EXISTS (
                        SELECT 1 FROM dbo.Products existing WHERE existing.[SKU] = seed.Sku
                    );

                INSERT INTO dbo.ProductVariants (ProductId, Size, Color, Quantity)
                SELECT
                    product.ProductId,
                    LTRIM(RTRIM(sizes.[value])),
                    LTRIM(RTRIM(colors.[value])),
                    4
                FROM dbo.Products product
                CROSS APPLY STRING_SPLIT(product.Sizes, N',') sizes
                CROSS APPLY STRING_SPLIT(product.Colors, N',') colors
                WHERE product.[SKU] LIKE N'LUX-DEMO-%'
                    AND NOT EXISTS (
                        SELECT 1 FROM dbo.ProductVariants variant
                        WHERE variant.ProductId = product.ProductId
                    );

                COMMIT TRANSACTION;
            END TRY
            BEGIN CATCH
                IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
                THROW;
            END CATCH;
            """
        );
        Console.WriteLine("SUCCESS: SQL Server connected and fashion schema is ready.");
    }
    else
    {
        Console.WriteLine("ERROR: SQL Server connection failed!");
    }
}

// ==========================================
// 12. RUN APPLICATION
// ==========================================

app.Run();
