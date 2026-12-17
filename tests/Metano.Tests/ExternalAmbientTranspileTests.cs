using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// Tests for the ambient contract carried by <c>[External]</c>:
/// <list type="bullet">
///   <item>Type with <c>[External]</c> generates NO .ts file</item>
///   <item>Other transpiled code can reference it (compiles in C#) but its name does
///   NOT appear as an import anywhere</item>
///   <item>When a lambda parameter's type is <c>[External]</c>, the lambda is emitted
///   without a parameter type annotation, letting TypeScript infer from context</item>
/// </list>
/// </summary>
public class ExternalAmbientTranspileTests
{
    private const string DomLibrary = """
        using Metano.Annotations;
        using Metano.Annotations.TypeScript;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("dom-lib")]

        namespace DomLib.Dom;

        [External]
        public interface HTMLElement
        {
            string Id { get; }
        }
        """;

    private const string AmbientLibrary = """
        using Metano.Annotations;
        using Metano.Annotations.TypeScript;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("dom-lib")]

        namespace DomLib.Dom;

        [External]
        public abstract class Window
        {
            public static Window Current { get; } = null!;

            public class Frame
            {
                public int Index { get; set; }
            }

            public enum NKind
            {
                A,
                B,
            }

            public record NRec(int X)
            {
                public int Default => 0;
            }

            public struct Sx
            {
                public int V;
            }

            [StringEnum]
            public enum Kind
            {
                X,
                Y,
            }

            public interface IListener
            {
                void Handle();
            }
        }

        [External]
        public struct ExtSx
        {
            public int V;
        }

        [External]
        public abstract class EventTarget
        {
            public string Name { get; set; } = "";
        }

        [External]
        public interface IDisposableNode
        {
            string Id { get; }
        }
        """;

    private const string NestedConsumer = """
        using System;
        using DomLib.Dom;

        [Transpile]
        public class Nested
        {
            public Type FrameType() => typeof(Window.Frame);

            public Type KindType() => typeof(Window.NKind);

            public bool Same(Window.NRec a, Window.NRec b) => a == b;

            public int DefaultOf(Window.NRec r) => r.Default;

            public Window.Sx Zero() => default;

            public ExtSx ZeroExt() => default;
        }
        """;

    private const string AmbientConsumer = """
        using System;
        using DomLib.Dom;

        [Transpile]
        public class Probe : EventTarget, IDisposableNode
        {
            public string Id => Name;

            public Window Current() => Window.Current;

            public Type WindowType() => typeof(Window);

            public bool IsWindow(object o) => o is Window;

            public Window? AsWindow(object o) => o as Window;

            public Window.Frame? FrameOf(Window.Frame? frame) => frame;

            public Window.Kind? KindOf(Window.Kind? kind) => kind;

            public Window.Kind Why() => Window.Kind.Y;

            public bool IsKind(object o) => o is Window.Kind;

            public bool IsListener(object o) => o is Window.IListener;

            public int Measure(Func<Window.Frame, int> measure) => measure(new Window.Frame());

            public int Use() => Measure(f => f.Index);
        }
        """;

    [Test]
    public async Task ExternalType_DoesNotProduceFile()
    {
        var result = TranspileHelper.Transpile(
            """
            using Metano.Annotations.TypeScript;

            [External]
            public interface IAmbient
            {
                IAmbient Text(string text);
            }

            [Transpile]
            public class Holder
            {
                public int Value { get; set; }
            }
            """
        );

        await Assert.That(result).DoesNotContainKey("i-ambient.ts");
        await Assert.That(result).ContainsKey("holder.ts");
    }

