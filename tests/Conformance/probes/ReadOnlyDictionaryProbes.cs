using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Conformance;

public sealed record DictionaryKeyRecord(string Name, int Rank);

public sealed record DictionaryBag(
    ReadOnlyDictionary<string, int> Views,
    FrozenDictionary<string, int> Frozen,
    IImmutableDictionary<string, int> Snapshots
);

public sealed record FrozenOnlyBag(FrozenDictionary<string, int> Frozen);

[JsonSerializable(typeof(DictionaryBag))]
[JsonSerializable(typeof(FrozenOnlyBag))]
public partial class DictionaryBagContext : JsonSerializerContext;

public sealed class ScoreBook : ReadOnlyDictionary<string, int>
{
    public ScoreBook(IDictionary<string, int> scores)
        : base(scores) { }

    public int Total() => Dictionary.Values.Sum();
}

static class DictionaryText
{
    public static string Pairs<TKey, TValue>(IEnumerable<KeyValuePair<TKey, TValue>> map) =>
        string.Join(",", map.Select(p => $"{p.Key}={p.Value}").OrderBy(x => x));

    public static string Thrown(Action action)
    {
        try
        {
            action();
            return "ok";
        }
        catch (Exception error)
        {
            return $"{error.GetType().Name}:{error.Message}";
        }
    }

    public static string ThrownName(Action action)
    {
        try
        {
            action();
            return "ok";
        }
        catch (Exception error)
        {
            return error.GetType().Name;
        }
    }
}

/// <summary>
/// Spec 001 FR-124 (#416): <c>ReadOnlyDictionary&lt;K, V&gt;</c> as the runtime
/// read-only view over another dictionary.
/// </summary>
public static class ReadOnlyDictionaryProbes
{
    static Dictionary<string, int> Source() => new() { ["a"] = 1, ["b"] = 2 };

    public static string LiveView()
    {
        var source = Source();
        var view = new ReadOnlyDictionary<string, int>(source);
        var extension = source.AsReadOnly();
        source["c"] = 3;
        source.Remove("a");
        return $"{view.Count}:{extension.Count}:{DictionaryText.Pairs(view)}:{string.Join(",", view.Keys.OrderBy(k => k))}";
    }

    public static string Lookups()
    {
        var view = new ReadOnlyDictionary<string, int>(Source());
        var found = view.TryGetValue("a", out var hit);
        var missed = view.TryGetValue("z", out var miss);
        return $"{view["b"]}:{view.ContainsKey("a")}:{view.ContainsKey("z")}:{found}:{hit}:{missed}:{miss}:{view.GetValueOrDefault("a")}:{view.GetValueOrDefault("z")}:{view.GetValueOrDefault("z", 9)}";
    }

    public static string ReferenceValuesMiss()
    {
        var view = new ReadOnlyDictionary<string, string>(
            new Dictionary<string, string> { ["a"] = "x" }
        );

        var found = view.TryGetValue("z", out var value);
        return $"{found}:{value is null}:{view.GetValueOrDefault("z") is null}";
    }

    public static string Views()
    {
        var view = new ReadOnlyDictionary<string, int>(Source());
        var keys = view.Keys;
        var values = view.Values;
        var copy = new string[keys.Count];
        keys.CopyTo(copy, 0);
        return $"{keys.Count}:{values.Count}:{keys.Contains("b")}:{keys.Contains("z")}:{values.Sum()}:{string.Join(",", copy.OrderBy(k => k))}:{view.Keys.Count}:{view.Values.Count}";
    }

    public static string MissingAndNullKeys()
    {
        var view = new ReadOnlyDictionary<string, int>(Source());
        return $"{DictionaryText.Thrown(() => _ = view["z"])}|{DictionaryText.Thrown(() => view.ContainsKey(null))}|{DictionaryText.Thrown(() => view.TryGetValue(null, out _))}";
    }

    public static string NullSource() =>
        DictionaryText.Thrown(() => _ = new ReadOnlyDictionary<string, int>(null))
        + "|"
        + DictionaryText.Thrown(() => _ = ((IDictionary<string, int>)null).AsReadOnly());

