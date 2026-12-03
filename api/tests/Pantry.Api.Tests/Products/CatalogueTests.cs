using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Inventory;
using Pantry.Api.Products;
using Pantry.Api.Receipts;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Products;

public class CatalogueTests : AppTest
{
    private const string Header =
        "code\tproduct_name\tquantity\tbrands\tbrands_tags\tcategories_tags\tstores\tcountries_tags\tnutriscore_grade\tnova_group\t" +
        "product_quantity\tenergy-kcal_100g\tfat_100g\tcarbohydrates_100g\tsugars_100g\tfiber_100g\tproteins_100g\tsalt_100g";

    private static string Row(string code, string name, string brandTags = "", string categories = "", string stores = "",
        string countries = "en:slovenia", string quantity = "400 g", string size = "400", string kcal = "63") =>
        $"{code}\t{name}\t{quantity}\tMilbona\t{brandTags}\t{categories}\t{stores}\t{countries}\ta\t1\t{size}\t{kcal}\t0.2\t4\t4\t\t11\t0.1";

    private Task<int> Import(params string[] rows) => InDb(db =>
        new CatalogueImporter(db).ImportAsync(new StringReader(string.Join('\n', [Header, .. rows])), null, default));

    private Task<HttpResponseMessage> Scan(string barcode) => Client.GetAsync($"/api/products/barcode/{barcode}");

    [Fact]
    public async Task Import_keeps_local_and_lidl_or_spar_products()
    {
        var kept = await Import(
            Row("4000000000010", "From Slovenia"),
            Row("4000000000027", "Sold at Lidl", stores: "Lidl,Aldi", countries: "en:france"),
            Row("4000000000034", "Spar shop", stores: "Interspar", countries: "en:austria"),
            Row("4000000000041", "Lidl brand", brandTags: "xx:milbona", countries: "en:germany"),
            Row("4000000000058", "Elsewhere", stores: "Sparkasse Markt", countries: "en:japan"),
            Row("4000000000065", "No nutrition", kcal: ""),
            Row("4000000000072", ""));
        Assert.Equal(4, kept);
        Assert.Equal(4, await InDb(db => db.Products.CountAsync()));
    }

    [Fact]
    public async Task Importing_again_updates_instead_of_duplicating()
    {
        await Import(Row("4000000000010", "Old name"));
        await Import(Row("4000000000010", "New name"));
        Assert.Equal("New name", await InDb(db => db.Products.Select(p => p.Name).SingleAsync()));
    }

    [Fact]
    public async Task Scanned_barcode_brings_name_size_kind_and_nutrition()
    {
        await Import(Row("4000000000010", "Skyr", categories: "en:dairies,en:yogurts"));
        var product = await GetAsync<ProductResponse>("/api/products/barcode/4000000000010");
        Assert.Equal(("Skyr", 400m, Unit.G, FoodCategory.Dairy, 63m),
            (product.Name, product.PackAmount, product.PackUnit, product.Category, product.Per100!.Kcal));
    }

    [Fact]
    public async Task Drinks_come_in_millilitres()
    {
        await Import(Row("4000000000010", "Juice", quantity: "1,5 l", size: "1500"));
        Assert.Equal(Unit.Ml, (await GetAsync<ProductResponse>("/api/products/barcode/4000000000010")).PackUnit);
    }

    [Fact]
    public async Task American_12_digit_code_finds_the_13_digit_product()
    {
        await Import(Row("0021130501366", "Peas"));
        Assert.Equal(HttpStatusCode.OK, (await Scan("021130501366")).StatusCode);
    }

    [Fact]
    public async Task Barcode_missing_from_the_catalogue_is_looked_up_online_once()
    {
        Off.ByBarcode["4000000000089"] = new OffProduct("4000000000089", "Rare cheese", null, null, null, null);
        Assert.Equal("Rare cheese", (await GetAsync<ProductResponse>("/api/products/barcode/4000000000089")).Name);
        Off.ByBarcode.Clear();
        Assert.Equal(HttpStatusCode.OK, (await Scan("4000000000089")).StatusCode);
    }

