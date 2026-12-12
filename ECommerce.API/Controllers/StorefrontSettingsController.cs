using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using ECommerce.API.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ECommerce.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class StorefrontSettingsController : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly HashSet<string> AllowedPageKeys =
    [
        "home", "products", "productDetails", "cart", "checkout", "orders",
        "orderDetails", "account", "profile", "reviews", "about", "contact",
        "faq", "shipping", "returns", "privacy", "terms", "login", "register", "notFound"
    ];
    private readonly ApplicationDbContext _context;

    public StorefrontSettingsController(ApplicationDbContext context)
    {
        _context = context;
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<ActionResult<StorefrontSettingsDto>> Get()
    {
        var json = await _context.Database
            .SqlQueryRaw<string>("SELECT [SettingsJson] AS [Value] FROM dbo.StorefrontSettings WHERE [Id] = 1")
            .FirstOrDefaultAsync();

        if (json is null)
            return Ok(StorefrontSettingsDto.Defaults);

        var settings = JsonSerializer.Deserialize<StorefrontSettingsDto>(json, JsonOptions);
        if (settings is null)
            return Problem("The saved storefront settings could not be read.");

        return Ok(settings);
    }

    [Authorize(Roles = "Admin")]
    [HttpPut]
    public async Task<ActionResult<StorefrontSettingsDto>> Update(StorefrontSettingsDto settings)
    {
        if (settings.Pages.Count > AllowedPageKeys.Count ||
            settings.Pages.Keys.Any(key => !AllowedPageKeys.Contains(key)))
            return BadRequest(new { message = "One or more page keys are not supported." });

        var json = JsonSerializer.Serialize(settings, JsonOptions);

        await _context.Database.ExecuteSqlInterpolatedAsync($"""
            IF EXISTS (SELECT 1 FROM dbo.StorefrontSettings WHERE [Id] = 1)
                UPDATE dbo.StorefrontSettings SET [SettingsJson] = {json} WHERE [Id] = 1;
            ELSE
                INSERT INTO dbo.StorefrontSettings ([Id], [SettingsJson]) VALUES (1, {json});
            """);

        return Ok(settings);
    }
}

public sealed class StorefrontSettingsDto
{
    [Required, StringLength(100)]
    public string SiteName { get; set; } = "LUX FASHION";

    [Required, StringLength(160)]
    public string Tagline { get; set; } = "FASHION TAGLINE";

    [StringLength(500)]
    public string LogoUrl { get; set; } = "";

    [StringLength(500)]
    public string FaviconUrl { get; set; } = "/favicon.svg";

    [Required, StringLength(500)]
    public string HeroImageUrl { get; set; } = "https://images.unsplash.com/photo-1539109136881-3be0616acf4b?w=2200&q=90";

    [StringLength(500)]
    public string HeroSecondaryImageUrl { get; set; } = "https://images.unsplash.com/photo-1529139574466-a303027c1d8b?w=2200&q=90";

    [Required, StringLength(500)]
    public string WomenImageUrl { get; set; } = "https://images.unsplash.com/photo-1483985988355-763728e1935b?w=900&q=85";

    [Required, StringLength(500)]
    public string MenImageUrl { get; set; } = "https://images.unsplash.com/photo-1515886657613-9f3515b0c78f?w=900&q=85";

    [Required, StringLength(500)]
    public string AccessoriesImageUrl { get; set; } = "https://images.unsplash.com/photo-1490481651871-ab68de25d43d?w=900&q=85";

    [Required, StringLength(500)]
    public string EditorialImageUrl { get; set; } = "https://images.unsplash.com/photo-1529139574466-a303027c1d8b?w=1200&q=85";

    [Required, RegularExpression("^#[0-9a-fA-F]{6}$")]
    public string PrimaryButtonColor { get; set; } = "#171717";

    public bool ShowDemoContent { get; set; } = true;

    [MaxLength(12)]
    public List<DemoProductDto> DemoProducts { get; set; } = [];

    [MaxLength(8)]
    public List<DemoReviewDto> DemoReviews { get; set; } = [];

    public Dictionary<string, PagePresentationDto> Pages { get; set; } = [];