    public static string MutatorsThrow()
    {
        IDictionary<string, int> view = new ReadOnlyDictionary<string, int>(Source());
        var add = DictionaryText.Thrown(() => view.Add("c", 3));
        var set = DictionaryText.Thrown(() => view["a"] = 9);
        var compound = DictionaryText.Thrown(() => view["a"] += 9);
        var remove = DictionaryText.Thrown(() => view.Remove("a"));
        var removeMissing = DictionaryText.Thrown(() => view.Remove("z"));
        var clear = DictionaryText.Thrown(() => view.Clear());
        return $"{add}|{set}|{compound}|{remove}|{removeMissing}|{clear}|{view.Count}|{view["a"]}";
    }

    public static string EmptyView()
    {
        var empty = ReadOnlyDictionary<string, int>.Empty;
        return $"{empty.Count}:{empty.ContainsKey("a")}:{ReferenceEquals(empty, ReadOnlyDictionary<string, int>.Empty)}";
    }

    public static string EnumerationSeesModification()
    {
        var source = Source();
        var view = new ReadOnlyDictionary<string, int>(source);

        return DictionaryText.ThrownName(() =>
        {
            foreach (var pair in view)
                source[pair.Key + "!"] = 1;
        });
    }

    public static string Deconstructed()
    {
        var total = 0;
        var keys = "";

        foreach (var (key, value) in new ReadOnlyDictionary<string, int>(Source()))
        {
            keys += key;
            total += value;
        }

        return $"{keys}:{total}";
    }

    public static string OverOtherDictionaries()
    {
        var sorted = new ReadOnlyDictionary<int, string>(
            new SortedDictionary<int, string> { [2] = "b", [1] = "a" }
        );

        var concurrent = new ReadOnlyDictionary<string, int>(
            new ConcurrentDictionary<string, int>([KeyValuePair.Create("k", 5)])
        );

        var nested = new ReadOnlyDictionary<int, string>(sorted);
        return $"{string.Join(",", sorted.Keys)}:{string.Join(",", sorted.Values)}:{concurrent["k"]}:{nested.Count}";
    }

    public static string ComparerFollowsTheSource()
    {
        var view = new ReadOnlyDictionary<string, int>(
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["A"] = 1 }
        );

        return $"{view.ContainsKey("a")}:{view["a"]}:{view.Keys.Contains("a")}";
    }

    public static string AsInterfaces()
    {
        var view = new ReadOnlyDictionary<string, int>(Source());
        IReadOnlyDictionary<string, int> readOnly = view;
        IDictionary<string, int> mutable = view;
        return $"{readOnly.Count}:{readOnly["a"]}:{string.Join(",", readOnly.Keys.OrderBy(k => k))}:{mutable.Count}:{mutable.ContainsKey("b")}:{readOnly.GetValueOrDefault("b")}";
    }

    public static string TypeTests()
    {
        object view = new ReadOnlyDictionary<string, int>(Source());
        return $"{view is ReadOnlyDictionary<string, int>}:{view is Dictionary<string, int>}:{view is IReadOnlyDictionary<string, int>}:{view is IDictionary<string, int>}:{view is ReadOnlyDictionary<int, int>}";
    }

    public static string ListAsReadOnly()
    {
        IList<int> source = new List<int> { 1, 2 };
        var view = source.AsReadOnly();
        var staticView = CollectionExtensions.AsReadOnly(source);
        source.Add(3);
        return $"{view.Count}:{staticView.Count}:{view[2]}";
    }

    public static string ArrayAsReadOnly()
    {
        var source = new[] { 1, 2 };
        var view = source.AsReadOnly();
        source[0] = 5;
        return $"{view.Count}:{view[0]}";
    }

    public static string NullListAsReadOnly() =>
        DictionaryText.Thrown(() => _ = ((IList<int>)null).AsReadOnly());

    public static string StaticAsReadOnly()
    {
        IDictionary<string, int> source = Source();
        var view = CollectionExtensions.AsReadOnly(source);
        source["c"] = 3;
        return $"{view.Count}:{view["c"]}";
    }

    public static string AsReadOnlyTypeTests()
    {
        IDictionary<string, int> map = Source();
        IList<int> list = new List<int> { 1 };
        object view = map.AsReadOnly();
        object staticView = CollectionExtensions.AsReadOnly(map);
        object listView = list.AsReadOnly();
        return $"{view is ReadOnlyDictionary<string, int>}:{view is ReadOnlyDictionary<int, int>}:{staticView is ReadOnlyDictionary<int, int>}:{listView is ReadOnlyCollection<int>}:{listView is ReadOnlyCollection<long>}";
    }

    public static string Subclass()
    {
        var book = new ScoreBook(Source());
        return $"{book.Count}:{book["b"]}:{book.Total()}:{book is ReadOnlyDictionary<string, int>}";
    }

    public static string SerializesAsAnObject() =>
        JsonSerializer
            .Serialize(
                new DictionaryBag(
                    new ReadOnlyDictionary<string, int>(Source()),
                    Source().ToFrozenDictionary(),
                    ImmutableDictionary.CreateRange(Source())
                ),
                DictionaryBagContext.Default.DictionaryBag
            )
            .Length.ToString();

    public static string CannotBeDeserialized()
    {
        var views = DictionaryText.Thrown(() =>
            JsonSerializer.Deserialize(
                "{\"Views\":{\"a\":1},\"Frozen\":null,\"Snapshots\":null}",
                DictionaryBagContext.Default.DictionaryBag
            )
        );

        var frozen = DictionaryText.ThrownName(() =>
            JsonSerializer.Deserialize(
                "{\"Frozen\":{\"a\":1}}",
                DictionaryBagContext.Default.FrozenOnlyBag
            )
        );

        return $"{views.Split(':')[0]}|{frozen}";
    }
}

