using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// A nested type, an extension block and a <c>[PlainObject]</c> hold no descriptor of the
/// type arguments of the type that declares a parameter, so code that would read one is
/// reported (MS0054) where the read would be written, and code that reads none is left
/// as it was (#724).
/// </summary>
public class UnheldTypeParameterReadTests
{
    private const string NestedZeroValues = """
        public struct Plain<V>
        {
            public V Value;
            public bool Holds(object o) => o is V;
        }

        public sealed class Outer<T>
        {
            public bool Is(object value) => value is T;

            public sealed class Inner
            {
                MEMBER
            }
        }
        """;

    [Test]
    [Arguments("public string Seen { get; } = \"\"; public Inner() => Seen = typeof(T).Name;")]
    [Arguments("public string Name() => typeof(T).Name;")]
    [Arguments("public bool Is(object value) => value is T;")]
    [Arguments("public T Cast(object value) => (T)value;")]
    [Arguments("public bool Call(object value) => Probe.Is<T>(value);")]
    [Arguments("public object Make() => new Cell<T>();")]
    [Arguments("public object Make() => new Cell<Cell<T>>();")]
    [Arguments("public T[] Sized() => new T[1];")]
    [Arguments("public bool Is(object value) => value is System.Collections.Generic.List<T>;")]
    [Arguments("public System.Type Of() => typeof(System.Collections.Generic.List<T>);")]
    [Arguments("public System.Type Of() => typeof(Cell<T>);")]
    [Arguments("public System.Type Of() => typeof(Plain<T>);")]
    [Arguments("public System.Type Of() => typeof(Outer<T>);")]
    [Arguments("public System.Func<object, bool> Test() => value => value is T;")]
    public async Task ReadingAContainerTypeParameter_IsReported(string member)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [assembly: TranspileAssembly]

            public static class Probe
            {
                public static bool Is<TValue>(object value) => value is TValue;
            }

            public sealed class Cell<TValue>
            {
                public bool Holds(object value) => value is TValue;
            }

            public sealed class Plain<TValue> { }