    public static StorefrontSettingsDto Defaults => new()
    {
        DemoProducts =
        [
            new DemoProductDto
            {
                Name = "Blazer oversize en laine",
                Category = "Collection femme",
                Price = 890,
                OriginalPrice = 1190,
                ImageUrl = "https://images.unsplash.com/photo-1591047139829-d91aecb6caea?w=900&q=85",
                Colors = [new DemoColorDto { Name = "Noir", Hex = "#252525" }, new DemoColorDto { Name = "Sable", Hex = "#c4ad8c" }, new DemoColorDto { Name = "Ivoire", Hex = "#eee8dc" }],
                Rating = 4.9,
                ReviewCount = 18
            },
            new DemoProductDto
            {
                Name = "Chemise en coton premium",
                Category = "Essentiels",
                Price = 420,
                ImageUrl = "https://images.unsplash.com/photo-1598033129183-c4f50c736f10?w=900&q=85",
                Colors = [new DemoColorDto { Name = "Blanc", Hex = "#f5f5f2" }, new DemoColorDto { Name = "Bleu ciel", Hex = "#a8bed0" }],
                Rating = 4.8,
                ReviewCount = 12
            },
            new DemoProductDto
            {
                Name = "Robe midi satinée",
                Category = "Nouvelle collection",
                Price = 760,
                ImageUrl = "https://images.unsplash.com/photo-1595777457583-95e059d581b8?w=900&q=85",
                Colors = [new DemoColorDto { Name = "Bordeaux", Hex = "#722f37" }, new DemoColorDto { Name = "Noir", Hex = "#252525" }],
                Rating = 5,
                ReviewCount = 9
            },
            new DemoProductDto
            {
                Name = "Sac porté épaule",
                Category = "Accessoires",
                Price = 650,
                OriginalPrice = 790,
                ImageUrl = "https://images.unsplash.com/photo-1584917865442-de89df76afd3?w=900&q=85",
                Colors = [new DemoColorDto { Name = "Cognac", Hex = "#9a6242" }, new DemoColorDto { Name = "Noir", Hex = "#252525" }],
                Rating = 4.7,
                ReviewCount = 15
            }
        ],
        DemoReviews =
        [
            new DemoReviewDto
            {
                Name = "Salma A.",
                Comment = "Les finitions sont superbes et la coupe tombe parfaitement. Ma nouvelle pièce préférée.",
                ImageUrl = "https://images.unsplash.com/photo-1534528741775-53994a69daeb?w=160&q=80",
                Rating = 5
            },
            new DemoReviewDto
            {
                Name = "Yasmine R.",
                Comment = "Très belle qualité, tissu doux et livraison soignée. Je recommande la collection.",
                ImageUrl = "https://images.unsplash.com/photo-1531123897727-8f129e1688ce?w=160&q=80",
                Rating = 5
            },
            new DemoReviewDto
            {
                Name = "Meryem B.",
                Comment = "Une expérience d’achat simple et des vêtements encore plus beaux en vrai.",
                ImageUrl = "https://images.unsplash.com/photo-1524504388940-b1c1722653e1?w=160&q=80",
                Rating = 5
            }
        ]
    };
}

public sealed class PagePresentationDto
{
    public bool Enabled { get; set; }

    [StringLength(120)]
    public string Title { get; set; } = "";

    [StringLength(500)]
    public string Description { get; set; } = "";

    [StringLength(500)]
    public string ImageUrl { get; set; } = "";

    [Required, RegularExpression("^#[0-9a-fA-F]{6}$")]
    public string ButtonColor { get; set; } = "#171717";
}

public sealed class DemoProductDto
{
    [Required, StringLength(120)]
    public string Name { get; set; } = "";

    [Required, StringLength(80)]
    public string Category { get; set; } = "";

    [Range(0, 1000000)]
    public decimal Price { get; set; }

    [Range(0, 1000000)]
    public decimal? OriginalPrice { get; set; }

    [Required, StringLength(500)]
    public string ImageUrl { get; set; } = "";

    [MaxLength(8)]
    public List<DemoColorDto> Colors { get; set; } = [];

    [Range(0, 5)]
    public double Rating { get; set; }

    [Range(0, 1000000)]
    public int ReviewCount { get; set; }
}

public sealed class DemoColorDto
{
    [Required, StringLength(40)]
    public string Name { get; set; } = "";

    [Required, RegularExpression("^#[0-9a-fA-F]{6}$")]
    public string Hex { get; set; } = "#171717";
}

public sealed class DemoReviewDto
{
    [Required, StringLength(80)]
    public string Name { get; set; } = "";

    [Required, StringLength(500)]
    public string Comment { get; set; } = "";

    [Required, StringLength(500)]
    public string ImageUrl { get; set; } = "";

    [Range(1, 5)]
    public int Rating { get; set; } = 5;
}
