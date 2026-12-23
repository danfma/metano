using System.Text;

namespace Metano.Tests;

/// <summary>
/// The C# program of <see cref="SpecializationEqualityMatrixTests"/>: <c>Key&lt;T&gt;</c> of
/// one type argument built in different places must be one value, and of different arguments
/// two. Each expectation is .NET's, except where <see cref="Indistinct"/> or
/// <see cref="Erased"/> says why the descriptors cannot tell the pair apart. Checked once by
/// compiling <see cref="Create"/>'s source against <c>Metano.dll</c> and running
/// <c>Probe.Run()</c> on .NET 10: it disagrees with the pairs of those two lists and with no
/// other cell.
/// </summary>
internal static class SpecializationEqualityMatrixProgram
{
    /// <summary>Type arguments written the same way everywhere.</summary>
    private static readonly string[] Arguments =
    [
        "int",
        "int?",
        "string",
        "string?",
        "object",
        "dynamic",
        "decimal",
        "decimal?",
        "long",
        "char",
        "Color",
        "Color?",
        "ConsoleColor?",
        "Mode",
        "UserId",
        "Money",
        "Cls",
        "Rec",
        "Point",
        "IShape",
        "IHas<int>",
        "Pair<int>",
        "Dto",
        "Animal",
        "Dog",
        "Outer.Nested",
        "List<int>",
        "Dictionary<string, int>",
        "List<int?>",
        "int[]",
        "(int, string)",
        "Func<int>",
        "IEnumerable<int>",
        "Box<int>",
        "Box<int[]>",
        "Version",
        "List<Version>",
        "List<Environment.SpecialFolder>",
        "List<int[]>",
        "List<(int, string)>",
        "List<Func<int>>",
        "List<UserId>",
        "List<Money>",
    ];

    /// <summary>Type arguments built from a type parameter, and the arguments it takes.</summary>
    private static readonly Composite[] Composites =
    [
        new(
            "{0}?",
            IsValueTypeOnly: true,
            ["int", "decimal", "Color", "Point", "long", "char", "DateTime", "Guid", "UserId"]
        ),
        new(
            "List<{0}>",
            IsValueTypeOnly: false,
            ["int", "int?", "decimal", "DateTime", "string", "object", "dynamic", "Cls", "Version"]
        ),
        new("Dictionary<string, {0}>", IsValueTypeOnly: false, ["int", "Cls"]),
        new("List<{0}?>", IsValueTypeOnly: true, ["int", "Color"]),
        new("{0}[]", IsValueTypeOnly: false, ["int", "Cls"]),
        new("({0}, int)", IsValueTypeOnly: false, ["int", "string"]),
        new("Func<{0}>", IsValueTypeOnly: false, ["int", "Cls"]),
        new("IEnumerable<{0}>", IsValueTypeOnly: false, ["int", "Cls"]),
        new("Box<{0}>", IsValueTypeOnly: false, ["int", "int?", "DateOnly?", "Cls", "Money"]),
        new("Box<{0}?>", IsValueTypeOnly: true, ["int"]),
        new("List<List<{0}>>", IsValueTypeOnly: false, ["int"]),
        new("IHas<{0}>", IsValueTypeOnly: false, ["int", "Version"]),
        new("Pair<{0}>", IsValueTypeOnly: false, ["int", "Money"]),
        new("Pair<{0}?>", IsValueTypeOnly: true, ["int"]),
        new("List<Pair<{0}?>>", IsValueTypeOnly: true, ["Color"]),
    ];

    /// <summary>Checks per method of the program, so no generated function grows huge.</summary>
    private const int ChecksPerMethod = 40;

