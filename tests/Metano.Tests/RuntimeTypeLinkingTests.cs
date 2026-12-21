using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// Phase 2.1 of #931 (#960, spec 011 D32): a class descriptor is an export nothing in the class
/// names, interface tests read a list of full names the runtime tags on first use, and
/// <c>GetType()</c> links classes to their descriptors only in a compilation that asks it.
/// </summary>
public class RuntimeTypeLinkingTests
{
    private const string InterfaceTestedSource = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]

        namespace Zoo;

        public interface IPet { }

        public interface IWild { }

        public class Dog : IPet { }

        public class Puppy : Dog, IWild { }

        public static class Probe
        {
            public static bool IsPet(object o) => o is IPet;

            public static IPet Make() => new Puppy();
        }
        """;

    [Test]
    public async Task AnUnaskedProgram_KeepsNoLinkOnItsClasses()
    {
        var files = TranspileHelper.Transpile(InterfaceTestedSource);

        await Assert.That(files["zoo/dog.ts"]).DoesNotContain("get $runtimeType");
        await Assert.That(files["zoo/puppy.ts"]).DoesNotContain("get $runtimeType");
        await Assert.That(files["zoo/probe.ts"]).DoesNotContain("getRuntimeType");
    }

    [Test]
    public async Task AClassListsTheFullNamesOfTheInterfacesATestFindsItBy()
    {
        var files = TranspileHelper.Transpile(InterfaceTestedSource);

        await Assert
            .That(files["zoo/dog.ts"])
            .Contains("static readonly $interfaces: readonly string[] = [\"Zoo.IPet\"];");

        // Nothing reads Dog's descriptor, so it states no CLR name either.
        await Assert.That(files["zoo/dog.ts"]).DoesNotContain("$typeName");
        await Assert.That(files["zoo/i-pet.ts"]).Contains("export const IPet$runtimeType");

        // IWild is never tested: it is neither listed nor described.
        await Assert.That(files["zoo/puppy.ts"]).DoesNotContain("Zoo.IWild");
        await Assert.That(files["zoo/i-wild.ts"]).DoesNotContain("$runtimeType");
    }

    [Test]
    public async Task ClassImportsNothingToListItsInterfaces()
    {
        var files = TranspileHelper.Transpile(InterfaceTestedSource);

        await Assert.That(files["zoo/dog.ts"]).DoesNotContain("IPet$runtimeType");
    }

    [Test]
    public async Task ALibraryListsEveryDescribableInterfaceItsClassesImplement()
    {
        var files = TranspileHelper.Transpile(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("zoo-lib")]

            namespace Zoo;

            public interface IPet { }

            public interface IWild { }

            public class Fox : IPet, IWild { }
            """
        );

        await Assert
            .That(files["zoo/fox.ts"])
            .Contains(
                "static readonly $interfaces: readonly string[] = [\"Zoo.IPet\", \"Zoo.IWild\"];"
            );
    }

    [Test]
    public async Task AskingGetType_LinksReachedClassesWithAPlainGetter()
    {
        var files = TranspileHelper.Transpile(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace Zoo;

            public class Animal { }

            public class Dog : Animal { }

            public class Box<T>
            {
                public T Value = default!;
            }

            public class ZooException : System.Exception { }

            public static class Probe
            {
                public static string NameOf(object o) => o.GetType().Name;

                public static bool IsIntBox(object o) => o.GetType() == typeof(Box<int>);

                public static bool IsDog(object o) => o.GetType() == typeof(Dog);

                public static bool IsZoo(object o) => o.GetType() == typeof(ZooException);
            }
            """
        );

        await Assert
            .That(files["zoo/animal.ts"])
            .Contains("static get $runtimeType(): ClassType<Animal> {")
            .And.Contains("return Animal$runtimeType;")
            .And.Contains("export const Animal$runtimeType: ClassType<Animal> = {");

        await Assert
            .That(files["zoo/dog.ts"])
            .Contains("static override get $runtimeType(): ClassType<Dog> {")
            .And.Contains("base: () => Animal$runtimeType,");

        await Assert
            .That(files["zoo/box.ts"])
            .Contains("static get $runtimeType(): ClassType<Box<unknown>> {")
            .And.Contains("export const Box$runtimeType");

        await Assert
            .That(files["zoo/zoo-exception.ts"])
            .Contains("static override get $runtimeType(): ClassType<ZooException> {");

        await Assert.That(files["zoo/probe.ts"]).Contains("getRuntimeType(o)");
    }

    [Test]
    public async Task AClassDerivedFromALibraryClass_IsRegisteredWhereGetTypeIsAsked()
    {
        const string library = """
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib
            {
                public class Cat { }
            }
            """;

        const string consumer = """
            [assembly: TranspileAssembly]

            namespace App
            {
                public class House : Lib.Cat { }

                public static class Probe
                {
                    public static string NameOf(object o) => o.GetType().Name;

                    public static System.Type Of() => typeof(House);
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(library);
        var consumerFiles = TranspileHelper.TranspileWithLibrary(library, consumer);
        var probe = consumerFiles["app/probe.ts"];

        await Assert.That(libraryFiles["lib/cat.ts"]).Contains("export const Cat$runtimeType");
        await Assert.That(libraryFiles["lib/cat.ts"]).DoesNotContain("get $runtimeType");

        await Assert
            .That(consumerFiles["app/house.ts"])
            .DoesNotContain("get $runtimeType")
            .And.Contains("export const House$runtimeType")
            .And.Contains("registerRuntimeType(House");

        await Assert
            .That(probe)
            .Contains("getRuntimeTypeRegistering(o, $registerRuntimeTypes)")
            .And.Contains("function $registerRuntimeTypes()")
            .And.Contains("Cat$runtimeType");

        var registrationsSection = probe[
            probe.IndexOf("function $registerRuntimeTypes()", StringComparison.Ordinal)..
        ];
        await Assert.That(registrationsSection).DoesNotContain("House");

        var (exitCode, output) = await Support.StrictTypeCheck.Run(libraryFiles, consumerFiles);

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task AFailedCast_NamesTheClassWithoutItsDescriptor()
    {
        var files = TranspileHelper.Transpile(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace Zoo;

            public class Cat { }

            public class Dog { }

            public static class Probe
            {
                public static Dog Convert(object o) => (Dog)o;

                public static System.Type Of() => typeof(Dog);
            }
            """
        );

        await Assert
            .That(files["zoo/dog.ts"])
            .Contains("static readonly $typeName: string = \"Zoo.Dog\";")
            .And.Contains("export const Dog$runtimeType");

        await Assert.That(files["zoo/probe.ts"]).Contains("castTo<Dog>(o, Dog)");
    }

    [Test]
    public async Task AJsonSpec_CarriesNoRuntimeTypeAndReachesNoClass()
    {
        var files = TranspileHelper.Transpile(
            """
            using System.Text.Json.Serialization;
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App;

            public record Todo(string Title, bool Done);

            [JsonSerializable(typeof(Todo))]
            public partial class AppJsonContext : JsonSerializerContext
            {
                public AppJsonContext() : base(new System.Text.Json.JsonSerializerOptions()) { }
                protected override System.Text.Json.JsonSerializerOptions? GeneratedSerializerOptions => null;
                public override System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(Type type) => null;
            }
            """
        );

        await Assert.That(files["app/app-json-context.ts"]).DoesNotContain("runtimeType");
        await Assert.That(files["app/todo.ts"]).DoesNotContain("$runtimeType");
    }

    private const string AcmeLibrary = """
        [assembly: TranspileAssembly]
        [assembly: EmitPackage("acme-lib")]

        namespace Lib
        {
            public interface ILib { }

            public class Base : ILib { }

            public class Unrelated { }

            public static class Checker
            {
                public static bool Check(object o) => o is ILib;
            }

            public static class Namer
            {
                public static string FullNameOf(object o) => o.GetType().FullName!;
            }
        }
        """;

    [Test]
    public async Task AClassOfAConsumerListsTheLibraryInterfacesItInherits_WhateverItTests()
    {
        const string consumer = """
            [assembly: TranspileAssembly]

            namespace App
            {
                public interface IMine { }

                public class AppDerived : Lib.Base, IMine { }

                public static class Probe
                {
                    public static bool Mine(object o) => o is IMine;
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(AcmeLibrary);
        var files = TranspileHelper.TranspileWithLibrary(AcmeLibrary, consumer);

        await Assert
            .That(files["app/app-derived.ts"])
            .Contains("\"Lib.ILib\"")
            .And.Contains("\"App.IMine\"");

        const string driver = """
            import { AppDerived } from './app/app-derived.ts';
            import { Probe } from './app/probe.ts';
            import { Base, Checker } from 'acme-lib/lib';

            const derived = new AppDerived();
            const first = Checker.check(derived);
            const second = Checker.check(new Base());
            console.log(`${first}:${second}:${Probe.mine(derived)}:${Probe.mine(new Base())}`);
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver, "acme-lib", libraryFiles))
            .IsEqualTo("true:true:true:false");
    }

    [Test]
    public async Task AStaticInitializerMayAskForTheDescriptorOfItsOwnClass()
    {
        var files = TranspileHelper.Transpile(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace Init;

            public class Foo
            {
                public static readonly System.Type T = typeof(Foo);
            }

            public class Bar
            {
                public static readonly string Label = new Bar().GetType().Name;
            }
            """
        );

        const string driver = """
            import { Foo, Foo$runtimeType } from './init/foo.ts';
            import { Bar, Bar$runtimeType } from './init/bar.ts';

            console.log(`${Foo.t === Foo$runtimeType}:${Bar.label}:${Bar$runtimeType.ctor === Bar}:${Foo$runtimeType.ctor === Foo}`);
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver))
            .IsEqualTo("true:Bar:true:true");

        // The descriptor sits before the class, which it reads through a getter.
        await Assert
            .That(
                files["init/foo.ts"]
                    .IndexOf("export const Foo$runtimeType", StringComparison.Ordinal)
            )
            .IsLessThan(files["init/foo.ts"].IndexOf("export class Foo", StringComparison.Ordinal));

        await Assert.That(files["init/foo.ts"]).Contains("get ctor() { return Foo$class; }");
    }

    [Test]
    public async Task APrivateNestedClassOfALibraryBase_IsRegisteredByItsOwnFileOnly()
    {
        const string consumer = """
            [assembly: TranspileAssembly]

            namespace App
            {
                public class Outer
                {
                    private class Secret : Lib.Base { }

                    public static object Make() => new Secret();

                    public static System.Type SecretType() => typeof(Secret);

                    public static string NameOfSecret() => Make().GetType().Name;
                }

                public static class Probe
                {
                    public static System.Type TypeOf(object o) => o.GetType();
                }
            }
            """;

        const string consumerWithoutGetTypeInOuter = """
            [assembly: TranspileAssembly]

            namespace App
            {
                public class Outer
                {
                    private class Secret : Lib.Base { }

                    public static object Make() => new Secret();

                    public static System.Type SecretType() => typeof(Secret);
                }

                public static class Probe
                {
                    public static System.Type TypeOf(object o) => o.GetType();
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(AcmeLibrary);
        var filesWith = TranspileHelper.TranspileWithLibrary(AcmeLibrary, consumer);
        var filesWithout = TranspileHelper.TranspileWithLibrary(
            AcmeLibrary,
            consumerWithoutGetTypeInOuter
        );

        await Assert.That(filesWith["app/outer.ts"]).Contains("registerRuntimeType(Outer$Secret");
        await Assert.That(filesWith["app/probe.ts"]).DoesNotContain("Secret");

        await Assert
            .That(filesWithout["app/outer.ts"])
            .Contains("registerRuntimeType(Outer$Secret")
            .And.DoesNotContain("$registerRuntimeTypes");
        await Assert.That(filesWithout["app/probe.ts"]).DoesNotContain("Secret");

        const string driver = """
            import { Outer } from './app/outer.ts';
            import { Probe } from './app/probe.ts';

            console.log(`${Probe.typeOf(Outer.make()) === Outer.secretType()}:${Probe.typeOf(Outer.make()).fullName}`);
            """;

        foreach (var files in new[] { filesWith, filesWithout })
        {
            var (exitCode, output) = await Support.StrictTypeCheck.Run(libraryFiles, files);

            await Assert.That(output).IsEmpty();
            await Assert.That(exitCode).IsEqualTo(0);

            await Assert
                .That(await Support.BunTestRunner.Run(files, driver, "acme-lib", libraryFiles))
                .IsEqualTo("true:App.Outer+Secret");
        }
    }

    [Test]
    public async Task ALibraryMethodAsksTheFullNameOfAProgramClassThatTypeofReached()
    {
        const string library = """
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib
            {
                public static class Namer
                {
                    public static string FullNameOf(object o) => o.GetType().FullName!;

                    public static System.Type TypeOf(object o) => o.GetType();
                }
            }
            """;

        const string consumer = """
            [assembly: TranspileAssembly]

            namespace App
            {
                public class Dog { }

                public static class Probe
                {
                    public static System.Type DogType() => typeof(Dog);
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(library);
        var files = TranspileHelper.TranspileWithLibrary(library, consumer);

        await Assert.That(files["app/dog.ts"]).Contains("static get $runtimeType()");

        const string driver = """
            import { Dog, Dog$runtimeType } from './app/dog.ts';
            import { Namer } from 'acme-lib/lib';

            const instance = new Dog();
            console.log(`${Namer.fullNameOf(instance)}:${Namer.typeOf(instance) === Dog$runtimeType}`);
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver, "acme-lib", libraryFiles))
            .IsEqualTo("App.Dog:true");
    }

    [Test]
    public async Task ALibraryClassNothingMentionsIsNeitherImportedNorRegistered()
    {
        const string consumer = """
            [assembly: TranspileAssembly]

            namespace App
            {
                public class House : Lib.Base { }

                public static class Probe
                {
                    public static string NameOf(object o) => o.GetType().Name;

                    public static System.Type HouseType() => typeof(House);
                }
            }
            """;

        var files = TranspileHelper.TranspileWithLibrary(AcmeLibrary, consumer);

        await Assert
            .That(files["app/probe.ts"])
            .Contains("getRuntimeTypeRegistering(o, $registerRuntimeTypes)");

        foreach (var (_, content) in files)
            await Assert.That(content).DoesNotContain("Unrelated");
    }

    [Test]
    public async Task ACastFails_WithTheClrNamesOfBothClasses_WithoutTypeofOrGetType()
    {
        var files = TranspileHelper.Transpile(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace Zoo;

            public class Cat { }

            public class Dog { }

            public static class Probe
            {
                public static Dog Convert() => (Dog)(object)new Cat();
            }
            """
        );

        await Assert
            .That(files["zoo/dog.ts"])
            .Contains("$typeName")
            .And.DoesNotContain("$runtimeType");
        await Assert.That(files["zoo/cat.ts"]).Contains("$typeName");

        const string driver = """
            import { Probe } from './zoo/probe.ts';

            try { Probe.convert(); } catch (e) { console.log((e as Error).message); }
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver))
            .IsEqualTo("Unable to cast object of type 'Zoo.Cat' to type 'Zoo.Dog'.");
    }

    [Test]
    public async Task ARenamedLibraryBase_KeepsTheTypeNameOverrideSound()
    {
        const string library = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            [Name("Renamed")]
            public class Original { }
            """;

        const string consumer = """
            [assembly: TranspileAssembly]

            namespace App
            {
                public class Child : Original { }

                public static class Probe
                {
                    public static System.Type T() => typeof(Child);
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(library);
        var files = TranspileHelper.TranspileWithLibrary(library, consumer);

        await Assert
            .That(libraryFiles["renamed.ts"])
            .Contains("static readonly $typeName: string = \"Original\";");
        await Assert.That(files["app/child.ts"]).Contains("static override readonly $typeName");

        var (exitCode, output) = await Support.StrictTypeCheck.Run(libraryFiles, files);

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task AClosedFamilyBaseInGlobalNamespace_KeepsTypeNameOverrideSound()
    {
        const string source = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            public closed record Tree
            {
                public sealed record Leaf : Tree;
            }

            namespace App
            {
                public static class Probe
                {
                    public static System.Type RootType() => typeof(Tree);
                    public static System.Type LeafType() => typeof(Tree.Leaf);
                }
            }
            """;

        var files = TranspileHelper.Transpile(source + ClosedFamilyUnionTests.ClosedPolyfill);

        await Assert
            .That(files["tree.ts"])
            .Contains("static readonly $typeName: string = \"Tree\";");
        await Assert
            .That(files["tree.ts"])
            .Contains("static override readonly $typeName: string = \"Tree+Leaf\";");

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            new Dictionary<string, string>(),
            files
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    [Arguments("$runtimeType", "[Name(\"$runtimeType\")] public static int Link => 1;")]
    [Arguments("$typeName", "[Name(\"$typeName\")] public static int TypeName => 1;")]
    [Arguments("$typeName", "[Name(\"$typeName\")] public static int SetterOnly { set { } }")]
    [Arguments("$interfaces", "[Name(\"$interfaces\")] public static int Interfaces => 1;")]
    public async Task AUserStaticNamedLikeAnEmittedStatic_ReportsMs0001(string name, string member)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace Clash;

            public interface IThing { }

            public class Widget : IThing
            {
                {{member}}
            }

            public static class Probe
            {
                public static bool Is(object o) => o is IThing;

                public static string NameOf(object o) => o.GetType().Name;

                public static System.Type T() => typeof(Widget);
            }
            """
        );

        var clash = diagnostics.Single(d => d.Message.Contains($"'{name}'"));

        await Assert.That(clash.Code).IsEqualTo(DiagnosticCodes.UnsupportedFeature);
        await Assert.That(clash.Severity).IsEqualTo(MetanoDiagnosticSeverity.Error);
    }

    [Test]
    public async Task ADeclarationNamedLikeTheDescriptorExport_ReportsMs0001WhicheverFileOrderItHas()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitRuntimeType]

            namespace Clash;

            [EmitInFile("widget")]
            public class Widget { }

            [EmitInFile("widget"), Name("Widget$runtimeType")]
            public class Other { }
            """
        );

        await Assert
            .That(
                diagnostics.Any(d =>
                    d.Code == DiagnosticCodes.UnsupportedFeature
                    && d.Severity == MetanoDiagnosticSeverity.Error
                    && d.Message.Contains("'Widget$runtimeType'")
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task AUsingAlias_DoesNotRenameTheDescriptorExport()
    {
        var files = TranspileHelper.Transpile(
            """
            using Pet = Zoo.Animal;
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace Zoo
            {
                public class Animal { }
            }

            namespace App
            {
                public static class Probe
                {
                    public static System.Type T() => typeof(Pet);
                }
            }
            """
        );

        await Assert
            .That(files["app/probe.ts"])
            .Contains("Animal$runtimeType")
            .And.DoesNotContain("Pet$runtimeType");
    }

    private const string TodoContextSource = """
        using System.Text.Json.Serialization;
        using Metano.Annotations;

        [assembly: TranspileAssembly]

        namespace App;

        public record Todo(string Title);

        [JsonSerializable(typeof(Todo))]
        public partial class AppJsonContext : JsonSerializerContext
        {
            public AppJsonContext() : base(new System.Text.Json.JsonSerializerOptions()) { }
            protected override System.Text.Json.JsonSerializerOptions? GeneratedSerializerOptions => null;
            public override System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(Type type) => null;
        }
        """;

    [Test]
    public async Task AQuestionedList_StillReachesTheClassItsContextConstructs()
    {
        var without = TranspileHelper.Transpile(TodoContextSource);

        var with = TranspileHelper.Transpile(
            TodoContextSource
                + """

                public static class Probe
                {
                    public static bool Is(object o) => o is System.Collections.Generic.List<Todo>;
                }
                """
        );

        await Assert.That(without["app/todo.ts"]).DoesNotContain("$runtimeType");
        await Assert.That(with["app/todo.ts"]).Contains("export const Todo$runtimeType");
    }

    [Test]
    public async Task AllStaticInitializerTdzForms_RunWithoutReferenceErrorAndPassStrictTypeCheck()
    {
        const string library = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib
            {
                public class Base { }
            }
            """;

        const string consumer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                public class Box<T>
                {
                    public static readonly System.Type Closed = typeof(Box<int>);
                }

                public class Inst
                {
                    public static readonly bool I = typeof(Inst).IsInstanceOfType(new Inst());
                }

                public class Animal { }

                public class Pup : Animal
                {
                    public static readonly bool A = typeof(Animal).IsAssignableFrom(typeof(Pup));
                }

                public class Kid : Lib.Base
                {
                    public static readonly string Label = new Kid().GetType().FullName!;
                }
            }
            """;

        const string multiKidConsumer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                [EmitInFile("multi-kid")]
                public class Kid1 : Lib.Base
                {
                    public static readonly string Label = new Kid1().GetType().FullName!;
                }

                [EmitInFile("multi-kid")]
                public class Kid2 : Lib.Base
                {
                    public string Tag => "k2";
                }

                public static class MultiProbe
                {
                    public static string Kid2FullName() => new Kid2().GetType().FullName!;
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(library);
        var files = TranspileHelper.TranspileWithLibrary(library, consumer);
        var multiFiles = TranspileHelper.TranspileWithLibrary(library, multiKidConsumer);

        var (exitCode, output) = await Support.StrictTypeCheck.Run(libraryFiles, files);

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        var (multiExit, multiOutput) = await Support.StrictTypeCheck.Run(libraryFiles, multiFiles);

        await Assert.That(multiOutput).IsEmpty();
        await Assert.That(multiExit).IsEqualTo(0);

        const string driver = """
            import { Int32Type, specialize } from 'metano-runtime';
            import { Box, Box$runtimeType } from './app/box.ts';
            import { Inst } from './app/inst.ts';
            import { Pup } from './app/pup.ts';
            import { Kid } from './app/kid.ts';

            console.log([
              Box.closed === specialize(Box$runtimeType, [Int32Type]),
              Inst.i,
              Pup.a,
              Kid.label,
            ].join(':'));
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver, "acme-lib", libraryFiles))
            .IsEqualTo("true:true:true:App.Kid");

        const string multiDriver = """
            import { Kid1 } from './app/multi-kid.ts';
            import { MultiProbe } from './app/multi-probe.ts';

            console.log(`${Kid1.label}:${MultiProbe.kid2FullName()}`);
            """;

        await Assert
            .That(
                await Support.BunTestRunner.Run(multiFiles, multiDriver, "acme-lib", libraryFiles)
            )
            .IsEqualTo("App.Kid1:App.Kid2");
    }

    [Test]
    public async Task UnfoldedStructGetType_WorksInLibraryAndConsumer()
    {
        const string library = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib
            {
                public struct Pt
                {
                    public int X;
                }

                public static class Factory
                {
                    public static Pt Make() => new Pt { X = 1 };

                    public static bool MatchesCall() => Make().GetType() == typeof(Pt);

                    public static bool MatchesIndexed(Pt[] a) => a[0].GetType() == typeof(Pt);
                }
            }
            """;

        const string consumer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                public static class Probe
                {
                    public static bool MatchesArrayElement(Lib.Pt[] a) => a[0].GetType() == typeof(Lib.Pt);

                    public static string NamespaceOfElement(Lib.Pt[] a) => a[0].GetType().Namespace!;
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(library);
        var files = TranspileHelper.TranspileWithLibrary(library, consumer);

        await Assert.That(libraryFiles["lib/pt.ts"]).Contains("static get $runtimeType()");
        await Assert
            .That(files["app/probe.ts"])
            .Contains("getRuntimeTypeRegistering")
            .And.Contains("Pt$runtimeType");

        var (exitCode, output) = await Support.StrictTypeCheck.Run(libraryFiles, files);

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Factory, Pt } from 'acme-lib/lib';
            import { Probe } from './app/probe.ts';

            const arr = [new Pt()];
            console.log(`${Factory.matchesCall()}:${Factory.matchesIndexed(arr)}:${Probe.matchesArrayElement(arr)}:${Probe.namespaceOfElement(arr)}`);
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver, "acme-lib", libraryFiles))
            .IsEqualTo("true:true:true:Lib");
    }

    [Test]
    public async Task CrossPackageExceptionGetType_PreservesProgramAndLibraryExceptionDescriptors()
    {
        const string library = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib
            {
                public class CustomEx : System.Exception
                {
                    public CustomEx(string message) : base(message) { }
                }

                public static class ExProbe
                {
                    public static System.Type Describe(System.Exception e) => e.GetType();

                    public static void Run() => throw new CustomEx("boom");
                }
            }
            """;

        const string consumer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                public class MyEx : System.Exception
                {
                    public MyEx(string message) : base(message) { }
                }

                public static class AppProbe
                {
                    public static System.Type MyExType() => typeof(MyEx);

                    public static System.Type LibDescribeMyEx() => Lib.ExProbe.Describe(new MyEx("hi"));

                    public static string CatchCustomFullName()
                    {
                        try
                        {
                            Lib.ExProbe.Run();
                            return "";
                        }
                        catch (System.Exception e)
                        {
                            return e.GetType().FullName! + "|" + e.GetType().Namespace!;
                        }
                    }
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(library);
        var files = TranspileHelper.TranspileWithLibrary(library, consumer);

        await Assert.That(files["app/my-ex.ts"]).Contains("static override get $runtimeType()");
        await Assert.That(files["app/app-probe.ts"]).Contains("CustomEx$runtimeType");

        var (exitCode, output) = await Support.StrictTypeCheck.Run(libraryFiles, files);

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { AppProbe } from './app/app-probe.ts';

            const described = AppProbe.libDescribeMyEx();
            console.log(`${described === AppProbe.myExType()}:${described.namespace}:${AppProbe.catchCustomFullName()}`);
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver, "acme-lib", libraryFiles))
            .IsEqualTo("true:App:Lib.CustomEx|Lib");
    }

    [Test]
    public async Task NonPublicLibraryConstructorsAndMultiLevelOverrides_PassStrictTypeCheck()
    {
        const string library = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib
            {
                internal interface ILibInternal { }

                public class Base : ILibInternal { }

                public class PrivateCtor
                {
                    private PrivateCtor() { }
                    public static PrivateCtor Make() => new PrivateCtor();
                }

                public class ProtectedCtor
                {
                    protected ProtectedCtor() { }
                    public static ProtectedCtor Make() => new ProtectedCtor();
                }
            }
            """;

        const string consumer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            public class GlobalMid : Lib.Base { }

            namespace App
            {
                public interface ILeaf { }

                public class Leaf : GlobalMid, ILeaf { }

                public static class Probe
                {
                    public static string NameOf(object o) => o.GetType().Name;

                    public static bool IsLeaf(object o) => o is ILeaf;

                    public static Leaf Cast(object o) => (Leaf)o;

                    public static string Touch(Lib.PrivateCtor a, Lib.ProtectedCtor b) => "";
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(library);
        var files = TranspileHelper.TranspileWithLibrary(library, consumer);

        await Assert
            .That(files["app/leaf.ts"])
            .Contains("static override readonly $typeName: string = \"App.Leaf\";")
            .And.Contains(
                "static override readonly $interfaces: readonly string[] = [\"App.ILeaf\"];"
            );

        await Assert
            .That(files["app/probe.ts"])
            .Contains("PrivateCtor as never")
            .And.Contains("ProtectedCtor as never");

        var (exitCode, output) = await Support.StrictTypeCheck.Run(libraryFiles, files);

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { PrivateCtor, ProtectedCtor } from 'acme-lib/lib';
            import { Probe } from './app/probe.ts';

            console.log(`${Probe.nameOf(PrivateCtor.make())}:${Probe.nameOf(ProtectedCtor.make())}`);
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver, "acme-lib", libraryFiles))
            .IsEqualTo("PrivateCtor:ProtectedCtor");
    }

    [Test]
    public async Task FriendLibraryInternalNestedPublicInterface_HasNoDescriptorReference()
    {
        const string library = """
            using Metano.Annotations;
            using System.Runtime.CompilerServices;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]
            [assembly: InternalsVisibleTo("TestConsumer")]

            namespace Lib
            {
                internal class Hidden
                {
                    public interface IPub { }
                }

                public class Base : Hidden.IPub { }
            }
            """;

        const string consumer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                public class Impl : Lib.Base { }

                public static class Probe
                {
                    public static System.Type T() => typeof(Impl);
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(library);
        var files = TranspileHelper.TranspileWithLibrary(library, consumer);

        await Assert
            .That(files["app/impl.ts"])
            .Contains("interfaces: [],")
            .And.DoesNotContain("IPub$runtimeType")
            .And.DoesNotContain("Lib.Hidden+IPub");

        var (exitCode, output) = await Support.StrictTypeCheck.Run(libraryFiles, files);

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task ExportedAsModuleFunctionNamedLikeDescriptorExportAfterClass_ReportsMs0001()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitRuntimeType]

            namespace Clash;

            [EmitInFile("widget")]
            public class Widget { }

            [EmitInFile("widget"), ExportedAsModule]
            public static class WidgetFns
            {
                [Name("Widget$runtimeType")]
                public static int Collide() => 1;
            }
            """
        );

        await Assert
            .That(
                diagnostics.Any(d =>
                    d.Code == DiagnosticCodes.UnsupportedFeature
                    && d.Severity == MetanoDiagnosticSeverity.Error
                    && d.Message.Contains("'Widget$runtimeType'")
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task UnemittedImportedTypeNamedLikeDescriptorExport_DoesNotReportFalseClash()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitRuntimeType]

            namespace Clash;

            [EmitInFile("widget")]
            public class Widget { }

            [EmitInFile("widget"), Import("ExternalThing", "some-pkg"), Name("Widget$runtimeType")]
            public class ExternalThing { }
            """
        );

        await Assert
            .That(diagnostics.Any(d => d.Message.Contains("'Widget$runtimeType'")))
            .IsFalse();
        await Assert.That(files["clash/widget.ts"]).Contains("export const Widget$runtimeType");
    }

    [Test]
    public async Task InheritedAndDirectLibraryInterfaces_AreBothTestedAcrossPackages()
    {
        const string library = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib
            {
                public interface IParent { }

                public static class ParentChecker
                {
                    public static bool IsParent(object o) => o is IParent;
                }
            }
            """;

        const string consumer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                public interface IChild : Lib.IParent { }

                public interface IB { }

                public class Kid : IChild { }

                public class Direct : Lib.IParent, IB { }

                public static class Probe
                {
                    public static bool IsB(object o) => o is IB;
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(library);
        var files = TranspileHelper.TranspileWithLibrary(library, consumer);

        await Assert.That(files["app/kid.ts"]).Contains("\"Lib.IParent\"");
        await Assert
            .That(files["app/direct.ts"])
            .Contains("\"Lib.IParent\"")
            .And.Contains("\"App.IB\"");

        var (exitCode, output) = await Support.StrictTypeCheck.Run(libraryFiles, files);

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { ParentChecker } from 'acme-lib/lib';
            import { Kid } from './app/kid.ts';
            import { Direct } from './app/direct.ts';
            import { Probe } from './app/probe.ts';

            console.log(`${ParentChecker.isParent(new Kid())}:${ParentChecker.isParent(new Direct())}:${Probe.isB(new Direct())}`);
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver, "acme-lib", libraryFiles))
            .IsEqualTo("true:true:true");
    }

    [Test]
    public async Task CrossFileAppHierarchy_BarrelImportsAndPreSuperGetType_RunWithoutCycles()
    {
        const string library = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib
            {
                public class Base
                {
                    public System.Type CtorType { get; }

                    public Base()
                    {
                        CtorType = this.GetType();
                    }
                }
            }
            """;

        const string hierarchyConsumer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                public class Alpha : Lib.Base
                {
                    public System.Type Me() => GetType();

                    public static System.Type EarlyType() => typeof(EarlyRet);
                }

                public class Zed : Alpha { }

                public class EarlyRet : Lib.Base
                {
                    public EarlyRet(bool early)
                    {
                        if (early)
                            return;
                    }
                }
            }
            """;

        const string staticConsumer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                public class Alpha
                {
                    public static System.Type Of(object o) => o.GetType();
                }

                public class Zed : Lib.Base
                {
                    public static readonly System.Type N = new Zed().GetType();
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(library);
        var hierarchyFiles = TranspileHelper.TranspileWithLibrary(library, hierarchyConsumer);
        var staticFiles = TranspileHelper.TranspileWithLibrary(library, staticConsumer);

        var (hierarchyExit, hierarchyOut) = await Support.StrictTypeCheck.Run(
            libraryFiles,
            hierarchyFiles
        );
        await Assert.That(hierarchyOut).IsEmpty();
        await Assert.That(hierarchyExit).IsEqualTo(0);

        var (staticExit, staticOut) = await Support.StrictTypeCheck.Run(libraryFiles, staticFiles);
        await Assert.That(staticOut).IsEmpty();
        await Assert.That(staticExit).IsEqualTo(0);

        const string hierarchyDriver = """
            import { Alpha, Alpha$runtimeType, EarlyRet, EarlyRet$runtimeType, Zed, Zed$runtimeType } from './app/index.ts';

            const z = new Zed();
            const e = new EarlyRet(true);
            console.log(
              [
                z.me() === Zed$runtimeType,
                z.ctorType === Zed$runtimeType,
                new Alpha().me() === Alpha$runtimeType,
                e.ctorType === EarlyRet$runtimeType,
              ].join(':'),
            );
            """;

        await Assert
            .That(
                await Support.BunTestRunner.Run(
                    hierarchyFiles,
                    hierarchyDriver,
                    "acme-lib",
                    libraryFiles
                )
            )
            .IsEqualTo("true:true:true:true");

        const string staticDriver = """
            import { Alpha, Zed, Zed$runtimeType } from './app/index.ts';

            console.log(`${Zed.n === Zed$runtimeType}:${Alpha.of(new Zed()) === Zed$runtimeType}`);
            """;

        await Assert
            .That(
                await Support.BunTestRunner.Run(staticFiles, staticDriver, "acme-lib", libraryFiles)
            )
            .IsEqualTo("true:true");
    }

    [Test]
    public async Task StructSelfGetTypeAndDefaultStructGetType_WorkInLibraryAndConsumer()
    {
        const string library = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib
            {
                public struct Pt
                {
                    public int X;

                    public bool SelfSame() => GetType() == typeof(Pt);
                }

                public static class StructProbes
                {
                    public static bool DefaultMatches() => default(Pt).GetType() == typeof(Pt);
                }
            }
            """;

        const string consumer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                public static class Probe
                {
                    public static bool DefaultMatches() => default(Lib.Pt).GetType() == typeof(Lib.Pt);
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(library);
        var files = TranspileHelper.TranspileWithLibrary(library, consumer);

        await Assert.That(libraryFiles["lib/pt.ts"]).DoesNotContain("getRuntimeType");

        var (exitCode, output) = await Support.StrictTypeCheck.Run(libraryFiles, files);

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Pt, StructProbes } from 'acme-lib/lib';
            import { Probe } from './app/probe.ts';

            console.log(`${new Pt().selfSame()}:${StructProbes.defaultMatches()}:${Probe.defaultMatches()}`);
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver, "acme-lib", libraryFiles))
            .IsEqualTo("true:true:true");
    }

    [Test]
    public async Task ProgramExceptionReachedOnlyByTypeof_LinksWithoutConsumerGetType()
    {
        const string library = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib
            {
                public static class ExProbe
                {
                    public static System.Type Describe(System.Exception e) => e.GetType();
                }
            }
            """;

        const string consumer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                public class MyEx : System.Exception
                {
                    public MyEx(string message) : base(message) { }
                }

                public static class AppProbe
                {
                    public static System.Type MyExType() => typeof(MyEx);

                    public static System.Type LibDescribe() => Lib.ExProbe.Describe(new MyEx("hi"));
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(library);
        var files = TranspileHelper.TranspileWithLibrary(library, consumer);

        await Assert.That(files["app/my-ex.ts"]).Contains("static override get $runtimeType()");

        var (exitCode, output) = await Support.StrictTypeCheck.Run(libraryFiles, files);

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { AppProbe } from './app/app-probe.ts';
            import { MyEx$runtimeType } from './app/my-ex.ts';

            console.log(`${AppProbe.libDescribe() === MyEx$runtimeType}:${AppProbe.myExType() === MyEx$runtimeType}`);
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver, "acme-lib", libraryFiles))
            .IsEqualTo("true:true");
    }

    [Test]
    public async Task ExportedAsModuleFunctionNamedLikeSyntheticGuardHelper_ReportsMs0001WithoutDuplicate()
    {
        const string library = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib
            {
                public class Base { }
            }
            """;

        var (classClashFiles, classClashDiagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitRuntimeType]

            namespace Clash;

            [EmitInFile("widget")]
            public class Widget
            {
                public static readonly System.Type Self = typeof(Widget);
            }

            [EmitInFile("widget"), ExportedAsModule]
            public static class WidgetFns
            {
                [Name("Widget$class")]
                public static int Collide() => 1;
            }
            """
        );

        await Assert
            .That(
                classClashDiagnostics.Any(d =>
                    d.Code == DiagnosticCodes.UnsupportedFeature
                    && d.Severity == MetanoDiagnosticSeverity.Error
                    && d.Message.Contains(
                        "The synthetic descriptor TDZ guard variable 'Widget$class'"
                    )
                )
            )
            .IsTrue();
        await Assert.That(classClashFiles["clash/widget.ts"]).DoesNotContain("let Widget$class");

        var (regClashFiles, regClashDiagnostics) =
            TranspileHelper.TranspileWithLibraryAndDiagnostics(
                library,
                """
                using Metano.Annotations;

                [assembly: TranspileAssembly]
                [assembly: EmitRuntimeType]

                namespace Clash;

                [EmitInFile("widget")]
                public class Widget : Lib.Base { }

                [EmitInFile("widget"), ExportedAsModule]
                public static class WidgetFns
                {
                    [Name("Widget$registered")]
                    public static int Collide() => 1;

                    public static string Of(object o) => o.GetType().FullName!;
                }
                """
            );

        await Assert
            .That(
                regClashDiagnostics.Any(d =>
                    d.Code == DiagnosticCodes.UnsupportedFeature
                    && d.Severity == MetanoDiagnosticSeverity.Error
                    && d.Message.Contains(
                        "The synthetic registration guard variable 'Widget$registered'"
                    )
                )
            )
            .IsTrue();
        await Assert.That(regClashFiles["clash/widget.ts"]).DoesNotContain("let Widget$registered");
    }

    [Test]
    public async Task PureStaticInitializersAndJsonContext_OmitTdzGuardEvenWhenOtherTypesReadDescriptors()
    {
        var files = TranspileHelper.Transpile(
            """
            using System;
            using System.Text.Json.Serialization;
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitRuntimeType]

            namespace PureCheck;

            public class Other { }

            public record Counter(int Count)
            {
                public static readonly Counter Zero = new(0);
            }

            public class Overloaded
            {
                public int X { get; }
                public Overloaded() { X = 1; }
                public Overloaded(int x) { X = x; }
            }

            [JsonSourceGenerationOptions]
            [JsonSerializable(typeof(Counter))]
            public partial class JsonContext : JsonSerializerContext
            {
                public JsonContext() : base(new System.Text.Json.JsonSerializerOptions()) { }
                protected override System.Text.Json.JsonSerializerOptions? GeneratedSerializerOptions => null;
                public override System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(Type type) => null;
            }

            public static class Probe
            {
                public static Type ReadOther() => typeof(Other);
            }
            """
        );

        foreach (
            var file in new[]
            {
                "pure-check/counter.ts",
                "pure-check/overloaded.ts",
                "pure-check/json-context.ts",
            }
        )
        {
            await Assert.That(files[file]).DoesNotContain("$class").And.DoesNotContain("static {");
        }

        await Assert
            .That(files["pure-check/counter.ts"])
            .Contains("export const Counter$runtimeType")
            .And.Contains("/* @__PURE__ */ new Counter(0)");
        await Assert
            .That(files["pure-check/overloaded.ts"])
            .Contains("export const Overloaded$runtimeType")
            .And.Contains("Symbol(");
        await Assert
            .That(files["pure-check/json-context.ts"])
            .Contains("export const JsonContext$runtimeType")
            .And.Contains("/* @__PURE__ */ new JsonContext()");
        await Assert.That(files["pure-check/other.ts"]).Contains("export const Other$runtimeType");
    }

    [Test]
    public async Task ProgramWithoutLocalGetType_SelfRegistersLibraryDerivedClassAndAskedException()
    {
        const string library = """
            using System;
            using System.Collections.Generic;
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib
            {
                public class Base { }

                public class LibEx1 : Exception
                {
                    public LibEx1(string message) : base(message) { }
                }

                public static class TypeMap
                {
                    private static readonly Dictionary<Type, int> Codes = new();

                    public static void Register(Type type, int code) => Codes[type] = code;

                    public static int Code(object o) => Codes.TryGetValue(o.GetType(), out var code) ? code : -1;
                }
            }
            """;

        const string consumer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                public class W3 : Lib.Base { }

                public class MyEx3 : Lib.LibEx1
                {
                    public MyEx3(string message) : base(message) { }
                }

                public class UnaskedEx3 : Lib.LibEx1
                {
                    public UnaskedEx3(string message) : base(message) { }
                }

                public static class Wiring
                {
                    public static void Init()
                    {
                        Lib.TypeMap.Register(typeof(W3), 8);
                        Lib.TypeMap.Register(typeof(MyEx3), 7);
                    }

                    public static int LookupW3() => Lib.TypeMap.Code(new W3());

                    public static int LookupEx3() => Lib.TypeMap.Code(new MyEx3("m"));
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(library);
        var files = TranspileHelper.TranspileWithLibrary(library, consumer);

        await Assert.That(files["app/w3.ts"]).Contains("registerRuntimeType(W3");
        await Assert.That(files["app/my-ex3.ts"]).Contains("registerRuntimeType(MyEx3");
        await Assert
            .That(files["app/unasked-ex3.ts"])
            .Contains("export const UnaskedEx3$runtimeType")
            .And.DoesNotContain("registerRuntimeType")
            .And.DoesNotContain("get $runtimeType");
        await Assert.That(files["app/wiring.ts"]).DoesNotContain("getRuntimeType");

        var (exitCode, output) = await Support.StrictTypeCheck.Run(libraryFiles, files);

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Wiring } from './app/wiring.ts';

            Wiring.init();
            console.log(`${Wiring.lookupW3()}:${Wiring.lookupEx3()}`);
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver, "acme-lib", libraryFiles))
            .IsEqualTo("8:7");
    }

    [Test]
    public async Task StaticInitCallingInstanceCtor_EmitsTdzGuardForSettersFieldsAndBaseCtors()
    {
        const string source = """
            using System;
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace TdzCases;

            public class Acc
            {
                private bool _b;

                public int V
                {
                    set { _b = typeof(Acc).IsInstanceOfType(this); }
                }

                public Acc(int v)
                {
                    V = v;
                }

                public bool Ok => _b;

                public static readonly Acc Inst = new Acc(1);
            }

            public class B0
            {
                public bool SeenExplicit { get; }

                public B0()
                {
                    SeenExplicit = typeof(DExplicit).IsInstanceOfType(this);
                }
            }

            public class DExplicit : B0
            {
                public DExplicit() : base() { }

                public static readonly DExplicit Inst = new DExplicit();
            }

            public class BImplicit
            {
                public bool SeenImplicit { get; }

                public BImplicit()
                {
                    SeenImplicit = typeof(DImplicit).IsInstanceOfType(this);
                }
            }

            public class DImplicit : BImplicit
            {
                public static readonly DImplicit Inst = new DImplicit();
            }

            public class FieldInit
            {
                public readonly bool Ok =
                    !typeof(FieldInit).IsInstanceOfType(new object())
                    && typeof(FieldInit).IsAssignableFrom(typeof(FieldInit));

                public static readonly FieldInit Inst = new();
            }

            public class SelfIs
            {
                public bool Ok { get; }

                public SelfIs(int _)
                {
                    Ok = typeof(SelfIs).IsInstanceOfType(this);
                }

                public static readonly SelfIs Inst = new(0);
            }
            """;

        var files = TranspileHelper.Transpile(source);

        foreach (
            var file in new[]
            {
                "tdz-cases/acc.ts",
                "tdz-cases/d-explicit.ts",
                "tdz-cases/d-implicit.ts",
                "tdz-cases/field-init.ts",
                "tdz-cases/self-is.ts",
            }
        )
        {
            await Assert.That(files[file]).Contains("$class = this;");
        }

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            new Dictionary<string, string>(),
            files
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Acc } from './tdz-cases/acc.ts';
            import { DExplicit } from './tdz-cases/d-explicit.ts';
            import { DImplicit } from './tdz-cases/d-implicit.ts';
            import { FieldInit } from './tdz-cases/field-init.ts';
            import { SelfIs } from './tdz-cases/self-is.ts';

            console.log(
              [
                Acc.inst.ok,
                DExplicit.inst.seenExplicit,
                DImplicit.inst.seenImplicit,
                FieldInit.inst.ok,
                SelfIs.inst.ok,
              ].join(':'),
            );
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver))
            .IsEqualTo("true:true:true:true:true");
    }

    [Test]
    public async Task IntermediateLibraryWithoutGetType_LinksAndSelfRegistersQuestionedClassesAcrossThreePackages()
    {
        const string libSource = """
            using System;
            using System.Collections.Generic;
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib
            {
                public class Base { }

                public class LibEx1 : Exception
                {
                    public LibEx1(string message) : base(message) { }
                }

                public static class TypeMap
                {
                    private static readonly Dictionary<Type, int> Codes = new();

                    public static void Register(Type type, int code) => Codes[type] = code;

                    public static int Code(object o) => Codes.TryGetValue(o.GetType(), out var code) ? code : -1;
                }
            }
            """;

        const string midSource = """
            using System;
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("mid-lib")]

            namespace Mid
            {
                public class MW : Lib.Base { }

                public class MW2 : MW { }

                public class MP { }

                public class ME : Exception
                {
                    public ME(string message) : base(message) { }
                }

                public class MX : Lib.LibEx1
                {
                    public MX(string message) : base(message) { }
                }

                public class UnaskedBase { }

                public class AskedSub : UnaskedBase { }

                public class AskedRoot { }

                public class UnaskedMid : AskedRoot { }

                public class AskedLeaf : UnaskedMid { }

                public class UnaskedSub : AskedRoot { }

                public static class MidReg
                {
                    public static void Setup()
                    {
                        Lib.TypeMap.Register(typeof(MW), 11);
                        Lib.TypeMap.Register(typeof(MX), 12);
                        Lib.TypeMap.Register(typeof(MW2), 13);
                        Lib.TypeMap.Register(typeof(AskedSub), 14);
                        Lib.TypeMap.Register(typeof(MP), 16);
                        Lib.TypeMap.Register(typeof(ME), 17);
                        Lib.TypeMap.Register(typeof(AskedRoot), 18);
                        Lib.TypeMap.Register(typeof(AskedLeaf), 19);
                    }

                    public static int CW() => Lib.TypeMap.Code(new MW());

                    public static void TouchUnasked()
                    {
                        _ = new UnaskedMid();
                        _ = new UnaskedSub();
                    }
                }
            }
            """;

        var (libComp, libFiles) = TranspileHelper.CompileAndTranspileLibrary(libSource, "AcmeLib");
        var (midComp, midFiles) = TranspileHelper.CompileAndTranspileLibrary(
            midSource,
            "MidLib",
            libComp
        );

        await Assert
            .That(midFiles["mid/mp.ts"])
            .Contains("static get $runtimeType()")
            .And.DoesNotContain("override get $runtimeType");
        await Assert.That(midFiles["mid/me.ts"]).Contains("static override get $runtimeType()");
        await Assert
            .That(midFiles["mid/unasked-base.ts"])
            .Contains("export const UnaskedBase$runtimeType")
            .And.DoesNotContain("get $runtimeType")
            .And.DoesNotContain("registerRuntimeType");
        await Assert
            .That(midFiles["mid/asked-sub.ts"])
            .Contains("static get $runtimeType()")
            .And.DoesNotContain("override get $runtimeType");
        await Assert
            .That(midFiles["mid/asked-root.ts"])
            .Contains("static get $runtimeType()")
            .And.DoesNotContain("override get $runtimeType");
        await Assert
            .That(midFiles["mid/asked-leaf.ts"])
            .Contains("static override get $runtimeType()");
        await Assert
            .That(midFiles["mid/unasked-mid.ts"])
            .Contains("export const UnaskedMid$runtimeType")
            .And.DoesNotContain("get $runtimeType")
            .And.DoesNotContain("registerRuntimeType");
        await Assert
            .That(midFiles["mid/unasked-sub.ts"])
            .Contains("export const UnaskedSub$runtimeType")
            .And.DoesNotContain("get $runtimeType")
            .And.DoesNotContain("registerRuntimeType");
        await Assert.That(midFiles["mid/mw.ts"]).Contains("registerRuntimeType(MW,");
        await Assert.That(midFiles["mid/mw2.ts"]).Contains("registerRuntimeType(MW2,");
        await Assert.That(midFiles["mid/mx.ts"]).Contains("registerRuntimeType(MX,");

        var (midExitCode, midOutput) = await Support.StrictTypeCheck.Run(
            midFiles,
            ("acme-lib", libFiles)
        );

        await Assert.That(midOutput).IsEmpty();
        await Assert.That(midExitCode).IsEqualTo(0);

        var app1Files = TranspileHelper.TranspileConsumer(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                public static class Wiring
                {
                    public static string Run()
                    {
                        Mid.MidReg.Setup();

                        return string.Join(
                            ":",
                            new[]
                            {
                                Mid.MidReg.CW(),
                                Lib.TypeMap.Code(new Mid.MW()),
                                Lib.TypeMap.Code(new Mid.MX("x")),
                                Lib.TypeMap.Code(new Mid.MW2()),
                                Lib.TypeMap.Code(new Mid.AskedSub()),
                                Lib.TypeMap.Code(new Mid.MP()),
                                Lib.TypeMap.Code(new Mid.ME("e")),
                                Lib.TypeMap.Code(new Mid.AskedRoot()),
                                Lib.TypeMap.Code(new Mid.AskedLeaf()),
                            }
                        );
                    }
                }
            }
            """,
            libComp,
            midComp
        );

        var app2Files = TranspileHelper.TranspileConsumer(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                public static class AppProbe
                {
                    public static string NameOf(object o) => o.GetType().FullName!;
                }

                public static class Wiring
                {
                    public static string Run()
                    {
                        Mid.MidReg.Setup();
                        var mwCode = Lib.TypeMap.Code(new Mid.MW());
                        var mpCode = Lib.TypeMap.Code(new Mid.MP());
                        var mwName = AppProbe.NameOf(new Mid.MW());

                        return $"{mwCode}:{mpCode}:{mwName}";
                    }
                }
            }
            """,
            libComp,
            midComp
        );

        foreach (var appFiles in new[] { app1Files, app2Files })
        {
            var (exitCode, output) = await Support.StrictTypeCheck.Run(
                appFiles,
                ("acme-lib", libFiles),
                ("mid-lib", midFiles)
            );

            await Assert.That(output).IsEmpty();
            await Assert.That(exitCode).IsEqualTo(0);
        }

        const string driver = """
            import { Wiring } from './app/wiring.ts';

            console.log(Wiring.run());
            """;

        await Assert
            .That(
                await Support.BunTestRunner.Run(
                    app1Files,
                    driver,
                    ("acme-lib", libFiles),
                    ("mid-lib", midFiles)
                )
            )
            .IsEqualTo("11:11:12:13:14:16:17:18:19");

        await Assert
            .That(
                await Support.BunTestRunner.Run(
                    app2Files,
                    driver,
                    ("acme-lib", libFiles),
                    ("mid-lib", midFiles)
                )
            )
            .IsEqualTo("11:16:Mid.MW");
    }

    [Test]
    public async Task DownstreamConsumerTypeofAndReifiedArgs_RegisterUnaskedLibraryClassesAcrossThreePackages()
    {
        const string libSource = """
            using System;
            using System.Collections.Generic;
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib
            {
                public class Base { }

                public class LibEx1 : Exception
                {
                    public LibEx1(string message) : base(message) { }
                }

                public static class TypeMap
                {
                    private static readonly Dictionary<Type, int> Codes = new();

                    public static void Register(Type type, int code) => Codes[type] = code;

                    public static int Code(object o) => Codes.TryGetValue(o.GetType(), out var code) ? code : -1;
                }
            }
            """;

        const string midSource = """
            using System;
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("mid-lib")]

            namespace Mid
            {
                public class MIs : Lib.Base { }

                public class MCast { }

                public class L2 { }

                public class L3 : L2 { }

                public abstract class QA { }

                public class QU : QA { }

                public class MEx : Exception
                {
                    public MEx(string message) : base(message) { }
                }

                public class MEx3 : MEx
                {
                    public MEx3(string message) : base(message) { }
                }

                public class MEb : Lib.LibEx1
                {
                    public MEb(string message) : base(message) { }
                }

                public class MEd : MEb
                {
                    public MEd(string message) : base(message) { }
                }

                public class MBox<T>
                {
                    public bool Holds(object o) => o is T;
                }

                public class MOuter
                {
                    public class MInner { }
                }

                public static class MidProbes
                {
                    public static bool IsMIs(object o) => o is MIs;

                    public static MCast CastMCast(object o) => (MCast)o;

                    public static MBox<int> MakeIntBox() => new MBox<int>();

                    public static MBox<string> MakeStrBox() => new MBox<string>();
                }
            }
            """;

        var (libComp, libFiles) = TranspileHelper.CompileAndTranspileLibrary(libSource, "AcmeLib");
        var (midComp, midFiles) = TranspileHelper.CompileAndTranspileLibrary(
            midSource,
            "MidLib",
            libComp
        );

        foreach (
            var midFile in new[]
            {
                "mid/m-is.ts",
                "mid/m-cast.ts",
                "mid/l2.ts",
                "mid/l3.ts",
                "mid/qa.ts",
                "mid/qu.ts",
                "mid/m-ex.ts",
                "mid/m-ex3.ts",
                "mid/m-eb.ts",
                "mid/m-ed.ts",
                "mid/m-box.ts",
                "mid/m-outer.ts",
            }
        )
        {
            await Assert
                .That(midFiles[midFile])
                .DoesNotContain("get $runtimeType")
                .And.DoesNotContain("registerRuntimeType");
        }

        var (midExitCode, midOutput) = await Support.StrictTypeCheck.Run(
            midFiles,
            ("acme-lib", libFiles)
        );

        await Assert.That(midOutput).IsEmpty();
        await Assert.That(midExitCode).IsEqualTo(0);

        var appFiles = TranspileHelper.TranspileConsumer(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                public static class Wiring
                {
                    private static void RegisterGeneric<T>(int code) =>
                        Lib.TypeMap.Register(typeof(T), code);

                    public static string Run()
                    {
                        Lib.TypeMap.Register(typeof(Mid.MIs), 1);
                        Lib.TypeMap.Register(typeof(Mid.MCast), 2);
                        Lib.TypeMap.Register(typeof(Mid.L3), 30);
                        Lib.TypeMap.Register(typeof(Mid.QU), 31);
                        Lib.TypeMap.Register(typeof(Mid.MEx3), 32);
                        Lib.TypeMap.Register(typeof(Mid.MEd), 33);
                        Lib.TypeMap.Register(typeof(Mid.MBox<int>), 34);
                        Lib.TypeMap.Register(typeof(Mid.MBox<string>), 35);
                        RegisterGeneric<Mid.MOuter.MInner>(36);

                        return string.Join(
                            ":",
                            new[]
                            {
                                Lib.TypeMap.Code(new Mid.MIs()),
                                Lib.TypeMap.Code(new Mid.MCast()),
                                Lib.TypeMap.Code(new Mid.L3()),
                                Lib.TypeMap.Code(new Mid.QU()),
                                Lib.TypeMap.Code(new Mid.MEx3("x")),
                                Lib.TypeMap.Code(new Mid.MEd("e")),
                                Lib.TypeMap.Code(Mid.MidProbes.MakeIntBox()),
                                Lib.TypeMap.Code(Mid.MidProbes.MakeStrBox()),
                                Lib.TypeMap.Code(new Mid.MOuter.MInner()),
                            }
                        );
                    }
                }
            }
            """,
            libComp,
            midComp
        );

        await Assert
            .That(appFiles["app/wiring.ts"])
            .Contains("registeredClassType(L3$runtimeType)");

        var appWithLaterGetType = TranspileHelper.TranspileConsumer(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                public static class AppProbe
                {
                    public static string NameOf(object o) => o.GetType().FullName!;
                }

                public static class Wiring
                {
                    public static string Run()
                    {
                        Lib.TypeMap.Register(typeof(Mid.L3), 30);
                        var l3Code = Lib.TypeMap.Code(new Mid.L3());
                        var l3Name = AppProbe.NameOf(new Mid.L3());

                        return $"{l3Code}:{l3Name}";
                    }
                }
            }
            """,
            libComp,
            midComp
        );

        foreach (var candidate in new[] { appFiles, appWithLaterGetType })
        {
            var (exitCode, output) = await Support.StrictTypeCheck.Run(
                candidate,
                ("acme-lib", libFiles),
                ("mid-lib", midFiles)
            );

            await Assert.That(output).IsEmpty();
            await Assert.That(exitCode).IsEqualTo(0);
        }

        const string driver = """
            import { Wiring } from './app/wiring.ts';

            console.log(Wiring.run());
            """;

        await Assert
            .That(
                await Support.BunTestRunner.Run(
                    appFiles,
                    driver,
                    ("acme-lib", libFiles),
                    ("mid-lib", midFiles)
                )
            )
            .IsEqualTo("1:2:30:31:32:33:34:35:36");

        await Assert
            .That(
                await Support.BunTestRunner.Run(
                    appWithLaterGetType,
                    driver,
                    ("acme-lib", libFiles),
                    ("mid-lib", midFiles)
                )
            )
            .IsEqualTo("30:Mid.L3");
    }

    [Test]
    public async Task IsolatedReifiedBaseArgumentTdz_EmitsClassGuard()
    {
        var reifiedFiles = TranspileHelper.Transpile(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace ReifiedTdz;

            public class Box<T>
            {
                public bool Matches { get; }

                public Box(object probe)
                {
                    Matches = probe is T;
                }
            }

            public class Widget : Box<Widget>
            {
                public static readonly Widget Instance = new();

                public Widget() : base(new object()) { }
            }
            """
        );

        await Assert.That(reifiedFiles["reified-tdz/widget.ts"]).Contains("$class = this;");

        var (reifiedExit, reifiedOut) = await Support.StrictTypeCheck.Run(
            new Dictionary<string, string>(),
            reifiedFiles
        );

        await Assert.That(reifiedOut).IsEmpty();
        await Assert.That(reifiedExit).IsEqualTo(0);

        await Assert
            .That(
                await Support.BunTestRunner.Run(
                    reifiedFiles,
                    """
                    import { Widget } from './reified-tdz/widget.ts';

                    console.log(`${Widget.instance instanceof Widget}:${Widget.instance.matches}`);
                    """
                )
            )
            .IsEqualTo("true:false");
    }

    [Test]
    public async Task IsolatedQuestionedCollectionLibraryTdz_EmitsClassGuard()
    {
        var libraryFiles = TranspileHelper.Transpile(
            """
            using System.Collections.Generic;
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib;

            public class BaseFoo { }

            public class Foo : BaseFoo
            {
                public static readonly bool Ok = ((object)new List<Foo>()) is List<BaseFoo>;
            }
            """
        );

        await Assert
            .That(libraryFiles["lib/foo.ts"])
            .Contains("Foo$class = this;")
            .And.DoesNotContain("get $runtimeType")
            .And.DoesNotContain("registerRuntimeType");

        var (collExit, collOut) = await Support.StrictTypeCheck.Run(
            new Dictionary<string, string>(),
            libraryFiles
        );

        await Assert.That(collOut).IsEmpty();
        await Assert.That(collExit).IsEqualTo(0);

        await Assert
            .That(
                await Support.BunTestRunner.Run(
                    libraryFiles,
                    """
                    import { Foo } from './lib/foo.ts';

                    console.log(String(Foo.ok));
                    """
                )
            )
            .IsEqualTo("false");
    }

    [Test]
    public async Task IsolatedLinkedAndSelfRegisteredLibraryCallbackTdz_EmitsClassGuard()
    {
        const string library = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib;

            public class Base { }

            public static class Inspector
            {
                public static bool SelfMatches(object o) => o.GetType().IsInstanceOfType(o);
            }
            """;

        const string program = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App;

            [EmitRuntimeType]
            public class Service
            {
                public static readonly bool Ok = Lib.Inspector.SelfMatches(new Service());
            }

            [EmitRuntimeType]
            public class LibService : Lib.Base
            {
                public static readonly bool Ok = Lib.Inspector.SelfMatches(new LibService());
            }
            """;

        var libFiles = TranspileHelper.Transpile(library);
        var progFiles = TranspileHelper.TranspileWithLibrary(library, program);

        await Assert.That(progFiles["app/service.ts"]).Contains("Service$class = this;");
        await Assert
            .That(progFiles["app/lib-service.ts"])
            .Contains("LibService$class = this;")
            .And.Contains("registerRuntimeType(LibService,")
            .And.DoesNotContain("get $runtimeType");

        var (cbExit, cbOut) = await Support.StrictTypeCheck.Run(libFiles, progFiles);

        await Assert.That(cbOut).IsEmpty();
        await Assert.That(cbExit).IsEqualTo(0);

        await Assert
            .That(
                await Support.BunTestRunner.Run(
                    progFiles,
                    """
                    import { Service } from './app/service.ts';
                    import { LibService } from './app/lib-service.ts';

                    console.log(`${Service.ok}:${LibService.ok}`);
                    """,
                    "acme-lib",
                    libFiles
                )
            )
            .IsEqualTo("true:true");
    }

    [Test]
    public async Task LibraryWithoutClassDescriptorReads_OmitsTdzGuardEvenOnCallStaticInitializer()
    {
        var files = TranspileHelper.Transpile(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib;

            public interface IFoo { }

            public class Service : IFoo
            {
                private static Service Make() => new Service();

                public static readonly Service Default = Make();

                public static bool Check(object o) => o is IFoo;
            }
            """
        );

        await Assert
            .That(files["lib/service.ts"])
            .Contains("export const Service$runtimeType")
            .And.DoesNotContain("$class")
            .And.DoesNotContain("static {");
    }
}
