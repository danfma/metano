namespace Conformance;

public class ReviewStaticParent
{
    public static string Run(int x) => "int";

    public static string Run(string x) => "string";
}

public class ReviewStaticChild : ReviewStaticParent
{
    public static string Run(bool b) => "bool";
}

public static class ReviewRound3StaticInheritanceProbes
{
    public static string StaticOverloads() =>
        ReviewStaticChild.Run(1)
        + ":"
        + ReviewStaticChild.Run("x")
        + ":"
        + ReviewStaticChild.Run(true);
}