/// <summary>
/// Spec 001 FR-124 (#416): <c>FrozenDictionary&lt;K, V&gt;</c> as the runtime
/// snapshot dictionary. .NET leaves its enumeration order unspecified, so the
/// rows print sorted.
/// </summary>
public static class FrozenDictionaryProbes
{
    static Dictionary<string, int> Source() => new() { ["a"] = 1, ["b"] = 2 };

    public static string Snapshot()
    {
        var source = Source();
        var frozen = source.ToFrozenDictionary();
        source["c"] = 3;
        source["a"] = 100;
        return $"{frozen.Count}:{frozen["a"]}:{frozen.ContainsKey("c")}:{DictionaryText.Pairs(frozen)}";
    }

    public static string Lookups()
    {
        var frozen = Source().ToFrozenDictionary();
        var found = frozen.TryGetValue("a", out var hit);
        var missed = frozen.TryGetValue("z", out var miss);
        return $"{frozen["b"]}:{found}:{hit}:{missed}:{miss}:{frozen.GetValueOrDefault("a")}:{frozen.GetValueOrDefault("z")}:{frozen.GetValueOrDefault("z", 7)}";
    }

    public static string KeysAndValues()
    {
        var frozen = Source().ToFrozenDictionary();
        var keys = frozen.Keys;
        var values = frozen.Values;
        var total = 0;

        for (var i = 0; i < values.Length; i++)
            total += values[i];

        return $"{keys.Length}:{values.Length}:{total}:{keys.IsEmpty}:{keys.Contains("a")}:{string.Join(",", keys.OrderBy(k => k))}";
    }

    public static string Comparers()
    {
        var insensitive = Source().ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

        var notInherited = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["A"] = 1,
        }.ToFrozenDictionary();