    // A record carries its type argument only if it asks about it: `Holds` makes `Key`, `SKey`
    // and `Box` carry theirs. `Pair` asks nothing, the other shape: a generic struct that
    // carries no argument, described only where it is an argument itself.
    private const string Declarations = """
        public record Key<T>(string Id)
        {
            public bool Holds(object o) => o is T;
            public static Key<T> Of() => new Key<T>("a");
        }
        public record Sub<T>(string Id) : Key<T>(Id);
        public record struct SKey<T>(string Id)
        {
            public bool Holds(object o) => o is T;
        }
        public record Box<T>(int N)
        {
            public bool Holds(object o) => o is T;
        }
        public record struct Pair<T>(int N);
        public interface IHas<T> { int Sides { get; } }

        public enum Color { Red, Green }
        public enum Shade { Dark, Light }
        [StringEnum] public enum Mode { On, Off }
        [StringEnum] public enum Power { Up, Down }
        [InlineWrapper] public readonly record struct UserId(int Value);
        [InlineWrapper] public readonly record struct OtherId(int Value);
        [InlineWrapper, Branded] public readonly record struct Money(decimal Value);
        [InlineWrapper, Branded] public readonly record struct Price(decimal Value);
        public class Cls { public int N; }
        public record Rec(int N);
        public record struct Point(int X);
        public interface IShape { int Sides { get; } }
        public interface IOther { int Sides { get; } }
        [PlainObject] public record Dto(int N);
        [PlainObject] public record OtherDto(int N);
        [ClosedFamily("type")] public abstract record Animal;
        public sealed record Dog : Animal;
        public sealed record Cat : Animal;
        public class Outer { public class Nested { } }

        public static class Make
        {
            public static Key<U> Plain<U>() => new Key<U>("a");
            public static Key<U> Factory<U>() => Key<U>.Of();
            public static Key<U> With<U>() => new Key<U>("b") with { Id = "a" };
            public static Sub<U> Sub<U>() => new Sub<U>("a");
            public static SKey<U> SKey<U>() => new SKey<U>("a");
            public static SKey<U> Default<U>() => default(SKey<U>);
        }
        public class Maker<U> { public Key<U> Make() => new Key<U>("a"); }

        // `U?` of an unconstrained parameter is `U` itself for a value type and a reference.
        public static class Loose
        {
            public static Key<U?> Plain<U>() => new Key<U?>("a");
            public static Key<List<U?>> ListOf<U>() => new Key<List<U?>>("a");
        }

        // The other constraints that make `U?` a `Nullable<U>`.
        public static class Valued
        {
            public static Key<U?> Unmanaged<U>() where U : unmanaged => new Key<U?>("a");
            public static Key<U?> Enumeration<U>() where U : struct, Enum => new Key<U?>("a");
        }

        public static class Matrix
        {
            public static List<string> Failures = new List<string>();
            public static int Cells;

            public static void Check(string cell, Func<object> left, Func<object> right, Func<bool> op)
            {
                Cells++;
                try
                {
                    var a = left();
                    var b = right();
                    var equals = a.Equals(b) && b.Equals(a);
                    var set = new HashSet<object> { a, b }.Count == 1;
                    var dictionary = new Dictionary<object, int> { { a, 1 } }.ContainsKey(b);
                    var same = op();
                    if (!(equals && set && dictionary && same))
                        Failures.Add(cell + " [" + (equals ? "1" : "0") + (set ? "1" : "0")
                            + (dictionary ? "1" : "0") + (same ? "1" : "0") + "]");
                }
                catch (Exception e)
                {
                    Failures.Add(cell + " threw " + e.Message);
                }
            }

            public static void Differ(string cell, Func<object> left, Func<object> right)
            {
                Cells++;
                try
                {
                    var a = left();
                    var b = right();
                    if (a.Equals(b) || b.Equals(a) || new HashSet<object> { a, b }.Count == 1)
                        Failures.Add(cell + " [equal]");
                }
                catch (Exception e)
                {
                    Failures.Add(cell + " threw " + e.Message);
                }
            }
        }
        """;

    /// <summary>Different arguments, both described: the keys differ, as in .NET.</summary>
    private static readonly (string Left, string Right)[] Distinct =
    [
        ("int", "string"),
        ("int", "int?"),
        ("int", "long"),
        ("int", "decimal"),
        ("int", "char"),
        ("nint", "int"),
        ("uint", "int"),
        ("short", "int"),
        ("byte", "sbyte"),
        ("float", "double"),
        ("ulong", "long"),
        ("DateTime", "DateTimeOffset"),
        ("DateOnly", "TimeOnly"),
        ("Guid", "string"),
        ("Color", "Shade"),
        ("Color", "int"),
        ("Color?", "Color"),
        ("Mode", "string"),
        ("Mode", "Power"),
        ("Cls", "Rec"),
        ("Cls", "Dto"),
        ("Dto", "OtherDto"),
        ("IShape", "IOther"),
        ("object", "string"),
        ("int?", "long?"),
        ("Animal", "Dog"),
        ("Outer.Nested", "Cls"),
        ("List<int>", "List<string>"),
        ("List<int>", "List<int?>"),
        ("List<uint>", "List<int>"),
        ("HashSet<int>", "List<int>"),
        ("IReadOnlyList<int>", "List<int>"),
        ("Dictionary<string, int>", "Dictionary<string, string>"),
        ("Box<int>", "Box<string>"),
        ("Pair<int>", "Pair<string>"),
        ("Box<IHas<int>>", "Box<IOther>"),
        // Types of another library, told apart by name as a collection's argument.
        ("List<Version>", "List<StringBuilder>"),
    ];

