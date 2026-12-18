using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// <c>ReadOnlyDictionary&lt;K, V&gt;</c> and <c>FrozenDictionary&lt;K, V&gt;</c>
/// as their metano-runtime classes (#416, spec 001 FR-124), their loud
/// <c>MS0001</c> gaps, and the Dart target's loud subset.
/// </summary>
public class ReadOnlyAndFrozenDictionaryTests
{
    private const string ReadOnlySource = """
        using System.Collections.Generic;
        using System.Collections.ObjectModel;

        [Transpile]
        public static class Views
        {
            public static ReadOnlyDictionary<string, int> Construct(Dictionary<string, int> source) =>
                new ReadOnlyDictionary<string, int>(source);

            public static ReadOnlyDictionary<string, int> Extension(IDictionary<string, int> source) =>
                source.AsReadOnly();

            public static ReadOnlyDictionary<string, int> None() => ReadOnlyDictionary<string, int>.Empty;

            public static string Read(ReadOnlyDictionary<string, int> view)
            {
                var found = view.TryGetValue("a", out var hit);
                var keys = view.Keys;
                return $"{view.Count}:{view["a"]}:{view.ContainsKey("b")}:{found}:{hit}:{view.GetValueOrDefault("z")}:{keys.Count}:{view.Values.Count}";
            }
        }
        """;

    private const string FrozenSource = """
        using System;
        using System.Collections.Frozen;
        using System.Collections.Generic;

        [Transpile]
        public static class Snapshots
        {
            public static FrozenDictionary<string, int> Copy(Dictionary<string, int> source) =>
                source.ToFrozenDictionary();

            public static FrozenDictionary<string, int> IgnoreCase(Dictionary<string, int> source) =>
                source.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

            public static FrozenDictionary<string, string> ByFirst(string[] words) =>
                words.ToFrozenDictionary(w => w[..1]);

            public static FrozenDictionary<string, int> Lengths(string[] words) =>
                words.ToFrozenDictionary(w => w, w => w.Length, StringComparer.OrdinalIgnoreCase);

            public static FrozenDictionary<string, int> Created(KeyValuePair<string, int> first) =>
                FrozenDictionary.Create(first);

            public static FrozenDictionary<string, int> None() => FrozenDictionary<string, int>.Empty;

            public static string Read(FrozenDictionary<string, int> frozen)
            {
                var found = frozen.TryGetValue("a", out var hit);
                return $"{frozen.Count}:{frozen["a"]}:{frozen.ContainsKey("b")}:{found}:{hit}:{frozen.GetValueOrDefault("z", 7)}:{frozen.Keys.Length}:{frozen.Values.Length}:{frozen.Comparer.Equals("a", "A")}";
            }
        }
        """;

    [Test]
    public async Task ReadOnlyDictionary_LowersToTheRuntimeView()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(ReadOnlySource);

        await Assert.That(diagnostics.Where(IsUnsupported)).IsEmpty();

        var views = files["views.ts"];

