namespace Conformance;

public class UninferredTag<T>
{
    public UninferredTag(int tag, int count)
    {
        Tag = tag + count;
    }

    public int Tag { get; }

    public T Echo(T value) => value;
}

public static class ConstructorTypeArgumentProbes
{
    public static string UnreferencedParameter()
    {
        var tag = new UninferredTag<int>(1, 2);

        return tag.Tag + "|" + tag.Echo(7);
    }
}