    [Fact]
    public async Task Unknown_barcode_is_remembered_once_you_name_it()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Scan("4000000000096")).StatusCode);
        var res = await Client.PostAsJsonAsync("/api/inventory", new { name = "Domači ajvar", quantity = 350, barcode = "4000000000096" });
        res.EnsureSuccessStatusCode();
        Assert.Equal("Domači ajvar", (await GetAsync<ProductResponse>("/api/products/barcode/4000000000096")).Name);
    }

    [Fact]
    public async Task Nonsense_barcode_is_not_found() => Assert.Equal(HttpStatusCode.NotFound, (await Scan("abc")).StatusCode);

    [Fact]
    public async Task Picked_product_is_added_as_it_is()
    {
        await Import(Row("4000000000010", "Skyr", categories: "en:dairies"));
        var skyr = await GetAsync<ProductResponse>("/api/products/barcode/4000000000010");
        (await Client.PostAsJsonAsync("/api/inventory", new { productId = skyr.Id, quantity = 400 })).EnsureSuccessStatusCode();
        var item = Assert.Single(await GetAsync<List<InventoryItemResponse>>("/api/inventory"));
        Assert.Equal((skyr.Id, 10), (item.ProductId, item.DaysLeft));
    }

    [Fact]
    public async Task Typed_name_does_not_silently_pick_a_stranger_from_the_catalogue()
    {
        await Import(Row("4000000000010", "Ajvar"));
        (await Client.PostAsJsonAsync("/api/inventory", new { name = "Ajvar", quantity = 350 })).EnsureSuccessStatusCode();
        Assert.Null(Assert.Single(await GetAsync<List<InventoryItemResponse>>("/api/inventory")).ProteinPer100Kcal);
    }

    [Fact]
    public async Task Search_ignores_accents_and_word_order_and_stays_offline()
    {
        await Import(Row("4000000000010", "Šunka pizza"), Row("4000000000027", "Rižota"));
        var found = await GetAsync<List<ProductResponse>>("/api/products/search?q=pizza%20sun");
        Assert.Equal("Šunka pizza", Assert.Single(found).Name);
        Assert.Empty(Off.Queries);
    }

    [Fact]
    public async Task Receipt_teaches_the_catalogue_what_kind_of_food_it_is()
    {
        await Import(Row("4000000000010", "Skyr naravni"));
        var receipt = await ScanAsync();
        Assert.Equal("Skyr naravni", receipt.Lines[1].ProductName);
        Assert.Equal(FoodCategory.Dairy, (await GetAsync<ProductResponse>("/api/products/barcode/4000000000010")).Category);
        Assert.DoesNotContain("Skyr naravni", Off.Queries);
    }

    [Fact]
    public async Task Receipt_lines_match_the_catalogue_without_going_online()
    {
        await Import(Row("4000000000010", "Skyr naravni 0,2%", categories: "en:dairies"), Row("4000000000027", "Skyr naravni bar", categories: "en:snacks"));
        var receipt = await ScanAsync();
        Assert.Equal((MatchSource.OpenFoodFacts, "Skyr naravni 0,2%"), (receipt.Lines[1].MatchSource, receipt.Lines[1].ProductName));
        Assert.DoesNotContain("Skyr naravni", Off.Queries);
    }
}

public class OffCategoriesTests
{
    [Theory]
    [InlineData("en:plant-based-foods,en:frozen-foods,en:frozen-vegetables", FoodCategory.FrozenFood)]
    [InlineData("en:seafood,en:fishes,en:canned-foods,en:canned-fishes", FoodCategory.Canned)]
    [InlineData("en:meats,en:poultries,en:chickens", FoodCategory.Poultry)]
    [InlineData("en:dairies,en:cheeses", FoodCategory.Cheese)]
    [InlineData("en:snacks,en:sweet-snacks", FoodCategory.Snacks)]
    [InlineData("en:undefined", FoodCategory.Other)]
    public void Kind_of_food_comes_from_the_tags(string tags, FoodCategory expected) =>
        Assert.Equal(expected, OffCategories.Map(tags.Split(',')));
}
