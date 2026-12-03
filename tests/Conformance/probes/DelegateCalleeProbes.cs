using Metano.Annotations;

namespace Conformance;

public static class DelegateCalleeCounter
{
    public static int Initializations;
}

public class GuardedDelegateCallee
{
    public static Func<int, int> Callback;

    static GuardedDelegateCallee()
    {
        DelegateCalleeCounter.Initializations++;
        Callback = x => x + 1;
    }
}

[NoContainer]
public static class DelegateCalleeModule
{
    public static Func<int> Callback = () => 7;
}

public class DelegateCalleeShadow
{
    public int Result = DelegateCalleeModule.Callback();
    public int Value;

    public DelegateCalleeShadow(int callback)
    {
        Value = callback;
    }
}

public static class DelegateCalleeProbes
{
    public static string staticDelegateRunsItsGuardOnce()
    {
        var before = DelegateCalleeCounter.Initializations;
        var first = GuardedDelegateCallee.Callback(4);
        var second = GuardedDelegateCallee.Callback(5);

        return $"{before}:{first}:{second}:{DelegateCalleeCounter.Initializations}";
    }

    public static string shadowedDelegateCalleeUsesTheImport()
    {
        var value = new DelegateCalleeShadow(3);

        return $"{value.Result}:{value.Value}";
    }
}
