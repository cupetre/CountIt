using Pantry.Api.Products;

namespace Pantry.Api.Tests.Infrastructure;

public class FakeOpenFoodFacts : IOpenFoodFactsClient
{
    public OffProduct? Result { get; set; }

    /// <summary>When set, answers each search with its own product.</summary>
    public Func<string, OffProduct?>? ByQuery { get; init; }
    public List<string> Queries { get; } = [];

    public Task<OffProduct?> SearchBestAsync(string query, CancellationToken ct)
    {
        Queries.Add(query);
        return Task.FromResult(ByQuery is null ? Result : ByQuery(query));
    }

    public async Task<IReadOnlyList<OffProduct>> SearchAsync(string query, CancellationToken ct) =>
        await SearchBestAsync(query, ct) is { } p ? [p] : [];
}

public class FakeUsda : IUsdaClient
{
    public UsdaFood? Result { get; set; }

    public Task<UsdaFood?> SearchGenericAsync(string query, CancellationToken ct) => Task.FromResult(Result);
}