        return $"{insensitive.ContainsKey("A")}:{insensitive["B"]}:{notInherited.ContainsKey("a")}:{insensitive.Comparer.Equals("x", "X")}:{notInherited.Comparer.Equals("x", "X")}";
    }

    public static string LastDuplicateWins()
    {
        var pairs = new[]
        {
            KeyValuePair.Create("a", 1),
            KeyValuePair.Create("b", 2),
            KeyValuePair.Create("a", 3),
        };

        var fromPairs = pairs.ToFrozenDictionary();
        var created = FrozenDictionary.Create(pairs[0], pairs[2]);

        var insensitive = FrozenDictionary.Create(
            StringComparer.OrdinalIgnoreCase,
            KeyValuePair.Create("a", 1),
            KeyValuePair.Create("A", 2)
        );

        return $"{DictionaryText.Pairs(fromPairs)}|{DictionaryText.Pairs(created)}|{insensitive.Count}:{insensitive["a"]}";
    }

    public static string Selectors()
    {
        var words = new[] { "one", "three" };
        var byFirst = words.ToFrozenDictionary(w => w[..1]);
        var lengths = words.ToFrozenDictionary(w => w, w => w.Length);
        var ignoring = words.ToFrozenDictionary(w => w, StringComparer.OrdinalIgnoreCase);
        var projected = words.Select(w => w + "!").ToFrozenDictionary(w => w, w => 1);
        return $"{DictionaryText.Pairs(byFirst)}|{DictionaryText.Pairs(lengths)}|{ignoring.ContainsKey("ONE")}|{projected.Count}";
    }

    public static string SelectorDuplicatesThrow()
    {
        var words = new[] { "a", "a" };
        return $"{DictionaryText.Thrown(() => words.ToFrozenDictionary(w => w))}|{DictionaryText.Thrown(() => words.ToFrozenDictionary(w => w, w => 1))}";
    }

    public static string NullArguments()
    {
        var words = new[] { "a" };

        return string.Join(
            "|",
            DictionaryText.Thrown(() =>
                ((IEnumerable<KeyValuePair<string, int>>)null).ToFrozenDictionary()
            ),
            DictionaryText.Thrown(() => ((IEnumerable<string>)null).ToFrozenDictionary(w => w)),
            DictionaryText.Thrown(() => words.ToFrozenDictionary((Func<string, string>)null)),
            DictionaryText.Thrown(() => words.ToFrozenDictionary(w => w, (Func<string, int>)null))
        );
    }

    public static string NullKeys()
    {
        var frozen = Source().ToFrozenDictionary();
        return $"{DictionaryText.Thrown(() => _ = frozen[null])}|{DictionaryText.Thrown(() => frozen.ContainsKey(null))}|{DictionaryText.Thrown(() => _ = frozen["z"])}";
    }

    public static string Identity()
    {
        var frozen = Source().ToFrozenDictionary();
        var insensitive = Source().ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        return $"{ReferenceEquals(frozen, frozen.ToFrozenDictionary())}:{ReferenceEquals(insensitive, insensitive.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase))}:{ReferenceEquals(insensitive, insensitive.ToFrozenDictionary())}";
    }

    public static string Empties()
    {
        var empty = FrozenDictionary<string, int>.Empty;
        var fromEmpty = new Dictionary<string, int>().ToFrozenDictionary();
        return $"{empty.Count}:{empty.Keys.Length}:{empty.ContainsKey("a")}:{ReferenceEquals(empty, fromEmpty)}";
    }

    public static string MutatorsThrow()
    {
        IDictionary<string, int> frozen = Source().ToFrozenDictionary();
        var add = DictionaryText.Thrown(() => frozen.Add("c", 3));
        var set = DictionaryText.Thrown(() => frozen["a"] = 9);
        var remove = DictionaryText.Thrown(() => frozen.Remove("a"));
        var clear = DictionaryText.Thrown(() => frozen.Clear());
        return $"{add}|{set}|{remove}|{clear}|{frozen.Count}|{frozen["a"]}";
    }

    public static string CopyTo()
    {
        var frozen = Source().ToFrozenDictionary();
        var blank = KeyValuePair.Create("", 0);
        var target = new[] { blank, blank, blank };
        frozen.CopyTo(target, 1);

        var copied = string.Join(
            ",",
            target.Skip(1).Select(p => $"{p.Key}={p.Value}").OrderBy(x => x)
        );

        return $"{copied}|{DictionaryText.Thrown(() => frozen.CopyTo(new[] { blank }, 0))}|{DictionaryText.ThrownName(() => frozen.CopyTo(target, -1))}|{DictionaryText.Thrown(() => frozen.CopyTo(target, 2))}";
    }

    public static string RecordKeys()
    {
        var frozen = new[] { new DictionaryKeyRecord("a", 1) }.ToFrozenDictionary(
            k => k,
            k => k.Name
        );

        return $"{frozen[new DictionaryKeyRecord("a", 1)]}:{frozen.ContainsKey(new DictionaryKeyRecord("a", 2))}";
    }

    public static string AsInterfaces()
    {
        var frozen = Source().ToFrozenDictionary();
        IReadOnlyDictionary<string, int> readOnly = frozen;
        var view = new ReadOnlyDictionary<string, int>(frozen);
        return $"{readOnly.Count}:{readOnly["a"]}:{string.Join(",", readOnly.Values.OrderBy(v => v))}:{view["b"]}:{view.Count}:{readOnly.GetValueOrDefault("z")}";
    }

    public static string TypeTests()
    {
        object frozen = Source().ToFrozenDictionary();
        return $"{frozen is FrozenDictionary<string, int>}:{frozen is Dictionary<string, int>}:{frozen is IReadOnlyDictionary<string, int>}:{frozen is IDictionary<string, int>}:{frozen is ReadOnlyDictionary<string, int>}";
    }

    public static string Enumeration()
    {
        var total = 0;

        foreach (var (_, value) in Source().ToFrozenDictionary())
            total += value;

        return $"{total}:{Source().ToFrozenDictionary().Where(p => p.Value > 1).Count()}";
    }
}

