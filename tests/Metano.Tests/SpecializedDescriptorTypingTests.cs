namespace Metano.Tests;

/// <summary>
/// A generic type's descriptor is typed as the closed type (#910):
/// <c>specialize&lt;Box&lt;number&gt;&gt;(Box.$runtimeType, [Int32Type])</c>.
/// TypeScript cannot derive it from the open descriptor, a
/// <c>ClassType&lt;Box&lt;unknown&gt;&gt;</c>, and its arguments, so the output
/// failed <c>tsgo --strict</c> wherever a typed descriptor was expected.
/// </summary>
public class SpecializedDescriptorTypingTests
{
    private const string ZeroValues = """
        [Transpile, EmitInFile("probes")]
        public struct Prop<T>
        {
            private T _value;

            public T Value => _value;
        }

        [Transpile, EmitInFile("probes")]
        public struct Box<T>
        {
            public T V;
        }

        [Transpile, EmitInFile("probes")]
        public static class Use
        {
            public static Prop<Box<U>> Open<U>() => default(Prop<Box<U>>);

            public static string Run() =>
                $"{default(Prop<Box<int>>).Value.V}|{Open<int>().Value.V}"
                + $"|{default(Prop<Box<string>>).Value.V is null}";
        }
        """;

    [Test]
    public async Task ZeroValueArguments_StateTheClosedType()
    {
        var probes = TranspileHelper.Transpile(ZeroValues)["probes.ts"];

        await Assert
            .That(probes)
            .Contains(
                "return Prop.$default<Box<U>>([specialize<Box<U>>(Box.$runtimeType, [U$type])]);"
            );

        await Assert
            .That(probes)
            .Contains(
                "Prop.$default<Box<number>>([specialize<Box<number>>(Box.$runtimeType, [Int32Type])])"
            );

        await Assert
            .That(probes)
            .Contains(
                "Prop.$default<Box<string>>([specialize<Box<string>>(Box.$runtimeType, [StringType])])"
            );
    }

    [Test]
    public async Task ZeroValueArguments_TypeCheckUnderStrict() =>
        await AssertTypeChecksUnderStrict(TranspileHelper.Transpile(ZeroValues));

    [Test]
    public async Task ZeroValueArguments_MatchTheCSharpDefaults() =>
        await Assert
            .That(await RunUse(TranspileHelper.Transpile(ZeroValues), "probes"))
            .IsEqualTo("0|0|True");

    private const string DescriptorSites = """
        using System;
        using System.Collections.Generic;

        [Transpile, EmitInFile("sites")]
        public struct Box<T>
        {
            public T V;
        }

        [Transpile, EmitInFile("sites")]
        public struct Mapping<T>
        {
            public Func<T, T>? Map;
        }

        [Transpile, EmitInFile("sites")]
        public class Cell<T>
        {
            public bool Holds(object o) => o is T;
        }

        [Transpile, EmitInFile("sites")]
        public static class Use
        {
            static bool Is<T>(object o) => o is T;

            static T? As<T>(object o)
                where T : class => o as T;

            static T Make<T>()
                where T : new() => new T();

            static T Cast<T>(object o) => (T)o;

            public static bool Test() => Is<Box<int>>(new Box<int>());

            public static Cell<Box<int>>? Lookup(object o) => As<Cell<Box<int>>>(o);

            public static Box<Box<string>> Made() => Make<Box<Box<string>>>();

            public static int Casted(object o) => Cast<Box<int>>(o).V;

            public static int Stored() => new Cell<Mapping<int>>().Holds(1) ? 1 : 0;

            public static int Listed(object o)
            {
                var list = o as List<Box<int>>;

                return list is null ? -1 : list[0].V;
            }

            public static int Narrowed(object o)
            {
                if (o is Dictionary<string, Box<int>> map)
                {
                    return map["a"].V;
                }

                return -1;
            }

            public static Type Dated() => typeof(Box<DateTime>);

            public static Type Priced() => typeof(Box<decimal>);

            public static string Run() =>
                $"{Test()}|{Lookup(new Cell<Box<int>>()) is null}|{Made().V.V is null}"
                + $"|{Casted(new Box<int>())}|{Stored()}|{Listed(new List<Box<int>> { new Box<int>() })}"
                + $"|{Narrowed(new Dictionary<string, Box<int>> { ["a"] = new Box<int>() })}"
                + $"|{Dated().Name}|{Priced().Name}";
        }
        """;

