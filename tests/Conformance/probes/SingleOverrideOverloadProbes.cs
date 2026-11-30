namespace Conformance;

public abstract class UpdateNode
{
    internal abstract bool Update();
}

public sealed class UpdateSignal<T> : UpdateNode
{
    public T Value;

    public UpdateSignal(T value) => Value = value;

    internal override bool Update() => true;

    public void Update(Func<T, T> update) => Value = update(Value);
}

public class SingleVirtualRoot
{
    public virtual string Run() => "root";
}

public class SingleVirtualMiddle : SingleVirtualRoot
{
    public override string Run() => "middle";

    public virtual string Run(int count) => "count";

    public string Run(string text) => text;
}

public class SingleVirtualGap : SingleVirtualMiddle { }

public class SingleVirtualLeaf : SingleVirtualGap
{
    public override string Run() => "leaf";

    public override string Run(int count) => "leaf-count";

    public string Run(bool flag) => "flag";
}

public class HideBase
{
    public virtual string Reset() => "base";
}

public class HideMid : HideBase
{
    public new string Reset() => "mid";
}

public static class SingleOverrideOverloadProbes
{
    public static string NewHidesReservedVirtual()
    {
        var mid = new HideMid();
        HideBase asBase = mid;
        return asBase.Reset() + ":" + mid.Reset();
    }

    public static string ThroughAbstractBase()
    {
        var signal = new UpdateSignal<int>(4);
        UpdateNode node = signal;
        signal.Update(value => value + 3);
        return node.Update() + ":" + signal.Value;
    }

    public static string ThroughVirtualBase()
    {
        var leaf = new SingleVirtualLeaf();
        SingleVirtualRoot root = leaf;
        SingleVirtualMiddle middle = leaf;
        return root.Run() + ":" + middle.Run(1) + ":" + leaf.Run(true) + ":" + leaf.Run("text");
    }
}
