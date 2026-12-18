using Metano.Compiler;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Frontend.Roslyn;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Metano.Tests;

/// <summary>
/// #947: Roslyn hands a consumer a referenced project's own source symbols or retargeted
/// copies of them, depending on what else the process has bound. The output and the
/// diagnostics must not depend on which.
/// </summary>
public class RetargetedProjectReferenceTests
{
    // The original repro retargeted 3 of 400 parallel compilations (#947).
    private const int ParallelRuns = 400;

    private const string FriendLibrary = """
        [assembly: TranspileAssembly]
        [assembly: EmitPackage("acme-lib")]
        [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("TestConsumer")]

        namespace MyLib;

        internal enum SecretEnum
        {
            Zero = 0,
            One = 1,
        }

        public sealed class Api
        {
            internal SecretEnum InternalEnum() => SecretEnum.One;
        }
        """;

    private const string ConcatConsumer = """
        [assembly: TranspileAssembly]

        namespace App;

        public static class Client
        {
            public static string Run()
            {
                var api = new MyLib.Api();
                return string.Concat("a", api.InternalEnum(), "b", 1);
            }
        }
        """;

    private const string TextAndBoxingConsumer = """
        [assembly: TranspileAssembly]

        namespace App;

        public static class Client
        {
            public static string Run()
            {
                var api = new MyLib.Api();
                object boxed = api.InternalEnum();
                return $"{api.InternalEnum()}" + api.InternalEnum().ToString() + boxed;
            }
        }
        """;

    private const string InlineLibrary = """
        [assembly: TranspileAssembly]
        [assembly: EmitPackage("acme-lib")]

        namespace MyLib;

        public static class Numbers
        {
            [Inline]
            public static int Offset => 40;

            [Inline(InlineMode.Substitute)]
            public static int Shift(int value) => value + Offset;

            [Inline]
            public static int Factorial(int n) => n <= 1 ? 1 : n * Factorial(n - 1);
        }
        """;

    private const string InlineConsumer = """
        [assembly: TranspileAssembly]

        namespace App;

        public static class Client
        {
            public static int Run(int input) => MyLib.Numbers.Shift(input);

            public static Func<int, int> Recursive() => MyLib.Numbers.Factorial;
        }
        """;

    private const string ChainedPlainObjectLibrary = """
        [assembly: TranspileAssembly]
        [assembly: EmitPackage("acme-lib")]

        namespace MyLib;

        [PlainObject]
        public sealed record Size(int Width, int Height)
        {
            public Size(int side)
                : this(side, side) { }
        }

        [PlainObject]
        public sealed record Pair<T>(T First, T Second)
        {
            public Pair(T both)
                : this(both, both) { }
        }
        """;

    private const string ChainedPlainObjectConsumer = """
        [assembly: TranspileAssembly]

        namespace App;

        public static class Client
        {
            public static int Run() => new MyLib.Size(3).Height + new MyLib.Pair<int>(4).Second;
        }
        """;

    private const string ConflictingMappingLibrary = """
        [assembly: TranspileAssembly]
        [assembly: EmitPackage("acme-lib")]
        [assembly: MapMethod(typeof(MyLib.Api), "Ping", JsMethod = "ping", JsTemplate = "ping()")]

        namespace MyLib;

        public sealed class Api
        {
            public void Ping() { }
        }
        """;

    private const string UnmirroredJsonLibrary = """
        using System.Text.Json.Serialization;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("acme-lib")]

        namespace MyLib;

        [PlainObject]
        public sealed record Payload(
            [property: JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] int Count
        );
        """;

    private const string JsonConsumer = """
        using System.Text.Json.Serialization;

        [assembly: TranspileAssembly]

        namespace App;

        [JsonSerializable(typeof(MyLib.Payload))]
        public partial class JsonContext : JsonSerializerContext
        {
            public JsonContext() : base(new System.Text.Json.JsonSerializerOptions()) { }
            protected override System.Text.Json.JsonSerializerOptions? GeneratedSerializerOptions => null;
            public override System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(Type type) => null;
        }
        """;

    private const string EmptyConsumer = """
        [assembly: TranspileAssembly]

        namespace App;

        public static class Client
        {
            public static int Run() => 1;
        }
        """;