        await Assert.That(views).Contains("from \"metano-runtime/system/collections\"");
        await Assert.That(views).Contains("new ReadOnlyDictionary<string, number>(source");
        await Assert.That(views).Contains("ReadOnlyDictionary.empty(");
        await Assert.That(views).Contains("view.count");
        await Assert.That(views).Contains("view.get(\"a\")");
        await Assert.That(views).Contains("view.containsKey(\"b\")");
        await Assert.That(views).Contains("view.tryGetValue(\"a\", 0)");
        await Assert.That(views).Contains("view.keys");
        await Assert.That(views).Contains("keys.count");
        await Assert.That(views).Contains("view.values.count");
        await Assert.That(views).DoesNotContain("asReadOnly()");
    }

    [Test]
    public async Task FrozenDictionary_LowersToTheRuntimeSnapshot()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(FrozenSource);

        await Assert.That(diagnostics.Where(IsUnsupported)).IsEmpty();

        var snapshots = files["snapshots.ts"];

        await Assert.That(snapshots).Contains("from \"metano-runtime/system/collections\"");
        await Assert.That(snapshots).Contains("FrozenDictionary.from(source");
        await Assert.That(snapshots).Contains("FrozenDictionary.fromKeys(words");
        await Assert.That(snapshots).Contains("FrozenDictionary.fromSelectors(words");
        await Assert.That(snapshots).Contains("FrozenDictionary.from([first])");
        await Assert.That(snapshots).DoesNotContain("$0");
        await Assert.That(snapshots).DoesNotContain("$1");
        await Assert.That(snapshots).DoesNotContain("$this");
        await Assert.That(snapshots).Contains("FrozenDictionary.empty(");
        await Assert.That(snapshots).Contains("frozen.count");
        await Assert.That(snapshots).Contains("frozen.get(\"a\")");
        await Assert.That(snapshots).Contains("frozen.tryGetValue(\"a\", 0)");
        await Assert.That(snapshots).Contains("frozen.keys.count");
        await Assert.That(snapshots).Contains("frozen.comparer.equals(");
        await Assert.That(snapshots).DoesNotContain("toFrozenDictionary");
    }

    [Test]
    public async Task UnmappedFrozenDictionaryMembers_ReportMs0001()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            using System.Collections.Frozen;
            using System.Collections.Generic;

            [Transpile]
            public static class Probe
            {
                public static void Copy(FrozenDictionary<string, int> frozen, KeyValuePair<string, int>[] target) =>
                    frozen.CopyTo(target.AsSpan());

                public static int Reference(FrozenDictionary<string, int> frozen) =>
                    frozen.GetValueRefOrNullRef("a");

                public static bool Alternate(FrozenDictionary<string, int> frozen) =>
                    frozen.TryGetAlternateLookup<ReadOnlySpan<char>>(out _);

                public static int Lookup(FrozenDictionary<string, int> frozen) =>
                    frozen.GetAlternateLookup<ReadOnlySpan<char>>()["a"];
            }
            """
        );

        var messages = string.Join("\n", diagnostics.Where(IsUnsupported).Select(d => d.Message));

        await Assert.That(messages).Contains("CopyTo");
        await Assert.That(messages).Contains("GetValueRefOrNullRef");
        await Assert.That(messages).Contains("TryGetAlternateLookup");
        await Assert.That(messages).Contains("GetAlternateLookup");
    }

    [Test]
    public async Task JsonContext_DescribesBothAsKeyedObjectsThatCannotBeRead()
    {
        var files = TranspileHelper.Transpile(
            """
            using System.Collections.Frozen;
            using System.Collections.ObjectModel;
            using System.Text.Json.Serialization;

            [Transpile]
            public sealed record Bag(
                ReadOnlyDictionary<string, int> Views,
                FrozenDictionary<string, int> Frozen
            );

            [Transpile]
            [JsonSerializable(typeof(Bag))]
            public partial class BagContext : JsonSerializerContext
            {
                public BagContext() : base(new System.Text.Json.JsonSerializerOptions()) { }
                protected override System.Text.Json.JsonSerializerOptions? GeneratedSerializerOptions => null;
                public override System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(System.Type type) => null;
            }
            """
        );

        var context = files["bag-context.ts"];

        await Assert.That(context).Contains("kind: \"readOnlyDictionary\"");
        await Assert.That(context).Contains("kind: \"frozenDictionary\"");

        await Assert
            .That(context)
            .Contains("Deserialization of types without a parameterless constructor");

        await Assert.That(context).Contains("is abstract, an interface, or is read only");
    }

    [Test]
    public async Task AsReadOnly_BuildsTheViewOfTheOverloadThatBound()
    {
        var files = TranspileHelper.Transpile(
            """
            using System.Collections.Generic;
            using System.Collections.ObjectModel;

            [Transpile]
            public static class Views
            {
                public static ReadOnlyCollection<int> List(IList<int> source) => source.AsReadOnly();

                public static ReadOnlyCollection<int> StaticList(IList<int> source) =>
                    CollectionExtensions.AsReadOnly(source);

                public static ReadOnlyDictionary<string, int> Map(IDictionary<string, int> source) =>
                    CollectionExtensions.AsReadOnly(source);
            }
            """
        );

        var views = files["views.ts"];

        await Assert.That(views).Contains("new ReadOnlyList<number>(source");
        await Assert.That(views).Contains("new ReadOnlyDictionary<string, number>(source");
        await Assert.That(views).DoesNotContain("$T1");
        await Assert.That(views).DoesNotContain("CollectionExtensions");
        await Assert.That(views.Split("new ReadOnlyList<").Length - 1).IsEqualTo(2);
    }

    [Test]
    public async Task AsReadOnly_DescribesTheViewWithItsTypeArguments()
    {
        var files = TranspileHelper.Transpile(
            """
            using System.Collections.Generic;
            using System.Collections.ObjectModel;

            [Transpile]
            public static class Views
            {
                public static bool Map(IDictionary<string, int> source)
                {
                    object view = source.AsReadOnly();
                    return view is ReadOnlyDictionary<int, int>;
                }

                public static bool List(IList<int> source)
                {
                    object view = source.AsReadOnly();
                    return view is ReadOnlyCollection<long>;
                }
            }
            """
        );

        var views = files["views.ts"];

        await Assert.That(views).Contains("(source, [StringType, Int32Type])");
        await Assert.That(views).Contains("(source, [Int32Type])");
        await Assert.That(views).DoesNotContain("UnknownType");
    }

    [Test]
    public async Task Dart_OnlyIteratesTheFrozenKeysAndValues()
    {
        var (_, diagnostics) = DartTranspileHelper.Transpile(
            """
            using System.Collections.Frozen;

            [Transpile]
            public class Lookup
            {
                public string First(FrozenDictionary<string, int> frozen) => frozen.Keys[0];

                public int Last(FrozenDictionary<string, int> frozen) => frozen.Values[^1];

                public int Sum(FrozenDictionary<string, int> frozen)
                {
                    var total = 0;

                    foreach (var value in (frozen.Values))
                        total += value;

                    return total + frozen.Keys.Length;
                }
            }
            """
        );

        var messages = diagnostics.Where(IsUnsupported).Select(d => d.Message).ToList();

        await Assert.That(messages.Count).IsEqualTo(2);
        await Assert.That(string.Join("\n", messages)).Contains("'Keys' used other than");
        await Assert.That(string.Join("\n", messages)).Contains("'Values' used other than");
    }

    [Test]
    public async Task Dart_KeepsTheMapReadsAndRejectsTheRest()
    {
        const string source = """
            using System.Collections.Frozen;
            using System.Collections.Generic;
            using System.Collections.ObjectModel;

            [Transpile]
            public class Lookup
            {
                public int Reads(ReadOnlyDictionary<string, int> view, FrozenDictionary<string, int> frozen) =>
                    view.Count + view["a"] + frozen.Count + frozen["a"] + (view.ContainsKey("b") ? 1 : 0);

                public ReadOnlyDictionary<string, int> Construct(Dictionary<string, int> source) =>
                    new ReadOnlyDictionary<string, int>(source);

                public ReadOnlyDictionary<string, int> Extension(Dictionary<string, int> source) =>
                    source.AsReadOnly();

                public FrozenDictionary<string, int> Copy(Dictionary<string, int> source) =>
                    source.ToFrozenDictionary();

                public FrozenDictionary<string, int> None() => FrozenDictionary<string, int>.Empty;

                public bool Try(FrozenDictionary<string, int> frozen) => frozen.TryGetValue("a", out _);

                public int Named(FrozenDictionary<string, int> frozen) =>
                    CollectionExtensions.GetValueOrDefault(key: "a", dictionary: frozen);
            }
            """;

        var (files, diagnostics) = DartTranspileHelper.Transpile(source);

        var dart = string.Join("\n", files.Values);

        await Assert.That(dart).Contains("Map<String, int>");
        await Assert.That(dart).Contains("view.length");
        await Assert.That(dart).Contains("frozen.length");
        await Assert.That(dart).Contains("view.containsKey('b')");

        var messages = string.Join("\n", diagnostics.Where(IsUnsupported).Select(d => d.Message));

        await Assert.That(messages).Contains("'ReadOnlyDictionary' constructor");
        await Assert.That(messages).Contains("AsReadOnly");
        await Assert.That(messages).Contains("ToFrozenDictionary");
        await Assert.That(messages).Contains("'Empty'");
        await Assert.That(messages).Contains("TryGetValue");
        await Assert.That(messages).Contains("GetValueOrDefault");
        await Assert.That(diagnostics.Count(IsUnsupported)).IsEqualTo(6);
    }

    private static bool IsUnsupported(MetanoDiagnostic diagnostic) =>
        diagnostic.Code == DiagnosticCodes.UnsupportedFeature;
}
