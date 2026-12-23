using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// In a generic class, a runtime collection's type argument slot and a dispatcher's check
/// write no read of the class's type parameter: the slot takes <c>UnknownType</c> and the
/// check admits any argument (#724).
/// </summary>
public class CollectionSlotInGenericClassTests
{
    [Test]
    public async Task ACollectionSlot_NeverTakesTheDescriptorOfTheClassTypeParameter()
    {
        var (files, _) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            using System.Collections.Generic;
            using System.Linq;
            [assembly: TranspileAssembly]

            public class Holder<T>
            {
                public bool Is(object value) => value is T;
                public List<T> Make<T>() => new List<T>();
                public List<T> Literal<T>(T item) => [item];
                public List<T> Copy<T>(IEnumerable<T> items) => items.ToList();
            }

            public class Bag<T>
            {
                public static List<T> Shared = new List<T>();
                public static List<T> Fresh => new List<T>();
                public List<string> Items = new();

                public Bag()
                {
                    List<T> Local() => new();
                    var built = Local();
                }

                public List<T> InLambda()
                {
                    Func<List<T>> build = () =>
                    {
                        List<T> Local() => new();

                        return Local();
                    };

                    return build();
                }

                public List<T> InStaticLocal()
                {
                    static List<T> Local() => new();

                    return Local();
                }
            }

            public static class Probe
            {
                public static string Run()
                {
                    var holder = new Holder<int>();
                    var bag = new Bag<int>();
                    object made = holder.Make<string>();
                    object literal = holder.Literal("a");
                    object copy = holder.Copy(new[] { "a" });
                    object items = bag.Items;

                    return $"{made is List<string>}|{literal is List<string>}|"
                        + $"{copy is List<string>}|{items is List<string>}|"
                        + $"{Bag<int>.Shared.Count}|{Bag<int>.Fresh.Count}|"
                        + $"{bag.InLambda().Count}|{bag.InStaticLocal().Count}|{holder.Is(1)}";
                }
            }
            """
        );

        var output = await Support.BunTestRunner.Run(
            files,
            "import { Probe } from './probe.ts';\nconsole.log(Probe.run());"
        );

        await Assert.That(output).IsEqualTo("True|True|True|True|0|0|0|0|True");
    }

    [Test]
    public async Task OverloadsThatDifferOnlyInAClassTypeArgument_AreStillReported()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            public interface IBag<V> { }

            public class Holder<T, U>
            {
                public bool Is(object value) => value is T || value is U;
                public string Put(IBag<T> bag) => "t";
                public string Put(IBag<U> bag) => "u";
            }
            """
        );

        await Assert
            .That(diagnostics.Select(d => d.Code))
            .Contains(DiagnosticCodes.AmbiguousRuntimeDispatch);

        await Assert.That(files["holder.ts"]).DoesNotContain("isType(args[0]");
    }
}