    private const string ForwarderLibrary = """
        [assembly: TranspileAssembly]

        namespace MyLib;

        public interface ICounter
        {
            int Count { get; }

            void Reset();
        }

        public class Counter : ICounter
        {
            public int Count => 1;

            int ICounter.Count => Count;

            public void Reset() { }

            void ICounter.Reset() => Reset();
        }

        public record Tally(int Count) : ICounter
        {
            int ICounter.Count => Count;

            public void Reset() { }

            void ICounter.Reset() => Reset();
        }
        """;

    private const string EveryMemberKindLibrary = """
        using System.Collections;
        using System.Collections.Generic;

        namespace MyLib;

        public record Point(int X, int Y);

        public class Box<T>(T value) : IEnumerable<T>
        {
            private readonly int _size = 1;

            public T Value { get; } = value;

            public int this[int index] => index + _size;

            public event Action? Changed;

            public static Box<T> operator +(Box<T> left, Box<T> right) => left;

            public static explicit operator int(Box<T> box) => box._size;

            public void Raise() => Changed?.Invoke();

            public TResult Map<TResult>(Func<T, TResult> map) => map(Value);

            public IEnumerator<T> GetEnumerator() => throw new NotSupportedException();

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

            public class Nested;
        }

        public enum Tone
        {
            Low,
        }

        public delegate void Listener(int value);

        public static class Extensions
        {
            extension(string text)
            {
                public int Size => text.Length;

                public string Twice() => text + text;
            }
        }
        """;

    [Test]
    public async Task ParallelRuns_OfAnotherPackagesInternalEnum_GiveOneResult()
    {
        var consumers = new[] { ConcatConsumer, TextAndBoxingConsumer };
        var results = new (string Consumer, string Output)[ParallelRuns];

        Parallel.For(0, results.Length, run =>
        {
            var consumer = consumers[run % consumers.Length];

            var result = TranspileHelper.TranspileWithLibraryAndDiagnostics(
                FriendLibrary,
                consumer
            );

            results[run] = (consumer, Render(result));
        });

        foreach (var runs in results.GroupBy(result => result.Consumer))
        {
            var outputs = runs.Select(result => result.Output).Distinct().ToList();

            await Assert.That(outputs.Count).IsEqualTo(1).Because(string.Join("\n---\n", outputs));
        }
    }

    [Test]
    [Arguments(FriendLibrary, ConcatConsumer)]
    [Arguments(FriendLibrary, TextAndBoxingConsumer)]
    [Arguments(InlineLibrary, InlineConsumer)]
    [Arguments(ChainedPlainObjectLibrary, ChainedPlainObjectConsumer)]
    [Arguments(ConflictingMappingLibrary, EmptyConsumer)]
    [Arguments(UnmirroredJsonLibrary, JsonConsumer)]
    public async Task RetargetedProjectReference_GivesTheResultOfTheSourceOne(
        string library,
        string consumer
    )
    {
        var retargetedLibrary = TranspileHelper.CompileLibraryToBeRetargeted(library);
        var sourceLibrary = TranspileHelper.CompileLibrary(library);

        var referencedAssembly = ReferencedAssemblySeenBy(
            TranspileHelper.CompileConsumer(EmptyConsumer, retargetedLibrary)
        );

        await Assert.That(referencedAssembly is ISourceAssemblySymbol).IsFalse();

        var retargetedResult = TranspileHelper.TranspileConsumerAndDiagnostics(
            consumer,
            retargetedLibrary
        );

        if (library == UnmirroredJsonLibrary)
        {
            var warning = retargetedResult.Diagnostics.Single(diagnostic =>
                diagnostic.Code == DiagnosticCodes.UnmirroredJsonOption
            );

            await Assert.That(warning.Message).Contains("'Payload.Count' has [JsonNumberHandling]");
            await Assert.That(warning.Location?.IsInSource).IsTrue();
            await Assert.That(warning.Location?.SourceTree?.GetText().ToString()).Contains(library);
        }

        var retargetedOutput = Render(retargetedResult);

        var sourceOutput = Render(
            TranspileHelper.TranspileConsumerAndDiagnostics(consumer, sourceLibrary)
        );

        await Assert.That(retargetedOutput).IsEqualTo(sourceOutput);
    }

