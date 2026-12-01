using Metano.Annotations;
using Metano.Compiler;
using Metano.Compiler.Diagnostics;
using Microsoft.CodeAnalysis;

namespace Metano.Tests;

public class InheritedIgnoreTests
{
    private const string OverrideShapes = """
        [Transpile]
        public abstract class Root<T>
        {
            [Ignore(Inherited = true)]
            public abstract T Render();

            [Ignore(Inherited = true)]
            public abstract T Value { get; }

            [Ignore(Inherited = true)]
            public abstract event System.Action Changed;

            [Ignore]
            public virtual int Plain() => 1;

            [Ignore(Inherited = false)]
            public virtual int ExplicitFalse() => 2;
        }

        [Transpile]
        public abstract class Middle<T> : Root<T>
        {
            public override T Render() => Stub.Make<T>();

            public override T Value => Stub.Make<T>();

            public override event System.Action Changed
            {
                add { Stub.Touch(); }
                remove { Stub.Touch(); }
            }
        }

        [Transpile]
        public sealed class Leaf : Middle<int>
        {
            public override int Render() => Stub.Make<int>();

            public override int Value => Stub.Make<int>();

            public override event System.Action Changed
            {
                add { Stub.Touch(); }
                remove { Stub.Touch(); }
            }

            public override int Plain() => 3;

            public override int ExplicitFalse() => 4;

            public int Build() => 5;
        }

        [Ignore]
        public static class Stub
        {
            public static T Make<T>() => default!;

            public static void Touch() { }
        }
        """;

    private const string InterfaceShapes = """
        [Transpile]
        public interface IView<T>
        {
            [Ignore(Inherited = true)]
            T Render();

            [Ignore(Inherited = true)]
            T Value { get; }

            [Ignore(Inherited = true)]
            event System.Action Changed;

            [Ignore]
            int Plain();
        }

        [Transpile]
        public class ImplicitView : IView<int>
        {
            public virtual int Render() => Stub.Make();

            public virtual int Value => Stub.Make();

            public virtual event System.Action Changed
            {
                add { Stub.Touch(); }
                remove { Stub.Touch(); }
            }

            public int Plain() => 1;

            public int Build() => 2;
        }

        [Transpile]
        public class DerivedView : ImplicitView
        {
            public override int Render() => Stub.Make();

            public override int Value => Stub.Make();
        }

        [Transpile]
        public class ExplicitView : IView<int>
        {
            int IView<int>.Render() => Stub.Make();

            int IView<int>.Value => Stub.Make();

            event System.Action IView<int>.Changed
            {
                add { Stub.Touch(); }
                remove { Stub.Touch(); }
            }

            public int Plain() => 3;

            public int Build() => 4;
        }

        [Ignore]
        public static class Stub
        {
            public static int Make() => 0;

            public static void Touch() { }
        }
        """;

    [Test]
    public async Task OverridesAcrossGenericChain_DropSignaturesAndBodiesWithoutDiagnostics()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(OverrideShapes);

        await AssertDroppedMembers(files["middle.ts"]);
        await AssertDroppedMembers(files["leaf.ts"]);
        await Assert.That(files["leaf.ts"]).Contains("plain(): number");
        await Assert.That(files["leaf.ts"]).Contains("explicitFalse(): number");
        await Assert.That(files["leaf.ts"]).Contains("build(): number");
        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    public async Task ImplicitExplicitAndOverriddenInterfaceImplementations_AreIgnored()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(InterfaceShapes);

        await AssertDroppedMembers(files["implicit-view.ts"]);
        await AssertDroppedMembers(files["explicit-view.ts"]);
        await AssertDroppedMembers(files["derived-view.ts"]);
        await Assert.That(files["implicit-view.ts"]).Contains("plain(): number");
        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    [Arguments("", true, true)]
    [Arguments("TargetLanguage.TypeScript, ", true, false)]
    [Arguments("TargetLanguage.Dart, ", false, true)]
    public async Task TargetedOptIn_AppliesOnlyToItsTarget(
        string targetArgument,
        bool ignoredByTypeScript,
        bool ignoredByDart
    )
    {
        var source = $$"""
            [Transpile]
            public abstract class Root
            {
                [Ignore({{targetArgument}}Inherited = true)]
                public abstract int Render();
            }

            [Transpile]
            public class Leaf : Root
            {
                public override int Render() => 7;
            }
            """;

        var (ts, tsDiagnostics) = TranspileHelper.TranspileWithDiagnostics(source);
        var (dart, dartDiagnostics) = DartTranspileHelper.Transpile(source);

        await Assert.That(ts["leaf.ts"].Contains("render(")).IsEqualTo(!ignoredByTypeScript);
        await Assert.That(dart["leaf.dart"].Contains("render(")).IsEqualTo(!ignoredByDart);
        await Assert.That(tsDiagnostics).IsEmpty();
        await Assert.That(dartDiagnostics).IsEmpty();
    }

