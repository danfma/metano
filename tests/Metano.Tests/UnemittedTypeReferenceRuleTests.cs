using Metano.Annotations;
using Metano.Compiler;
using Metano.Compiler.Diagnostics;
using Metano.Tests.Support;

namespace Metano.Tests;

/// <summary>
/// #784: <c>MS0002</c> fires only where the emitted target code actually names or
/// references an unemitted type (<c>file</c>-local under assembly-wide mode, or
/// an internal type of a friend package reached via <c>[InternalsVisibleTo]</c>),
/// and <see cref="Compiler.TypeScript.Transformation.ImportCollector"/> does not
/// emit unused imports for template type arguments whose <c>$T</c> placeholder is
/// absent.
/// </summary>
public class UnemittedTypeReferenceRuleTests
{
    private const string FriendLibrary = """
        [assembly: TranspileAssembly]
        [assembly: EmitPackage("acme-lib")]
        [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("TestConsumer")]

        namespace MyLib;

        internal sealed class Secret
        {
            public int V => 1;

            public static Secret Make() => new();
        }

        [Transpile]
        internal struct SecretStruct
        {
            public int A;
        }

        [Transpile]
        internal struct SecretCtorStruct
        {
            public int A;

            public SecretCtorStruct(int a) => A = a;
        }

        internal enum SecretEnum
        {
            Zero = 0,
            One = 1,
        }

        internal enum SecretNoZeroEnum
        {
            One = 1,
            Two = 2,
        }

        public sealed class PublicBox<T>(T value)
        {
            public T Value { get; } = value;

            public static int StaticCount() => 42;
        }

        public sealed class PhantomBox<T, U>(U value)
        {
            public U Value { get; } = value;
        }

        public sealed class CustomFlag(bool value)
        {
            public bool Value { get; } = value;

            public static bool operator ==(CustomFlag left, CustomFlag right) =>
                left.Value == right.Value;

            public static bool operator !=(CustomFlag left, CustomFlag right) =>
                left.Value != right.Value;

            public static bool operator !(CustomFlag flag) => !flag.Value;

            public static explicit operator bool(CustomFlag flag) => flag.Value;

            public override bool Equals(object? obj) =>
                obj is CustomFlag other && Value == other.Value;

            public override int GetHashCode() => Value.GetHashCode();
        }

        public sealed class Api
        {
            internal bool FlagProp => true;

            internal bool GetFlag() => true;

            internal Secret Internal() => new();

            internal Secret? InternalOrNull() => null;

            internal System.Collections.Generic.IEnumerable<Secret> Internals() => [];

            internal System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<string, Secret>> InternalPairs() =>
                [];

            internal (Secret First, int Count) InternalTuple() => (new(), 1);

            internal SecretEnum InternalEnum() => SecretEnum.One;

            internal SecretNoZeroEnum InternalNoZeroEnum() => SecretNoZeroEnum.One;

            internal SecretStruct GetStruct() => default;

            internal SecretCtorStruct GetCtorStruct() => default;

            internal System.Collections.Generic.IEnumerable<SecretStruct> Structs() => [];

            internal System.Collections.Generic.IEnumerable<SecretEnum> Enums() => [];

            internal int TakeList(System.Collections.Generic.List<Secret> xs) => xs.Count;

            internal int TakeSet(System.Collections.Generic.HashSet<Secret> xs) => xs.Count;

            internal int TakeStruct(SecretStruct value) => value.A;

            internal int TakeCtorStruct(SecretCtorStruct value) => value.A;

            internal int TakeEnum(SecretEnum value) => (int)value;

            internal int TakeClass(Secret? value) => value?.V ?? 0;

            internal bool TryGet(out Secret value)
            {
                value = new();
                return true;
            }

            internal void TryGetVoid(out Secret value) => value = new();

            internal bool TryGetWithFlag(out Secret value, out bool ok)
            {
                value = new();
                ok = true;
                return true;
            }

            internal bool TryGetInt(out int value)
            {
                value = 1;
                return true;
            }

            internal CustomFlag TryGetCustom(out Secret value)
            {
                value = new();
                return new(true);
            }

            internal int[] TryGetNumbers(out Secret value)
            {
                value = new();
                return [1, 2];
            }

            internal bool? TryGetNullableBool(out Secret value)
            {
                value = new();
                return true;
            }

            internal Secret TryGetSecret(out int value)
            {
                value = 1;
                return new();
            }

            internal System.Collections.Generic.Dictionary<string, SecretStruct> GetStructDict() => [];

            internal System.Collections.Generic.Dictionary<string, SecretEnum> GetEnumDict() => [];

            internal System.Collections.Generic.Dictionary<string, SecretNoZeroEnum> GetNoZeroEnumDict() =>
                [];

            internal System.Collections.Generic.Queue<SecretStruct> GetStructQueue() => new();

            internal System.Collections.Generic.Stack<SecretStruct> GetStructStack() => new();

            internal System.Collections.Generic.HashSet<SecretStruct> GetStructSet() => [];

            internal System.Collections.Generic.Dictionary<string, Secret> GetClassDict() => [];

            internal System.Collections.Generic.Dictionary<string, SecretStruct?> GetNullableStructDict() =>
                [];

            internal System.Collections.Generic.IReadOnlyDictionary<string, SecretStruct> GetReadOnlyStructDict() =>
                GetStructDict();

            internal System.Collections.Immutable.ImmutableDictionary<string, SecretStruct> GetImmutableStructDict() =>
                System.Collections.Immutable.ImmutableDictionary<string, SecretStruct>.Empty;

            internal System.Collections.Generic.List<SecretStruct> GetStructList() => [];

            internal System.Collections.Immutable.ImmutableList<SecretStruct> GetImmutableStructList() =>
                [];

            internal System.Collections.Generic.List<SecretEnum> GetEnumList() => [];

            internal System.Collections.Generic.List<Secret> GetClassList() => [];

            internal System.Predicate<SecretStruct> GetStructPredicate() => s => s.A >= 0;

            internal System.Predicate<SecretEnum> GetEnumPredicate() => e => (int)e >= 0;

            internal System.Predicate<Secret> GetClassPredicate() => s => s.V >= 0;

            internal SecretEnum[] EnumArray() => [];
        }
        """;