    /// <summary>
    /// Different in .NET, equal here: a side has no runtime type descriptor, which matches any
    /// argument (spec 011 FR-024). Those are an array, a tuple, a delegate, a branded or
    /// <c>[InlineWrapper]</c> wrapper and a type of another library, except as a collection's
    /// argument, where its name is compared.
    /// </summary>
    private static readonly (string Left, string Right)[] Indistinct =
    [
        ("UserId", "int"),
        ("UserId", "OtherId"),
        ("Money", "decimal"),
        ("Money", "Price"),
        ("int[]", "string[]"),
        ("int[]", "int"),
        ("(int, string)", "(string, int)"),
        ("Func<int>", "Func<string>"),
        ("IEnumerable<int>", "IEnumerable<string>"),
        ("Version", "StringBuilder"),
    ];

    /// <summary>Different in .NET, equal here: a generic interface's arguments are erased.</summary>
    private static readonly (string Left, string Right)[] Erased = [("IHas<int>", "IHas<string>")];

    /// <summary>The source, whose <c>Probe.Run()</c> answers the cell count and the failures.</summary>
    public static MatrixProgram Create()
    {
        var program = new MatrixProgramBuilder();

        AddArgumentCells(program);
        AddConstraintCells(program);
        AddCompositeCells(program);
        AddPairCells(program);

        return program.Build();
    }

    private static void AddArgumentCells(MatrixProgramBuilder program)
    {
        for (var index = 0; index < Arguments.Length; index++)
        {
            var argument = Arguments[index];

            program.Declare($"public class Field{index} {{ public SKey<{argument}> F; }}");
            program.Check($"{argument} static factory", Direct(argument), $"Key<{argument}>.Of()");

            program.CheckEveryConstruction(
                argument,
                argument,
                new("Make", $"<{argument}>", $"new Maker<{argument}>()", $"new Field{index}()")
            );
        }

        // One type in C#, two spellings.
        program.CheckValues("string = string?", Direct("string"), "Make.Plain<string?>()");
        program.CheckValues("object = dynamic", Direct("object"), "Make.Plain<dynamic>()");

        foreach (var argument in new[] { "int", "string", "Cls", "Color" })
        {
            program.CheckValues(
                $"unconstrained {argument}?",
                Direct(argument),
                $"Loose.Plain<{argument}>()"
            );

            program.CheckValues(
                $"unconstrained List<{argument}?>",
                Direct($"List<{argument}>"),
                $"Loose.ListOf<{argument}>()"
            );
        }
    }

    private static void AddConstraintCells(MatrixProgramBuilder program)
    {
        program.CheckValues("unmanaged int?", Direct("int?"), "Valued.Unmanaged<int>()");
        program.CheckValues("enum Color?", Direct("Color?"), "Valued.Enumeration<Color>()");
    }

    private static void AddCompositeCells(MatrixProgramBuilder program)
    {
        for (var index = 0; index < Composites.Length; index++)
        {
            var composite = Composites[index];

            program.Declare(GenericContexts(index, composite));

            foreach (var argument in composite.Arguments)
            {
                program.CheckEveryConstruction(
                    $"{composite.Of("U")} of {argument}",
                    composite.Of(argument),
                    new(
                        $"Make{index}",
                        $"<{argument}>",
                        $"new Maker{index}<{argument}>()",
                        $"new Holder{index}<{argument}>()"
                    )
                );
            }
        }
    }

    private static void AddPairCells(MatrixProgramBuilder program)
    {
        foreach (var (left, right) in Distinct)
        {
            program.Differ($"{left} != {right}", Direct(left), Direct(right));

            program.Differ(
                $"{left} != {right}, generic",
                $"Make.Plain<{left}>()",
                $"Make.Plain<{right}>()"
            );
        }

        foreach (var (left, right) in Indistinct.Concat(Erased))
        {
            program.CheckValues($"{left} ~ {right}", Direct(left), Direct(right));

            program.CheckValues(
                $"{left} ~ {right}, generic",
                $"Make.Plain<{left}>()",
                $"Make.Plain<{right}>()"
            );
        }
    }

    private static string Direct(string argument) => $"new Key<{argument}>(\"a\")";

