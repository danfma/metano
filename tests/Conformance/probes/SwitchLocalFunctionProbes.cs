namespace Conformance;

public static class SwitchLocalFunctionProbes
{
    public static string CrossCall() => CrossCallCore(1).ToString();

    private static int CrossCallCore(int key)
    {
        switch (key)
        {
            case 1:
                return F();
            case 2:
                static int G() => 7;
                static int F() => G();
                return 0;
            default:
                return -1;
        }
    }

    public static string LaterSection() => new SwitchFunctionReceiver().Read(2).ToString();

    public static string EarlierThisSection() =>
        new SwitchFunctionReceiver().ReadEarly(1).ToString();

    public static string CrossThisCall() => new SwitchFunctionReceiver().CrossRead(1).ToString();

    public static string PatternIndependentThis() =>
        new SwitchFunctionReceiver().PatternRead("s").ToString();

    public static string LaterStaticSection() => LaterStaticCore(2).ToString();

    private static int LaterStaticCore(int key)
    {
        switch (key)
        {
            case 1:
                static int G() => 7;
                return 0;
            default:
                return G();
        }
    }

    public static string PatternIndependent() => PatternCore("s").ToString();

    private static int PatternCore(object value)
    {
        switch (value)
        {
            case string:
                return H();
            case int n:
                static int H() => 9;
                return n;
            default:
                return -1;
        }
    }

    public static string CapturedSectionLocal() => CapturedCore(2).ToString();

    private static int CapturedCore(int key)
    {
        switch (key)
        {
            case 1:
                int x = 5;
                int C()
                {
                    x = 3;
                    return x;
                }
                return x;
            default:
                return C();
        }
    }

    public static string SubjectShadowing() => SwitchSubjectModule.Run().ToString();
}

public class SwitchFunctionReceiver
{
    public int Value = 4;

    public int Read(int key)
    {
        switch (key)
        {
            case 1:
                int F() => Value;
                return 0;
            default:
                return F();
        }
    }

    public int ReadEarly(int key)
    {
        switch (key)
        {
            case 1:
                return F();
            case 2:
                int F() => Value;
                return 0;
            default:
                return -1;
        }
    }

    public int CrossRead(int key)
    {
        switch (key)
        {
            case 1:
                return F();
            case 2:
                int G() => Value;
                int F() => G();
                return 0;
            default:
                return -1;
        }
    }

    public int PatternRead(object value)
    {
        switch (value)
        {
            case string:
                return H();
            case int n:
                int H() => Value;
                return n;
            default:
                return -1;
        }
    }
}

[Metano.Annotations.ExportedAsModule]
public static class SwitchSubjectModule
{
    public static int F() => 1;

    public static int Run()
    {
        switch (F())
        {
            case 1:
                return F() * 10;
            case 2:
                static int F() => 7;
                return 0;
            default:
                return -1;
        }
    }
}
