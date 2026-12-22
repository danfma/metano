using Metano.Compiler.TypeScript;

namespace Metano.Tests;

/// <summary>The token that carries a marker character of user text through the printer.</summary>
public class DeferredNamesTests
{
    [Test]
    [Arguments("\uE000")]
    [Arguments("\uE001")]
    [Arguments("\uE002")]
    public async Task TheTokenOfAMarker_SpellsNoIdentifier(string marker)
    {
        var token = DeferredNames.Verbatim(marker);

        await Assert.That(token.Any(char.IsAsciiLetter)).IsFalse();
        await Assert.That(DeferredNames.Resolve(token, null)).IsEqualTo(marker);
    }

    [Test]
    [Arguments("\uE000\uE002zz\uE001")]
    [Arguments("\uE000\uE002\uE001")]
    [Arguments("\uE000\uE00299999999999\uE001")]
    [Arguments("\uE000\uE00265\uE001")]
    public async Task AKeyThatIsNoMarker_StaysAsText(string text)
    {
        await Assert.That(DeferredNames.Resolve(text, null)).IsEqualTo(text);
    }
}
