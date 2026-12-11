namespace Conformance;

/// <summary>
/// An extension container whose static fields and properties TypeScript emits as
/// module variables beside its functions (#859).
/// </summary>
public static class XhCounter
{
    public const int XhStart = 3;

    public static readonly string XhLabel = "hits";

    public static int XhHits = 7;

    public static int XhStep { get; set; } = 2;

    public static int XhTwice(this int x) => x * 2;

    public static void XhHit() => XhHits += XhStep;

    public static void XhSetStep(int step) => XhStep = step;
}

public static class ExtensionHostStateProbes
{
    public static string readsFields() =>
        $"{XhCounter.XhStart},{XhCounter.XhLabel},{XhCounter.XhLabel.Length}";

    public static string writesThroughTheHost()
    {
        var before = XhCounter.XhHits;
        XhCounter.XhHit();
        XhCounter.XhSetStep(5);
        XhCounter.XhHit();

        return $"{before},{XhCounter.XhHits},{XhCounter.XhStep},{4.XhTwice()}";
    }
}
