using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// <c>ReadOnlyDictionary&lt;K, V&gt;</c> and <c>FrozenDictionary&lt;K, V&gt;</c>
/// as their metano-runtime classes (#416, spec 001 FR-125), their loud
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
        await Assert.That(diagnostics.Count(IsUnsupported)).IsEqualTo(4);
    }

    [Test]
    public async Task RejectedAlternateLookup_KeepsOutLocalAndTypeChecksUnderStrict()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            using System.Collections.Frozen;

            [Transpile]
            public static class Probe
            {
                public static bool Contains(FrozenDictionary<string, int> frozen, string key)
                {
                    if (frozen.TryGetAlternateLookup<ReadOnlySpan<char>>(out var lookup))
                        return lookup.ContainsKey(key);

                    return false;
                }
            }
            """
        );

        var rejectedCalls = diagnostics
            .Where(IsUnsupported)
            .Where(d => d.Message.Contains("this target's runtime collection"))
            .ToList();

        await Assert.That(rejectedCalls.Count).IsEqualTo(1);
        await Assert.That(rejectedCalls[0].Message).Contains("TryGetAlternateLookup");
        await Assert.That(files["probe.ts"]).Contains("let lookup: any;");
        await Assert.That(files["probe.ts"]).DoesNotContain("AlternateLookup<");

        var (exitCode, errors) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(errors).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task DictionaryEnumerators_HaveRuntimeMappingsAndTypeCheck()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Collections.Frozen;
            using System.Collections.Generic;
            using System.Collections.ObjectModel;

            [Transpile]
            public static class Probe
            {
                public static IEnumerator<KeyValuePair<string, int>> View(ReadOnlyDictionary<string, int> view) =>
                    view.GetEnumerator();

                public static IEnumerator<KeyValuePair<string, int>> Frozen(FrozenDictionary<string, int> frozen) =>
                    frozen.GetEnumerator();
            }
            """
        );

        await Assert.That(diagnostics.Where(IsUnsupported)).IsEmpty();
        await Assert.That(files["probe.ts"]).Contains("view[Symbol.iterator]()");
        await Assert.That(files["probe.ts"]).Contains("frozen[Symbol.iterator]()");

        var (exitCode, errors) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(errors).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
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
    [Arguments("source.AsReadOnly()", "source.asReadOnly()")]
    [Arguments(
        "CollectionExtensions.AsReadOnly(source)",
        "CollectionExtensions.asReadOnly(source)"
    )]
    public async Task AsReadOnly_OfASetStaysTheUnmappedCallAndIsReported(
        string call,
        string emitted
    )
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System.Collections.Generic;

            [Transpile]
            public static class Probe
            {
                public static object Set(ISet<int> source) => {{call}};
            }
            """
        );

        var messages = diagnostics
            .Where(IsUnsupported)
            .Select(diagnostic => diagnostic.Message)
            .ToList();

        await Assert.That(files["probe.ts"]).Contains(emitted);
        await Assert.That(messages.Count).IsEqualTo(1);
        await Assert.That(messages[0]).Contains("AsReadOnly");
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

    [Test]
    [Arguments("public object? As(object value) => value as FrozenDictionary<string, int>;")]
    [Arguments("public bool Is(object value) => value is ReadOnlyDictionary<string, int>;")]
    [Arguments(
        "public bool Declared(object value) => value is FrozenDictionary<string, int> found && found.Count > 0;"
    )]
    [Arguments("public bool Typed(object value) => value is not FrozenDictionary<string, int>;")]
    [Arguments(
        "public bool Braced(object value) => value is FrozenDictionary<string, int> { Count: 1 };"
    )]
    [Arguments(
        "public int Arm(object value) => value switch { FrozenDictionary<string, int> found => found.Count, _ => 0 };"
    )]
    [Arguments(
        "public int Bare(object value) => value switch { ReadOnlyDictionary<string, int> => 1, _ => 0 };"
    )]
    [Arguments("public int Cast(object value) => ((ReadOnlyDictionary<string, int>)value).Count;")]
    [Arguments("public bool Nested(object value) => value is List<FrozenDictionary<string, int>>;")]
    [Arguments(
        "public int Label(object value) { switch (value) { case FrozenDictionary<string, int> found: return found.Count; default: return 0; } }"
    )]
    [Arguments(
        "public int BareLabel(object value) { switch (value) { case FrozenDictionary<string, int>: return 1; default: return 0; } }"
    )]
    public async Task Dart_ReportsATypeTestNamingAReadOnlyOrFrozenDictionary(string member)
    {
        var (_, diagnostics) = DartTranspileHelper.Transpile(DartClassWith(member));

        var messages = diagnostics
            .Where(IsUnsupported)
            .Select(diagnostic => diagnostic.Message)
            .Where(message => message.Contains("cannot be told apart from any other map"));

        // The Dart printer also reports a bound type pattern, which it cannot print.
        await Assert.That(messages.Count()).IsEqualTo(1);
    }

    [Test]
    [Arguments(
        "public void Local(ReadOnlyDictionary<string, int> view) { IDictionary<string, int> map = view; map[\"a\"] = 1; }"
    )]
    [Arguments(
        "public IDictionary<string, int> Returned(FrozenDictionary<string, int> frozen) => frozen;"
    )]
    [Arguments(
        "public void Entries(FrozenDictionary<string, int> frozen) { ICollection<KeyValuePair<string, int>> entries = frozen; entries.Clear(); }"
    )]
    [Arguments(
        "public void Argument(ReadOnlyDictionary<string, int> view) => Fill(view); public void Fill(IDictionary<string, int> map) => map[\"a\"] = 1;"
    )]
    [Arguments(
        "public void Explicit(ReadOnlyDictionary<string, int> view) => ((IDictionary<string, int>)view)[\"a\"] = 1;"
    )]
    [Arguments(
        "public object? AsMap(FrozenDictionary<string, int> frozen) => frozen as IDictionary<string, int>;"
    )]
    [Arguments(
        "public IDictionary<string, int> Either(bool flag, ReadOnlyDictionary<string, int> view, Dictionary<string, int> map) => flag ? view : map;"
    )]
    [Arguments(
        "public IDictionary<string, int> Fallback(IDictionary<string, int>? map, FrozenDictionary<string, int> frozen) => map ?? frozen;"
    )]
    [Arguments(
        "public IDictionary<string, int>[] Listed(FrozenDictionary<string, int> frozen) => new IDictionary<string, int>[] { frozen };"
    )]
    [Arguments(
        "public bool Added(FrozenDictionary<string, int> frozen) => frozen.TryAdd(\"a\", 1);"
    )]
    [Arguments(
        "public void Bound(FrozenDictionary<string, int> frozen) { if (frozen is IDictionary<string, int> map) map[\"a\"] = 1; }"
    )]
    [Arguments(
        "public void Switched(FrozenDictionary<string, int> frozen) { switch (frozen) { case ICollection<KeyValuePair<string, int>> entries: entries.Clear(); break; } }"
    )]
    [Arguments(
        "public IDictionary<string, int> Pick(FrozenDictionary<string, int>? frozen, IDictionary<string, int> map) => frozen ?? map;"
    )]
    [Arguments(
        "public void Go(FrozenDictionary<string, int> frozen) => Fill(frozen); public static void Fill<T>(T map) where T : IDictionary<string, int> => map[\"a\"] = 1;"
    )]
    [Arguments(
        "public IEnumerable<IDictionary<string, int>> All(List<ReadOnlyDictionary<string, int>> views) => views;"
    )]
    [Arguments(
        "public void Each(List<ReadOnlyDictionary<string, int>> views) { foreach (IDictionary<string, int> map in views) map[\"a\"] = 1; }"
    )]
    public async Task Dart_ReportsAReadOnlyOrFrozenDictionaryViewedAsMutable(string member)
    {
        var (_, diagnostics) = DartTranspileHelper.Transpile(DartClassWith(member));

        var messages = diagnostics
            .Where(IsUnsupported)
            .Select(diagnostic => diagnostic.Message)
            .Where(message => message.Contains("takes writes"));

        // The Dart printer also reports a bound type pattern, which it cannot print.
        await Assert.That(messages.Count()).IsEqualTo(1);
    }

    [Test]
    public async Task Dart_AcceptsTheReadOnlyViewsAndTheTestsOfOtherDictionaries()
    {
        var (_, diagnostics) = DartTranspileHelper.Transpile(
            DartClassWith(
                """
                public IReadOnlyDictionary<string, int> Read(FrozenDictionary<string, int> frozen) => frozen;

                public IDictionary<string, int> Own(Dictionary<string, int> map) => map;

                public bool Other(object value) => value is Dictionary<string, int>;

                public bool Present(FrozenDictionary<string, int>? frozen) => frozen is not null;

                public bool Filled(FrozenDictionary<string, int> frozen) => frozen.Count > 0;

                public FrozenDictionary<string, int> Same(FrozenDictionary<string, int> frozen) =>
                    (FrozenDictionary<string, int>)frozen;

                public FrozenDictionary<string, int>? Missing() => (FrozenDictionary<string, int>?)null;

                public IDictionary<string, FrozenDictionary<string, int>> Keyed(Dictionary<string, FrozenDictionary<string, int>> map) => map;

                public IEnumerable<FrozenDictionary<string, int>> Listed(List<FrozenDictionary<string, int>> all) => all;

                public bool Answers(FrozenDictionary<string, int> frozen) => frozen is IDictionary<string, int>;
                """
            )
        );

        await Assert.That(diagnostics.Where(IsUnsupported)).IsEmpty();
    }

    [Test]
    [Arguments(
        "public void Assigned(FrozenDictionary<string, int> frozen) { IDictionary<string, int> map = (FrozenDictionary<string, int>)frozen; }"
    )]
    [Arguments(
        "public IDictionary<string, int> Returned(FrozenDictionary<string, int> frozen) => (FrozenDictionary<string, int>)frozen;"
    )]
    [Arguments(
        "public IDictionary<string, int> Either(FrozenDictionary<string, int>? frozen, IDictionary<string, int> map) => ((FrozenDictionary<string, int>?)frozen) ?? map;"
    )]
    [Arguments(
        "public bool? Added(FrozenDictionary<string, int>? frozen) => frozen?.TryAdd(\"a\", 1);"
    )]
    [Arguments(
        "public IDictionary<string, int>[] Spread(FrozenDictionary<string, int>[] views) => [.. views];"
    )]
    public async Task Dart_ReportsNestedAndConditionalWritableViews(string member)
    {
        var (_, diagnostics) = DartTranspileHelper.Transpile(DartClassWith(member));

        await Assert
            .That(diagnostics.Count(d => IsUnsupported(d) && d.Message.Contains("takes writes")))
            .IsEqualTo(1);
    }

    [Test]
    [Arguments(
        "public object? Comparer(FrozenDictionary<string, int>? frozen) => frozen?.Comparer;",
        "Comparer"
    )]
    [Arguments(
        "public string? First(FrozenDictionary<string, int>? frozen) => frozen?.Keys[0];",
        "Keys"
    )]
    [Arguments(
        "public int? Last(FrozenDictionary<string, int>? frozen) => frozen?.Values[^1];",
        "Values"
    )]
    [Arguments("public FrozenDictionary<string, int> Empty() => [];", "collection expression")]
    [Arguments(
        "public FrozenDictionary<string, int> CastEmpty() => (FrozenDictionary<string, int>)[];",
        "collection expression"
    )]
    [Arguments(
        "public bool ComparerPattern(FrozenDictionary<string, int> frozen) => frozen is { Comparer: not null };",
        "Comparer"
    )]
    [Arguments(
        "public bool KeysPattern(FrozenDictionary<string, int> frozen) => frozen is { Keys: var k };",
        "Keys"
    )]
    public async Task Dart_ReportsUnsupportedConditionalAndPatternMembers(
        string member,
        string message
    )
    {
        var (_, diagnostics) = DartTranspileHelper.Transpile(DartClassWith(member));

        await Assert
            .That(diagnostics.Count(d => IsUnsupported(d) && d.Message.Contains(message)))
            .IsEqualTo(1);
    }

    [Test]
    public async Task Dart_AcceptsConditionalLengthAndUserNamedFactories()
    {
        var (_, diagnostics) = DartTranspileHelper.Transpile(
            DartClassWith(
                """
                public int? Length(FrozenDictionary<string, int>? frozen) => frozen?.Keys.Length;
                public bool LengthPattern(FrozenDictionary<string, int> frozen) => frozen is { Keys.Length: > 0 };
                public ReadOnlyDictionary<string, int> AsReadOnly() => null!;
                public ReadOnlyDictionary<string, int> UserFactory() => AsReadOnly();
                public int GetValueOrDefault() => 1;
                public int UserDefault() => GetValueOrDefault();
                """
            )
        );

        await Assert.That(diagnostics.Where(IsUnsupported)).IsEmpty();
    }

    [Test]
    [Arguments(
        "public int Property(Holder<FrozenDictionary<string, int>> holder) => holder.Value;"
    )]
    [Arguments("public int Field(Holder<FrozenDictionary<string, int>> holder) => holder.Field;")]
    [Arguments("public int Index(Holder<FrozenDictionary<string, int>> holder) => holder[\"a\"];")]
    [Arguments(
        "public int? ConditionalIndex(Holder<FrozenDictionary<string, int>>? holder) => holder?[\"a\"];"
    )]
    [Arguments(
        "public int Nested(Holder<FrozenDictionary<string, int>>.Nested holder) => holder.Value;"
    )]
    public async Task Dart_ReportsWritableConstraintsOnMemberContainers(string member)
    {
        var (_, diagnostics) = DartTranspileHelper.Transpile(
            DartClassWith(member)
                + """

                public class Holder<T> where T : System.Collections.Generic.IDictionary<string, int>
                {
                    public int Value => 1;
                    public int Field;
                    public int this[string key] => 1;
                    public class Nested { public int Value => 1; }
                }
                """
        );

        await Assert
            .That(diagnostics.Count(d => IsUnsupported(d) && d.Message.Contains("takes writes")))
            .IsEqualTo(1);
    }

    private static string DartClassWith(string members) =>
        $$"""
            using System.Collections.Frozen;
            using System.Collections.Generic;
            using System.Collections.ObjectModel;

            [Transpile]
            public class Lookup
            {
                {{members}}
            }
            """;

    private static bool IsUnsupported(MetanoDiagnostic diagnostic) =>
        diagnostic.Code == DiagnosticCodes.UnsupportedFeature;
}