    /// <summary>
    /// The sites a typed descriptor reaches: a reified call's and construction's
    /// arguments, and a collection's element descriptor, whose test narrows the value
    /// to the closed collection.
    /// </summary>
    [Test]
    public async Task DescriptorSites_TypeCheckUnderStrict() =>
        await AssertTypeChecksUnderStrict(TranspileHelper.Transpile(DescriptorSites));

    [Test]
    public async Task DescriptorSites_MatchTheCSharpValues() =>
        await Assert
            .That(await RunUse(TranspileHelper.Transpile(DescriptorSites), "sites"))
            .IsEqualTo("True|False|True|0|0|0|0|Box`1<DateTime>|Box`1<Decimal>");

    private const string AssertedDescriptors = """
        using System.Collections.Generic;

        [Transpile, EmitInFile("nested")]
        public class Outer<T>
        {
            [Transpile, EmitInFile("nested")]
            public class Plain
            {
                public T? Item;
            }
        }

        [Transpile, EmitInFile("nested")]
        public interface IRepo<T>
        {
            T Get();
        }

        [Transpile, EmitInFile("nested")]
        public interface IDerived<T> : IRepo<T>;

        [Transpile, EmitInFile("nested")]
        public class Numbers : IDerived<int>
        {
            public int Get() => 7;
        }

        [Transpile, EmitInFile("nested")]
        public static class Use
        {
            static T Make<T>()
                where T : new() => new T();

            static bool Is<T>(object o) => o is T;

            public static Outer<string>.Plain Made() => Make<Outer<string>.Plain>();

            public static int Narrowed(object o)
            {
                if (o is IRepo<int> repo)
                {
                    int got = repo.Get();

                    return got;
                }

                return -1;
            }

            public static int Listed(object o) => o is List<IRepo<int>> list ? list[0].Get() : -1;

            public static string Run() =>
                $"{Made().Item is null}|{typeof(Outer<int>.Plain) == typeof(Outer<string>.Plain)}"
                + $"|{Is<IRepo<int>>(new Numbers())}|{Narrowed(new Numbers())}"
                + $"|{Listed(new List<IRepo<int>> { new Numbers() })}";
        }
        """;

    /// <summary>
    /// An open descriptor read where a closed one is expected, a generic interface's or
    /// that of a class with no type parameters of its own nested in a generic one, is
    /// asserted to the closed type. A <c>System.Type</c> value and a descriptor's
    /// interface list are not.
    /// </summary>
    [Test]
    public async Task OpenDescriptorReads_AreAssertedToTheClosedType()
    {
        var nested = TranspileHelper.Transpile(AssertedDescriptors)["nested.ts"];

        await Assert
            .That(nested)
            .Contains("Outer$Plain.$runtimeType as ClassType<Outer$Plain<string>>");

        await Assert.That(nested).Contains("IRepo$runtimeType as InterfaceType<IRepo<number>>");

        await Assert.That(nested).Contains("Outer$Plain.$runtimeType === Outer$Plain.$runtimeType");

        await Assert.That(nested).Contains("() => IRepo$runtimeType,");

        await Assert.That(nested).DoesNotContain("() => IRepo$runtimeType as");

        await Assert.That(nested).DoesNotContain("InterfaceType<IRepo<T>>");
    }

    [Test]
    public async Task OpenDescriptorReads_TypeCheckUnderStrict() =>
        await AssertTypeChecksUnderStrict(TranspileHelper.Transpile(AssertedDescriptors));

    [Test]
    public async Task OpenDescriptorReads_MatchTheCSharpValues() =>
        await Assert
            .That(await RunUse(TranspileHelper.Transpile(AssertedDescriptors), "nested"))
            .IsEqualTo("True|True|True|7|7");

    private const string TypeValues = """
        using System.Collections.Generic;

        [Transpile, EmitInFile("types")]
        public struct Box<T>
        {
            public T V;
        }

        [Transpile, EmitInFile("types")]
        public static class Use
        {
            public static string Run() =>
                $"{typeof(Box<int>) == typeof(Box<string>)}"
                + $"|{new Box<int>().GetType() == typeof(Box<string>)}"
                + $"|{typeof(List<Box<int>>) == typeof(List<Box<string>>)}";
        }
        """;

