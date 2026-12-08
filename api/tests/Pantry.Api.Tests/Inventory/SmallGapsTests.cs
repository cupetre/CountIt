using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Inventory;
using Pantry.Api.Products;
using Pantry.Api.Receipts;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Inventory;

public class SmallGapsTests : AppTest
{
    private async Task<InventoryItemResponse> Chicken() =>
        (await StockUpAsync()).Single(i => i.Name == "Chicken breast"); // 534 g

    private async Task<ConsumeResult> Eat(Guid id, decimal quantity, string kind = "Eaten") =>
        (await (await Client.PostAsJsonAsync($"/api/inventory/{id}/consume", new { quantity, kind })).Content
            .ReadFromJsonAsync<ConsumeResult>(Json))!;

    private Task<InventoryItem> Item(Guid id) => InDb(db => db.InventoryItems.SingleAsync(i => i.Id == id));

    [Fact]
    public async Task Eating_can_be_undone()
    {
        var chicken = await Chicken();
        var eaten = await Eat(chicken.Id, 200);
        (await Client.DeleteAsync($"/api/inventory/eaten/{eaten.EventId}")).EnsureSuccessStatusCode();

        Assert.Equal((534m, InventoryStatus.Active), ((await Item(chicken.Id)).QuantityLeft, (await Item(chicken.Id)).Status));
        Assert.Equal(0, await InDb(db => db.ConsumptionEvents.CountAsync()));
    }

    [Fact]
    public async Task Undo_gives_back_only_what_was_really_there()
    {
        var chicken = await Chicken();
        var eaten = await Eat(chicken.Id, 900); // more than the 534 g left
        (await Client.DeleteAsync($"/api/inventory/eaten/{eaten.EventId}")).EnsureSuccessStatusCode();
        Assert.Equal((534m, InventoryStatus.Active), ((await Item(chicken.Id)).QuantityLeft, (await Item(chicken.Id)).Status));
    }

    [Fact]
    public async Task Throwing_out_can_be_undone()
    {
        var chicken = await Chicken();
        await Eat(chicken.Id, 100);
        var wasted = await Eat(chicken.Id, 434, "Wasted");
        (await Client.DeleteAsync($"/api/inventory/eaten/{wasted.EventId}")).EnsureSuccessStatusCode();
        Assert.Equal((434m, InventoryStatus.Active), ((await Item(chicken.Id)).QuantityLeft, (await Item(chicken.Id)).Status));
    }

    [Fact]
    public async Task Removing_an_item_takes_it_out_and_keeps_what_was_already_eaten()
    {
        var chicken = await Chicken();
        await Eat(chicken.Id, 200);
        Assert.Equal(HttpStatusCode.NoContent, (await Client.DeleteAsync($"/api/inventory/{chicken.Id}")).StatusCode);

        Assert.DoesNotContain(await GetAsync<List<InventoryItemResponse>>("/api/inventory"), i => i.Id == chicken.Id);
        Assert.Equal(0, await InDb(db => db.InventoryItems.CountAsync(i => i.Id == chicken.Id)));
        Assert.Equal(1, await InDb(db => db.FoodEntries.CountAsync()));
        Assert.Equal(HttpStatusCode.NotFound, (await Client.DeleteAsync($"/api/inventory/{chicken.Id}")).StatusCode);
    }

    [Fact]
    public async Task Someone_else_cannot_remove_your_item()
    {
        var chicken = await Chicken();
        var other = await InviteAsync("ana@example.com");
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/api/inventory/{chicken.Id}")).StatusCode);
        Assert.Equal(1, await InDb(db => db.InventoryItems.CountAsync(i => i.Id == chicken.Id)));
    }

    [Fact]
    public async Task Unknown_undo_is_not_found() =>
        Assert.Equal(HttpStatusCode.NotFound, (await Client.DeleteAsync($"/api/inventory/eaten/{Guid.NewGuid()}")).StatusCode);

