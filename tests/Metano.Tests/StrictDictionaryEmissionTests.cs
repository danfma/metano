namespace Metano.Tests;

/// <summary>
/// The dictionary shapes of #416 compile under <c>tsgo --strict</c> against the
/// runtime, with the two general emission gaps they exposed: an indexer write as
/// a <c>void</c> lambda body, and a class deriving from a runtime collection
/// that a type test asks about.
/// </summary>
public class StrictDictionaryEmissionTests
{
    [Test]
    public async Task ReadOnlyFrozenAndImmutableDictionaries_TypeCheck() =>
        await AssertTypeChecks(
            """
            using System;
            using System.Collections.Frozen;
            using System.Collections.Generic;
            using System.Collections.Immutable;
            using System.Collections.ObjectModel;

            [Transpile]
            public static class Probe
            {
                public static string Views(Dictionary<string, int> source)
                {
                    ReadOnlyDictionary<string, int> view = source.AsReadOnly();
                    var frozen = source.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
                    var byKey = new[] { "a" }.ToFrozenDictionary(k => k);
                    IReadOnlyDictionary<string, int> readOnly = frozen;
                    IDictionary<string, int> mutable = view;
                    var none = FrozenDictionary<string, int>.Empty;
                    var found = view.TryGetValue("a", out var hit);
                    return $"{view["a"]}{frozen.Keys.Length}{byKey.Count}{readOnly.Count}{mutable.Count}{none.Count}{found}{hit}{view.Keys.Count}";
                }

                public static string Snapshots(IImmutableDictionary<string, int> map)
                {
                    var next = map.Add("a", 1).SetItem("a", 2).Remove("b").RemoveRange(["c"]).Clear();
                    var has = next.TryGetKey("a", out var key);
                    return $"{next.Count}{has}{key}{next.Contains(KeyValuePair.Create("a", 1))}{next.GetValueOrDefault("a")}";
                }
            }
            """
        );

    [Test]
    public async Task ANullableKeyComparerOverNonNullKeys_TypeChecks() =>
        await AssertTypeChecks(
            """
            using System;
            using System.Collections.Frozen;
            using System.Collections.Generic;
            using System.Collections.Immutable;

            [Transpile]
            public static class Probe
            {
                public static FrozenDictionary<string, int> Copy(Dictionary<string, int> source) =>
                    source.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

                public static FrozenDictionary<string, string> ByKey(string[] words) =>
                    words.ToFrozenDictionary(word => word, StringComparer.OrdinalIgnoreCase);

                public static FrozenDictionary<string, int> Lengths(string[] words) =>
                    words.ToFrozenDictionary(word => word, word => word.Length, StringComparer.OrdinalIgnoreCase);

                public static ImmutableDictionary<string, int> Immutable(Dictionary<string, int> source) =>
                    source.ToImmutableDictionary(StringComparer.OrdinalIgnoreCase);

                public static ImmutableDictionary<string, string> ImmutableByKey(string[] words) =>
                    words.ToImmutableDictionary(word => word, StringComparer.OrdinalIgnoreCase);

                public static ImmutableDictionary<string, int> ImmutableLengths(string[] words) =>
                    words.ToImmutableDictionary(word => word, word => word.Length, StringComparer.OrdinalIgnoreCase);
            }
            """
        );

    [Test]
    public async Task IndexerWriteAsAVoidLambdaBody_DeclaresNoUntypedTemporary()
    {
        const string source = """
            using System;
            using System.Collections.Generic;

            [Transpile]
            public static class Probe
            {
                public static void Run(Action action) => action();

                public static void Write(Dictionary<string, int> map, List<int> list)
                {
                    Run(() => map["a"] = 1);
                    Run(() => map["a"] += 2);
                    Run(() => list[0] = 3);
                }

                public static void Compound(IDictionary<string, int> map, IList<int> list)
                {
                    Run(() => map["a"] += 2);
                    Run(() => map["a"]++);
                    Run(() => list[0] += 1);
                }
            }
            """;

        var probe = TranspileHelper.Transpile(source)["probe.ts"];

        // Each lambda shape is the write itself, with no temporary for its value.
        await Assert.That(probe).Contains("map.set(\"a\", 1);");
        await Assert.That(probe).Contains("map.set(\"a\", (map.get(\"a\") + 2) | 0);");
        await Assert.That(probe).Contains("list.set(0, 3);");
        await Assert.That(probe).Contains("map.set(\"a\", (map.get(\"a\") + 1) | 0);");
        await Assert.That(probe).Contains("list.set(0, (list.get(0) + 1) | 0);");
        await Assert.That(probe).DoesNotContain("let $");
        await AssertTypeChecks(source);
    }

    [Test]
    public async Task ASubclassOfARuntimeCollection_TypeChecks() =>
        await AssertTypeChecks(
            """
            using System;
            using System.Collections.Generic;
            using System.Collections.ObjectModel;

            [Transpile]
            public sealed class Scores : ReadOnlyDictionary<string, int>
            {
                public Scores(IDictionary<string, int> source) : base(source) { }

                public int Total => Dictionary.Count;
            }

            [Transpile]
            public class Names : Dictionary<string, int> { }

            [Transpile]
            public class Tags : HashSet<string> { }

            [Transpile]
            public class Jobs : Queue<int> { }

            [Transpile]
            public class Trail : Stack<int> { }

            [Transpile]
            public class Readable : ReadOnlyCollection<int>
            {
                public Readable(IList<int> list) : base(list) { }
            }

            [Transpile]
            public class Ordered : SortedSet<int> { }

            [Transpile]
            public class Ledger : SortedDictionary<string, int> { }

            [Transpile]
            public class Ranking : SortedList<string, int> { }

            [Transpile]
            public class Shared : System.Collections.Concurrent.ConcurrentDictionary<string, int> { }

            [Transpile]
            public static class Probe
            {
                public static Type[] Described() =>
                [
                    typeof(Scores), typeof(Names), typeof(Tags), typeof(Jobs),
                    typeof(Trail), typeof(Readable), typeof(Ordered), typeof(Ledger), typeof(Ranking), typeof(Shared),
                ];
            }
            """
        );

    [Test]
    public async Task ClosedDictionarySubclasses_TypeCheckUnderStrict() =>
        await AssertTypeChecks(
            """
            using System;
            using System.Collections.Generic;
            using System.Collections.ObjectModel;

            [Transpile]
            public sealed class ClosedView : ReadOnlyDictionary<string, int>
            {
                public ClosedView(IDictionary<string, int> source) : base(source) { }
            }

            [Transpile]
            public sealed class ClosedMap : Dictionary<string, int> { }

            [Transpile]
            public sealed class ClosedList : List<int> { }

            [Transpile]
            public static class Probe
            {
                public static Type ViewType() => typeof(ClosedView);
                public static Type MapType() => typeof(ClosedMap);
                public static Type ListType() => typeof(ClosedList);
            }
            """
        );

    private static async Task AssertTypeChecks(string source)
    {
        var (exitCode, errors) = await Support.StrictTypeCheck.Run(
            TranspileHelper.Transpile(source),
            new Dictionary<string, string>()
        );

        await Assert.That(errors).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }
}
