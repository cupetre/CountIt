using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Inventory;
using Pantry.Api.Products;
using Pantry.Api.Receipts;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Receipts;

public class ReceiptReviewTests : AppTest
{
    private Task<HttpResponseMessage> Commit(Guid id) => Client.PostAsync($"/api/receipts/{id}/commit", null);

    private Task<HttpResponseMessage> Edit(ReceiptResponse receipt, int line, object change) =>
        Client.PutAsJsonAsync($"/api/receipts/{receipt.Id}/lines/{receipt.Lines[line].Id}", change);

    [Fact]
    public async Task Commit_creates_items_only_for_food_lines()
    {
        var items = await StockUpAsync();

        Assert.Equal(["Chicken breast", "Skyr naravni", "Jajca M"], items.Select(i => i.Name));
        var chicken = items[0];
        Assert.Equal((534m, Unit.G, StorageLocation.Fridge), (chicken.QuantityLeft, chicken.Unit, chicken.Location));
        Assert.Equal(new DateOnly(2026, 12, 4), chicken.ExpiresOn); // bought on the 2nd, poultry keeps 2 days
        Assert.Equal(5.33m, await InDb(db => db.InventoryItems.Where(i => i.Id == chicken.Id).Select(i => i.Price).SingleAsync()));
    }

    [Fact]
    public async Task Commit_uses_label_expiry_over_estimate()
    {
        var receipt = await ScanAsync();
        (await Edit(receipt, 0, new { labelExpiry = "2026-12-09" })).EnsureSuccessStatusCode();
        (await Commit(receipt.Id)).EnsureSuccessStatusCode();

        var chicken = (await GetAsync<List<InventoryItemResponse>>("/api/inventory")).Single(i => i.Name == "Chicken breast");
        Assert.Equal((new DateOnly(2026, 12, 9), ExpirySource.Label), (chicken.ExpiresOn, chicken.ExpirySource));
    }

    [Fact]
    public async Task Commit_saves_alias_so_next_receipt_autoaccepts_same_raw_text()
    {
        MakeChickenUncertain();
        var first = await ScanAsync();
        (await Edit(first, 0, new { })).EnsureSuccessStatusCode();
        (await Commit(first.Id)).EnsureSuccessStatusCode();

        Claude.Json = Claude.Json.Replace("18:04", "19:30"); // another visit to the same store
        var second = await ScanAsync();

        Assert.Equal(ReceiptStatus.Ready, second.Status);
        Assert.Equal(MatchSource.Alias, second.Lines[0].MatchSource);
    }

    [Fact]
    public async Task Commit_rejected_while_unconfirmed_food_lines_exist()
    {
        MakeChickenUncertain();
        var receipt = await ScanAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await Commit(receipt.Id)).StatusCode);

        (await Edit(receipt, 0, new { isFood = false })).EnsureSuccessStatusCode();
        (await Commit(receipt.Id)).EnsureSuccessStatusCode();
        Assert.Equal(2, (await GetAsync<List<InventoryItemResponse>>("/api/inventory")).Count);
    }

    [Fact]
    public async Task Committing_twice_adds_items_once()
    {
        var receipt = await ScanAsync();
        var results = await Task.WhenAll(Commit(receipt.Id), Commit(receipt.Id));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], results.Select(r => r.StatusCode).Order());
        Assert.Equal(3, await InDb(db => db.InventoryItems.CountAsync()));
    }

    [Fact]
    public async Task Commit_deletes_image_when_configured()
    {
        var receipt = await ScanAsync();
        var path = await InDb(db => db.Receipts.Select(r => r.ImagePath).SingleAsync());
        Assert.NotEmpty(await Images.ReadAsync(path, default));
        (await Commit(receipt.Id)).EnsureSuccessStatusCode();
        await Assert.ThrowsAnyAsync<IOException>(() => Images.ReadAsync(path, default));
    }

    [Fact]
    public async Task Line_can_be_changed_to_a_searched_product()
    {
        var receipt = await ScanAsync();
        var found = await GetAsync<List<ProductResponse>>("/api/products/search?q=Puran&category=Poultry&online=true");
        (await Edit(receipt, 0, new { productId = found.Single().Id, quantity = 600, location = "Freezer" })).EnsureSuccessStatusCode();

        var line = (await GetAsync<ReceiptResponse>($"/api/receipts/{receipt.Id}")).Lines[0];
        Assert.Equal(("Puran", 600m, StorageLocation.Freezer), (line.ProductName, line.Quantity, line.Location));
    }

    [Fact]
    public async Task Search_lists_known_products_first_and_once()
    {
        await ScanAsync();
        var found = await GetAsync<List<ProductResponse>>("/api/products/search?q=skyr%20naravni");
        Assert.Equal("Skyr naravni", found[0].Name);
        Assert.Equal(found.Select(p => p.Id).Distinct().Count(), found.Count);
    }
}
