using Pantry.Api.Common;
using Pantry.Api.Products;
using Pantry.Api.Receipts;

namespace Pantry.Api.Tests.Receipts;

public class ReceiptTextReaderTests
{
    // The layout of a Lidl Plus receipt, as the phone reads it. Products are made up.
    public const string Lidl = """
        Splača se.
        Lidl Slovenija d.o.o. k.d.
        ID DDV: SI00000000
        Artikel          Količina/Cena       EUR
        SOLATA LEDENKA         1x           1,50 A
        SKYR S SAD             1x           0,70 A
        SKYR S SAD             1x           0,70 A
        SVEŽA JAJCA IZ HL      1x           2,20A
        TRAJNO MLEKO 3,5%      1x           0,90 A
        TUNA V SONČ. OLJU      2x   1,20    2,40 A
        PIŠČ. MESO IK          1x           5,00 A
        Lidl Plus popust              -1,50
        NAKUP. VREČKA PAP.     1x           0,25 B
        Za plačilo:                        12,15
        Kartica                            12,15
        24.11.26 20:17
        """;

    private static ParsedLine Line(string start) => ReceiptTextReader.Read(Lidl)!.Lines.Single(l => l.RawText.StartsWith(start));

    [Fact]
    public void Reads_store_time_total_and_every_product()
    {
        var receipt = ReceiptTextReader.Read(Lidl)!;
        Assert.Equal(("Lidl", 12.15m), (receipt.Store, receipt.Total));
        Assert.Equal(new DateTimeOffset(2026, 11, 24, 19, 17, 0, TimeSpan.Zero), receipt.PurchasedAt);
        Assert.Equal(7, receipt.Lines.Count); // the two skyrs are one line, the discount is none
    }

    [Fact]
    public void Same_product_twice_is_added_up() =>
        Assert.Equal((2m, 1.40m), (Line("SKYR").Quantity, Line("SKYR").LineTotal));

    [Fact]
    public void Discount_lowers_the_product_above() => Assert.Equal(3.50m, Line("PIŠČ").LineTotal);

    [Theory]
    [InlineData("SOLATA", FoodCategory.LeafyVeg, 1, Unit.Pcs)]
    [InlineData("SVEŽA JAJCA", FoodCategory.Eggs, 10, Unit.Pcs)]
    [InlineData("TRAJNO MLEKO", FoodCategory.Dairy, 1000, Unit.Ml)]
    [InlineData("TUNA", FoodCategory.Canned, 2, Unit.Pcs)]
    [InlineData("PIŠČ", FoodCategory.Poultry, 1, Unit.Pcs)]
    public void Knows_the_kind_of_food_and_usual_size(string start, FoodCategory category, decimal quantity, Unit unit) =>
        Assert.Equal((category, quantity, unit), (Line(start).Category, Line(start).Quantity, Line(start).Unit));

    [Fact]
    public void Bag_is_not_food() => Assert.False(Line("NAKUP").IsFood);

    [Theory]
    [InlineData("RIBANI SIR ZA GRA", FoodCategory.Cheese)]
    [InlineData("MEŠ.MLET. MESO", FoodCategory.Meat)]
    [InlineData("JOG.NA GR.NAČ", FoodCategory.Dairy)]
    [InlineData("ČAJNA KLOB.", FoodCategory.Meat)]
    [InlineData("WOK-ZELENJAVA", FoodCategory.OtherVeg)]
    [InlineData("CURRY V PRAHU", FoodCategory.Condiments)]
    [InlineData("POLNOZR. TORTILJE", FoodCategory.Bread)]
    [InlineData("XYZ", FoodCategory.Other)]
    public void Kind_of_food_from_abbreviations(string raw, FoodCategory expected) =>
        Assert.Equal(expected, ReceiptTextReader.CategoryOf(raw));

    [Fact]
    public void Weighed_goods_and_printed_sizes_are_understood()
    {
        var lines = ReceiptTextReader.Read("SPAR\nBANANE 1,234 kg 1,50 1,85 A\nMOKA 1KG 1x 0,99 A\nSKUPAJ 2,84")!.Lines;
        Assert.Equal((1234m, Unit.G), (lines[0].Quantity, lines[0].Unit));
        Assert.Equal((1000m, Unit.G), (lines[1].Quantity, lines[1].Unit));
    }

    [Fact]
    public void Receipt_that_does_not_add_up_is_not_trusted() =>
        Assert.Null(ReceiptTextReader.Read(Lidl.Replace("5,00 A", "8,00 A")));

    [Theory]
    [InlineData("")]
    [InlineData("Just a photo of a cat")]
    [InlineData("SKUPAJ 0,00")]
    public void Other_text_is_not_a_receipt(string text) => Assert.Null(ReceiptTextReader.Read(text));
}