    [Test]
    public async Task ExternalType_NotImportedFromConsumer()
    {
        // Even when a transpiled type references an [Import]'d external class whose
        // method takes a callback over an [External] interface, the .ts output must
        // not try to import the [External] type from anywhere.
        var result = TranspileHelper.Transpile(
            """
            using System;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]

            [Import(name: "ExternalLib", from: "external-lib")]
            public class ExternalLib
            {
                public void Subscribe(Action<IExternalContext> handler) => throw new NotSupportedException();
            }

            [External]
            public interface IExternalContext
            {
                IExternalContext Send(string text);
            }

            public class Wiring
            {
                public void Setup()
                {
                    var ext = new ExternalLib();
                    ext.Subscribe(c => c.Send("hi"));
                }
            }
            """
        );

        var output = result["wiring.ts"];
        await Assert.That(output).Contains("import { ExternalLib } from \"external-lib\"");
        await Assert.That(output).DoesNotContain("IExternalContext");
    }

    [Test]
    public async Task ExternalLambdaParameter_OmitsTypeAnnotation()
    {
        // The lambda parameter c has C# type IExternalContext (which is [External]).
        // The generated arrow function should have no `: IExternalContext` annotation —
        // so TypeScript infers the type from the External.subscribe signature in the
        // real .d.ts of "external-lib".
        var result = TranspileHelper.Transpile(
            """
            using System;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]

            [Import(name: "ExternalLib", from: "external-lib")]
            public class ExternalLib
            {
                public void Subscribe(Action<IExternalContext> handler) => throw new NotSupportedException();
            }

            [External]
            public interface IExternalContext
            {
                IExternalContext Send(string text);
            }

            public class Wiring
            {
                public void Setup()
                {
                    var ext = new ExternalLib();
                    ext.Subscribe(c => c.Send("hi"));
                }
            }
            """
        );

        var output = result["wiring.ts"];
        await Assert.That(output).Contains("(c) => c.send(\"hi\")");
        await Assert.That(output).DoesNotContain("c: I");
    }

    [Test]
    public async Task ExternalType_BindingLib_WithoutTranspileAssembly_SurfacesNameOverride()
    {
        // DOM binding pattern: the binding library is a plain-C# project
        // with no `[assembly: TranspileAssembly]` and no
        // `[assembly: EmitPackage]`. Every type is individually marked
        // `[External, Name("…")]` so Metano knows about them via Roslyn
        // metadata alone. The untargeted `[Name]` override must still
        // surface at reference sites on the consumer side.
        var result = TranspileHelper.TranspileWithLibrary(
            """
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [External, Name("HTMLElement")]
            public abstract class HtmlElement {}
            """,
            """
            [assembly: TranspileAssembly]

            public class Renderer
            {
                public HtmlElement? Target { get; set; }
            }
            """
        );

        var output = result["renderer.ts"];
        await Assert.That(output).Contains("HTMLElement");
        await Assert.That(output).DoesNotContain("HtmlElement");
    }

    [Test]
    public async Task ExternalType_CrossAssembly_SurfacesUntargetedNameOverride()
    {
        var result = TranspileHelper.TranspileWithLibrary(
            """
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("dom-bindings")]

            [External, Name("HTMLElement")]
            public abstract class HtmlElement {}
            """,
            """
            [assembly: TranspileAssembly]

            public class Renderer
            {
                public HtmlElement? Target { get; set; }

                public void Attach(HtmlElement element) {}
            }
            """
        );

        var output = result["renderer.ts"];
        await Assert.That(output).Contains("HTMLElement");
        await Assert.That(output).DoesNotContain("HtmlElement");
    }

    [Test]
    public async Task ExternalType_WithUntargetedNameOverride_SurfacesOverrideAtReferenceSites()
    {
        var result = TranspileHelper.Transpile(
            """
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]

            [External, Name("HTMLElement")]
            public abstract class HtmlElement {}

            public class Renderer
            {
                public HtmlElement? Target { get; set; }

                public void Attach(HtmlElement element) {}
            }
            """
        );

        var output = result["renderer.ts"];
        await Assert.That(output).Contains("HTMLElement");
        await Assert.That(output).DoesNotContain("HtmlElement");
    }