/// <summary>
/// Spec 001 FR-124 (#416): every member of <c>IImmutableDictionary&lt;K, V&gt;</c>
/// through an interface-typed receiver.
/// </summary>
public static class ImmutableDictionaryInterfaceProbes
{
    static IImmutableDictionary<string, int> Source() =>
        ImmutableDictionary.CreateRange(new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 });

    public static string Mutators()
    {
        var root = Source();
        var added = root.Add("c", 3);
        var same = root.Add("a", 1);
        var ranged = root.AddRange(new[] { KeyValuePair.Create("d", 4) });
        var set = root.SetItem("a", 9);

        var many = root.SetItems(
            new[] { KeyValuePair.Create("b", 8), KeyValuePair.Create("e", 5) }
        );

        var removed = root.Remove("a");
        var removedRange = root.RemoveRange(new[] { "a", "b", "z" });
        var cleared = root.Clear();
        return $"{DictionaryText.Pairs(added)}|{ReferenceEquals(root, same)}|{DictionaryText.Pairs(ranged)}|{DictionaryText.Pairs(set)}|{DictionaryText.Pairs(many)}|{DictionaryText.Pairs(removed)}|{removedRange.Count}|{cleared.Count}|{DictionaryText.Pairs(root)}";
    }

    public static string AddConflictThrows() =>
        DictionaryText.ThrownName(() => Source().Add("a", 2));

    public static string Reads()
    {
        var map = Source();
        var found = map.TryGetValue("a", out var hit);
        var missed = map.TryGetValue("z", out var miss);
        return $"{map.Count}:{map["b"]}:{map.ContainsKey("a")}:{map.ContainsKey("z")}:{found}:{hit}:{missed}:{miss}:{string.Join(",", map.Keys.OrderBy(k => k))}:{map.Values.Sum()}:{map.Keys.Contains("a")}:{map.Keys.Count()}";
    }

    public static string Extensions()
    {
        var map = Source();
        return $"{map.GetValueOrDefault("a")}:{map.GetValueOrDefault("z")}:{map.GetValueOrDefault("z", 5)}:{map.Contains(KeyValuePair.Create("a", 1))}:{map.Contains("a", 2)}:{ReferenceEquals(map, map.ToImmutableDictionary())}";
    }

    public static string TryGetKey()
    {
        IImmutableDictionary<string, int> map = ImmutableDictionary.Create<string, int>(
            StringComparer.OrdinalIgnoreCase
        );

        map = map.Add("Key", 1);
        var found = map.TryGetKey("KEY", out var stored);
        var missed = map.TryGetKey("other", out var missing);

        IImmutableDictionary<int, string> numbers = ImmutableDictionary<int, string>.Empty.Add(
            1,
            "one"
        );

        var number = numbers.TryGetKey(2, out var key);
        var text = numbers.TryGetValue(2, out var value);
        return $"{found}:{stored}:{missed}:{missing}:{number}:{key}:{text}:{value is null}:{stored.Length}";
    }

    public static string Upcasts()
    {
        IImmutableDictionary<string, int> map = Source();
        IReadOnlyDictionary<string, int> readOnly = map;
        object boxed = map;
        var total = 0;

        foreach (var (_, value) in map)
            total += value;

        return $"{readOnly.Count}:{boxed is IImmutableDictionary<string, int>}:{boxed is ImmutableDictionary<string, int>}:{boxed is Dictionary<string, int>}:{total}";
    }
}
