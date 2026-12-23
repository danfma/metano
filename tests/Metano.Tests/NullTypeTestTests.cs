using Metano.Tests.Support;

namespace Metano.Tests;

/// <summary>
/// <c>null is T</c> is false, as in .NET, also where <c>T</c> is <c>int?</c> and its
/// descriptor accepts <c>null</c> (#724). The expected lines are what .NET prints.
/// </summary>
public class NullTypeTestTests
{
    [Test]
    public async Task NullIsNoType_InMethodsAndClasses_AndDispatchersStillAcceptIt()
    {
        var files = TranspileHelper.Transpile(
            """
            #nullable enable
            using System;
            using Metano.Annotations;
            [assembly: TranspileAssembly]

            public class Cls { }

            public class Holder<T>
            {
                public bool Is(object? o) => o is T;
                public bool IsNot(object? o) => !(o is T);
                public bool Binds(object? o) => o is T value && value != null;
            }

            public static class Ask
            {
                public static bool Is<T>(object? o) => o is T;
                public static bool IsNot<T>(object? o) => !(o is T);
                public static bool Binds<T>(object? o) => o is T value && value != null;
                public static bool Instance<T>(object? o) => typeof(T).IsInstanceOfType(o);
            }

            public static class Nullables
            {
                public static bool Is<U>(object? o) where U : struct => Ask.Is<U?>(o);
                public static Holder<U?> Hold<U>() where U : struct => new Holder<U?>();
            }

            public class Pick
            {
                public string Of(int? number) => number.HasValue ? "int " + number.Value : "no int";
                public string Of(string text) => "text " + text;
            }

            public static class Probe
            {
                static string Row(string name, bool method, bool not, bool binds, bool instance) =>
                    name + " " + method + "," + not + "," + binds + "," + instance;

                static string Method<T>(string name, object? value) =>
                    Row(name, Ask.Is<T>(null), Ask.IsNot<T>(null), Ask.Binds<T>(null), Ask.Instance<T>(null))
                    + " | value " + Ask.Is<T>(value);

                static string Class(string name, bool @is, bool not, bool binds) =>
                    name + " " + @is + "," + not + "," + binds;

                static string Held<T>(string name, Holder<T> holder, object? value) =>
                    Class(name, holder.Is(null), holder.IsNot(null), holder.Binds(null)) + " | value " + holder.Is(value);

                public static string Run()
                {
                    var pick = new Pick();
                    int? none = null;
                    int? one = 1;

                    return string.Join("\n",
                        Method<int?>("method int?", 1),
                        Method<string>("method string", "s"),
                        Method<Cls>("method class", new Cls()),
                        Method<int>("method int", 1),
                        "method U? " + Nullables.Is<int>(null) + " | value " + Nullables.Is<int>(1),
                        Held("class int?", new Holder<int?>(), 1),
                        Held("class U?", Nullables.Hold<int>(), 1),
                        Held("class string", new Holder<string>(), "s"),
                        Held("class class", new Holder<Cls>(), new Cls()),
                        pick.Of(none) + ", " + pick.Of(one) + ", " + pick.Of("s"));
                }
            }
            """
        );

        var output = await BunTestRunner.Run(
            files,
            "import { Probe } from './probe.ts';\nconsole.log(Probe.run());"
        );

        await Assert
            .That(output.Trim())
            .IsEqualTo(
                """
                method int? False,True,False,False | value True
                method string False,True,False,False | value True
                method class False,True,False,False | value True
                method int False,True,False,False | value True
                method U? False | value True
                class int? False,True,False | value True
                class U? False,True,False | value True
                class string False,True,False | value True
                class class False,True,False | value True
                no int, int 1, text s
                """
            );
    }
}