            public sealed class Outer<T>
            {
                public sealed class Inner<U>
                {
                    {{member}}
                }
            }
            """
        );

        var reported = diagnostics.Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter);
        var error = await Assert.That(reported).HasSingleItem();

        await Assert.That(error!.Severity).IsEqualTo(MetanoDiagnosticSeverity.Error);
        await Assert.That(error.Message).Contains("'T'");
        await Assert.That(error.Message).Contains("its containing type 'Outer'");
    }

    [Test]
    [Arguments("public T? Zero() => default(T);")]
    [Arguments("public T? Zero() { T? value = default; return value; }")]
    [Arguments("public static T? Zero() => default(T);")]
    public async Task DefaultOfACarriedContainerTypeParameter_IsReported(string member)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [assembly: TranspileAssembly]

            public sealed class Outer<T>
            {
                public bool Is(object value) => value is T;

                public sealed class Inner
                {
                    {{member}}
                }
            }
            """
        );

        var reported = diagnostics.Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter);
        var error = await Assert.That(reported).HasSingleItem();

        await Assert.That(error!.Message).Contains("'Inner.Zero' cannot read 'T'");
    }

    [Test]
    public async Task DefaultOfAContainerTypeParameterNothingCarries_IsNotReported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            public sealed class Outer<T>
            {
                public sealed class Inner
                {
                    public T? Zero() => default(T);
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter))
            .IsEmpty();
    }

    [Test]
    [Arguments("public bool Row(object o) => o is Box<T>;", "return o instanceof Box;")]
    [Arguments("public bool Row(object o) => o is Plain<T>;", "return o instanceof Plain;")]
    [Arguments(
        "public bool Row(object o) => o is IMark<T>;",
        "return isType(o, IMark$runtimeType as InterfaceType<IMark<T>>);"
    )]
    [Arguments("public object Row(object o) => (List<T>)o;", "return o as List<T>;")]
    [Arguments("public object Row(object o) => (Box<T>)o;", "return castTo<Box<T>>(o, Box);")]
    [Arguments("public Type Row() => typeof(IMark<T>);", "return IMark$runtimeType;")]
    [Arguments("public Type Row() => typeof(Inner);", "return Outer$Inner$runtimeType;")]
    [Arguments(
        "public object Row() => new Cell<IMark<T>>();",
        "return new (specializeClass(Cell, [IMark$runtimeType as InterfaceType<IMark<T>>]))<IMark<T>>();"
    )]
    [Arguments(
        "public object Row() => new Cell<Inner>();",
        "return new (specializeClass(Cell, [Outer$Inner$runtimeType as ClassType<Outer$Inner<T>>]))<Outer$Inner<T>>();"
    )]
    [Arguments("public object Row() => new List<T>();", "new List<T>(null, [UnknownType])")]
    public async Task AContainerTypeParameterNoReadIsWrittenFor_IsNotReported(
        string member,
        string emitted
    )
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System;
            using System.Collections.Generic;
            [assembly: TranspileAssembly]

            public class Box<V> { public bool Is(object o) => o is V; }

            public class Plain<V> { }

            public interface IMark<V> { }

            public sealed class Cell<V> { public bool Holds(object o) => o is V; }

            public sealed class Outer<T>
            {
                public bool Is(object o) => o is T || o is List<T>;

                public sealed class Inner
                {
                    {{member}}
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert.That(string.Concat(files.Values)).Contains(emitted);
    }

    [Test]
    public async Task ValidShapesOfANestedType_CompileAndRun()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            [assembly: TranspileAssembly]

            public class Plain<V> { }

            public interface IMark<V> { }

            public abstract record Expr<T>
            {
                public sealed record Lit(int V) : Expr<T>;
                public sealed record Neg(int V) : Expr<T>;
            }

            public sealed class Tree<T>
            {
                public T? Own() => default(T);

                public sealed class Node
                {
                    public enum Kind { A, B }

                    public struct Point { public int X; }

                    public sealed class Inner { }

                    public bool A(object o) => o is Node other && other != null;
                    public object? B(object o) => o as Inner;
                    public object C(object o) => (Inner)o;
                    public bool D(object o) => o is Tree<T>.Node.Inner;
                    public bool E(object o) => o is Tree<T>;
                    public bool F(object o) => o is Plain<T>;
                    public int H(object o) => o switch { Inner => 1, _ => 0 };
                    public Type I() => typeof(Inner);
                    public bool J(object o) => o.GetType() == typeof(Inner);
                    public Kind K() => Kind.B;
                    public Point L() => new Point();
                }
            }

            public static class Probe
            {
                public static string Run()
                {
                    var n = new Tree<int>.Node();
                    var i = new Tree<int>.Node.Inner();

                    return $"{n.A(n)}|{n.B(i) != null}|{n.C(i) != null}|{n.D(i)}|"
                        + $"{n.E(new Tree<int>())}|{n.F(new Plain<int>())}|{n.H(i)}|{n.J(i)}|"
                        + $"{n.L().X}|{new Tree<int>().Own()}|"
                        + $"{new Expr<int>.Lit(1).Equals(new Expr<int>.Neg(1))}";
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var output = await Support.BunTestRunner.Run(
            files,
            "import { Probe } from './probe.ts';\nconsole.log(Probe.run());"
        );

        await Assert.That(output).IsEqualTo("True|True|True|True|True|True|1|True|0|0|False");
    }

    [Test]
    public async Task ASelfTypedStatic_IsNotReportedByTheDiscardedAnalysisPass()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("sample")]

            public abstract class Component<TSelf>
                where TSelf : Component<TSelf>, new()
            {
                public static TSelf Create() => new TSelf();
            }

            public class Card<T> : Component<Card<T>> { }

            public sealed class Outer<T>
            {
                public sealed class Inner
                {
                    public Card<T> Make() => Card<T>.Create();
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter))
            .IsEmpty();
    }

    [Test]
    [Arguments("public bool Row(object o) => o is T;")]
    [Arguments("public string Row() => typeof(T).Name;")]
    [Arguments("public T Row() => (T)(object)box.Value!;")]
    [Arguments("public T[] Row() => new T[2];")]
    [Arguments("public object Row() => new Cell<T>();")]
    [Arguments("public bool Row => box.Value is T;")]
    [Arguments("public bool Row(object o) { bool Test() => o is T; return Test(); }")]
    public async Task ReadingAnExtensionBlockTypeParameter_IsReported(string member)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [assembly: TranspileAssembly]

            public class Box<V> { public V? Value; }

            public class Cell<V> { public bool Holds(object o) => o is V; }

            public static class BoxExtensions
            {
                extension<T>(Box<T> box)
                {
                    {{member}}
                }
            }
            """
        );

        var reported = diagnostics.Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter);
        var error = await Assert.That(reported).HasSingleItem();

        await Assert.That(error!.Message).Contains("its extension block");
        await Assert.That(error.Location).IsNotNull();
    }

    [Test]
    [Arguments("public bool Row(object o) => o is T;")]
    [Arguments("public string Row() => typeof(T).Name;")]
    public async Task ReadingAPlainObjectTypeParameter_IsReported(string member)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [assembly: TranspileAssembly]

            [PlainObject]
            public record class Data<T>(int A)
            {
                {{member}}
            }
            """
        );

        var reported = diagnostics.Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter);
        var error = await Assert.That(reported).HasSingleItem();

        await Assert.That(error!.Message).Contains("of the [PlainObject] 'Data'");
    }

    [Test]
    public async Task ReadingTheTypeParameterOfAnOuterContainer_IsReported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            public sealed class Outer<T>
            {
                public sealed class Middle
                {
                    public sealed class Inner
                    {
                        public bool Is(object value) => value is T;
                    }
                }
            }
            """
        );

        var reported = diagnostics.Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter);
        var error = await Assert.That(reported).HasSingleItem();

        await Assert.That(error!.Message).Contains("its containing type 'Outer'");
    }

    [Test]
    public async Task Dart_ReportsNoUnheldRead()
    {
        var (_, diagnostics) = DartTranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            public sealed class Outer<T>
            {
                public bool Is(object value) => value is T;

                public sealed class Inner
                {
                    public bool Is(object value) => value is T;
                    public T? Zero() => default(T);
                    public static T? StaticZero() => default(T);
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter))
            .IsEmpty();
    }

    [Test]
    public async Task ReadingItsOwnTypeParameter_InANestedType_AnswersTheArgument()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            public sealed class Outer<T>
            {
                public sealed class Inner<U>
                {
                    public string Seen { get; }

                    public Inner() => Seen = typeof(U).Name;

                    public string Name() => typeof(U).Name;

                    public bool Is(object value) => value is U;
                }
            }

            public static class Probe
            {
                public static string Run()
                {
                    var inner = new Outer<int>.Inner<string>();

                    return $"{inner.Seen}|{inner.Name()}|{inner.Is("a")}|{inner.Is(1)}";
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter))
            .IsEmpty();

        var output = await Support.BunTestRunner.Run(
            files,
            "import { Probe } from './probe.ts';\nconsole.log(Probe.run());"
        );

        await Assert.That(output).IsEqualTo("String|String|True|False");
    }

    [Test]
    [Arguments("public static string Name() => typeof(T).Name;")]
    [Arguments("public static bool Is(object value) => value is T;")]
    [Arguments("public static T New() => new T();")]
    [Arguments("public static T[] Sized() => new T[1];")]
    [Arguments("public static object Make() => new Cell<T>();")]
    [Arguments("public static bool Call(object value) => Probe.Is<T>(value);")]
    public async Task AStaticMemberOfANestedType_ThatNeedsAContainerArgument_IsReported(
        string member
    )
    {
        var (_, diagnostics) = TranspileStaticHelper(member);

        var error = await Assert.That(diagnostics).HasSingleItem();

        await Assert.That(error!.Code).IsEqualTo(DiagnosticCodes.UnreifiableTypeParameter);
        await Assert.That(error.Message).Contains("its containing type 'Outer'");
    }

    /// <summary>
    /// A cast and a generic collection test run without the argument, unchecked and
    /// erased, so a static member of a nested type keeps them.
    /// </summary>
    [Test]
    [Arguments(
        "public static T Cast(object value) => (T)value;",
        "return value as T;",
        DiagnosticCodes.UncheckedCast
    )]
    [Arguments(
        "public static System.Func<object, T> Cast() => value => (T)value;",
        "value as T",
        DiagnosticCodes.UncheckedCast
    )]
    [Arguments(
        "public static bool Is(object value) => value is System.Collections.Generic.List<T>;",
        "return isType(value, listType(UnknownType));",
        DiagnosticCodes.ErasedTypeArgumentTest
    )]
    public async Task AStaticMemberOfANestedType_KeepsWhatRunsWithoutTheArgument(
        string member,
        string emitted,
        string reported
    )
    {
        var (files, diagnostics) = TranspileStaticHelper(member);

        await Assert.That(diagnostics.Select(d => d.Code)).IsEquivalentTo([reported]);
        await Assert.That(files["outer.ts"]).Contains(emitted);
    }

    /// <summary>
    /// A static local function belongs to the member around it: in an instance member its
    /// cast is the instance member's, reported once as unreifiable.
    /// </summary>
    [Test]
    public async Task ACastInAStaticLocalFunctionOfAnInstanceMember_IsReportedOnlyAsUnreifiable()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            public sealed class Outer<T>
            {
                public sealed class Inner
                {
                    public T Row(object value)
                    {
                        static T Cast(object held) => (T)held;

                        return Cast(value);
                    }
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Select(d => d.Code))
            .IsEquivalentTo([DiagnosticCodes.UnreifiableTypeParameter]);
    }

    private static (
        Dictionary<string, string> Files,
        IReadOnlyList<MetanoDiagnostic> Diagnostics
    ) TranspileStaticHelper(string member) =>
        TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [assembly: TranspileAssembly]

            public sealed class Cell<TValue>
            {
                public bool Holds(object value) => value is TValue;
            }

            public static class Probe
            {
                public static bool Is<TValue>(object value) => value is TValue;
            }

            public sealed class Outer<T>
                where T : new()
            {
                public static class Helper
                {
                    {{member}}
                }
            }
            """
        );

    [Test]
    [Arguments("public Der() => Seen = typeof(T).Name;", "The constructor of 'Der'")]
    [Arguments("public string Name => typeof(T).Name;", "'Der.Name'")]
    [Arguments("public string Name { get; } = typeof(T).Name;", "'Der.Name'")]
    public async Task TheReader_IsNamedAsTheCodeDeclaresIt(string member, string reader)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [assembly: TranspileAssembly]

            public sealed class Outer<T>
            {
                public sealed class Der
                {
                    public string? Seen;

                    {{member}}
                }
            }
            """
        );

        var reported = diagnostics.Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter);
        var error = await Assert.That(reported).HasSingleItem();

        await Assert.That(error!.Message).StartsWith($"{reader} cannot read 'T'");
    }

    /// <summary>A test against a nested type is answered by its class alone.</summary>
    [Test]
    [Arguments("public bool Row(object o) => o is Inner;")]
    [Arguments("public object? Row(object o) => o as Inner;")]
    [Arguments("public bool Row(object o) => o is Inner inner && inner != this;")]
    public async Task ATestAgainstANestedType_ReadsNoContainerArgument(string member)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [assembly: TranspileAssembly]

            public sealed class Outer<T>
            {
                public sealed class Inner
                {
                    {{member}}

                    public object Make() => new Outer<T>();
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter))
            .IsEmpty();

        await Assert.That(files["outer.ts"]).Contains("return new Outer<T>();");
    }

    /// <summary>
    /// C# gives the argument's zero value, which a nested type cannot spell: the value is
    /// built without the descriptor and the site warns. <c>null</c> is right for a
    /// reference type, so an unrelated question in the container does not make it an error.
    /// </summary>
    [Test]
    [Arguments("public object? Row() => default(Plain<T>).Value;")]
    [Arguments("public object Row() => new Plain<T>();")]
    [Arguments("public static object? Row() => default(Plain<T>).Value;")]
    [Arguments("public Plain<T> Kept = default; public object? Row() => Kept.Value;")]
    public async Task AZeroValueOverACarriedContainerArgument_IsAWarning(string member)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            "[assembly: TranspileAssembly]\n" + NestedZeroValues.Replace("MEMBER", member)
        );

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsNotEmpty();
    }

    /// <summary>A struct with no field to spell is silent about its fields, not about 'T'.</summary>
    [Test]
    public async Task AZeroValueOfAStructWithoutFieldsOfTheArgument_WarnsAboutTheDescriptor()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            public struct Marked<V>
            {
                public bool Holds(object o) => o is V;
            }

            public sealed class Outer<T>
            {
                public sealed class Inner
                {
                    public object Row() => default(Marked<T>);
                }
            }
            """
        );

        var warning = await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .HasSingleItem();

        await Assert
            .That(warning!.Message)
            .IsEqualTo(
                "'default(Marked<T>)' is built without the descriptor of 'T', a type parameter "
                    + "of a containing type: asking the value for it throws."
            );

        await Assert.That(warning.Location!.GetLineSpan().StartLinePosition.Line).IsEqualTo(14);
        await Assert.That(warning.Location.GetLineSpan().StartLinePosition.Character).IsEqualTo(31);
    }

    [Test]
    [Arguments("public object? Row() => default(Plain<int>).Value;")]
    [Arguments("public object Row() => new Plain<string>();")]
    [Arguments("public Plain<T> Kept; public object Row(Plain<T> value) => value;")]
    public async Task ANeighbourOfThatZeroValue_Compiles(string member)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            "[assembly: TranspileAssembly]\n" + NestedZeroValues.Replace("MEMBER", member)
        );

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();
    }

    /// <summary>
    /// Code that only mentions a container's parameter, without reading its descriptor,
    /// still compiles in a nested type of a carrying class.
    /// </summary>
    [Test]
    [Arguments("public object Row() => new System.Collections.Generic.List<T>();")]
    [Arguments(
        "public int Row(System.Collections.Generic.List<T> items) => 1; "
            + "public int Row(string text) => 2;"
    )]
    [Arguments("public int Row(T item) => 1; public int Row(int a, int b) => 2;")]
    public async Task MentioningAContainerParameter_IsNotReported(string member)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            "[assembly: TranspileAssembly]\n" + NestedZeroValues.Replace("MEMBER", member)
        );

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();
    }

    /// <summary>
    /// The member that reads <c>default(T)</c> is reported even when another member of the
    /// block is what reads the parameter first.
    /// </summary>
    [Test]
    public async Task EveryMemberOfAnExtensionBlockThatReads_IsReported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            public static class Extensions
            {
                extension<T>(int number)
                {
                    public bool Is(object value) => value is T;
                    public T? Zero() => default(T);
                }
            }
            """
        );

        await Assert
            .That(
                diagnostics
                    .Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter)
                    .Select(d => d.Message.Split(' ')[0])
            )
            .IsEquivalentTo(["'Extensions.Is'", "'Extensions.Zero'"]);
    }

    /// <summary>One error is reported per location: fixing it brings up the next.</summary>
    [Test]
    public async Task TwoContainerParametersReadAtOneLocation_ReportTheFirst()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            public static class Probe
            {
                public static bool Two<A, B>(object o) => o is A || o is B;
            }

            public sealed class Outer<T, U>
            {
                public sealed class Inner
                {
                    public bool Row(object o) => Probe.Two<T, U>(o);
                }
            }
            """
        );

        var error = await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter))
            .HasSingleItem();

        await Assert.That(error!.Message).Contains("cannot read 'T'");
    }

    [Test]
    [Arguments("static Inner() { _ = typeof(T); }", "The static constructor of 'Inner'")]
    [Arguments(
        "public static Inner operator +(Inner a, Inner b) { _ = default(T); return a; }",
        "An operator of 'Inner'"
    )]
    public async Task AReaderWithoutASourceName_IsDescribed(string member, string reader)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            "[assembly: TranspileAssembly]\n" + NestedZeroValues.Replace("MEMBER", member)
        );

        var error = await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter))
            .HasSingleItem();

        await Assert.That(error!.Message).StartsWith($"{reader} cannot read 'T'");
    }
}
