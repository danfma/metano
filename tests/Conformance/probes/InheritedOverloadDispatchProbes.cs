namespace Conformance;

public class ReviewSingleRoot
{
    public virtual string Run() => "root";
}

public class ReviewSingleMiddle : ReviewSingleRoot
{
    public override string Run() => "middle";
}

public class ReviewSingleLeaf : ReviewSingleMiddle
{
    public string Run(int x) => "count";
}

public class ReviewMixedLeaf : ReviewSingleRoot
{
    public override string Run() => "mixed";

    public string Run(int x) => "instance";

    public static string Run(int a, int b) => "static";
}

public class ReviewFastMiddle : ReviewSingleRoot
{
    public override string Run() => "fast";

    public string Run(int x) => "int";
}

public class ReviewFastLeaf : ReviewFastMiddle
{
    public string Run(string x) => "string";
}

public static class InheritedOverloadDispatchProbes
{
    public static string SingleAncestor()
    {
        var leaf = new ReviewSingleLeaf();
        ReviewSingleRoot root = leaf;
        return root.Run() + ":" + leaf.Run(1);
    }

    public static string StaticAndInstance()
    {
        var leaf = new ReviewMixedLeaf();
        ReviewSingleRoot root = leaf;
        return root.Run() + ":" + leaf.Run(1) + ":" + ReviewMixedLeaf.Run(1, 2);
    }

    public static string FastPathAncestor()
    {
        var leaf = new ReviewFastLeaf();
        ReviewFastMiddle middle = leaf;
        ReviewSingleRoot root = leaf;
        return root.Run() + ":" + middle.Run(1) + ":" + leaf.Run("x");
    }
}
