using Pantry.Api.Common;
using Pantry.Api.Products;

namespace Pantry.Api.Receipts;

public record ParsedLine(
    string RawText, decimal Quantity, Unit Unit, decimal LineTotal, bool IsFood, string GuessNameLocal,
    string GuessNameEn, FoodCategory Category, decimal? GramsPerPiece, Nutrition? EstPer100, double Confidence);

public record ParsedReceipt(string Store, DateTimeOffset PurchasedAt, decimal Total, IReadOnlyList<ParsedLine> Lines);