    [Test]
    public async Task ExternalTypeFromReferencedPackage_IsNotImported()
    {
        var result = TranspileHelper.TranspileWithLibrary(
            DomLibrary,
            """
            using System.Collections.Generic;
            using DomLib.Dom;

            [Transpile]
            public class Renderer
            {
                public HTMLElement? Target { get; set; }

                private HTMLElement? _cached;

                public List<HTMLElement> Children { get; } = new();

                public string Describe(HTMLElement element)
                {
                    HTMLElement local = element;
                    _cached = local;
                    return local.Id;
                }
            }
            """
        );

        var output = result["renderer.ts"];
        await Assert.That(output).Contains("HTMLElement");
        await Assert.That(output).DoesNotContain("dom-lib");
    }

    [Test]
    public async Task NonExternalTypeFromReferencedPackage_StillImported()
    {
        var result = TranspileHelper.TranspileWithLibrary(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("dom-lib")]

            namespace DomLib.Dom;

            public record Point(int X, int Y);
            """,
            """
            using DomLib.Dom;

            [Transpile]
            public class Renderer
            {
                public Point? Target { get; set; }
            }
            """
        );

        await Assert.That(result["renderer.ts"]).Contains("import");
        await Assert.That(result["renderer.ts"]).Contains("dom-lib");
    }

    [Test]
    public async Task ExternalTypesFromReferencedPackage_InValuePositionsAreNotImported()
    {
        var result = TranspileHelper.TranspileWithLibrary(AmbientLibrary, AmbientConsumer);

        var output = result["probe.ts"];
        await Assert.That(output).Contains("Window.current");
        await Assert.That(output).Contains("Window.Kind.Y");
        await Assert.That(output).Contains("return this.measure((f) => f.index);");
        await Assert.That(output).DoesNotContain("dom-lib");
    }

    [Test]
    public async Task ExternalTypesFromReferencedPackage_AddNoPackageDependency()
    {
        var library = TranspileHelper.CompileLibrary(AmbientLibrary);
        var consumer = TranspileHelper.CompileConsumer(AmbientConsumer, library);

        var transformer = TranspileHelper.NewTransformer(consumer);
        transformer.TransformAll();

        await Assert.That(transformer.CrossPackageDependencies.ContainsKey("dom-lib")).IsFalse();
    }

    [Test]
    public async Task IsOverInterfaceNestedInReferencedExternal_ReportsUnsupported()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            AmbientLibrary,
            """
            using DomLib.Dom;

            [Transpile]
            public class Listening
            {
                public bool IsListener(object o) => o is Window.IListener;
            }
            """
        );

        await Assert.That(files["listening.ts"]).Contains("Unsupported expression: IsExpression");

        await Assert
            .That(diagnostics.Any(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsTrue();
    }

    [Test]
    public async Task TypeOfTypeNestedInReferencedExternal_ReportsNoDescriptor()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            AmbientLibrary,
            NestedConsumer
        );

        var messages = diagnostics
            .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
            .Select(d => d.Message)
            .ToList();

        var reportsFrame = messages.Any(m => m.Contains("typeof(DomLib.Dom.Window.Frame)"));
        var reportsKind = messages.Any(m => m.Contains("typeof(DomLib.Dom.Window.NKind)"));

        await Assert.That(reportsFrame).IsTrue();
        await Assert.That(reportsKind).IsTrue();
        await Assert.That(files["nested.ts"]).Contains("Unsupported expression: TypeOfExpression");
    }

    [Test]
    public async Task TypesNestedInReferencedExternal_FollowTheHostTypePolicy()
    {
        var result = TranspileHelper.TranspileWithLibrary(AmbientLibrary, NestedConsumer);

        var output = result["nested.ts"];
        await Assert.That(output).Contains("return a === b;");
        await Assert.That(output).Contains("return r.default;");
        await Assert.That(output).Contains("return undefined;");
        await Assert.That(output).DoesNotContain("new Window.Sx()");
    }

    [Test]
    public async Task DefaultOfStructNestedInReferencedExternal_EmitsUndefinedAndReportsMs0001()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            AmbientLibrary,
            NestedConsumer
        );

        var output = files["nested.ts"];
        await Assert.That(output).Contains("  zero(): Window.Sx {\n    return undefined;");
        await Assert.That(output).Contains("  zeroExt(): ExtSx {\n    return undefined;");

        var unsupported = diagnostics
            .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
            .Select(d => d.Message)
            .ToList();

        await Assert.That(unsupported).Contains(m => m.Contains("'default(DomLib.Dom.Window.Sx)'"));
        await Assert.That(unsupported).Contains(m => m.Contains("'default(DomLib.Dom.ExtSx)'"));
    }

    [Test]
    public async Task TypeNestedInLocalExternal_HasNoSelectorsOrFactories()
    {
        var result = TranspileHelper.Transpile(
            """
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]

