namespace Product.Application;

public sealed record ProductDto(Guid Id, string Sku, string Name, decimal Price, bool IsActive);

public sealed record CreateProductRequest(string Sku, string Name, decimal Price);

public sealed record UpdateProductRequest(string Name, decimal Price, bool IsActive);

public interface IProductRepository
{
    Task<ProductDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProductDto>> GetAllAsync(CancellationToken cancellationToken);
    Task<ProductDto> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken);
    Task<ProductDto?> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