    [Fact]
    public async Task Editing_a_shared_food_corrects_it_for_everyone_and_says_who()
    {
        var chicken = await Chicken();
        var res = await Client.PatchAsJsonAsync($"/api/inventory/{chicken.Id}/food", new
        {
            name = "Piščančji file", category = "Poultry", per100 = new { kcal = 110, proteinG = 23.5, carbsG = 0, fatG = 1.5 },
        });
        res.EnsureSuccessStatusCode();

        var detail = await GetAsync<InventoryDetailResponse>($"/api/inventory/{chicken.Id}");
        Assert.Equal((chicken.ProductId, "Piščančji file", 110m), (detail.Product.Id, detail.Product.Name, detail.Product.Per100!.Kcal));
        var product = await InDb(db => db.Products.SingleAsync(p => p.Id == chicken.ProductId));
        Assert.NotNull(product.EditedBy);
        Assert.Equal(Clock.UtcNow, product.EditedAt);
        // It stays the USDA product, so a later import still recognises it and leaves it alone.
        Assert.Equal(NutritionSource.Usda, product.Source);
    }

    [Fact]
    public async Task Only_the_owner_is_told_who_changed_a_shared_food()
    {
        var chicken = await Chicken();
        (await Client.PatchAsJsonAsync($"/api/inventory/{chicken.Id}/food", new
        {
            name = "Piščančji file", category = "Poultry", per100 = new { kcal = 110, proteinG = 23.5, carbsG = 0, fatG = 1.5 },
        })).EnsureSuccessStatusCode();
        var owner = await GetAsync<InventoryDetailResponse>($"/api/inventory/{chicken.Id}");
        Assert.Equal(ApiFactory.Email, owner.FoodEditedBy);

        ActAs(await InviteAsync("ana@example.com"));
        var hers = (await StockUpAsync()).First(i => i.ProductId == chicken.ProductId);
        Assert.DoesNotContain("@example.com", await Client.GetStringAsync($"/api/inventory/{hers.Id}"));
    }

    [Fact]
    public async Task Editing_your_own_food_changes_it_in_place()
    {
        (await Client.PostAsJsonAsync("/api/inventory", new { name = "Ajvar", quantity = 350 })).EnsureSuccessStatusCode();
        var ajvar = Assert.Single(await GetAsync<List<InventoryItemResponse>>("/api/inventory"));
        (await Client.PatchAsJsonAsync($"/api/inventory/{ajvar.Id}/food", new { name = "Domači ajvar" })).EnsureSuccessStatusCode();
        var detail = await GetAsync<InventoryDetailResponse>($"/api/inventory/{ajvar.Id}");
        Assert.Equal((ajvar.ProductId, "Domači ajvar"), (detail.Product.Id, detail.Product.Name));
    }

    [Fact]
    public async Task Edited_food_needs_a_name() =>
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Client.PatchAsJsonAsync($"/api/inventory/{(await Chicken()).Id}/food", new { name = " " })).StatusCode);

    [Fact]
    public async Task Receipt_can_be_deleted_and_its_food_stays()
    {
        var items = await StockUpAsync();
        var receipt = Assert.Single(await GetAsync<List<ReceiptSummary>>("/api/receipts"));
        (await Client.DeleteAsync($"/api/receipts/{receipt.Id}")).EnsureSuccessStatusCode();

        Assert.Empty(await GetAsync<List<ReceiptSummary>>("/api/receipts"));
        Assert.Equal(items.Count, (await GetAsync<List<InventoryItemResponse>>("/api/inventory")).Count);
    }

    [Fact]
    public async Task Unread_receipt_can_be_deleted_with_its_picture()
    {
        var receipt = await ScanAsync();
        var path = await InDb(db => db.Receipts.Select(r => r.ImagePath).SingleAsync());
        (await Client.DeleteAsync($"/api/receipts/{receipt.Id}")).EnsureSuccessStatusCode();
        await Assert.ThrowsAnyAsync<IOException>(() => Images.ReadAsync(path, default));
        Assert.Equal(0, await InDb(db => db.ReceiptLines.CountAsync()));
    }
}
