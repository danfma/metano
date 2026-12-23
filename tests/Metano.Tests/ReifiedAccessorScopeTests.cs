namespace Metano.Tests;

/// <summary>
/// Instance property accessors of a reified generic class read its type
/// arguments from the class's prototype, as instance methods do
/// (spec 011 FR-024, #860).
/// </summary>
public class ReifiedAccessorScopeTests
{
    private const string Source = """
        using System;
        using System.Collections.Generic;
        using Metano.Annotations;

        [Transpile, EmitInFile("probes")]
        public class Box<T>
        {
            private string _last = "none";

            public string Name => typeof(T).Name;

            public string NameOf() => typeof(T).Name;

            public string Stored { get; } = typeof(T).Name;

            public object Last
            {
                get { return _last + ":" + typeof(T).Name; }
                set { _last = value is T ? "match" : "other"; }
            }
        }

        [Transpile, EmitInFile("probes")]
        public class ListBox<U> : Box<List<U>>
        {
            public string Inner => typeof(U).Name;

            public bool Holds(object o) => o is U;
        }

        [Transpile, EmitInFile("probes")]
        public record Tagged<T>(string Tag)
        {
            public string Label => Tag + "<" + typeof(T).Name + ">";
        }

        [Transpile, EmitInFile("probes")]
        public class Seen<T>
        {
            private string _value = "";

            public string Value
            {
                get => _value;
                init { _value = value + ":" + typeof(T).Name; }
            }
        }

        [Transpile, EmitInFile("probes")]
        public class Outer
        {
            public Seen<int> Inner { get; set; } = new Seen<int>();
        }

        [Transpile, EmitInFile("probes")]
        public class Pack<T>
        {
            public Pack(params int[] items)
            {
                Count = items.Length;
            }

            public int Count { get; }

            public string Tag { get; set; } = "";

            public string Name => Tag + typeof(T).Name + Count;
        }

        [Transpile, EmitInFile("probes")]
        public class Overloaded<T>
        {
            public Overloaded() { }

            public Overloaded(int size) { }

            public string Name => typeof(T).Name;
        }

        [Transpile, EmitInFile("probes")]
        public struct Cell<T>
        {
            public Cell(int size) { }

            public string Name => typeof(T).Name;
        }

        [Transpile, EmitInFile("probes")]
        public static class Accessors
        {
            public static string Run()
            {
                var text = new Box<string>();
                var number = new Box<int>();
                var list = new ListBox<string>();
                Seen<string> typed = new() { Value = "y" };
                var outer = new Outer { Inner = new Seen<int> { Value = "n" } };

                text.Last = "hi";
                number.Last = "hi";

                return text.Name
                    + "|" + number.Name
                    + "|" + text.NameOf()
                    + "|" + text.Stored
                    + "|" + text.Last
                    + "|" + number.Last
                    + "|" + (list.Name == typeof(List<string>).Name ? "list" : "?")
                    + "|" + list.Inner
                    + "|" + new Tagged<int>("t").Label
                    + "|" + new Seen<int> { Value = "x" }.Value
                    + "|" + typed.Value
                    + "|" + outer.Inner.Value
                    + "|" + new Pack<string>(1, 2) { Tag = "p" }.Name
                    + "|" + new Overloaded<string>().Name
                    + "|" + new Overloaded<int>(1).Name
                    + "|" + new Cell<string>(1).Name;
            }
        }
        """;

    [Test]
    public async Task Accessors_ReadThePrototype_StoredMembersReadTypeArgs()
    {
        var files = TranspileHelper.Transpile(Source);
        var probes = files["probes.ts"];

        await Assert
            .That(probes)
            .Contains("get name(): string {\n    return typeArgumentOf<T>(this, Box, 0).name;");

        await Assert
            .That(probes)
            .Contains(
                "get inner(): string {\n    return typeArgumentOf<U>(this, ListBox, 0).name;"
            );

        await Assert
            .That(probes)
            .Contains("isType(value, typeArgumentOf<T>(this, Box, 0)) ? \"match\" : \"other\"");

        await Assert.That(probes).Contains("this.stored = ($typeArgs?.[0] ?? UnknownType).name;");
        await Assert.That(probes).Contains("new (specializeClass(Seen, [Int32Type]))<number>()");
    }

    [Test]
    public async Task Output_TypeChecksUnderStrict()
    {
        var files = TranspileHelper.Transpile(Source);

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task Accessors_ReturnTheCSharpValues()
    {
        var files = TranspileHelper.Transpile(Source);

        var driver = """
            import { Accessors } from "./probes.ts";

            console.log(Accessors.run());
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files["probes.ts"], driver))
            .IsEqualTo(
                "String|Int32|String|String|match:String|other:Int32|list|String|t<Int32>|x:Int32|y:String|n:Int32|pString2|String|Int32|String"
            );
    }
}
