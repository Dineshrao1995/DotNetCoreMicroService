namespace Product.Domain;

public sealed class ProductItem
{
    public Guid Id { get; private set; }
    public string Sku { get; private set; } = default!;
    public string Name { get; private set; } = default!;
    public decimal Price { get; private set; }
    public bool IsActive { get; private set; }
    public DateTime CreatedUtc { get; private set; }

    private ProductItem()
    {
        // EF
    }

    public ProductItem(Guid id, string sku, string name, decimal price)
    {
        if (id == Guid.Empty) throw new ArgumentException("Id is required.", nameof(id));
        if (string.IsNullOrWhiteSpace(sku)) throw new ArgumentException("SKU is required.", nameof(sku));
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Name is required.", nameof(name));
        if (price <= 0) throw new ArgumentOutOfRangeException(nameof(price), "Price must be positive.");

        Id = id;
        Sku = sku.Trim();
        Name = name.Trim();
        Price = price;
        IsActive = true;
        CreatedUtc = DateTime.UtcNow;
    }

    public void UpdateDetails(string name, decimal price, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Name is required.", nameof(name));
        if (price <= 0) throw new ArgumentOutOfRangeException(nameof(price), "Price must be positive.");

        Name = name.Trim();
        Price = price;
        IsActive = isActive;
    }
}