    /// <summary>
    /// A <c>System.Type</c> value states no closed type: TypeScript rejects a comparison
    /// of two closed descriptors as having no overlap (TS2367), where C# compares any two
    /// types.
    /// </summary>
    [Test]
    public async Task TypeValues_StateNoClosedType()
    {
        var types = TranspileHelper.Transpile(TypeValues)["types.ts"];

        await Assert.That(types).Contains("specialize(Box.$runtimeType, [Int32Type])");
        await Assert.That(types).DoesNotContain("specialize<");
    }

    [Test]
    public async Task TypeValuesOfTwoClosedTypes_CompareUnderStrict() =>
        await AssertTypeChecksUnderStrict(TranspileHelper.Transpile(TypeValues));

    [Test]
    public async Task TypeValuesOfTwoClosedTypes_MatchTheCSharpValues() =>
        await Assert
            .That(await RunUse(TranspileHelper.Transpile(TypeValues), "types"))
            .IsEqualTo("False|False|False");

    private const string UnnameableTypes = """
        using System;
        using System.Collections.Generic;

        [Transpile, EmitInFile("any")]
        public struct Box<T>
        {
            public T V;
        }

        [Transpile, EmitInFile("any")]
        public class Required<T>
            where T : notnull
        {
            public T? V;
        }

        [Transpile, EmitInFile("any")]
        public class Outer<T>
        {
            [Transpile, EmitInFile("any")]
            public class Inner
            {
                public static bool Holds(object o) => o is List<Box<T>>;
            }
        }

        [Transpile, EmitInFile("any")]
        public interface IRepo<T>
        {
            T Get();
        }

        [Transpile, EmitInFile("any")]
        public static class Use
        {
            static bool Is<T>(object o) => o is T;

            public static bool NullRepo(object o) => Is<IRepo<string?>>(o);

            public static bool Versions(object o) => o is List<Box<Version>>;

            public static bool Nulls(object o) => o is List<Required<string?>>;
        }
        """;

    /// <summary>
    /// A closed type reads <c>any</c> where the output cannot name one: a type
    /// parameter with no descriptor in a static member, a type with no TypeScript
    /// declaration, and a nullable argument.
    /// </summary>
    [Test]
    public async Task UnnameableTypeArguments_ReadAny()
    {
        var output = TranspileHelper.Transpile(UnnameableTypes)["any.ts"];

        // Both the static nested class's and the undeclared type's site.
        await Assert
            .That(output.Split("specialize<Box<any>>(Box.$runtimeType, [UnknownType])").Length - 1)
            .IsEqualTo(2);

        await Assert
            .That(output)
            .Contains("specialize<Required<any>>(Required.$runtimeType, [StringType])");

        await Assert.That(output).DoesNotContain("Box<Version>");
        await Assert.That(output).DoesNotContain("Box<T>>(");
    }

    [Test]
    public async Task UnnameableTypeArguments_TypeCheckUnderStrict() =>
        await AssertTypeChecksUnderStrict(TranspileHelper.Transpile(UnnameableTypes));

    private const string StructConstrained = """
        using System;
        using System.Collections.Generic;

        [Transpile, EmitInFile("constrained")]
        public enum Color
        {
            Red,
        }

        [Transpile, EmitInFile("constrained")]
        public class Required<T>
            where T : notnull
        {
            public T? V;
        }

        [Transpile, EmitInFile("constrained")]
        public struct Prop<T>
        {
            private T _value;

            public T Value => _value;
        }

        [Transpile, EmitInFile("constrained")]
        public class Holder<T>
            where T : struct
        {
            public bool Holds(object o) => o is List<Required<T>>;
        }

        [Transpile, EmitInFile("constrained")]
        public static class Use
        {
            static T Make<T>()
                where T : new() => new T();

            static bool Tests<U>(object o)
                where U : struct, Enum => o is List<Required<U>>;

            static bool Made<U>()
                where U : unmanaged => Make<Required<U>>() is not null;

            static Prop<Required<U>> Open<U>()
                where U : struct => default(Prop<Required<U>>);

            public static string Run() =>
                $"{new Holder<int>().Holds(new List<Required<int>>())}"
                + $"|{Tests<Color>(new List<Required<Color>>())}|{Made<int>()}"
                + $"|{Open<int>().Value is null}";
        }
        """;

