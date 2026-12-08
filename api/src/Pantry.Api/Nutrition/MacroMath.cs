using Pantry.Api.Common;

// Not "Pantry.Api.Nutrition": that would hide the Nutrition record everywhere in the app.
namespace Pantry.Api.Tracking;

/// <summary>Incomplete means at least one food had no known weight, so the real total is higher.</summary>
public record MacroTotals(decimal Kcal, decimal ProteinG, decimal CarbsG, decimal FatG, bool Incomplete = false)
{
    public static readonly MacroTotals Zero = new(0, 0, 0, 0);
    public static readonly MacroTotals Unknown = new(0, 0, 0, 0, Incomplete: true);

    public static MacroTotals operator +(MacroTotals a, MacroTotals b) =>
        new(a.Kcal + b.Kcal, a.ProteinG + b.ProteinG, a.CarbsG + b.CarbsG, a.FatG + b.FatG, a.Incomplete || b.Incomplete);

    public MacroTotals Times(decimal factor) => new(Kcal * factor, ProteinG * factor, CarbsG * factor, FatG * factor, Incomplete);
}

public static class MacroMath
{
    public static MacroTotals For(Products.Nutrition? per100, decimal quantity, Unit unit, decimal? gramsPerPiece)
    {
        if (per100 is null || unit == Unit.Pcs && gramsPerPiece is null) return MacroTotals.Unknown;
        var hundreds = (unit == Unit.Pcs ? quantity * gramsPerPiece!.Value : quantity) / 100;
        return new(per100.Kcal * hundreds, per100.ProteinG * hundreds, per100.CarbsG * hundreds, per100.FatG * hundreds);
    }
}
