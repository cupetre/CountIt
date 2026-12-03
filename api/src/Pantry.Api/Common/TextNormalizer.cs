using System.Globalization;
using System.Text;

namespace Pantry.Api.Common;

public static class TextNormalizer
{
    /// <summary>Uppercase, no diacritics, single spaces. Used to compare receipt text and names.</summary>
    public static string Fold(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        var pendingSpace = false;
        foreach (var c in raw.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsWhiteSpace(c))
            {
                pendingSpace = sb.Length > 0;
                continue;
            }
            if (pendingSpace) sb.Append(' ');
            pendingSpace = false;
            // đ has no decomposed form, so FormD leaves it as it is.
            sb.Append(c is 'đ' or 'Đ' ? 'D' : char.ToUpperInvariant(c));
        }
        return sb.ToString();
    }
}