    /// <summary>
    /// A <c>struct</c> constrained type parameter is never null, so it satisfies the
    /// <c>T extends {}</c> of a <c>notnull</c> class it is an argument of (TS2344).
    /// </summary>
    [Test]
    public async Task StructConstrainedArguments_TypeCheckUnderStrict()
    {
        var files = TranspileHelper.Transpile(StructConstrained);

        await Assert.That(files["constrained.ts"]).Contains("tests<U extends {}>(");
        await AssertTypeChecksUnderStrict(files);
    }

    [Test]
    public async Task StructConstrainedArguments_MatchTheCSharpValues() =>
        await Assert
            .That(await RunUse(TranspileHelper.Transpile(StructConstrained), "constrained"))
            .IsEqualTo("True|True|True|True");

    /// <summary>
    /// A <c>Temporal</c> type only a body names imports the polyfill, rather than
    /// binding to whatever global the consumer's <c>lib</c> declares.
    /// </summary>
    [Test]
    public async Task TemporalTypeNamedInABodyAlone_ImportsThePolyfill()
    {
        var output = TranspileHelper.Transpile(
            """
            using System;
            using System.Collections.Generic;

            [Transpile, EmitInFile("dates")]
            public struct Box<T>
            {
                public T V;
            }

            [Transpile, EmitInFile("dates")]
            public static class Use
            {
                public static bool Dates(object o) => o is List<Box<DateTime>>;
            }
            """
        )["dates.ts"];

        await Assert.That(output).Contains("specialize<Box<Temporal.PlainDateTime>>(");
        await Assert.That(output).Contains("import { Temporal } from \"@js-temporal/polyfill\";");
    }

    /// <summary>
    /// A file whose signature already names a <c>Temporal</c> type imports the polyfill
    /// once.
    /// </summary>
    [Test]
    public async Task TemporalTypeNamedInASignatureToo_ImportsThePolyfillOnce()
    {
        var output = TranspileHelper.Transpile(
            """
            using System;
            using System.Collections.Generic;

            [Transpile, EmitInFile("dates")]
            public struct Box<T>
            {
                public T V;
            }

            [Transpile, EmitInFile("dates")]
            public static class Use
            {
                public static bool Dates(DateTime at, object o) => o is List<Box<DateTime>>;
            }
            """
        )["dates.ts"];

        await Assert
            .That(output.Split("import { Temporal } from \"@js-temporal/polyfill\";").Length - 1)
            .IsEqualTo(1);
    }

    private const string Library = """
        [assembly: TranspileAssembly]
        [assembly: EmitPackage("acme-lib")]

        namespace Acme;

        public struct Box<T>
        {
            public T V;
        }
        """;

    /// <summary>
    /// The closed type of a referenced package's generic names that package's type.
    /// </summary>
    [Test]
    public async Task ReferencedClosedGeneric_TypeChecksUnderStrict()
    {
        var consumerFiles = TranspileHelper.TranspileWithLibrary(
            Library,
            """
            using Acme;

            [assembly: TranspileAssembly]

            public static class Use
            {
                static T Make<T>()
                    where T : new() => new T();

                public static int Run() => Make<Box<int>>().V;
            }
            """
        );

        await AssertTypeChecksUnderStrict(TranspileHelper.Transpile(Library), consumerFiles);
    }

    private static async Task AssertTypeChecksUnderStrict(
        IReadOnlyDictionary<string, string> files,
        IReadOnlyDictionary<string, string>? consumerFiles = null
    )
    {
        var (exitCode, errors) = await Support.StrictTypeCheck.Run(
            files,
            consumerFiles ?? new Dictionary<string, string>()
        );

        await Assert.That(errors).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    private static Task<string> RunUse(IReadOnlyDictionary<string, string> files, string module) =>
        Support.BunTestRunner.Run(
            files,
            $$"""
            import { Use } from './{{module}}.ts';

            console.log(Use.run());
            """
        );
}
