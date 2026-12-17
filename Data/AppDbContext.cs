using Microsoft.EntityFrameworkCore;
using Rabbent.Api.Helpers;
using Rabbent.Api.Models;

namespace Rabbent.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
    public DbSet<Inventory> Inventories => Set<Inventory>();
    public DbSet<Address> Addresses => Set<Address>();
    public DbSet<DeliveryLocation> DeliveryLocations => Set<DeliveryLocation>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<WishlistItem> WishlistItems => Set<WishlistItem>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<Banner> Banners => Set<Banner>();
    public DbSet<PaymentSetting> PaymentSettings => Set<PaymentSetting>();
    public DbSet<OrderPaymentAudit> OrderPaymentAudits => Set<OrderPaymentAudit>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(x => x.Email).IsUnique();
            entity.Property(x => x.Email).IsRequired();
            entity.Property(x => x.FullName).IsRequired();
            entity.Property(x => x.Role).IsRequired();
        });

        modelBuilder.Entity<Category>(entity =>
        {
            entity.Property(x => x.Name).IsRequired();
            entity.HasIndex(x => x.Name).IsUnique();
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.Property(x => x.Name).IsRequired();
            entity.Property(x => x.Price).HasPrecision(18, 2);
            entity.Property(x => x.DiscountPrice).HasPrecision(18, 2);
            entity.HasOne(x => x.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(x => x.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.ToTable(t => t.HasCheckConstraint("CK_Product_Price", "[Price] >= 0 AND ([DiscountPrice] IS NULL OR ([DiscountPrice] >= 0 AND [DiscountPrice] <= [Price]))"));
        });

        modelBuilder.Entity<ProductImage>(entity =>
        {
            entity.Property(x => x.Url).IsRequired();
            entity.HasIndex(x => x.Url);
            entity.HasOne(x => x.Product)
                .WithMany(p => p.Images)
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProductVariant>(entity =>
        {
            entity.HasIndex(x => x.Sku).IsUnique();
            entity.Property(x => x.Sku).IsRequired();
            entity.HasOne(x => x.Product)
                .WithMany(p => p.Variants)
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Inventory>(entity =>
        {
            entity.HasIndex(x => x.ProductVariantId).IsUnique();
            entity.HasOne(x => x.ProductVariant)
                .WithOne(v => v.Inventory)
                .HasForeignKey<Inventory>(x => x.ProductVariantId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.ToTable(t => t.HasCheckConstraint("CK_Inventory_Quantity", "[Quantity] >= 0"));
        });

        modelBuilder.Entity<Address>(entity =>
        {
            entity.HasOne(x => x.User)
                .WithMany(u => u.Addresses)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.HasIndex(x => x.OrderNumber).IsUnique();
            entity.HasIndex(x => x.PaymentReference);
            entity.HasIndex(x => x.PaymentReferenceKey)
                .IsUnique()
                .HasDatabaseName(PaymentRules.ReferenceIndexName)
                .HasFilter("[PaymentReferenceKey] IS NOT NULL");
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.PaymentStatus).HasMaxLength(30);
            entity.Property(x => x.Subtotal).HasPrecision(18, 2);
            entity.Property(x => x.DeliveryFee).HasPrecision(18, 2);
            entity.Property(x => x.DiscountAmount).HasPrecision(18, 2);
            entity.Property(x => x.TotalAmount).HasPrecision(18, 2);

            entity.HasOne(x => x.User)
                .WithMany(u => u.Orders)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.NoAction);

            entity.HasOne(x => x.Address)
                .WithMany(a => a.Orders)
                .HasForeignKey(x => x.AddressId)
                .OnDelete(DeleteBehavior.NoAction);

            entity.HasOne(x => x.DeliveryLocation)
                .WithMany(d => d.Orders)
                .HasForeignKey(x => x.DeliveryLocationId)
                .OnDelete(DeleteBehavior.NoAction);

            entity.HasOne(x => x.Coupon)
                .WithMany(c => c.Orders)
                .HasForeignKey(x => x.CouponId)
                .OnDelete(DeleteBehavior.NoAction);

            entity.HasOne(x => x.PaymentVerifiedByUser)
                .WithMany()
                .HasForeignKey(x => x.PaymentVerifiedByUserId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<PaymentSetting>(entity =>
        {
            entity.HasIndex(x => x.PaymentMethod).IsUnique();
            entity.Property(x => x.PaymentMethod).IsRequired();
        });

        modelBuilder.Entity<OrderPaymentAudit>(entity =>
        {
            entity.HasOne(x => x.Order)
                .WithMany()
                .HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.ActorUser)
                .WithMany()
                .HasForeignKey(x => x.ActorUserId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<OrderItem>(entity =>
        {
            entity.Property(x => x.UnitPrice).HasPrecision(18, 2);
            entity.Property(x => x.LineTotal).HasPrecision(18, 2);

            entity.HasOne(x => x.Order)
                .WithMany(o => o.Items)
                .HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Product)
                .WithMany()
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.NoAction);

            entity.HasOne(x => x.ProductVariant)
                .WithMany(v => v.OrderItems)
                .HasForeignKey(x => x.ProductVariantId)
                .OnDelete(DeleteBehavior.NoAction);
        });

        modelBuilder.Entity<CartItem>(entity =>
        {
            entity.HasIndex(x => new { x.UserId, x.ProductVariantId }).IsUnique();
            entity.HasOne(x => x.User)
                .WithMany(u => u.CartItems)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.ProductVariant)
                .WithMany(v => v.CartItems)
                .HasForeignKey(x => x.ProductVariantId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.ToTable(t => t.HasCheckConstraint("CK_CartItem_Quantity", "[Quantity] > 0"));
        });

        modelBuilder.Entity<WishlistItem>(entity =>
        {
            entity.HasIndex(x => new { x.UserId, x.ProductId }).IsUnique();
            entity.HasOne(x => x.User)
                .WithMany(u => u.WishlistItems)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Product)
                .WithMany()
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Review>(entity =>
        {
            entity.HasIndex(x => new { x.UserId, x.ProductId }).IsUnique();
            entity.HasOne(x => x.User)
                .WithMany(u => u.Reviews)
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Product)
                .WithMany(p => p.Reviews)
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.ToTable(t => t.HasCheckConstraint("CK_Review_Rating", "[Rating] >= 1 AND [Rating] <= 5"));
        });

        modelBuilder.Entity<Coupon>(entity =>
        {
            entity.HasIndex(x => x.Code).IsUnique();
            entity.Property(x => x.Code).IsRequired();
            entity.Property(x => x.DiscountType).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.DiscountValue).HasPrecision(18, 2);
            entity.Property(x => x.MinOrderAmount).HasPrecision(18, 2);
            entity.Property(x => x.MaxDiscountAmount).HasPrecision(18, 2);
            entity.ToTable(t => t.HasCheckConstraint("CK_Coupon_Value", "[DiscountValue] > 0 AND [MinOrderAmount] >= 0"));
        });

        modelBuilder.Entity<DeliveryLocation>(entity =>
        {
            entity.Property(x => x.DeliveryFee).HasPrecision(18, 2);
            entity.ToTable(t => t.HasCheckConstraint("CK_DeliveryLocation_Fee", "[DeliveryFee] >= 0"));
        });

        modelBuilder.Entity<Banner>(entity =>
        {
            entity.Property(x => x.Title).IsRequired();
            entity.Property(x => x.ImageUrl).IsRequired();
        });
    }
}
