using Pantry.Api.Products;

namespace Pantry.Api.Tests.Infrastructure;

public class FakeOpenFoodFacts : IOpenFoodFactsClient
{
    public OffProduct? Result { get; set; }

    /// <summary>When set, answers each search with its own product.</summary>
    public Func<string, OffProduct?>? ByQuery { get; init; }
    public List<string> Queries { get; } = [];
    public Dictionary<string, OffProduct> ByBarcode { get; } = [];

    public Task<OffProduct?> FindByBarcodeAsync(string barcode, CancellationToken ct) =>
        Task.FromResult(ByBarcode.GetValueOrDefault(barcode));

    public Task<IReadOnlyList<OffProduct>> SearchAsync(string query, CancellationToken ct)
    {
        Queries.Add(query);
        var hit = ByQuery is null ? Result : ByQuery(query);
        return Task.FromResult<IReadOnlyList<OffProduct>>(hit is null ? [] : [hit]);
    }
}

public class FakeUsda : IUsdaClient
{
    public UsdaFood? Result { get; set; }

    public Task<IReadOnlyList<UsdaFood>> SearchGenericAsync(string query, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<UsdaFood>>(Result is null ? [] : [Result]);
}
