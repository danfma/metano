using Metano.Compiler.Diagnostics;
using Metano.Compiler.TypeScript;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static Metano.Tests.Support.ReferencedProjects;

namespace Metano.Tests;

/// <summary>
/// #961 (spec 013 FR-032): a call into a referenced package reaches the function C#
/// bound. Each case transpiles against project references and against metadata-only
/// images, runs the emitted code and compares it with what .NET prints.
/// </summary>
public class CrossPackageCallBindingTests
{
    private const string PackageA = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("pkg-a")]

        namespace PkgA;

        [NoContainer]
        public static class CalcA
        {
            public static string Twice(int x) => "a-int";

            public static string Twice(string s) => "a-string";

            public static string Shout(int x) => "a-shout";

            public static string Tag(this int x) => "a-tag";
        }
        """;

    private const string PackageB = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("pkg-b")]

        namespace PkgB;

        [NoContainer]
        public static class CalcB
        {
            public static string Twice(int x) => "b-int";

            public static string Twice(double d) => "b-double";

            public static string Shout(int x) => "b-shout";

            public static string Tag(this string x) => "b-tag";
        }
        """;

    private const string NestedContainers = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("pkg-a")]

        namespace PkgA;

        [NoContainer]
        public static class Top
        {
            public static string Root() => "root";

            [NoContainer]
            public static class Under
            {
                public static string Foo() => "under";
            }
        }

        public class Generic<T>
        {
            [NoContainer]
            public static class Inside
            {
                public static string Bar() => "generic";
            }
        }

        public static class Outer
        {
            public static class Middle
            {
                [NoContainer]
                public static class Inner
                {
                    public static int Count = 5;

                    public static string Baz() => "baz";

                    public static string Again() => Baz();
                }
            }
        }

        public sealed record Box(int Value)
        {
            [NoContainer]
            public static class Tools
            {
                public static string Qux() => "record";
            }
        }
        """;

    private const string NestedCalls =
        "PkgA.Top.Root() + PkgA.Top.Under.Foo() + PkgA.Generic<int>.Inside.Bar() + PkgA.Box.Tools.Qux() "
        + "+ Baz() + Again() + group() + Count";

    private const string QueriedContainers = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("pkg-a")]

        namespace PkgA
        {
            [ExportedAsModule]
            public static class Extras
            {
                public static int Counter = 10;

                public static int Twice(int value) => value * 2;

                public static int Twice(string value) => value.Length * 2;

                public static int Thrice(int value) => value * 3;

                [NoContainer]
                public static class Deep
                {
                    public static int Next(int value) => value + 1;
                }
            }
        }
        """;

    private const string Queries = """
        public static IQueryable<int> Overload(IQueryable<int> items) =>
            items.Select(x => Extras.Twice(x));

        public static IQueryable<int> Single(IQueryable<int> items) =>
            items.Select(x => Extras.Thrice(x));

        public static IQueryable<int> Field(IQueryable<int> items) =>
            items.Select(x => x + Extras.Counter);

        public static IQueryable<int> Nested(IQueryable<int> items) =>
            items.Select(x => Extras.Deep.Next(x));

        public static IQueryable<int> Fused(IQueryable<int> items) =>
            items
                .Where(x => Extras.Twice(x) > 2)
                .Where(x => Extras.Twice("ab") + Extras.Thrice(x) > 10);
        """;

    private const string QueryDriver = """
        import { compileLambdaBody } from 'metano-runtime/system/linq';
        import { Use } from './app/use.ts';

        const stages = Symbol.for('metano-runtime/system/linq:stages');
        const source = [1, 2, 3];

        for (const query of [Use.overload, Use.single, Use.field, Use.nested]) {
          const result = query(source) as any;
          const tree = compileLambdaBody(result[stages][0].queryable);
          console.log(JSON.stringify([Array.from(result), source.map(tree)]));
        }

        const fused = Use.fused(source) as any;
        const predicate = compileLambdaBody(fused[stages][0].queryable);
        console.log(JSON.stringify([Array.from(fused), source.filter(predicate)]));
        """;

    private const string QueryResults =
        "[[2,4,6],[2,4,6]]\n"
        + "[[3,6,9],[3,6,9]]\n"
        + "[[11,12,13],[11,12,13]]\n"
        + "[[2,3,4],[2,3,4]]\n"
        + "[[3],[3]]";

    private static readonly (string Package, string Source)[] TwoPackages =
    [
        ("pkg-a", PackageA),
        ("pkg-b", PackageB),
    ];
}
