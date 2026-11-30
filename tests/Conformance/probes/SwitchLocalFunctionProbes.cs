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

    public static string OwningDesignator() => OwningDesignatorCore(12).ToString();

    private static int OwningDesignatorCore(object value)
    {
        switch (value)
        {
            case int n:
                int Read() => n + 1;
                int Call() => Read();
                return Call();
            default:
                return -1;
        }
    }

    public static string SharedSubjectShadowing() => SharedSubjectModule.Run().ToString();

    public static string DeferredLoopControl()
    {
        var count = 0;
        var sum = 0;

        do
        {
            switch (count)
            {
                case 0:
                    int Read()
                    {
                        for (var i = 0; i < 2; i++)
                        {
                            if (i == 0)
                                continue;

                            return 5;
                        }

                        return -1;
                    }
                    sum += Read();
                    break;
                default:
                    sum += 2;
                    break;
            }

            count++;
        } while (Next(count, out var value) && value < 3);
        return $"{count}:{sum}";
    }

    private static bool Next(int count, out int value)
    {
        value = count;
        return true;
    }

    public static string ConstructorDeferredThis() =>
        new LocalConstructorReceiver(11).Result.ToString();
}

public class LocalConstructorBase
{
    public int Value;

    public LocalConstructorBase(int value)
    {
        Value = value;
    }
}

public class LocalConstructorReceiver : LocalConstructorBase
{
    public int Result;

    public LocalConstructorReceiver(int value)
        : base(value)
    {
        int Read() => this.Value;
        Result = Read();
    }
}

[Metano.Annotations.ExportedAsModule]
public static class SharedSubjectModule
{
    [Metano.Annotations.Name("sharedSubject")]
    public static int Subject() => 1;

    [Metano.Annotations.Name("sharedRun")]
    public static int Run()
    {
        switch (Subject())
        {
            case 1:
                int sharedSubject = 7;
                return sharedSubject;
            case 2:
                sharedSubject = 9;
                return sharedSubject;
            default:
                return -1;
        }
    }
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
