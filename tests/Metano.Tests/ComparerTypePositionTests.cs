using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// The abstract BCL comparers in type positions (#845): <c>EqualityComparer&lt;T&gt;</c>
/// and <c>Comparer&lt;T&gt;</c> are the runtime <c>IEqualityComparer&lt;T&gt;</c> and
/// <c>IComparer&lt;T&gt;</c> their <c>Default</c> values implement, and
/// <c>Comparer&lt;T&gt;.Default</c> / <c>Create</c> map to the runtime comparers.
/// </summary>
public class ComparerTypePositionTests
{
    private const string Source = """
        using System.Collections.Generic;

        [Transpile]
        public record Point(int X, int Y);

        [Transpile]
        public class Keyed<TKey>
        {
            private readonly EqualityComparer<TKey> _equality = EqualityComparer<TKey>.Default;
            private readonly Comparer<TKey> _order = Comparer<TKey>.Default;

            public EqualityComparer<TKey> Equality => _equality;

            public bool Same(TKey a, TKey b) => _equality.Equals(a, b);

            public int Order(TKey a, TKey b) => _order.Compare(a, b);

            public static Comparer<int> Pass(Comparer<int> comparer) => comparer;
        }

        [Transpile]
        public static class Comparers
        {
            public static string Run()
            {
                var points = new Keyed<Point>();
                var numbers = new Keyed<int>();
                var descending = Comparer<int>.Create((x, y) => y.CompareTo(x));

                return $"{points.Same(new Point(1, 2), new Point(1, 2))}"
                    + $"|{points.Equality.Equals(new Point(1, 2), new Point(2, 1))}"
                    + $"|{numbers.Order(1, 2)}|{numbers.Order(5, 5)}"
                    + $"|{Keyed<int>.Pass(descending).Compare(1, 2)}";
            }
        }
        """;

    [Test]
    public async Task TypePositions_NameTheRuntimeComparerInterfaces()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(Source);

        var keyed = files["keyed.ts"];

        await Assert
            .That(keyed)
            .Contains("declare private readonly _equality: IEqualityComparer<TKey>;");

        await Assert.That(keyed).Contains("declare private readonly _order: IComparer<TKey>;");
        await Assert.That(keyed).Contains("get equality(): IEqualityComparer<TKey> {");

        await Assert
            .That(keyed)
            .Contains("static pass(comparer: IComparer<number>): IComparer<number> {");

        await Assert
            .That(keyed)
            .Contains(
                "import type { IComparer, IEqualityComparer } from \"metano-runtime/system/collections\";"
            );

        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    public async Task ComparerMembers_MapToRuntimeHelpers()
    {
        var files = TranspileHelper.Transpile(Source);

        await Assert.That(files["keyed.ts"]).Contains("this._order = defaultComparerFor();");

        await Assert
            .That(files["keyed.ts"])
            .Contains(
                "import { defaultComparerFor, defaultEqualityComparerFor } from \"metano-runtime\";"
            );

        await Assert
            .That(files["comparers.ts"])
            .Contains("const descending = createComparer((x: number, y: number) =>");

        await Assert
            .That(files["comparers.ts"])
            .Contains("import { createComparer } from \"metano-runtime/system/collections\";");
    }

    [Test]
    public async Task TypeTestAgainstTheAbstractComparer_IsReported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Collections.Generic;

            [Transpile]
            public static class Checks
            {
                public static bool IsComparer(object value) => value is Comparer<int>;
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsNotEmpty();
    }

    [Test]
    public async Task UserComparerOutsideTheBcl_KeepsItsName()
    {
        var files = TranspileHelper.Transpile(
            """
            namespace App
            {
                [Transpile]
                public class Comparer<T>
                {
                    public int Weight;
                }

                [Transpile]
                public class Uses
                {
                    public Comparer<int>? Held;
                }
            }
            """
        );

        var uses = files.Single(file => file.Key.EndsWith("uses.ts")).Value;

        await Assert.That(uses).Contains("held: Comparer<number> | null");
        await Assert.That(uses).DoesNotContain("IComparer");
    }

    [Test]
    public async Task Output_TypeChecksUnderStrict()
    {
        var files = TranspileHelper.Transpile(Source);

        var (exitCode, errors) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(errors).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task Comparers_BehaveAsTheBclOnes()
    {
        var files = TranspileHelper.Transpile(Source);

        var driver = """
            import { Comparers } from './comparers.ts';

            console.log(Comparers.run());
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver))
            .IsEqualTo("True|False|-1|0|1");
    }
}