    [Test]
    public async Task MetadataOverridesAndInterfaceImplementations_InheritIgnore()
    {
        const string library = """
            using Metano.Annotations;
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]
            namespace Lib;

            public abstract class Root<T>
            {
                [Ignore(Inherited = true)]
                public abstract T Render();

                [Ignore(Inherited = true)]
                public abstract T Value { get; }

                [Ignore(Inherited = true)]
                public abstract event System.Action Changed;
            }

            public interface IView<T>
            {
                [Ignore(Inherited = true)]
                T Describe();

                [Ignore(Inherited = true)]
                T Label { get; }

                [Ignore(Inherited = true)]
                event System.Action Notified;
            }
            """;

        const string consumer = """
            [Transpile]
            public class View : Lib.Root<int>, Lib.IView<int>
            {
                public override int Render() => Stub.Make();

                public override int Value => Stub.Make();

                public int Describe() => Stub.Make();

                public int Label => Stub.Make();

                public override event System.Action Changed
                {
                    add { Stub.Make(); }
                    remove { Stub.Make(); }
                }

                public event System.Action Notified
                {
                    add { Stub.Make(); }
                    remove { Stub.Make(); }
                }

                public int Build() => 9;
            }

            [Ignore]
            public static class Stub
            {
                public static int Make() => 0;
            }
            """;

        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryImageAndDiagnostics(
            library,
            consumer
        );

        await AssertDroppedMembers(files["view.ts"]);
        await Assert.That(files["view.ts"]).DoesNotContain("describe(");
        await Assert.That(files["view.ts"]).DoesNotContain("label");
        await Assert.That(files["view.ts"]).DoesNotContain("notified");
        await Assert.That(files["view.ts"]).Contains("build(): number");
        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    public async Task ReferencesFromKeptBodies_StillReportMs0013()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public abstract class Root
            {
                [Ignore(Inherited = true)]
                public abstract int Render();
            }

            [Transpile]
            public class Leaf : Root
            {
                public override int Render() => 7;

                public int Build() => Render();
            }
            """
        );

        await Assert
            .That(
                diagnostics.Count(d => d.Code == DiagnosticCodes.IgnoreReferencedByTranspiledCode)
            )
            .IsEqualTo(1);
    }

    [Test]
    public async Task HidingMemberAndOverload_DoNotInheritIgnore()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public class Root
            {
                [Ignore(Inherited = true)]
                public virtual int Render() => 1;
            }

            [Transpile]
            public class Leaf : Root
            {
                public new int Render() => 2;

                public int Render(int count) => count;
            }
            """
        );

        await Assert.That(files["leaf.ts"]).Contains("return 2;");
        await Assert.That(files["leaf.ts"]).Contains("count: number");
        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    public async Task AttributeDefaultsToNonInherited()
    {
        await Assert.That(new IgnoreAttribute().Inherited).IsFalse();
        await Assert.That(new IgnoreAttribute(TargetLanguage.TypeScript).Inherited).IsFalse();
    }

    [Test]
    public async Task IgnoredTypeDoesNotOptItsMembersIntoInheritedIgnore()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Ignore(Inherited = true)]
            public interface IView
            {
                int Render();
            }

            [Transpile]
            public class View : IView
            {
                public int Render() => 7;
            }
            """
        );

        await Assert.That(files["view.ts"]).Contains("render(): number");
        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    [Arguments("TargetLanguage.TypeScript", true, false)]
    [Arguments("TargetLanguage.Dart", false, true)]
    public async Task TargetedInterfaceOptIn_FiltersImplementations(
        string targetArgument,
        bool ignoredByTypeScript,
        bool ignoredByDart
    )
    {
        var source = $$"""
            [Transpile]
            public interface IView<T>
            {
                [Ignore({{targetArgument}}, Inherited = true)]
                T Render();
            }

            [Transpile]
            public class View : IView<int>
            {
                public int Render() => 7;
            }
            """;

        var (ts, tsDiagnostics) = TranspileHelper.TranspileWithDiagnostics(source);
        var (dart, dartDiagnostics) = DartTranspileHelper.Transpile(source);

        await Assert.That(ts["view.ts"].Contains("render(")).IsEqualTo(!ignoredByTypeScript);
        await Assert.That(dart["view.dart"].Contains("render(")).IsEqualTo(!ignoredByDart);
        await Assert.That(tsDiagnostics).IsEmpty();
        await Assert.That(dartDiagnostics).IsEmpty();
    }

    [Test]
    public async Task EachAttributePairsItsOwnTargetWithItsOwnInheritedFlag()
    {
        var compilation = TranspileHelper.CompileLibrary(
            """
            using Metano.Annotations;
            public class Root
            {
                [Ignore(TargetLanguage.TypeScript)]
                [Ignore(TargetLanguage.Dart, Inherited = true)]
                public virtual int Render() => 1;
            }
            public class Leaf : Root
            {
                public override int Render() => 2;
            }
            """
        );

        var member = compilation
            .GetTypeByMetadataName("Leaf")!
            .GetMembers("Render")
            .OfType<IMethodSymbol>()
            .Single();

        await Assert.That(SymbolHelper.HasIgnore(member)).IsFalse();
        await Assert.That(SymbolHelper.HasIgnore(member, TargetLanguage.TypeScript)).IsFalse();
        await Assert.That(SymbolHelper.HasIgnore(member, TargetLanguage.Dart)).IsTrue();
    }

    private static async Task AssertDroppedMembers(string output)
    {
        await Assert.That(output).DoesNotContain("render(");
        await Assert.That(output).DoesNotContain("value");
        await Assert.That(output).DoesNotContain("changed");
        await Assert.That(output).DoesNotContain("Stub");
    }
}
