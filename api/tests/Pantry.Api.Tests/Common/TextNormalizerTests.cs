using Pantry.Api.Common;

namespace Pantry.Api.Tests.Common;

public class TextNormalizerTests
{
    [Theory]
    [InlineData("  jog.  nav 1,5%  ", "JOG. NAV 1,5%")]
    [InlineData("Čokolada Milka", "COKOLADA MILKA")]
    [InlineData("Svinjski đuveč", "SVINJSKI DUVEC")]
    public void Fold_normalises(string raw, string expected) =>
        Assert.Equal(expected, TextNormalizer.Fold(raw));
}