    [Test]
    [Arguments("Counter", "Count")]
    [Arguments("Counter", "Reset")]
    [Arguments("Tally", "Count")]
    [Arguments("Tally", "Reset")]
    public async Task RetargetedProjectReference_ForwarderIsRecognized(string type, string name)
    {
        var consumer = RegisteredRetargetingConsumer(ForwarderLibrary);
        var owner = consumer.GetTypeByMetadataName($"MyLib.{type}")!;

        var forwarder = owner
            .GetMembers()
            .Single(member => member.Name == $"MyLib.ICounter.{name}");

        var claiming = owner.GetMembers(name).Single();

        var isForwarder = ForwardingImplementations.IsPureForwarder(forwarder, claiming);

        await Assert.That(owner.ContainingAssembly is ISourceAssemblySymbol).IsFalse();
        await Assert.That(isForwarder).IsTrue();
    }

    [Test]
    public async Task RetargetedProjectReference_EveryMemberResolvesToItsDeclaration()
    {
        // Guard against an empty or accidentally reduced fixture passing vacuously.
        const int MinimumSymbolsInFixture = 40;
        var consumer = RegisteredRetargetingConsumer(EveryMemberKindLibrary);
        var referencedAssembly = ReferencedAssemblySeenBy(consumer);

        await Assert.That(referencedAssembly is ISourceAssemblySymbol).IsFalse();

        // Compiler-generated names (a record's `<Clone>$`) are ones no source can bind.
        var symbols = SymbolsUnder(referencedAssembly.GlobalNamespace)
            .Where(symbol => !symbol.Name.StartsWith('<'))
            .ToList();

        var unresolved = symbols
            .Where(symbol => !ResolvesToItsDeclaration(symbol))
            .Select(symbol => $"{symbol.Kind} {symbol.ToDisplayString()}");

        await Assert.That(symbols.Count).IsGreaterThan(MinimumSymbolsInFixture);
        await Assert.That(string.Join("\n", unresolved)).IsEmpty();
    }

    [Test]
    public async Task RetargetedProjectReference_NamedAsTheBaseClassLibrary_IsNotPartOfIt()
    {
        var library = TranspileHelper
            .CompileLibraryToBeRetargeted("public static class Extensions;")
            .WithAssemblyName("System.Acme");

        var consumer = TranspileHelper.CompileConsumer("class Client;", library);

        TranspileHelper.RegisterRetargetingConsumer(consumer);

        var referencedAssembly = ReferencedAssemblySeenBy(consumer);

        await Assert.That(referencedAssembly is ISourceAssemblySymbol).IsFalse();
        await Assert.That(referencedAssembly.IsBclAssembly()).IsFalse();
    }

    private static CSharpCompilation RegisteredRetargetingConsumer(string librarySource)
    {
        var library = TranspileHelper.CompileLibraryToBeRetargeted(librarySource);
        var consumer = TranspileHelper.CompileConsumer(EmptyConsumer, library);

        TranspileHelper.RegisterRetargetingConsumer(consumer);

        return consumer;
    }

    private static bool ResolvesToItsDeclaration(ISymbol symbol)
    {
        var declared = symbol.AsDeclared();

        return declared.ContainingAssembly is ISourceAssemblySymbol
            && declared.Kind == symbol.Kind
            && declared.ToDisplayString() == symbol.ToDisplayString();
    }

    private static IAssemblySymbol ReferencedAssemblySeenBy(CSharpCompilation consumer)
    {
        var reference = consumer.References.OfType<CompilationReference>().Single();

        return (IAssemblySymbol)consumer.GetAssemblyOrModuleSymbol(reference)!;
    }

    private static IEnumerable<ISymbol> SymbolsUnder(INamespaceOrTypeSymbol container)
    {
        foreach (var member in container.GetMembers())
        {
            yield return member;

            if (member is not INamespaceOrTypeSymbol nested)
                continue;

            foreach (var symbol in SymbolsUnder(nested))
                yield return symbol;
        }
    }

    private static string Render(
        (Dictionary<string, string> Files, IReadOnlyList<MetanoDiagnostic> Diagnostics) result
    )
    {
        var files = result
            .Files.OrderBy(file => file.Key, StringComparer.Ordinal)
            .Select(file => $"// {file.Key}\n{file.Value}");

        var diagnostics = result.Diagnostics.Select(diagnostic =>
            $"{diagnostic.Code} {diagnostic.Message} @ {diagnostic.Location?.GetLineSpan()}"
        );

        return string.Join("\n", files.Concat(diagnostics));
    }
}
