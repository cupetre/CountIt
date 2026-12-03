using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Products;
using Pantry.Api.Receipts;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Products;

public class ProductResolverTests : IAsyncLifetime
{
    private static readonly Nutrition Per100 = new(63, 11, 4, 0.2m, null, 4, 0.1m);
    private readonly ApiFactory _factory = new();
    private readonly FakeOpenFoodFacts _off = new();
    private readonly FakeUsda _usda = new();
    private IServiceScope _scope = null!;
    private Guid _userId;

    private IProductResolver Resolver => _scope.ServiceProvider.GetRequiredService<IProductResolver>();
    private PantryDbContext Db => _scope.ServiceProvider.GetRequiredService<PantryDbContext>();

    public async Task InitializeAsync()
    {
        _factory.Replace<IOpenFoodFactsClient>(_off);
        _factory.Replace<IUsdaClient>(_usda);
        await _factory.InitializeAsync();
        await _factory.CreateAuthedClientAsync();
        _scope = _factory.Services.CreateScope();
        _userId = await Db.Users.Select(u => u.Id).SingleAsync();
    }

    public Task DisposeAsync()
    {
        _scope.Dispose();
        return ((IAsyncLifetime)_factory).DisposeAsync();
    }

    private static ParsedLine Line(string raw = "SKYR NAT", FoodCategory category = FoodCategory.Dairy, double confidence = 0.9,
        string nameEn = "skyr plain") =>
        new(raw, 1, Unit.Pcs, 1.99m, true, "Skyr naravni", nameEn, category, 150, Per100, confidence);

    [Fact]
    public async Task Resolver_prefers_alias_and_autoaccepts()
    {
        var product = new Product
        {
            Name = "My skyr", Category = FoodCategory.Dairy, Per100 = Per100, Source = NutritionSource.Manual, UserId = _userId,
        };
        Db.Add(product);
        Db.Add(new ProductAlias { UserId = _userId, Store = "Lidl", RawFolded = "SKYR NAT", ProductId = product.Id });
        await Db.SaveChangesAsync();

        var match = await Resolver.ResolveAsync(_userId, "Lidl", Line(" skyr  nat ", confidence: 0.1), default);

        Assert.Equal(new ProductMatch(product.Id, MatchSource.Alias, true), match);
        Assert.Empty(_off.Queries);
    }

    [Theory]
    [InlineData(0.8, true)]
    [InlineData(0.79, false)]
    public async Task Resolver_autoaccepts_only_from_0_8_confidence(double confidence, bool accepted)
    {
        _off.Result = new OffProduct("111", "Skyr", "Milbona", Per100, 'A', 3);
        var match = await Resolver.ResolveAsync(_userId, "Lidl", Line(confidence: confidence), default);
        Assert.Equal(MatchSource.OpenFoodFacts, match.Source);
        Assert.Equal(accepted, match.AutoAccept);
    }

    [Fact]
    public async Task Resolver_falls_back_to_estimate_when_sources_return_null()
    {
        var match = await Resolver.ResolveAsync(_userId, "Lidl", Line(confidence: 1), default);
        var product = await Db.Products.SingleAsync(p => p.Id == match.ProductId);
        Assert.Equal(MatchSource.Estimate, match.Source);
        Assert.False(match.AutoAccept);
        Assert.Equal(Per100, product.Per100);
        Assert.Equal(_userId, product.UserId);
    }

    [Fact]
    public async Task Resolver_ignores_a_hit_that_is_a_different_food()
    {
        // What USDA really answers for "skyr plain".
        _usda.Result = new UsdaFood("555", "Croutons, plain", Per100);
        var match = await Resolver.ResolveAsync(_userId, "Lidl", Line(confidence: 1), default);
        Assert.Equal((MatchSource.Estimate, false), (match.Source, match.AutoAccept));
    }

    [Fact]
    public async Task Resolver_reuses_existing_product_by_external_id()
    {
        _off.Result = new OffProduct("222", "Skyr", null, Per100, null, null);
        var first = await Resolver.ResolveAsync(_userId, "Lidl", Line("SKYR A"), default);
        var second = await Resolver.ResolveAsync(_userId, "Spar", Line("SKYR B"), default);
        Assert.Equal(first.ProductId, second.ProductId);
        Assert.Equal(1, await Db.Products.CountAsync());
    }

    [Fact]
    public async Task Resolver_asks_usda_first_for_loose_food()
    {
        _off.Result = new OffProduct("333", "Banana chips", null, Per100, null, null);
        _usda.Result = new UsdaFood("444", "Bananas, raw", new(89, 1.1m, 23, 0.3m, 2.6m, 12, 0));
        var match = await Resolver.ResolveAsync(_userId, "Lidl", Line("BANANE", FoodCategory.Fruit, nameEn: "banana raw"), default);
        Assert.Equal(MatchSource.Usda, match.Source);
        Assert.Equal(150m, (await Db.Products.SingleAsync()).GramsPerPiece);
    }
}
