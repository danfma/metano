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