    private static string GenericContexts(int index, Composite composite)
    {
        var type = composite.Of("U");
        var constraint = composite.IsValueTypeOnly ? " where U : struct" : "";

        return $$"""
            public static class Make{{index}}
            {
                public static Key<{{type}}> Plain<U>(){{constraint}} => new Key<{{type}}>("a");
                public static Key<{{type}}> Factory<U>(){{constraint}} => Key<{{type}}>.Of();
                public static Key<{{type}}> With<U>(){{constraint}} => new Key<{{type}}>("b") with { Id = "a" };
                public static Sub<{{type}}> Sub<U>(){{constraint}} => new Sub<{{type}}>("a");
                public static SKey<{{type}}> SKey<U>(){{constraint}} => new SKey<{{type}}>("a");
                public static SKey<{{type}}> Default<U>(){{constraint}} => default(SKey<{{type}}>);
            }
            public class Maker{{index}}<U>{{constraint}} { public Key<{{type}}> Make() => new Key<{{type}}>("a"); }
            public class Holder{{index}}<U>{{constraint}}
            {
                public SKey<{{type}}> F;
                public bool Holds(object o) => o is U;
            }
            """;
    }

    /// <summary>The program's source and how many cells it checks.</summary>
    public sealed record MatrixProgram(string Source, int Cells);

    /// <summary>A type written with a type parameter at <c>{0}</c>.</summary>
    private sealed record Composite(string Template, bool IsValueTypeOnly, string[] Arguments)
    {
        public string Of(string argument) => string.Format(Template, argument);
    }

    /// <summary>The generic code that builds one cell's type over its type arguments.</summary>
    private sealed record Contexts(
        string GenericMethods,
        string TypeArguments,
        string Maker,
        string Holder
    );

    private sealed class MatrixProgramBuilder
    {
        private readonly StringBuilder _declarations = new();
        private readonly List<string> _checks = [];

        public void Declare(string declaration) => _declarations.AppendLine(declaration);

        /// <summary>Compared by <c>Equals</c>, <c>==</c>, a set and a dictionary.</summary>
        public void Check(string cell, string left, string right) =>
            _checks.Add(
                $"Matrix.Check(\"{Escape(cell)}\", () => {left}, () => {right}, () => {left} == {right});"
            );

        /// <summary>As <see cref="Check"/>, for two static types <c>==</c> does not relate.</summary>
        public void CheckValues(string cell, string left, string right) =>
            _checks.Add(
                $"Matrix.Check(\"{Escape(cell)}\", () => {left}, () => {right}, () => true);"
            );

        public void Differ(string cell, string left, string right) =>
            _checks.Add($"Matrix.Differ(\"{Escape(cell)}\", () => {left}, () => {right});");

        /// <summary>A direct construction against each other way of building the same type.</summary>
        public void CheckEveryConstruction(string cell, string type, Contexts contexts)
        {
            var (methods, arguments, maker, holder) = contexts;
            var direct = Direct(type);
            var defaultStruct = $"default(SKey<{type}>)";

            Check($"{cell}, generic method", direct, $"{methods}.Plain{arguments}()");
            Check($"{cell}, member of a generic class", direct, $"{maker}.Make()");
            Check($"{cell}, generic factory", direct, $"{methods}.Factory{arguments}()");
            Check($"{cell}, with", direct, $"{methods}.With{arguments}()");

            Check(
                $"{cell}, base of a derived record",
                $"new Sub<{type}>(\"a\")",
                $"{methods}.Sub{arguments}()"
            );

            Check($"{cell}, struct", $"new SKey<{type}>(\"a\")", $"{methods}.SKey{arguments}()");
            Check($"{cell}, default struct", defaultStruct, $"{methods}.Default{arguments}()");
            Check($"{cell}, defaulted struct field", defaultStruct, $"{holder}.F");
        }

        public MatrixProgram Build()
        {
            var methods = _checks
                .Chunk(ChecksPerMethod)
                .Select(
                    (checks, index) =>
                        $"static void Part{index}()\n{{\n{string.Join("\n", checks)}\n}}"
                )
                .ToList();

            var calls = string.Concat(methods.Select((_, index) => $"Part{index}();\n"));

            var source = $$"""
                #nullable enable
                using System;
                using System.Collections.Generic;
                using System.Text;
                using Metano.Annotations;
                using Metano.Annotations.TypeScript;
                [assembly: TranspileAssembly]

                {{Declarations}}
                {{_declarations}}
                public static class Probe
                {
                {{string.Join("\n", methods)}}

                    public static string Run()
                    {
                        {{calls}}
                        return Matrix.Cells + " cells\n" + string.Join("\n", Matrix.Failures);
                    }
                }
                """;

            return new MatrixProgram(source, _checks.Count);
        }

        private static string Escape(string cell) => cell.Replace("\"", "\\\"");
    }
}
