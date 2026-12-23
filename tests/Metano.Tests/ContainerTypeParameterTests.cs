using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// A nested type holds no descriptor of its containing type's arguments, so a member of
/// it that needs one is reported (MS0054) instead of reading the nested type's own at
/// the same position (#724).
/// </summary>
public class ContainerTypeParameterTests
{
    [Test]
    [Arguments("public string Seen { get; } = \"\"; public Inner() => Seen = typeof(T).Name;")]
    [Arguments("public string Name() => typeof(T).Name;")]
    [Arguments("public static string Name() => typeof(T).Name;")]
    [Arguments("public bool Is(object value) => value is T;")]
    [Arguments("public T Cast(object value) => (T)value;")]
    [Arguments("public bool Call(object value) => Probe.Is<T>(value);")]
    [Arguments("public object Make() => new Cell<T>();")]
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
    public async Task CollectionTest_InAClosedGenericFamily_ReadsTheFamilyArgument()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Collections.Generic;
            [assembly: TranspileAssembly]

            public closed record Shape<T>
            {
                public bool Holds(object value) => value is List<T>;
            }

            public sealed record Circle<T> : Shape<T>;

            public static class Probe
            {
                public static string Run()
                {
                    Shape<int> shape = new Circle<int>();

                    return $"{shape.Holds(new List<int>())}|{shape.Holds(new List<string>())}";
                }
            }
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var output = await Support.BunTestRunner.Run(
            files,
            "import { Probe } from './probe.ts';\nconsole.log(Probe.run());"
        );

        await Assert.That(output).IsEqualTo("True|False");
    }
}
