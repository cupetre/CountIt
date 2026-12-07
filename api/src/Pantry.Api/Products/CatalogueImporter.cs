using System.IO.Compression;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Data;

namespace Pantry.Api.Products;

/// <summary>
/// Copies the products we are likely to meet out of the Open Food Facts bulk file: sold in Slovenia, Croatia or
/// North Macedonia, sold at Lidl or Spar anywhere, or one of their own brands. Run it again to update.
/// </summary>
public partial class CatalogueImporter(PantryDbContext db)
{
    public const string Source = "https://static.openfoodfacts.org/data/en.openfoodfacts.org.products.csv.gz";
    private const int BatchSize = 1000;

    private static readonly string[] Countries = ["en:slovenia", "en:croatia", "en:north-macedonia"];

    private static readonly HashSet<string> ShopBrands =
    [
        "milbona", "pilos", "pikok", "dulano", "sondey", "solevita", "freeway", "snack-day", "crownfield", "alesto", "bellarom",
        "baresa", "combino", "freshona", "italiamo", "vemondo", "favorina", "mcennedy", "harvest-basket", "golden-sun", "nixe",
        "ocean-sea", "vitasia", "kania", "belbake", "tastino", "fin-carre", "chef-select", "saguaro", "gelatelli",
        "s-budget", "spar", "despar", "spar-natur-pur", "spar-premium", "spar-veggie",
    ];

    /// <summary>Streams the file from the web (or a local copy), so it never has to fit on disk.</summary>
    public async Task<int> ImportAsync(string source, Action<string>? progress, CancellationToken ct)
    {
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Pantry/1.0");
        await using var raw = source.StartsWith("http") ? await http.GetStreamAsync(source, ct) : File.OpenRead(source);
        await using var unzipped = new GZipStream(raw, CompressionMode.Decompress);
        using var reader = new StreamReader(unzipped);
        return await ImportAsync(reader, progress, ct);
    }

    public async Task<int> ImportAsync(TextReader reader, Action<string>? progress, CancellationToken ct)
    {
        var header = (await reader.ReadLineAsync(ct) ?? "").Split('\t');
        var columns = header.Select((name, i) => (name, i)).ToDictionary(c => c.name, c => c.i);
        var batch = new List<OffProduct>(BatchSize);
        int kept = 0, read = 0;

        while (await reader.ReadLineAsync(ct) is { } line)
        {
            if (++read % 250_000 == 0) progress?.Invoke($"{read:N0} products read, {kept + batch.Count:N0} kept");
            var cells = line.Split('\t');
            if (cells.Length != header.Length) continue;
            string? Field(string name) => columns.TryGetValue(name, out var i) ? cells[i] : null;

            if (!IsRelevant(Field) || OffMapping.Map(Field) is not { Per100: not null } product) continue;
            batch.Add(product);
            if (batch.Count < BatchSize) continue;
            kept += await SaveAsync(batch, ct);
            batch.Clear();
        }
        return kept + await SaveAsync(batch, ct);
    }

    private static bool IsRelevant(Func<string, string?> field) =>
        Countries.Any((field("countries_tags") ?? "").Split(',').Contains)
        || Shops().IsMatch(field("stores") ?? "")
        // Brand tags look like "xx:milbona".
        || (field("brands_tags") ?? "").Split(',').Any(tag => ShopBrands.Contains(tag[(tag.IndexOf(':') + 1)..]));

    private async Task<int> SaveAsync(List<OffProduct> batch, CancellationToken ct)
    {
        var products = batch.DistinctBy(p => p.Code).ToList();
        var codes = products.ConvertAll(p => p.Code);
        var known = await db.Products
            .Where(p => p.UserId == null && p.Source == NutritionSource.OpenFoodFacts && codes.Contains(p.ExternalId!))
            .ToDictionaryAsync(p => p.ExternalId!, ct);
        foreach (var hit in products)
        {
            if (known.TryGetValue(hit.Code, out var product))
            {
                // Someone fixed it in the app. Their numbers win.
                if (product.EditedAt is null) product.UpdateFrom(hit);
            }
            else db.Products.Add(SharedProducts.Create(hit, FoodCategory.Other));
        }
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return products.Count;
    }

    [GeneratedRegex(@"\b(lidl|\w*spar)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Shops();
}
