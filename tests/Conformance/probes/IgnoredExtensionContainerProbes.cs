using Metano.Annotations;

namespace Conformance;

public static class ReviewIgnoredExtensionView
{
    public static int Render(int x) => x + 1;

    [Ignore(TargetLanguage.TypeScript)]
    public static int DotNetOnly(this int x) => x;
}

public static class ReviewIgnoredBlockView
{
    public static int Render(int x) => x + 2;

    extension(int x)
    {
        [Ignore(TargetLanguage.TypeScript)]
        public int DotNetOnlyBlock() => x;
    }
}

public static class IgnoredExtensionContainerProbes
{
    public static string QualifiedCalls() =>
        ReviewIgnoredExtensionView.Render(3) + ":" + ReviewIgnoredBlockView.Render(3);
}
