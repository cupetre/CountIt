using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Inventory;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Inventory;

public class InventoryTests : AppTest
{
    private InventoryItemResponse _chicken = null!, _skyr = null!;

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        var items = await StockUpAsync();
        _chicken = items.Single(i => i.Name == "Chicken breast"); // 534 g, expires 4 Dec
        _skyr = items.Single(i => i.Name == "Skyr naravni");      // 800 g, expires 12 Dec
    }

    private Task<HttpResponseMessage> Consume(Guid id, decimal quantity, string kind = "Eaten") =>
        Client.PostAsJsonAsync($"/api/inventory/{id}/consume", new { quantity, kind });

    private async Task<InventoryItem> Patch(Guid id, object change)
    {
        (await Client.PatchAsJsonAsync($"/api/inventory/{id}", change)).EnsureSuccessStatusCode();
        return await InDb(db => db.InventoryItems.SingleAsync(i => i.Id == id));
    }

    [Fact]
    public async Task Consume_partial_reduces_quantity()
    {
        var result = await (await Consume(_chicken.Id, 200)).Content.ReadFromJsonAsync<ConsumeResult>(Json);
        Assert.Equal((334m, InventoryStatus.Active), (result!.QuantityLeft, result.Status));
    }

    [Fact]
    public async Task Consume_more_than_left_clamps_to_zero_and_finishes_item()
    {
        await Consume(_chicken.Id, 334);
        var result = await (await Consume(_chicken.Id, 300)).Content.ReadFromJsonAsync<ConsumeResult>(Json);
        Assert.Equal((0m, InventoryStatus.Finished), (result!.QuantityLeft, result.Status));
        Assert.Equal(300m, await InDb(db => db.ConsumptionEvents.Where(e => e.Id == result.EventId).Select(e => e.Quantity).SingleAsync()));
    }

    [Fact]
    public async Task Finished_item_cannot_be_eaten_again()
    {
        await Consume(_chicken.Id, 534);
        Assert.Equal(HttpStatusCode.Conflict, (await Consume(_chicken.Id, 534)).StatusCode);
    }

    [Fact]
    public async Task Zero_or_negative_quantity_is_rejected() =>
        Assert.Equal(HttpStatusCode.BadRequest, (await Consume(_chicken.Id, -5)).StatusCode);

    [Fact]
    public async Task Waste_sets_status_wasted()
    {
        var result = await (await Consume(_chicken.Id, 534, "Wasted")).Content.ReadFromJsonAsync<ConsumeResult>(Json);
        Assert.Equal((0m, InventoryStatus.Wasted), (result!.QuantityLeft, result.Status));
    }

    [Fact]
    public async Task Opening_dairy_shortens_expiry_to_today_plus_4()
    {
        var item = await Patch(_skyr.Id, new { opened = true });
        Assert.Equal((Clock.Today, Clock.Today.AddDays(4)), (item.OpenedOn, item.ExpiresOn));
    }

    [Fact]
    public async Task Opening_never_extends_expiry()
    {
        Clock.UtcNow = Clock.UtcNow.AddDays(8); // 10 Dec, two days before it expires
        Assert.Equal(new DateOnly(2026, 12, 12), (await Patch(_skyr.Id, new { opened = true })).ExpiresOn);
    }

    [Fact]
    public async Task Opening_an_item_with_a_distant_label_date_still_shortens_it()
    {
        await Patch(_skyr.Id, new { labelExpiry = "2027-05-01" });
        Assert.Equal(Clock.Today.AddDays(4), (await Patch(_skyr.Id, new { opened = true })).ExpiresOn);
    }

    [Fact]
    public async Task Moving_meat_to_freezer_extends_expiry_even_with_a_label_date()
    {
        await Patch(_chicken.Id, new { labelExpiry = "2026-12-03" });
        Assert.Equal(Clock.Today.AddDays(120), (await Patch(_chicken.Id, new { location = "Freezer" })).ExpiresOn);
    }

    [Fact]
    public async Task Thawed_meat_expires_soon_again()
    {
        await Patch(_chicken.Id, new { location = "Freezer" });
        Clock.UtcNow = Clock.UtcNow.AddDays(30);
        Assert.Equal(Clock.Today.AddDays(2), (await Patch(_chicken.Id, new { location = "Fridge" })).ExpiresOn);
    }

    [Fact]
    public async Task Gone_finishes_item_without_logging_food()
    {
        Assert.Equal(InventoryStatus.Finished, (await Patch(_skyr.Id, new { quantityLeft = 0 })).Status);
        Assert.Equal(0, await InDb(db => db.ConsumptionEvents.CountAsync()));
    }

    [Fact]
    public async Task Inventory_list_sorted_by_days_left()
    {
        var items = await GetAsync<List<InventoryItemResponse>>("/api/inventory?location=Fridge");
        Assert.Equal([2, 10, 28], items.Select(i => i.DaysLeft));
    }

    [Fact]
    public async Task Use_soon_lists_only_items_about_to_expire() =>
        Assert.Equal("Chicken breast", Assert.Single(await GetAsync<List<InventoryItemResponse>>("/api/inventory/use-soon?days=3")).Name);

    [Fact]
    public async Task Detail_shows_price_history_protein_and_rating()
    {
        (await Client.PutAsJsonAsync($"/api/products/{_chicken.ProductId}/rating", new { rating = 4 })).EnsureSuccessStatusCode();
        var detail = await GetAsync<InventoryDetailResponse>($"/api/inventory/{_chicken.Id}");

        Assert.Equal(("Lidl", 5.33m), (detail.Purchases.Single().Store, detail.Purchases.Single().Price));
        Assert.Equal(122.8m, decimal.Round(detail.PerPack.ProteinG, 1));   // 534 g at 23 g per 100 g
        Assert.Equal(23.0m, detail.ProteinPerEuro);
        Assert.Equal(4, detail.Rating);
    }

    [Fact]
    public async Task Food_can_be_added_by_hand()
    {
        var res = await Client.PostAsJsonAsync("/api/inventory",
            new { productId = _skyr.ProductId, quantity = 150, unit = "G", location = "Fridge" });
        res.EnsureSuccessStatusCode();
        Assert.Equal(4, (await GetAsync<List<InventoryItemResponse>>("/api/inventory")).Count);
    }
}
