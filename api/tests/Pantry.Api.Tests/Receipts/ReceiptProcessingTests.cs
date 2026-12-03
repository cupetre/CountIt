using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Claude;
using Pantry.Api.Inventory;
using Pantry.Api.Products;
using Pantry.Api.Receipts;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Receipts;

public class ReceiptProcessingTests : AppTest
{
    [Fact]
    public async Task All_autoaccepted_lines_make_receipt_ready()
    {
        var receipt = await ScanAsync();

        Assert.Equal(ReceiptStatus.Ready, receipt.Status);
        Assert.Equal("Lidl", receipt.Store);
        Assert.Equal(["PIŠČ.FILE", "SKYR NAT 400G", "JAJCA M10", "VREČKA"], receipt.Lines.Select(l => l.RawText));
        Assert.All(receipt.Lines, l => Assert.True(l.Confirmed));
        Assert.Equal((MatchSource.Usda, StorageLocation.Fridge, "Chicken breast"),
            (receipt.Lines[0].MatchSource, receipt.Lines[0].Location, receipt.Lines[0].ProductName));
        Assert.Null(receipt.Lines[3].ProductId); // the shopping bag
    }

    [Fact]
    public async Task Text_read_by_the_phone_is_used_without_claude()
    {
        Claude.Error = new ClaudeRequestException("Claude must not be asked.");
        await InDb(async db => { await PlainFoods.SeedAsync(db, default); return 0; });

        var receipt = await ScanAsync(ReceiptTextReaderTests.Lidl);

        Assert.Equal((ReceiptStatus.NeedsReview, "Lidl", 12.15m), (receipt.Status, receipt.Store, receipt.Total));
        var lettuce = receipt.Lines.Single(l => l.RawText == "SOLATA LEDENKA");
        Assert.Equal(("Iceberg lettuce", true), (lettuce.ProductName, lettuce.Confirmed));
        var chicken = receipt.Lines.Single(l => l.RawText == "PIŠČ. MESO IK");
        Assert.Equal(("Pišč. meso ik", false), (chicken.ProductName, chicken.Confirmed)); // unknown, so it asks
        Assert.Empty(Off.Queries);
        Assert.Null(await InDb(db => db.Receipts.Select(r => r.Text).SingleAsync())); // holds card details, so it isn't kept
    }

    [Fact]
    public async Task With_a_key_claude_reads_first_because_it_knows_the_abbreviations()
    {
        ClaudeSettings.ApiKey = "key";
        Assert.Equal(14.60m, (await ScanAsync(ReceiptTextReaderTests.Lidl)).Total);
    }

    [Fact]
    public async Task When_claude_is_down_the_text_still_gets_read()
    {
        ClaudeSettings.ApiKey = "key";
        Claude.Error = new ClaudeUnavailableException("busy");
        Assert.Equal(12.15m, (await ScanAsync(ReceiptTextReaderTests.Lidl)).Total);
    }

    [Fact]
    public async Task Text_that_does_not_add_up_goes_to_claude()
    {
        var receipt = await ScanAsync("Blurry photo SKUPAJ 3,00");
        Assert.Equal(("Lidl", 14.60m), (receipt.Store, receipt.Total)); // Claude's fixture receipt
    }

    [Fact]
    public async Task One_low_confidence_line_makes_receipt_needs_review()
    {
        MakeChickenUncertain();
        var receipt = await ScanAsync();
        Assert.Equal(ReceiptStatus.NeedsReview, receipt.Status);
        Assert.Equal("PIŠČ.FILE", Assert.Single(receipt.Lines, l => !l.Confirmed).RawText);
    }

    [Fact]
    public async Task Same_file_twice_returns_409_with_existing_id()
    {
        var first = await (await UploadAsync([9, 9])).Content.ReadFromJsonAsync<UploadResponse>(Json);
        var second = await UploadAsync([9, 9]);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(first!.Id, (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("existingId").GetGuid());
    }

    [Fact]
    public async Task Same_store_time_total_is_marked_duplicate()
    {
        await ScanAsync();
        var second = await ScanAsync();
        Assert.Equal(ReceiptStatus.Duplicate, second.Status);
        Assert.Empty(second.Lines);
    }

    [Fact]
    public async Task Second_photo_of_a_receipt_still_in_review_is_marked_duplicate()
    {
        MakeChickenUncertain();
        await ScanAsync();
        Assert.Equal(ReceiptStatus.Duplicate, (await ScanAsync()).Status);
    }

    [Fact]
    public async Task Claude_unavailable_sets_parse_failed_and_retry_requeues()
    {
        Claude.Error = new ClaudeUnavailableException("busy");
        var receipt = await ScanAsync();
        Assert.Equal(ReceiptStatus.ParseFailed, receipt.Status);
        Assert.NotNull(receipt.Error);

        Claude.Error = null;
        (await Client.PostAsync($"/api/receipts/{receipt.Id}/retry", null)).EnsureSuccessStatusCode();
        receipt = await WaitUntilReadAsync(receipt.Id);
        Assert.Equal(ReceiptStatus.Ready, receipt.Status);
        Assert.Null(receipt.Error);
        Assert.Equal(HttpStatusCode.Conflict, (await Client.PostAsync($"/api/receipts/{receipt.Id}/retry", null)).StatusCode);
    }

    [Fact]
    public async Task Unexpected_error_fails_that_receipt_and_the_next_one_still_works()
    {
        Claude.Error = new InvalidOperationException("boom");
        Assert.Equal(ReceiptStatus.ParseFailed, (await ScanAsync()).Status);
        Claude.Error = null;
        Assert.Equal(ReceiptStatus.Ready, (await ScanAsync()).Status);
    }

    [Fact]
    public async Task Uploading_a_failed_receipt_again_reads_it_again()
    {
        Claude.Error = new ClaudeRequestException("no key");
        var first = await (await UploadAsync([7, 7])).Content.ReadFromJsonAsync<UploadResponse>(Json);
        Assert.Equal(ReceiptStatus.ParseFailed, (await WaitUntilReadAsync(first!.Id)).Status);

        var second = await UploadAsync([7, 7], ReceiptTextReaderTests.Lidl);
        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        Assert.Equal(first.Id, (await second.Content.ReadFromJsonAsync<UploadResponse>(Json))!.Id);
        Assert.Equal(12.15m, (await WaitUntilReadAsync(first.Id)).Total);
    }

    [Fact]
    public async Task Unsupported_file_is_rejected()
    {
        var file = new ByteArrayContent([1]);
        file.Headers.ContentType = new("text/html");
        var res = await Client.PostAsync("/api/receipts", new MultipartFormDataContent { { file, "file", "x.html" } });
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, res.StatusCode);
    }

    [Fact]
    public async Task Receipts_can_be_listed_by_status()
    {
        var receipt = await ScanAsync();
        Assert.Equal(receipt.Id, Assert.Single(await GetAsync<List<ReceiptSummary>>("/api/receipts?status=Ready")).Id);
        Assert.Empty(await GetAsync<List<ReceiptSummary>>("/api/receipts?status=Committed"));
    }
}