            [External]
            public abstract class Outer
            {
                public class Inner
                {
                    public Inner() {}
                    public Inner(int x) {}
                }
            }

            public class Derived : Outer.Inner
            {
                public Derived() : base(1) {}
            }

            public class User
            {
                public Outer.Inner Make() => new Outer.Inner(1);
            }
            """
        );

        await Assert.That(result["derived.ts"]).Contains("super(1);");
        await Assert.That(result["user.ts"]).Contains("return new Outer.Inner(1);");
    }

    [Test]
    public async Task OutArgumentOnReferencedNestedExternalType_ReportsMs0001()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            """
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("dom-lib")]

            namespace DomLib.Dom;

            [External]
            public abstract class Window
            {
                public class Storage
                {
                    public bool TryGet(string key, out int value)
                    {
                        value = 0;
                        return false;
                    }
                }
            }
            """,
            """
            using DomLib.Dom;

            [Transpile]
            public class Reader
            {
                public int Read(Window.Storage storage)
                {
                    if (storage.TryGet("k", out var value))
                        return value;
                    return -1;
                }
            }
            """
        );

        var messages = diagnostics
            .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
            .Select(d => d.Message)
            .ToList();

        await Assert
            .That(messages)
            .Contains(m =>
                m.Contains(
                    "'DomLib.Dom.Window.Storage.TryGet' takes 'out' arguments but has no declarative mapping"
                )
            );
        await Assert.That(files["reader.ts"]).Contains("storage.tryGet(\"k\")");
    }

    [Test]
    public async Task OutArgumentAndDeconstructOnLocalNestedExternalType_ReportMs0001()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]

            [External]
            public abstract class Outer
            {
                public class Inner
                {
                    public bool TryGet(string key, out int value)
                    {
                        value = 0;
                        return false;
                    }

                    public void Deconstruct(out int a, out int b)
                    {
                        a = 0;
                        b = 0;
                    }
                }
            }

            public class Reader
            {
                public int Read(Outer.Inner inner) => inner.TryGet("k", out var v) ? v : -1;

                public int Split(Outer.Inner inner)
                {
                    var (x, y) = inner;
                    return x + y;
                }
            }
            """
        );

        var messages = diagnostics
            .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
            .Select(d => d.Message)
            .ToList();

        await Assert
            .That(messages)
            .Contains(m =>
                m.Contains(
                    "'Outer.Inner.TryGet' takes 'out' arguments but has no declarative mapping"
                )
            );
        await Assert
            .That(messages)
            .Contains(m =>
                m.Contains("Deconstruction through 'Inner.Deconstruct' is not supported")
            );
        await Assert.That(files["reader.ts"]).DoesNotContain("inner.deconstruct()");
    }

    [Test]
    public async Task OmittedDefaultArgumentOnNestedExternalType_PassesExplicitDefault()
    {
        var local = TranspileHelper.Transpile(
            """
            using System.Runtime.CompilerServices;
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]

            [External]
            public abstract class Window
            {
                public class Pt
                {
                    public void Check(
                        bool cond,
                        string? message = "dflt",
                        [CallerArgumentExpression(nameof(cond))] string expr = ""
                    ) { }
                }
            }

            public class Checker
            {
                public void Run(Window.Pt pt, int a) => pt.Check(a > 1);
            }
            """
        );

        var referenced = TranspileHelper.TranspileWithLibrary(
            """
            using System.Runtime.CompilerServices;
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("dom-lib")]

            namespace DomLib.Dom;

            [External]
            public abstract class Window
            {
                public class Pt
                {
                    public void Check(
                        bool cond,
                        string? message = "dflt",
                        [CallerArgumentExpression(nameof(cond))] string expr = ""
                    ) { }
                }
            }
            """,
            """
            using DomLib.Dom;

            [Transpile]
            public class Checker
            {
                public void Run(Window.Pt pt, int a) => pt.Check(a > 1);
            }
            """
        );

        foreach (var output in new[] { local["checker.ts"], referenced["checker.ts"] })
        {
            await Assert.That(output).Contains("pt.check(a > 1, \"dflt\", \"a > 1\")");
            await Assert.That(output).DoesNotContain("undefined");
        }
    }

    [Test]
    public async Task JsonRootNestedInReferencedExternal_ReportsMs0035()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            AmbientLibrary,
            """
            using System.Text.Json.Serialization;
            using DomLib.Dom;

            namespace App;

            [Transpile]
            public sealed record Leaf(string Name);

            [Transpile]
            [JsonSerializable(typeof(Leaf))]
            [JsonSerializable(typeof(Window.NRec))]
            public partial class AppJsonContext : JsonSerializerContext
            {
                public AppJsonContext() : base(new System.Text.Json.JsonSerializerOptions()) { }
                protected override System.Text.Json.JsonSerializerOptions? GeneratedSerializerOptions => null;
                public override System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(Type type) => null;
            }
            """
        );

        var error = diagnostics.Single(d => d.Code == DiagnosticCodes.InvalidJsonSerializableRoot);

        await Assert.That(error.Severity).IsEqualTo(MetanoDiagnosticSeverity.Error);
        await Assert.That(error.Message).Contains("Window.NRec");
        await Assert.That(files["app/app-json-context.ts"]).Contains("get leaf(): TypeSpec<Leaf>");
        await Assert.That(files["app/app-json-context.ts"]).DoesNotContain("new Window.NRec(");
    }

    [Test]
    public async Task JsonRootNestedInLocalExternal_ReportsMs0035()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Text.Json.Serialization;
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]

            namespace App;

            [External]
            public abstract class Window
            {
                public record Pt(int X, int Y);
            }

            public sealed record Leaf(string Name);

            [JsonSerializable(typeof(Leaf))]
            [JsonSerializable(typeof(Window.Pt))]
            public partial class AppJsonContext : JsonSerializerContext
            {
                public AppJsonContext() : base(new System.Text.Json.JsonSerializerOptions()) { }
                protected override System.Text.Json.JsonSerializerOptions? GeneratedSerializerOptions => null;
                public override System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(Type type) => null;
            }
            """
        );

        var error = diagnostics.Single(d => d.Code == DiagnosticCodes.InvalidJsonSerializableRoot);

        await Assert.That(error.Severity).IsEqualTo(MetanoDiagnosticSeverity.Error);
        await Assert.That(error.Message).Contains("Window.Pt");
        await Assert.That(files["app/app-json-context.ts"]).Contains("get leaf(): TypeSpec<Leaf>");
        await Assert.That(files["app/app-json-context.ts"]).DoesNotContain("new Window.Pt(");
    }

    [Test]
    public async Task DartDerivedFromNestedExternal_DoesNotInheritOverloadClaims()
    {
        var (_, diagnostics) = DartTranspileHelper.Transpile(
            """
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]

            [External]
            public abstract class Outer
            {
                public class Inner
                {
                    public void Ping(int id) { }
                    public void Ping(string label) { }
                }
            }

            public class Derived : Outer.Inner
            {
                public void PingLabel(int x) { }
            }
            """
        );

        await Assert
            .That(
                diagnostics.Any(d =>
                    d.Code
                        is DiagnosticCodes.OverloadFastPathHijacked
                            or DiagnosticCodes.OverloadNameShadowed
                )
            )
            .IsFalse();
    }

    [Test]
    public async Task GenericCallOnNestedExternal_DropsWrittenTypeArguments()
    {
        var result = TranspileHelper.TranspileWithLibrary(
            """
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("dom-lib")]

            namespace DomLib.Dom;

            [External]
            public abstract class Window
            {
                public class Frame
                {
                    public T Read<T>(string key) => default!;
                    public static T StaticRead<T>(string key) => default!;
                }
            }
            """,
            """
            using DomLib.Dom;

            [Transpile]
            public class Reader
            {
                public string ReadBoth(Window.Frame frame) =>
                    frame.Read<string>("a") + Window.Frame.StaticRead<string>("b");
            }
            """
        );

        var output = result["reader.ts"];
        await Assert.That(output).Contains("frame.read(\"a\")");
        await Assert.That(output).Contains("Window.Frame.staticRead(\"b\")");
        await Assert.That(output).DoesNotContain("<string>");
    }

    [Test]
    public async Task ExtensionMethodOnExternalContainer_DoesNotEmitModuleImportOrFlatten()
    {
        var result = TranspileHelper.Transpile(
            """
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]

            [External]
            public static class HostExt
            {
                public static int Twice(this int x) => x * 2;
            }

            public class Caller
            {
                public int Run(int value) => value.Twice();
            }
            """
        );

        var output = result["caller.ts"];
        await Assert.That(output).Contains("value.twice()");
        await Assert.That(output).DoesNotContain("host-ext");
        await Assert.That(output).DoesNotContain("return twice(");
    }

    [Test]
    public async Task NestedExternalInPlainBindingLibrary_EmitsStaticMembersWithoutMs0001()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            """
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [External]
            public abstract class Window
            {
                public class Frame
                {
                    public static int Depth => 1;
                    public static string Main() => "";
                }
            }
            """,
            """
            [assembly: TranspileAssembly]

            public class Probe
            {
                public string Run() => Window.Frame.Main() + Window.Frame.Depth;
            }
            """
        );

        await Assert
            .That(diagnostics.Any(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsFalse();
        await Assert.That(files["probe.ts"]).Contains("Window.Frame.main()");
        await Assert.That(files["probe.ts"]).Contains("Window.Frame.depth");
    }

    [Test]
    public async Task NestedExternalWithNameOverride_SurfacesOverrideInTypeNameMap()
    {
        var withTranspileAssembly = TranspileHelper.TranspileWithLibrary(
            """
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("dom-lib")]

            [External]
            public abstract class Window
            {
                [Name("RenamedFrame")]
                public class Frame { }
            }
            """,
            """
            [assembly: TranspileAssembly]

            public class Probe
            {
                public Window.Frame? Current { get; set; }
            }
            """
        );

        var withoutTranspileAssembly = TranspileHelper.TranspileWithLibrary(
            """
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [External]
            public abstract class Window
            {
                [Name("RenamedFrame")]
                public class Frame { }
            }
            """,
            """
            [assembly: TranspileAssembly]

            public class Probe
            {
                public Window.Frame? Current { get; set; }
            }
            """
        );

        await Assert.That(withTranspileAssembly["probe.ts"]).Contains("Window.RenamedFrame");
        await Assert.That(withoutTranspileAssembly["probe.ts"]).Contains("Window.RenamedFrame");
    }

    [Test]
    public async Task ReifiedTypeQuestionsWithNestedExternal_ReportDiagnosticsMatchingTopLevel()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]

            [External]
            public abstract class Outer
            {
                public class Frame { }

                public interface IGenericHandler
                {
                    bool Handle<T>(object value);
                }
            }

            public class Probe : Outer.IGenericHandler
            {
                public static bool Check<T>(object value) => value is T;

                public static T Create<T>() where T : new() => new T();

                public bool Handle<T>(object value) => value is T;

                public void Use()
                {
                    _ = Check<Outer.Frame>(new object());
                    _ = Create<Outer.Frame>();
                }
            }
            """
        );

        var unsupported = diagnostics
            .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
            .Select(d => d.Message)
            .ToList();

        await Assert
            .That(unsupported)
            .Contains(m => m.Contains("'Outer.Frame' has no runtime type descriptor"));
        await Assert
            .That(unsupported)
            .Contains(m => m.Contains("'Outer.Frame' has no 'create' factory"));
        await Assert
            .That(diagnostics.Any(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter))
            .IsTrue();
    }

    [Test]
    public async Task DisposableNestedInLocalExternal_DoesNotClaimNativeDisposalProtocol()
    {
        var result = TranspileHelper.Transpile(
            """
            using System;
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]

            [External]
            public abstract class Outer
            {
                public class Handle : IDisposable
                {
                    public void Dispose() { }
                }

                public static Handle Open() => null!;
            }

            public class User
            {
                public void Run()
                {
                    using var handle = Outer.Open();
                }
            }
            """
        );

        var output = result["user.ts"];
        await Assert.That(output).Contains("try {");
        await Assert.That(output).Contains("finally {");
        await Assert.That(output).DoesNotContain("using handle =");
    }

    [Test]
    public async Task InterpolatedStringHandlerNestedInLocalExternal_ReportsMs0001()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Runtime.CompilerServices;
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]

            [External]
            public abstract class Outer
            {
                [InterpolatedStringHandler]
                public struct Handler
                {
                    public Handler(int literalLength, int formattedCount) { }
                    public void AppendLiteral(string value) { }
                    public void AppendFormatted<T>(T value) { }
                }

                public static void Log(Handler handler) { }
            }

            public class User
            {
                public void Write(int count) => Outer.Log($"count={count}");
            }
            """
        );

        await Assert
            .That(
                diagnostics.Any(d =>
                    d.Code == DiagnosticCodes.UnsupportedFeature
                    && d.Message.Contains("the handler type is neither transpiled nor imported")
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task RecordHoldingStructNestedInLocalExternal_ReportsMs0001OnThrowIfEqual()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]

            [External]
            public abstract class Outer
            {
                public struct Pair
                {
                    public int A;
                }
            }

            public sealed record Wrapper(Outer.Pair Pair);

            public class Guarded
            {
                public static void Check(Wrapper left, Wrapper right) =>
                    ArgumentOutOfRangeException.ThrowIfEqual(left, right);
            }
            """
        );

        await Assert
            .That(
                diagnostics.Any(d =>
                    d.Code == DiagnosticCodes.UnsupportedFeature
                    && d.Message.Contains("ArgumentOutOfRangeException.ThrowIfEqual")
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task NestedJsxElementInsideExternal_IsRecognizedAsMarkedJsxElement()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            [assembly: TranspileAssembly]

            [External]
            public static class Host
            {
                public abstract record JsxElement;

                public sealed record AmbientWidget : JsxElement;
            }

            [JsxComponentBuilder]
            public abstract record ComponentBase : IJsxComponentBuilder<ComponentBase, Host.JsxElement>
            {
                public abstract Host.JsxElement Render();

                public static implicit operator Host.JsxElement(ComponentBase component) =>
                    throw new NotImplementedException();

                public static Host.JsxElement Text(object? content) =>
                    throw new NotImplementedException();
            }

            public sealed record PlainPoco : Host.JsxElement;

            [Import(name: "NativeWidget", from: "widget-lib")]
            public sealed record NativeWidget : Host.JsxElement;

            public sealed record GoodComponent : ComponentBase
            {
                public override Host.JsxElement Render() => new NativeWidget();
            }

            public sealed record AmbientComponent : ComponentBase
            {
                public override Host.JsxElement Render() => new Host.AmbientWidget();
            }

            public sealed record BadComponent : ComponentBase
            {
                public override Host.JsxElement Render() => new PlainPoco();
            }
            """
        );

        var ms0026 = diagnostics
            .Where(d => d.Code == DiagnosticCodes.JsxRenderableUnrecognized)
            .ToList();

        await Assert.That(ms0026).Count().IsEqualTo(1);
        await Assert.That(ms0026[0].Message).Contains("PlainPoco");
    }
}
