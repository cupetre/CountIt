using Microsoft.Extensions.Options;
using Pantry.Api.Claude;
using Pantry.Api.Common;
using Pantry.Api.Products;
using Pantry.Api.Receipts;
using Pantry.Api.Tests.Infrastructure;

namespace Pantry.Api.Tests.Receipts;

public class ReceiptParserTests
{
    [Fact]
    public async Task Parser_maps_fixture_to_parsed_receipt()
    {
        var parser = new ReceiptParser(new FakeClaudeClient(), Options.Create(new ClaudeOptions()));
        var receipt = await parser.ParseAsync([new ClaudeContent.Pdf([1])], default);

        Assert.Equal(("Lidl", 14.60m, 4), (receipt.Store, receipt.Total, receipt.Lines.Count));
        Assert.Equal((534m, Unit.G, FoodCategory.Poultry),
            (receipt.Lines[0].Quantity, receipt.Lines[0].Unit, receipt.Lines[0].Category));
        Assert.Equal(new Nutrition(63, 11, 4, 0.2m, 0, 4, 0.1m), receipt.Lines[1].EstPer100);
        Assert.Equal((800m, 3.58m), (receipt.Lines[1].Quantity, receipt.Lines[1].LineTotal));
        Assert.Equal(55m, receipt.Lines[2].GramsPerPiece);
    }
}

/// <summary>
/// Reads a real receipt with the real API. Needs Claude__ApiKey and RECEIPT_FILE (a jpg, png or pdf):
/// dotnet test api --filter Category=Live --logger "console;verbosity=detailed"
/// </summary>
public class LiveReceiptTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private sealed class LiveFactAttribute : FactAttribute
    {
        public LiveFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("Claude__ApiKey") is null or "" ||
                Environment.GetEnvironmentVariable("RECEIPT_FILE") is null or "")
                Skip = "Set Claude__ApiKey and RECEIPT_FILE to run.";
        }
    }

    [LiveFact, Trait("Category", "Live")]
    public async Task Reads_a_real_receipt()
    {
        var file = Environment.GetEnvironmentVariable("RECEIPT_FILE")!;
        var mediaType = Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf", ".png" => "image/png", _ => "image/jpeg",
        };
        var options = Options.Create(new ClaudeOptions { ApiKey = Environment.GetEnvironmentVariable("Claude__ApiKey")! });
        var http = new HttpClient { BaseAddress = new Uri("https://api.anthropic.com"), Timeout = TimeSpan.FromMinutes(5) };
        var parser = new ReceiptParser(new ClaudeClient(http, options), options);

        var receipt = await parser.ParseAsync(
            ReceiptImagePreparer.Prepare(await File.ReadAllBytesAsync(file), mediaType), default);

        output.WriteLine($"{receipt.Store} {receipt.PurchasedAt:u} {receipt.Total} €");
        foreach (var l in receipt.Lines)
            output.WriteLine($"{l.Confidence:0.00} {l.RawText} → {l.GuessNameLocal}, {l.Quantity} {l.Unit}, {l.LineTotal} €");
        Assert.NotEmpty(receipt.Lines);
    }
}