    [Test]
    public async Task SuppressedPositions_OnTypeScript_ReportNoMS0002AndTypeCheckCleanly()
    {
        const string consumer = """
            using System.Collections.Generic;
            using System.Linq;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                public static int Read()
                {
                    var api = new MyLib.Api();
                    var inferred = api.Internal();
                    MyLib.Secret explicitLocal = api.Internal();
                    MyLib.Secret? nullableLocal = api.InternalOrNull();
                    var items = api.Internals();
                    var pairs = api.InternalPairs();

                    var listCopy = new List<MyLib.Secret>(items);
                    List<MyLib.Secret> implicitListCopy = new(items);
                    var dictCopy = new Dictionary<string, MyLib.Secret>(pairs);
                    var setCopy = new HashSet<MyLib.Secret>(items);
                    var queueCopy = new Queue<MyLib.Secret>(items);
                    var stackCopy = new Stack<MyLib.Secret>(items);

                    var refArray = new MyLib.Secret[2];
                    var nullableStructArray = new MyLib.SecretStruct?[2];
                    var arrayLiteral = new MyLib.Secret[] { inferred };
                    MyLib.Secret[] collectionExpr = [inferred];

                    var defClass = default(MyLib.Secret);
                    var defNullableStruct = default(MyLib.SecretStruct?);
                    var box = new MyLib.PublicBox<MyLib.Secret>(inferred);
                    var linqCount = items.Count<MyLib.Secret>();
                    var (tFirst, tCount) = api.InternalTuple();
                    (MyLib.Secret aFirst, int aCount) = api.InternalTuple();

                    foreach (var x in listCopy)
                    {
                        _ = x.V;
                    }

                    foreach (MyLib.Secret x in listCopy)
                    {
                        _ = x.V;
                    }

                    return inferred.V
                        + explicitLocal.V
                        + (nullableLocal?.V ?? 0)
                        + refArray.Length
                        + nullableStructArray.Length
                        + arrayLiteral.Length
                        + collectionExpr.Length
                        + (defClass is null ? 0 : 1)
                        + (defNullableStruct is null ? 0 : 1)
                        + box.Value.V
                        + linqCount
                        + implicitListCopy.Count
                        + dictCopy.Count
                        + setCopy.Count
                        + queueCopy.Count
                        + stackCopy.Count
                        + tFirst.V
                        + aFirst.V
                        + tCount
                        + aCount;
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(FriendLibrary);
        var (consumerFiles, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnresolvedType))
            .IsEmpty();

        var emitted = consumerFiles["app/client.ts"];

        await Assert.That(emitted).DoesNotContain("Secret");

        var (exitCode, output) = await StrictTypeCheck.Run(libraryFiles, consumerFiles);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }

    [Test]
    [Arguments("return new MyLib.Secret().V;", "Secret")]
    [Arguments("MyLib.Secret s = new(); return s.V;", "Secret")]
    [Arguments("MyLib.Secret s; s = new MyLib.Api().Internal(); return s.V;", "Secret")]
    [Arguments("MyLib.Secret? s = null; return s?.V ?? 0;", "Secret")]
    [Arguments("MyLib.Secret s = null!; return s.V;", "Secret")]
    [Arguments(
        "MyLib.Secret? s = new MyLib.Api().Internal(); s = null; return s?.V ?? 0;",
        "Secret"
    )]
    [Arguments("var s = new MyLib.Api().Internal(); s = null; return s?.V ?? 0;", "Secret")]
    [Arguments("MyLib.Secret[] a = []; return a.Length;", "Secret")]
    [Arguments("var a = new MyLib.Secret[] { }; return a.Length;", "Secret")]
    [Arguments(
        "var a = new MyLib.Secret?[] { new MyLib.Api().Internal() }; return a.Length;",
        "Secret"
    )]
    [Arguments(
        "System.Collections.Generic.List<MyLib.Secret> xs = [new MyLib.Api().Internal()]; return xs.Count;",
        "Secret"
    )]
    [Arguments("return new System.Collections.Generic.List<MyLib.Secret>().Count;", "Secret")]
    [Arguments("return new System.Collections.Generic.List<MyLib.Secret>(4).Count;", "Secret")]
    [Arguments(
        "return new System.Collections.Generic.List<MyLib.Secret> { new MyLib.Api().Internal() }.Count;",
        "Secret"
    )]
    [Arguments(
        "return new System.Collections.Generic.Dictionary<string, MyLib.Secret>().Count;",
        "Secret"
    )]
    [Arguments("return new System.Collections.Generic.HashSet<MyLib.Secret>().Count;", "Secret")]
    [Arguments("return new System.Collections.Generic.Queue<MyLib.Secret>().Count;", "Secret")]
    [Arguments("return new System.Collections.Generic.Stack<MyLib.Secret>().Count;", "Secret")]
    [Arguments(
        "return new System.Collections.Generic.KeyValuePair<string, MyLib.Secret>(\"k\", new MyLib.Api().Internal()).Key.Length;",
        "Secret"
    )]
    [Arguments("return new MyLib.PhantomBox<MyLib.Secret, int>(1).Value;", "Secret")]
    [Arguments("object o = 1; return o is MyLib.Secret ? 1 : 0;", "Secret")]
    [Arguments("object o = 1; return o as MyLib.Secret is null ? 0 : 1;", "Secret")]
    [Arguments("object o = 1; return ((MyLib.Secret)o).V;", "Secret")]
    [Arguments("return typeof(MyLib.Secret).Name.Length;", "Secret")]
    [Arguments("return MyLib.Secret.Make().V;", "Secret")]
    [Arguments("return default(MyLib.SecretStruct).A;", "SecretStruct")]
    [Arguments("return default(MyLib.SecretCtorStruct).A;", "SecretCtorStruct")]
    [Arguments("return (int)default(MyLib.SecretEnum);", "SecretEnum")]
    [Arguments("return new MyLib.SecretEnum[2].Length;", "SecretEnum")]
    [Arguments("var e = new MyLib.Api().InternalEnum(); return (int)e;", "SecretEnum")]
    [Arguments(
        "return System.Linq.Enumerable.Count(new MyLib.Api().Internals(), x => x.V > 0);",
        "Secret"
    )]
    [Arguments(
        "return System.Linq.Enumerable.Count(System.Linq.Enumerable.Select<MyLib.Secret, int>(new MyLib.Api().Internals(), x => x.V));",
        "Secret"
    )]
    public async Task FiringPositions_OnTypeScript_ReportMS0002(string body, string expectedType)
    {
        var consumer = $$"""
            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                public static int Run()
                {
                    {{body}}
                }
            }
            """;

        var (_, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        var unresolved = diagnostics
            .Where(diagnostic => diagnostic.Code == DiagnosticCodes.UnresolvedType)
            .ToList();

        await Assert.That(unresolved).IsNotEmpty();
        await Assert.That(unresolved.Any(d => d.Message.Contains($"'{expectedType}'"))).IsTrue();
    }

    [Test]
    public async Task QuestionedCopyCollectionConstructor_ReportsMS0002()
    {
        const string libraryWithTranspiledInternal = """
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]
            [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("TestConsumer")]

            namespace MyLib;

            [Transpile]
            internal sealed class Secret
            {
                public int V => 1;
            }

            public sealed class Api
            {
                internal System.Collections.Generic.IEnumerable<Secret> Internals() => [];
            }
            """;

        const string consumer = """
            using System.Collections.Generic;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                public static int Run(object maybe)
                {
                    var copy = new List<MyLib.Secret>(new MyLib.Api().Internals());
                    return maybe is List<int> ? copy.Count : 0;
                }
            }
            """;

        var libCompilation = TranspileHelper.CompileLibrary(libraryWithTranspiledInternal);
        var consumerCompilation = TranspileHelper.CompileConsumer(consumer, libCompilation);

        var diagnostics = new CSharpSourceFrontend()
            .ExtractFromCompilation(consumerCompilation, TargetLanguage.TypeScript)
            .Diagnostics;

        await Assert
            .That(
                diagnostics.Where(diagnostic =>
                    diagnostic.Code == DiagnosticCodes.UnresolvedType
                    && diagnostic.Message.Contains("'Secret'")
                )
            )
            .IsNotEmpty();
    }

    [Test]
    public async Task ExplicitGenericCallAndImplicitNew_ReportMS0002()
    {
        const string consumer = """
            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                private static T Id<T>(T value) => value;

                public static int Run(bool flag)
                {
                    var a = Id<MyLib.Secret>(new MyLib.Api().Internal());
                    MyLib.Secret b = new();
                    var c = flag && new MyLib.Api().TryGet(out var outSecret) ? outSecret.V : 0;
                    return a.V + b.V + c;
                }
            }
            """;

        var (_, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        var unresolved = diagnostics
            .Where(diagnostic =>
                diagnostic.Code == DiagnosticCodes.UnresolvedType
                && diagnostic.Message.Contains("'Secret'")
            )
            .ToList();

        // Expected: Id<Secret> (1) + b = new() (1) + hoisted out var (1) = 3.
        await Assert.That(unresolved.Count).IsEqualTo(3);
    }

    [Test]
    public async Task FileLocalTypes_SuppressUnprintedPositionsAndReportEmittedOnes()
    {
        const string source = """
            using System.Collections.Generic;
            using System.Linq;

            [assembly: TranspileAssembly]

            file sealed class Hidden
            {
                public int V => 1;
            }

            public static class Holder
            {
                public static int Suppressed()
                {
                    var arr = new Hidden[2];
                    var def = default(Hidden);
                    var copied = new List<Hidden>(Enumerable.Empty<Hidden>());
                    return arr.Length + (def is null ? 0 : 1) + copied.Count;
                }
            }
            """;

        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(source);

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnresolvedType))
            .IsEmpty();

        const string emittedSource = """
            using System.Collections.Generic;

            [assembly: TranspileAssembly]

            file sealed class Hidden
            {
                public int V => 1;
            }

            public static class Holder
            {
                public static int Emitted() => new List<Hidden>().Count;

                public static int ImplicitWidenedArray() => new[] { default(Hidden)!, null }.Length;
            }
            """;

        var (_, emittedDiagnostics) = TranspileHelper.TranspileWithDiagnostics(emittedSource);

        await Assert
            .That(
                emittedDiagnostics.Where(d =>
                    d.Code == DiagnosticCodes.UnresolvedType && d.Message.Contains("'Hidden'")
                )
            )
            .Count()
            .IsEqualTo(2);
    }

    [Test]
    [Arguments(
        "System.Collections.Generic.HashSet<MyLib.Secret> hs = [new MyLib.Api().Internal()]; return hs.Count;",
        "Secret"
    )]
    [Arguments(
        "System.Collections.Immutable.ImmutableHashSet<MyLib.Secret> hs = [new MyLib.Api().Internal()]; return hs.Count;",
        "Secret"
    )]
    [Arguments(
        "System.Collections.Generic.SortedSet<MyLib.Secret> hs = [new MyLib.Api().Internal()]; return hs.Count;",
        "Secret"
    )]
    [Arguments(
        "System.Collections.Immutable.ImmutableDictionary<string, MyLib.Secret> d = [new(\"k\", new MyLib.Api().Internal())]; return d.Count;",
        "Secret"
    )]
    [Arguments("return new MyLib.Api().TakeSet([new MyLib.Api().Internal()]);", "Secret")]
    [Arguments("return new MyLib.Api().TakeList([new MyLib.Api().Internal()]);", "Secret")]
    [Arguments("var a = new[] { new MyLib.Api().Internal(), null }; return a.Length;", "Secret")]
    [Arguments("var s = new MyLib.Api().Internal(); return new[] { s, null }.Length;", "Secret")]
    [Arguments("return default(System.Span<MyLib.Secret>).Length;", "Secret")]
    [Arguments("return System.Span<MyLib.Secret>.Empty.Length;", "Secret")]
    [Arguments("return new MyLib.Api().TakeStruct(default);", "SecretStruct")]
    [Arguments("return new MyLib.Api().TakeCtorStruct(default);", "SecretCtorStruct")]
    [Arguments("return new MyLib.Api().TakeEnum(default);", "SecretEnum")]
    [Arguments(
        "return (new System.Random().Next() > 0 ? new MyLib.Api().GetStruct() : default).A;",
        "SecretStruct"
    )]
    [Arguments("return new[] { new MyLib.Api().GetStruct(), default }.Length;", "SecretStruct")]
    [Arguments("return new MyLib.Api().Structs().FirstOrDefault().A;", "SecretStruct")]
    [Arguments("return new MyLib.Api().Structs().LastOrDefault().A;", "SecretStruct")]
    [Arguments("return new MyLib.Api().Structs().SingleOrDefault().A;", "SecretStruct")]
    [Arguments("return new MyLib.Api().Structs().ElementAtOrDefault(0).A;", "SecretStruct")]
    [Arguments("return new MyLib.Api().Structs().DefaultIfEmpty().Count();", "SecretStruct")]
    [Arguments("return (int)new MyLib.Api().Enums().FirstOrDefault();", "SecretEnum")]
    [Arguments(
        "return Enumerable.FirstOrDefault<MyLib.SecretStruct>(new MyLib.Api().Structs()).A;",
        "SecretStruct"
    )]
    [Arguments(
        "return (int)Enumerable.LastOrDefault<MyLib.SecretEnum>(new MyLib.Api().Enums());",
        "SecretEnum"
    )]
    [Arguments(
        "return Enumerable.DefaultIfEmpty<MyLib.SecretStruct>(new MyLib.Api().Structs()).Count();",
        "SecretStruct"
    )]
    public async Task Round1FalseNegatives_OnTypeScript_ReportMS0002(
        string body,
        string expectedType
    )
    {
        var consumer = $$"""
            using System.Linq;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                public static int Run()
                {
                    {{body}}
                }
            }
            """;

        var (_, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        var unresolved = diagnostics
            .Where(diagnostic => diagnostic.Code == DiagnosticCodes.UnresolvedType)
            .ToList();

        await Assert.That(unresolved).IsNotEmpty();
        await Assert.That(unresolved.Any(d => d.Message.Contains($"'{expectedType}'"))).IsTrue();
    }

    [Test]
    public async Task Round1FalsePositives_OnTypeScript_SuppressMS0002AndTypeCheckCleanly()
    {
        const string consumer = """
            using System.Collections.Generic;
            using System.Linq;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                public static int Run(bool flag)
                {
                    var api = new MyLib.Api();
                    var item = api.Internal();
                    var items = api.Internals();

                    var listWithInitAdd = new List<MyLib.Secret>(items) { item };
                    var total = listWithInitAdd.Count;

                    if (api.TryGet(out var ifOut))
                    {
                        total += ifOut.V;
                    }

                    if (!flag)
                    {
                        total += 1;
                    }
                    else if (api.TryGet(out var elseIfOut))
                    {
                        total += elseIfOut.V;
                    }

                    while (api.TryGet(out var whileOut))
                    {
                        total += whileOut.V;
                        break;
                    }

                    var staticCount = MyLib.PublicBox<MyLib.Secret>.StaticCount();
                    var classDefault = api.TakeClass(default);
                    var refFirst = api.Internals().FirstOrDefault();
                    var fallbackStruct = api.GetStruct();
                    var structWithFallback = api.Structs().FirstOrDefault(fallbackStruct);

                    return total
                        + staticCount
                        + classDefault
                        + (refFirst is null ? 0 : 1)
                        + structWithFallback.A;
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(FriendLibrary);

        var (consumerFiles, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnresolvedType))
            .IsEmpty();

        var emitted = consumerFiles["app/client.ts"];

        await Assert.That(emitted).DoesNotContain("Secret");

        var (exitCode, output) = await StrictTypeCheck.Run(libraryFiles, consumerFiles);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }

    [Test]
    [Arguments(
        "var api = new MyLib.Api(); if (api.TryGet(out var x) && api.TryGet(out var y)) { return x.V + y.V; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var flag = true; if (flag && api.TryGet(out var x) && api.TryGet(out var y)) { return x.V + y.V; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var flag = true; if (!(flag && api.TryGet(out var x))) { return 0; } return 1;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var flag = true; var flag2 = false; if ((flag && api.TryGet(out var x)) || flag2) { return 1; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var flag = true; var flag2 = false; if (flag && (api.TryGet(out var x) || flag2)) { return 1; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var flag = true; if (flag && (api.TryGet(out var x) == true)) { return 1; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); if (api.GetFlag() == api.TryGet(out var x)) { return 1; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); if (api.FlagProp == api.TryGet(out var x)) { return 1; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var ok = api.GetFlag() == api.TryGet(out var x); return ok ? 1 : 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); return (api.GetFlag() == api.TryGet(out var x)) ? x.V : 0;",
        "Secret"
    )]
    [Arguments(
        "object a = new[] { new MyLib.Api().Internal(), null }; return a is null ? 0 : 1;",
        "Secret"
    )]
    [Arguments(
        "System.Array a = new[] { new MyLib.Api().Internal(), null }; return a.Length;",
        "Secret"
    )]
    [Arguments(
        "System.Collections.Generic.IEnumerable<object?> a = new[] { new MyLib.Api().Internal(), null }; return a.Count();",
        "Secret"
    )]
    [Arguments(
        "System.Collections.Generic.IReadOnlyList<object?> a = new[] { new MyLib.Api().Internal(), null }; return a.Count;",
        "Secret"
    )]
    [Arguments(
        "System.Collections.Generic.ICollection<object?> a = new[] { new MyLib.Api().Internal(), null }; return a.Count;",
        "Secret"
    )]
    [Arguments(
        "return System.Collections.Immutable.ImmutableList<MyLib.Secret>.Empty.Count;",
        "Secret"
    )]
    [Arguments(
        "return System.Collections.Immutable.ImmutableArray<MyLib.Secret>.Empty.Length;",
        "Secret"
    )]
    [Arguments(
        "return System.Collections.Immutable.ImmutableHashSet<MyLib.Secret>.Empty.Count;",
        "Secret"
    )]
    [Arguments(
        "return System.Collections.Immutable.ImmutableDictionary<string, MyLib.Secret>.Empty.Count;",
        "Secret"
    )]
    public async Task Round2FalseNegatives_OnTypeScript_ReportMS0002(
        string body,
        string expectedType
    )
    {
        var consumer = $$"""
            using System.Linq;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                public static int Run()
                {
                    {{body}}
                }
            }
            """;

        var (_, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        var unresolved = diagnostics
            .Where(diagnostic => diagnostic.Code == DiagnosticCodes.UnresolvedType)
            .ToList();

        await Assert.That(unresolved).IsNotEmpty();
        await Assert.That(unresolved.Any(d => d.Message.Contains($"'{expectedType}'"))).IsTrue();
    }

    [Test]
    public async Task Round2FalsePositives_OnTypeScript_SuppressMS0002AndTypeCheckCleanly()
    {
        const string consumer = """
            using System.Collections.Generic;
            using MyLib;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                public static int Run()
                {
                    var api = new Api();
                    var total = 0;

                    api.TryGetVoid(out var voidOut);
                    api.TryGet(out var discarded);
                    var ok = api.TryGet(out var boundLocal);

                    if (ok)
                    {
                        total += boundLocal.V;
                    }

                    if (api.TryGet(out var ifOut))
                    {
                        total += ifOut.V;
                    }

                    if (!api.TryGet(out var notOut))
                    {
                        total += 1;
                    }
                    else
                    {
                        total += notOut.V;
                    }

                    while (api.TryGet(out var whileOut))
                    {
                        total += whileOut.V;
                        break;
                    }

                    switch (api.TryGet(out var swOut))
                    {
                        case true:
                            total += swOut.V;
                            break;
                        case false:
                            break;
                    }

                    foreach (var n in api.TryGetNumbers(out var feOut))
                    {
                        total += n + feOut.V;
                    }

                    var staticCount = PublicBox<Secret>.StaticCount();
                    var eq = EqualityComparer<Secret>.Default;
                    var eqQualified = EqualityComparer<MyLib.Secret>.Default;
                    object?[] explicitArray = new[] { api.Internal(), null };

                    return total
                        + staticCount
                        + (Check(api) ? 1 : 0)
                        + (eq is not null && eqQualified is not null ? 1 : 0)
                        + explicitArray.Length
                        + (voidOut is null ? 0 : 1)
                        + (discarded is null ? 0 : 1);
                }

                private static bool Check(Api api)
                {
                    return api.TryGet(out var retOut);
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(FriendLibrary);
        var (consumerFiles, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnresolvedType))
            .IsEmpty();

        var emitted = consumerFiles["app/client.ts"];

        await Assert.That(emitted).DoesNotContain("Secret");

        var (exitCode, output) = await StrictTypeCheck.Run(libraryFiles, consumerFiles);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }

    [Test]
    [Arguments(
        "var api = new MyLib.Api(); var flag = true; if (flag && api.TryGetWithFlag(out var x, out var ok)) { return x.V; } ok = true; return ok ? 1 : 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var flag = true; if (flag && api.TryGet(out var x) && api.TryGetInt(out var n)) { return x.V + n; } n = 5; return n;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var flag = true; object o = 1; if (flag && api.TryGet(out var x) && o is int n) { return x.V + n; } n = 5; return n;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var flag = true; if (flag && api.TryGet(out var x)) { return x.V; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); decimal d1 = 1m, d2 = 1m; if ((d1 == d2) == api.TryGet(out var x)) { return 1; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); decimal d1 = 1m, d2 = 1m; if ((d1 + d2 == 2m) == api.TryGet(out var x)) { return 1; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var a = new MyLib.CustomFlag(true); var b = new MyLib.CustomFlag(true); if ((a == b) == api.TryGet(out var x)) { return 1; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var a = new MyLib.CustomFlag(true); if ((!a) == api.TryGet(out var x)) { return 1; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var a = new MyLib.CustomFlag(true); if (((bool)a) == api.TryGet(out var x)) { return 1; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); if (!api.TryGetCustom(out var x)) { return 1; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var flag = true; if (flag == api.TryGetWithFlag(out var x, out flag)) { return 1; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); object boxed = api.TryGet(out var x); return boxed is null ? 0 : 1;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var flag = true; if (api.TryGet(out var x) && flag) { return x.V; } return 0;",
        "Secret"
    )]
    public async Task Round3OutVarBlockers_OnTypeScript_ReportMS0002(
        string body,
        string expectedType
    )
    {
        var consumer = $$"""
            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                public static int Run()
                {
                    {{body}}
                }
            }
            """;

        var (_, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        var unresolved = diagnostics
            .Where(diagnostic => diagnostic.Code == DiagnosticCodes.UnresolvedType)
            .ToList();

        await Assert.That(unresolved).IsNotEmpty();
        await Assert.That(unresolved.Any(d => d.Message.Contains($"'{expectedType}'"))).IsTrue();
    }

    [Test]
    [Arguments(
        "var api = new MyLib.Api(); var b = !api.TryGetNullableBool(out var x); return b == true ? x.V : 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); bool? b = !api.TryGetNullableBool(out var x); return b == true ? x.V : 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); bool? Check() { return !api.TryGetNullableBool(out var x); } return Check() == true ? 1 : 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); switch (!api.TryGetNullableBool(out var x)) { case true: return 1; default: return 0; }",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var n = 1; switch (n) { case 1: api.TryGet(out var x); return x.V; case 2: x = api.Internal(); return x.V; default: return 0; }",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var n = 1; switch (n) { case 1: var ok = api.TryGet(out var x); if (ok) return x.V; break; case 2: ok = false; return ok ? 1 : 0; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var n = 1; switch (n) { case 1: if (api.TryGet(out var x)) return x.V; break; case 2: x = api.Internal(); return x.V; } return 0;",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var n = 1; switch (n) { case 1: api.TryGet(out var x); int Local() => x.V; return Local(); default: return 0; }",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var n = 1; switch (n) { case 1: var x = api.Internal(); return x.V; case 2: x = api.Internal(); return x.V; default: return 0; }",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var n = 1; switch (n) { case 1: var x = api.Internal(); int Local() => x.V; return Local(); default: return 0; }",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var n = 1; switch (n) { case 1: MyLib.Secret x = api.Internal(); return x.V; case 2: x = api.Internal(); return x.V; default: return 0; }",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var n = 1; switch (n) { case 1: var s = api.TryGetSecret(out var m); return s.V + m; case 2: m = 5; return m; default: return 0; }",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var n = 1; switch (n) { case 1: var (x, y) = api.InternalTuple(); return x.V + y; case 2: x = api.Internal(); return x.V; default: return 0; }",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var n = 1; switch (n) { case 1: (var x, var y) = api.InternalTuple(); return x.V + y; case 2: x = api.Internal(); return x.V; default: return 0; }",
        "Secret"
    )]
    [Arguments(
        "var api = new MyLib.Api(); return api.GetStructDict().TryGetValue(\"k\", out var x) ? x.A : 0;",
        "SecretStruct"
    )]
    [Arguments(
        "var api = new MyLib.Api(); return api.GetEnumDict().TryGetValue(\"k\", out var x) ? (int)x : 0;",
        "SecretEnum"
    )]
    [Arguments(
        "var api = new MyLib.Api(); return api.GetNoZeroEnumDict().TryGetValue(\"k\", out var x) ? (int)x : 0;",
        "SecretNoZeroEnum"
    )]
    [Arguments(
        "var api = new MyLib.Api(); return api.GetStructQueue().TryDequeue(out var x) ? x.A : 0;",
        "SecretStruct"
    )]
    [Arguments(
        "var api = new MyLib.Api(); return api.GetStructStack().TryPop(out var x) ? x.A : 0;",
        "SecretStruct"
    )]
    [Arguments(
        "var api = new MyLib.Api(); return api.GetStructSet().TryGetValue(api.GetStruct(), out var x) ? x.A : 0;",
        "SecretStruct"
    )]
    [Arguments(
        "var api = new MyLib.Api(); return api.GetStructDict().TryGetValue(\"k\", out _) ? 1 : 0;",
        "SecretStruct"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var existing = api.GetStruct(); return api.GetStructDict().TryGetValue(\"k\", out existing) ? existing.A : 0;",
        "SecretStruct"
    )]
    public async Task Round4Blockers_OnTypeScript_ReportMS0002(string body, string expectedType)
    {
        var consumer = $$"""
            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                public static int Run()
                {
                    {{body}}
                }
            }
            """;

        var (_, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        var unresolved = diagnostics
            .Where(diagnostic => diagnostic.Code == DiagnosticCodes.UnresolvedType)
            .ToList();

        await Assert.That(unresolved).IsNotEmpty();
        await Assert.That(unresolved.Any(d => d.Message.Contains($"'{expectedType}'"))).IsTrue();
    }

    [Test]
    public async Task Round4NegativeCases_OnTypeScript_SuppressMS0002AndTypeCheckCleanly()
    {
        const string consumer = """
            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                public static int Run(int n)
                {
                    var api = new MyLib.Api();

                    switch (n)
                    {
                        case 1:
                            var x = api.Internal();
                            return x.V;
                        case 2:
                            api.TryGet(out var y);
                            return y.V;
                        default:
                            break;
                    }

                    var total = 0;

                    if (api.GetClassDict().TryGetValue("k", out var cls))
                    {
                        total += cls is null ? 0 : cls.V;
                    }

                    if (api.GetNullableStructDict().TryGetValue("k", out var ns))
                    {
                        total += ns is null ? 0 : 1;
                    }

                    if (api.GetClassDict().TryGetValue("k", out _))
                    {
                        total += 1;
                    }

                    return total;
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(FriendLibrary);

        var (consumerFiles, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnresolvedType))
            .IsEmpty();

        var emitted = consumerFiles["app/client.ts"];

        await Assert.That(emitted).DoesNotContain("Secret");

        var (exitCode, output) = await StrictTypeCheck.Run(libraryFiles, consumerFiles);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }

    [Test]
    [Arguments(
        "var api = new MyLib.Api(); var x = api.GetStructDict().GetValueOrDefault(\"k\"); return x.A;",
        "SecretStruct"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var x = api.GetReadOnlyStructDict().GetValueOrDefault(\"k\"); return x.A;",
        "SecretStruct"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var x = api.GetImmutableStructDict().GetValueOrDefault(\"k\"); return x.A;",
        "SecretStruct"
    )]
    [Arguments(
        "var api = new MyLib.Api(); return (int)api.GetEnumDict().GetValueOrDefault(\"k\");",
        "SecretEnum"
    )]
    [Arguments(
        "var api = new MyLib.Api(); return (int)api.GetNoZeroEnumDict().GetValueOrDefault(\"k\");",
        "SecretNoZeroEnum"
    )]
    [Arguments(
        "var api = new MyLib.Api(); return System.Collections.Generic.CollectionExtensions.GetValueOrDefault(api.GetReadOnlyStructDict(), \"k\").A;",
        "SecretStruct"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var p = api.GetStructPredicate(); var x = api.GetStructList().Find(p); return x.A;",
        "SecretStruct"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var p = api.GetStructPredicate(); var x = api.GetStructList().FindLast(p); return x.A;",
        "SecretStruct"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var p = api.GetStructPredicate(); var x = api.GetImmutableStructList().Find(p); return x.A;",
        "SecretStruct"
    )]
    [Arguments(
        "var api = new MyLib.Api(); return (int)api.GetEnumList().Find(api.GetEnumPredicate());",
        "SecretEnum"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var s = string.Join(\",\", api.Enums()); return s.Length;",
        "SecretEnum"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var s = string.Join(\",\", api.EnumArray()); return s.Length;",
        "SecretEnum"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var s = string.Concat(api.Enums()); return s.Length;",
        "SecretEnum"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var s = string.Concat(api.EnumArray()); return s.Length;",
        "SecretEnum"
    )]
    [Arguments(
        "var api = new MyLib.Api(); var e = api.InternalEnum(); return (int)(e + 1);",
        "SecretEnum"
    )]
    public async Task Round5Blockers_OnTypeScript_ReportMS0002(string body, string expectedType)
    {
        var consumer = $$"""
            using System.Collections.Generic;
            using System.Collections.Immutable;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                public static int Run()
                {
                    {{body}}
                }
            }
            """;

        var (_, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        var unresolved = diagnostics
            .Where(diagnostic => diagnostic.Code == DiagnosticCodes.UnresolvedType)
            .ToList();

        await Assert.That(unresolved).IsNotEmpty();
        await Assert.That(unresolved.Any(d => d.Message.Contains($"'{expectedType}'"))).IsTrue();
    }

    [Test]
    public async Task Round5NegativeCases_OnTypeScript_SuppressMS0002AndTypeCheckCleanly()
    {
        const string consumer = """
            using System.Collections.Generic;

            [assembly: TranspileAssembly]

            namespace App;

            public sealed class Holder<Secret>(Secret value)
            {
                public Secret Value { get; } = value;
            }

            public static class Client
            {
                public static int Run()
                {
                    var api = new MyLib.Api();
                    var fallback = api.GetStruct();
                    var s = api.GetStructDict().GetValueOrDefault("k", fallback);
                    var cls = api.GetClassDict().GetValueOrDefault("k");
                    var pred = api.GetClassPredicate();
                    var foundCls = api.GetClassList().Find(pred);
                    var joinedClasses = string.Join(",", api.Internals());
                    var x = api.Internal();
                    var holder = new Holder<int>(x.V);

                    return s.A
                        + (cls?.V ?? 0)
                        + (foundCls?.V ?? 0)
                        + joinedClasses.Length
                        + holder.Value;
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(FriendLibrary);

        var (consumerFiles, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnresolvedType))
            .IsEmpty();

        var emitted = consumerFiles["app/client.ts"];

        await Assert.That(emitted).DoesNotContain("Secret");

        var (exitCode, output) = await StrictTypeCheck.Run(libraryFiles, consumerFiles);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }

    [Test]
    public async Task Round5Backstop_FrontendAndBackstopDoNotDuplicateDiagnostics()
    {
        const string consumer = """
            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                public static int Run()
                {
                    var s = new MyLib.Secret();
                    var e = new MyLib.Api().InternalEnum();
                    return s.V + (int)(e + 1);
                }
            }
            """;

        var (_, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        var unresolved = diagnostics.Where(d => d.Code == DiagnosticCodes.UnresolvedType).ToList();

        await Assert.That(unresolved.Count(d => d.Message.Contains("'Secret'"))).IsEqualTo(1);
        await Assert.That(unresolved.Count(d => d.Message.Contains("'SecretEnum'"))).IsEqualTo(1);
    }

    [Test]
    public async Task DartTarget_ReportsMS0002OnExplicitTypedLocalAndSuppressesOnVar()
    {
        var libCompilation = TranspileHelper.CompileLibrary(FriendLibrary);

        const string explicitConsumer = """
            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                public static int Read()
                {
                    MyLib.Secret s = new MyLib.Api().Internal();
                    return s.V;
                }
            }
            """;

        var explicitDiagnostics = new CSharpSourceFrontend()
            .ExtractFromCompilation(
                TranspileHelper.CompileConsumer(explicitConsumer, libCompilation),
                TargetLanguage.Dart
            )
            .Diagnostics;

        await Assert
            .That(
                explicitDiagnostics.Where(d =>
                    d.Code == DiagnosticCodes.UnresolvedType && d.Message.Contains("'Secret'")
                )
            )
            .Count()
            .IsEqualTo(1);

        const string varConsumer = """
            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                public static int Read()
                {
                    var s = new MyLib.Api().Internal();
                    return s.V;
                }
            }
            """;

        var varDiagnostics = new CSharpSourceFrontend()
            .ExtractFromCompilation(
                TranspileHelper.CompileConsumer(varConsumer, libCompilation),
                TargetLanguage.Dart
            )
            .Diagnostics;

        await Assert
            .That(varDiagnostics.Where(d => d.Code == DiagnosticCodes.UnresolvedType))
            .IsEmpty();
    }

    [Test]
    public async Task IgnoredTypes_StillReportMS0013AcrossAllPositions()
    {
        const string source = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App;

            [Ignore]
            public sealed class NetOnly
            {
                public int V => 1;
            }

            public static class Producer
            {
                [Ignore]
                public static NetOnly Make() => new();
            }

            public static class Consumer
            {
                public static int Run()
                {
                    var a = Producer.Make();
                    var b = new NetOnly[1];
                    var c = default(NetOnly);
                    return a.V + b.Length + (c is null ? 0 : 1);
                }
            }
            """;

        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(source);

        var ignoredCount = diagnostics.Count(d =>
            d.Code == DiagnosticCodes.IgnoreReferencedByTranspiledCode
        );

        await Assert.That(ignoredCount).IsGreaterThanOrEqualTo(3);
    }

    /// <summary>
    /// The frontend reports at the file that spells the reference, which need not be
    /// the file of the <c>[EmitInFile]</c> module's first type.
    /// </summary>
    [Test]
    public async Task EmitInFileModule_ReferencingFromALaterFile_ReportsMS0002Once()
    {
        var nonReferencingFile = (
            "A.cs",
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App;

            [EmitInFile("shared")]
            public static class ClientA
            {
                public static int Run() => 1;
            }
            """
        );

        var referencingFile = (
            "B.cs",
            """
            using Metano.Annotations;

            namespace App;

            [EmitInFile("shared")]
            public static class ClientB
            {
                public static int Run() => new MyLib.Secret().V;
            }
            """
        );

        var (_, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            nonReferencingFile,
            referencingFile
        );

        var reportedFiles = diagnostics
            .Where(diagnostic => diagnostic.Code == DiagnosticCodes.UnresolvedType)
            .Select(diagnostic => diagnostic.Location?.SourceTree?.FilePath ?? string.Empty)
            .ToList();

        await Assert.That(reportedFiles).IsEquivalentTo(["B.cs"]);
    }

    /// <summary>
    /// Four or more arguments bind the expanded <c>params</c> overload of
    /// <c>string.Concat</c>. With boxing disabled the enum is passed raw, so only the
    /// walk over the arguments can report it; with boxing on it is still reported once.
    /// </summary>
    [Test]
    [Arguments("", "api.InternalEnum()", "SecretEnum")]
    [Arguments("", "api.InternalNoZeroEnum()", "SecretNoZeroEnum")]
    [Arguments("[assembly: DisableBoxing]", "api.InternalEnum()", "SecretEnum")]
    [Arguments("[assembly: DisableBoxing]", "api.InternalNoZeroEnum()", "SecretNoZeroEnum")]
    public async Task ExpandedParamsStringConcat_OfUnemittedEnum_ReportsMS0002(
        string assemblyAttribute,
        string argument,
        string expectedType
    )
    {
        var consumer = $$"""
            [assembly: TranspileAssembly]
            {{assemblyAttribute}}

            namespace App;

            public static class Client
            {
                public static int Run()
                {
                    var api = new MyLib.Api();
                    return string.Concat("a", {{argument}}, "b", 1).Length;
                }
            }
            """;

        var (_, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        var reports = diagnostics
            .Where(diagnostic => diagnostic.Code == DiagnosticCodes.UnresolvedType)
            .Select(diagnostic => diagnostic.Message)
            .ToList();

        await Assert.That(reports.Count).IsEqualTo(1);
        await Assert.That(reports[0]).Contains($"'{expectedType}'");
    }

    [Test]
    public async Task ExpandedParamsStringConcat_OfEmittedInternalEnum_ReportsNothingAndTypeChecks()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            namespace App;

            internal enum Tone
            {
                Low = 1,
            }

            public static class Client
            {
                public static string Run() => string.Concat("a", Tone.Low, "b", 1);
            }
            """
        );

        await Assert
            .That(
                diagnostics.Where(diagnostic => diagnostic.Code == DiagnosticCodes.UnresolvedType)
            )
            .IsEmpty();

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }

    /// <summary>
    /// Another package's internal enum has no descriptor to import, so a box keeps the
    /// raw value and a type test reads none.
    /// </summary>
    [Test]
    [Arguments(
        "object value = new MyLib.Api().InternalEnum(); return value != null ? 1 : 0;",
        "const value = new Api().internalEnum();"
    )]
    [Arguments("object value = 1; return value is MyLib.SecretEnum ? 1 : 0;", "const value = 1;")]
    [Arguments(
        "object value = 1; switch (value) { case MyLib.SecretEnum.One: return 1; default: return 0; }",
        "const value = 1;"
    )]
    [Arguments(
        "object value = 1; return value is System.Collections.Generic.List<MyLib.SecretEnum> ? 1 : 0;",
        "const value = 1;"
    )]
    [Arguments(
        "object value = 1; var items = new System.Collections.Generic.List<MyLib.SecretEnum>(); return value is System.Collections.Generic.List<int> ? items.Count : 0;",
        "const value = 1;"
    )]
    public async Task RuntimeUseOfAnotherPackagesInternalEnum_OnTypeScript_ReadsNoDescriptor(
        string body,
        string expectedLine
    )
    {
        var consumer = $$"""
            [assembly: TranspileAssembly]

            namespace App;

            public static class Client
            {
                public static int Run()
                {
                    {{body}}
                }
            }
            """;

        var (files, _) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        await Assert.That(files["app/client.ts"]).Contains(expectedLine);
        await Assert.That(files["app/client.ts"]).DoesNotContain("SecretEnum$runtimeType");
    }

    /// <summary>
    /// A descriptor is looked up by namespace and name, so another package's internal
    /// type must not take it from a type of this compilation with the same two.
    /// </summary>
    [Test]
    public async Task EnumNamedAsAnotherPackagesInternalOne_OnTypeScript_KeepsItsDescriptor()
    {
        var consumer = """
            [assembly: TranspileAssembly]

            namespace MyLib;

            public enum SecretEnum
            {
                Zero = 0,
            }

            public static class Client
            {
                public static bool Run(object value) => value is SecretEnum;
            }
            """;

        var (files, _) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            FriendLibrary,
            consumer
        );

        var client = files.Single(file => file.Key.EndsWith("client.ts", StringComparison.Ordinal));

        await Assert.That(client.Value).Contains("SecretEnum$runtimeType");
    }
}
