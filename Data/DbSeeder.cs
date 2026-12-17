using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Models;
using Rabbent.Api.Services;

namespace Rabbent.Api.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext db, IPasswordHasherService hasher, IConfiguration configuration, bool includeSampleData)
    {
        await SeedUsersAsync(db, hasher, configuration);
        if (!includeSampleData) return;
        await SeedDeliveryLocationsAsync(db);
        await SeedCategoriesAndProductsAsync(db);
        await SeedCouponsAsync(db);
        await SeedBannersAsync(db);
    }

    private static async Task SeedUsersAsync(AppDbContext db, IPasswordHasherService hasher, IConfiguration configuration)
    {
        if (!await db.Users.AnyAsync(u => u.Role == Roles.Admin && u.IsActive))
        {
            var adminPassword = configuration["AdminSeed:Password"];
            if (string.IsNullOrWhiteSpace(adminPassword) || adminPassword.Length < 12)
            {
                throw new InvalidOperationException(
                    "No active administrator exists. Configure AdminSeed:Password with at least 12 characters " +
                    "using user-secrets or the AdminSeed__Password environment variable before starting the API.");
            }

            var adminEmail = configuration["AdminSeed:Email"];
            if (string.IsNullOrWhiteSpace(adminEmail))
            {
                adminEmail = "admin@rabbent.com";
            }

            db.Users.Add(new User
            {
                FullName = "Rabbent Administrator",
                Email = adminEmail.Trim(),
                PasswordHash = hasher.Hash(adminPassword),
                Phone = "03001234567",
                Role = Roles.Admin,
                IsActive = true
            });
        }

        await db.SaveChangesAsync();
    }

    private static async Task SeedDeliveryLocationsAsync(AppDbContext db)
    {
        if (await db.DeliveryLocations.AnyAsync())
        {
            return;
        }

        db.DeliveryLocations.AddRange(
            new DeliveryLocation { Name = "Karachi Central", City = "Karachi", DeliveryFee = 200, EstimatedDeliveryDays = 2 },
            new DeliveryLocation { Name = "Lahore Central", City = "Lahore", DeliveryFee = 250, EstimatedDeliveryDays = 3 },
            new DeliveryLocation { Name = "Islamabad Central", City = "Islamabad", DeliveryFee = 250, EstimatedDeliveryDays = 3 },
            new DeliveryLocation { Name = "Rawalpindi Central", City = "Rawalpindi", DeliveryFee = 300, EstimatedDeliveryDays = 4 },
            new DeliveryLocation { Name = "Faisalabad Central", City = "Faisalabad", DeliveryFee = 300, EstimatedDeliveryDays = 4 },
            new DeliveryLocation { Name = "Multan Central", City = "Multan", DeliveryFee = 350, EstimatedDeliveryDays = 5 });

        await db.SaveChangesAsync();
    }

    private static async Task SeedCategoriesAndProductsAsync(AppDbContext db)
    {
        if (await db.Categories.AnyAsync())
        {
            return;
        }

        var men = new Category
        {
            Name = "Men",
            Description = "Everyday essentials and modern menswear.",
            ImageUrl = "https://images.unsplash.com/photo-1490578474895-699cd4e2cf59?w=600&q=80"
        };
        var women = new Category
        {
            Name = "Women",
            Description = "Contemporary styles designed for comfort and confidence.",
            ImageUrl = "https://images.unsplash.com/photo-1483985988355-763728e1935b?w=600&q=80"
        };
        var footwear = new Category
        {
            Name = "Footwear",
            Description = "Sneakers, flats and everyday shoes.",
            ImageUrl = "https://images.unsplash.com/photo-1549298916-b41d501d3772?w=600&q=80"
        };
        var accessories = new Category
        {
            Name = "Accessories",
            Description = "Bags, caps and finishing touches.",
            ImageUrl = "https://images.unsplash.com/photo-1523170335258-f5ed11844a49?w=600&q=80"
        };
        var kids = new Category
        {
            Name = "Kids",
            Description = "Playful and durable outfits for little ones.",
            ImageUrl = "https://images.unsplash.com/photo-1519238263530-99bdd11df2ea?w=600&q=80"
        };

        db.Categories.AddRange(men, women, footwear, accessories, kids);
        await db.SaveChangesAsync();

        var products = new List<Product>
        {
            new()
            {
                Name = "Classic Cotton T-Shirt",
                Description = "Soft 100% cotton crew-neck t-shirt with a relaxed fit.",
                Brand = "Rabbent Basics",
                CategoryId = men.Id,
                Price = 1999,
                DiscountPrice = 1499,
                ImageUrl = "https://images.unsplash.com/photo-1521572163474-6864f9cf17ab?w=600&q=80",
                Variants = new List<ProductVariant>
                {
                    NewVariant("S", "Black", "RBN-TS-BLK-S", 25),
                    NewVariant("M", "Black", "RBN-TS-BLK-M", 30),
                    NewVariant("L", "Black", "RBN-TS-BLK-L", 20),
                    NewVariant("S", "White", "RBN-TS-WHT-S", 18),
                    NewVariant("M", "White", "RBN-TS-WHT-M", 22),
                    NewVariant("L", "White", "RBN-TS-WHT-L", 15)
                }
            },
            new()
            {
                Name = "Slim Fit Denim Jeans",
                Description = "Stretch denim jeans with a slim fit and five-pocket styling.",
                Brand = "Rabbent Denim",
                CategoryId = men.Id,
                Price = 4499,
                DiscountPrice = 3999,
                ImageUrl = "https://images.unsplash.com/photo-1541099649105-f69ad21f3246?w=600&q=80",
                Variants = new List<ProductVariant>
                {
                    NewVariant("30", "Blue", "RBN-DJ-BLU-30", 12),
                    NewVariant("32", "Blue", "RBN-DJ-BLU-32", 16),
                    NewVariant("34", "Blue", "RBN-DJ-BLU-34", 10),
                    NewVariant("36", "Blue", "RBN-DJ-BLU-36", 8)
                }
            },
            new()
            {
                Name = "Linen Casual Shirt",
                Description = "Breathable linen-blend shirt with a button-down front.",
                Brand = "Rabbent Linen",
                CategoryId = men.Id,
                Price = 3299,
                DiscountPrice = 2899,
                ImageUrl = "https://images.unsplash.com/photo-1596755094514-f87e34085b2c?w=600&q=80",
                Variants = new List<ProductVariant>
                {
                    NewVariant("M", "White", "RBN-LS-WHT-M", 14),
                    NewVariant("L", "White", "RBN-LS-WHT-L", 12),
                    NewVariant("M", "Sky Blue", "RBN-LS-SKY-M", 10),
                    NewVariant("L", "Sky Blue", "RBN-LS-SKY-L", 9)
                }
            },
            new()
            {
                Name = "Oversized Fleece Hoodie",
                Description = "Cozy oversized hoodie with kangaroo pocket and brushed fleece interior.",
                Brand = "Rabbent Street",
                CategoryId = women.Id,
                Price = 3499,
                DiscountPrice = 2999,
                ImageUrl = "https://images.unsplash.com/photo-1556821840-3a63f95609a7?w=600&q=80",
                Variants = new List<ProductVariant>
                {
                    NewVariant("S", "Beige", "RBN-HD-BEI-S", 18),
                    NewVariant("M", "Beige", "RBN-HD-BEI-M", 20),
                    NewVariant("L", "Beige", "RBN-HD-BEI-L", 12),
                    NewVariant("M", "Black", "RBN-HD-BLK-M", 14)
                }
            },
            new()
            {
                Name = "Floral Summer Dress",
                Description = "Lightweight midi dress with a floral print and adjustable straps.",
                Brand = "Rabbent Studio",
                CategoryId = women.Id,
                Price = 3999,
                ImageUrl = "https://images.unsplash.com/photo-1496747611176-843222e1e57c?w=600&q=80",
                Variants = new List<ProductVariant>
                {
                    NewVariant("S", "Pink", "RBN-DR-PNK-S", 10),
                    NewVariant("M", "Pink", "RBN-DR-PNK-M", 14),
                    NewVariant("L", "Pink", "RBN-DR-PNK-L", 8)
                }
            },
            new()
            {
                Name = "Pleated Midi Skirt",
                Description = "Elegant pleated skirt with a comfortable elastic waistband.",
                Brand = "Rabbent Studio",
                CategoryId = women.Id,
                Price = 2799,
                DiscountPrice = 2399,
                ImageUrl = "https://images.unsplash.com/photo-1583496661160-fb5886a13d44?w=600&q=80",
                Variants = new List<ProductVariant>
                {
                    NewVariant("S", "Navy", "RBN-SK-NVY-S", 12),
                    NewVariant("M", "Navy", "RBN-SK-NVY-M", 15),
                    NewVariant("L", "Navy", "RBN-SK-NVY-L", 9)
                }
            },
            new()
            {
                Name = "Minimal Leather Sneakers",
                Description = "Clean low-top sneakers crafted from soft leather with cushioned soles.",
                Brand = "Rabbent Footwear",
                CategoryId = footwear.Id,
                Price = 5999,
                DiscountPrice = 5299,
                ImageUrl = "https://images.unsplash.com/photo-1549298916-b41d501d3772?w=600&q=80",
                Variants = new List<ProductVariant>
                {
                    NewVariant("40", "White", "RBN-SN-WHT-40", 8),
                    NewVariant("41", "White", "RBN-SN-WHT-41", 10),
                    NewVariant("42", "White", "RBN-SN-WHT-42", 7),
                    NewVariant("43", "White", "RBN-SN-WHT-43", 5)
                }
            },
            new()
            {
                Name = "Canvas Tote Bag",
                Description = "Durable canvas tote with an interior zip pocket. Fits a 14-inch laptop.",
                Brand = "Rabbent Goods",
                CategoryId = accessories.Id,
                Price = 1499,
                ImageUrl = "https://images.unsplash.com/photo-1544816155-12df9643f363?w=600&q=80",
                Variants = new List<ProductVariant>
                {
                    NewVariant("One Size", "Tan", "RBN-TOTE-TAN-OS", 35),
                    NewVariant("One Size", "Black", "RBN-TOTE-BLK-OS", 28)
                }
            },
            new()
            {
                Name = "Sports Baseball Cap",
                Description = "Adjustable cotton cap with embroidered Rabbent logo.",
                Brand = "Rabbent Goods",
                CategoryId = accessories.Id,
                Price = 999,
                DiscountPrice = 799,
                ImageUrl = "https://images.unsplash.com/photo-1588850561407-ed78c282e89b?w=600&q=80",
                Variants = new List<ProductVariant>
                {
                    NewVariant("One Size", "Black", "RBN-CAP-BLK-OS", 40),
                    NewVariant("One Size", "Navy", "RBN-CAP-NVY-OS", 25)
                }
            },
            new()
            {
                Name = "Kids Graphic T-Shirt",
                Description = "Fun printed t-shirt made from soft breathable cotton.",
                Brand = "Rabbent Kids",
                CategoryId = kids.Id,
                Price = 1299,
                ImageUrl = "https://images.unsplash.com/photo-1519238263530-99bdd11df2ea?w=600&q=80",
                Variants = new List<ProductVariant>
                {
                    NewVariant("4Y", "Blue", "RBN-KTS-BLU-4Y", 16),
                    NewVariant("6Y", "Blue", "RBN-KTS-BLU-6Y", 18),
                    NewVariant("8Y", "Blue", "RBN-KTS-BLU-8Y", 12)
                }
            }
        };

        db.Products.AddRange(products);
        await db.SaveChangesAsync();
    }

    private static ProductVariant NewVariant(string size, string color, string sku, int quantity)
    {
        return new ProductVariant
        {
            Size = size,
            Color = color,
            Sku = sku,
            IsActive = true,
            Inventory = new Inventory
            {
                Quantity = quantity,
                LowStockThreshold = 5
            }
        };
    }

    private static async Task SeedCouponsAsync(AppDbContext db)
    {
        if (await db.Coupons.AnyAsync())
        {
            return;
        }

        db.Coupons.AddRange(
            new Coupon
            {
                Code = "WELCOME10",
                Description = "10% off your first order, maximum discount 500.",
                DiscountType = DiscountType.Percentage,
                DiscountValue = 10,
                MinOrderAmount = 2000,
                MaxDiscountAmount = 500,
                StartsAt = DateTime.UtcNow.AddDays(-1),
                ExpiresAt = DateTime.UtcNow.AddDays(90),
                UsageLimit = 1000,
                IsActive = true
            },
            new Coupon
            {
                Code = "FLAT300",
                Description = "Flat 300 off on orders above 3000.",
                DiscountType = DiscountType.Fixed,
                DiscountValue = 300,
                MinOrderAmount = 3000,
                StartsAt = DateTime.UtcNow.AddDays(-1),
                ExpiresAt = DateTime.UtcNow.AddDays(60),
                UsageLimit = 500,
                IsActive = true
            },
            new Coupon
            {
                Code = "RABBENT20",
                Description = "20% off orders above 5000, maximum discount 1500.",
                DiscountType = DiscountType.Percentage,
                DiscountValue = 20,
                MinOrderAmount = 5000,
                MaxDiscountAmount = 1500,
                StartsAt = DateTime.UtcNow.AddDays(-1),
                ExpiresAt = DateTime.UtcNow.AddDays(30),
                UsageLimit = 200,
                IsActive = true
            });

        await db.SaveChangesAsync();
    }

    private static async Task SeedBannersAsync(AppDbContext db)
    {
        if (await db.Banners.AnyAsync())
        {
            return;
        }

        db.Banners.AddRange(
            new Banner
            {
                Title = "New Season Essentials",
                ImageUrl = "https://images.unsplash.com/photo-1445205170230-053b83016050?w=1600&q=80",
                LinkUrl = "/products",
                DisplayOrder = 1,
                IsActive = true
            },
            new Banner
            {
                Title = "Up To 30% Off Footwear",
                ImageUrl = "https://images.unsplash.com/photo-1460353581641-37baddab0fa2?w=1600&q=80",
                LinkUrl = "/products?category=footwear",
                DisplayOrder = 2,
                IsActive = true
            },
            new Banner
            {
                Title = "Everyday Accessories",
                ImageUrl = "https://images.unsplash.com/photo-1523170335258-f5ed11844a49?w=1600&q=80",
                LinkUrl = "/products?category=accessories",
                DisplayOrder = 3,
                IsActive = true
            });

        await db.SaveChangesAsync();
    }
}
