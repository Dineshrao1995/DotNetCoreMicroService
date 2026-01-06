using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Product.Application;
using Product.Domain;

namespace Product.Infrastructure;

public sealed class ProductDbContext : DbContext
{
    public ProductDbContext(DbContextOptions<ProductDbContext> options) : base(options)
    {
    }

    public DbSet<ProductItem> Products => Set<ProductItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProductItem>(b =>
        {
            b.ToTable("Products");
            b.HasKey(x => x.Id);
            b.Property(x => x.Sku).HasMaxLength(64).IsRequired();
            b.HasIndex(x => x.Sku).IsUnique();
            b.Property(x => x.Name).HasMaxLength(256).IsRequired();
            b.Property(x => x.Price).HasColumnType("decimal(18,2)");
            b.Property(x => x.CreatedUtc).IsRequired();
        });
    }
}

public static class ProductInfrastructure
{
    public static IServiceCollection AddProductInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<ProductDbContext>(options =>
        {
            options.UseSqlServer(configuration.GetConnectionString("ProductDb"));
        });

        services.AddScoped<IProductRepository, EfProductRepository>();
        return services;
    }
}

internal sealed class EfProductRepository : IProductRepository
{
    private readonly ProductDbContext _db;

    public EfProductRepository(ProductDbContext db)
    {
        _db = db;
    }

    public async Task<ProductDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        return await _db.Products
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new ProductDto(p.Id, p.Sku, p.Name, p.Price, p.IsActive))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ProductDto>> GetAllAsync(CancellationToken cancellationToken)
    {
        return await _db.Products
            .AsNoTracking()
            .OrderBy(p => p.Name)
            .Select(p => new ProductDto(p.Id, p.Sku, p.Name, p.Price, p.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<ProductDto> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken)
    {
        var entity = new ProductItem(Guid.NewGuid(), request.Sku, request.Name, request.Price);
        _db.Products.Add(entity);
        await _db.SaveChangesAsync(cancellationToken);

        return new ProductDto(entity.Id, entity.Sku, entity.Name, entity.Price, entity.IsActive);
    }

    public async Task<ProductDto?> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken cancellationToken)
    {
        var entity = await _db.Products.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (entity is null)
        {
            return null;
        }

        entity.UpdateDetails(request.Name, request.Price, request.IsActive);
        await _db.SaveChangesAsync(cancellationToken);

        return new ProductDto(entity.Id, entity.Sku, entity.Name, entity.Price, entity.IsActive);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await _db.Products.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (entity is null)
        {
            return false;
        }

        _db.Products.Remove(entity);
        await _db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
