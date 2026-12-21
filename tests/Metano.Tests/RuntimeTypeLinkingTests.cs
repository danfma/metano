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

        await Assert.That(consumerFiles["app/house.ts"]).DoesNotContain("get $runtimeType");
        await Assert.That(consumerFiles["app/house.ts"]).Contains("export const House$runtimeType");

        await Assert
            .That(probe)
            .Contains("getRuntimeTypeRegistering(o, $registerRuntimeTypes)")
            .And.Contains("function $registerRuntimeTypes()")
            .And.Contains("Cat$runtimeType")
            .And.Contains("House$runtimeType");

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

        await Assert.That(files["init/foo.ts"]).Contains("get ctor() { return Foo; }");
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
                    public static string NameOf(object o) => o.GetType().Name;
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(AcmeLibrary);
        var files = TranspileHelper.TranspileWithLibrary(AcmeLibrary, consumer);

        await Assert
            .That(files["app/outer.ts"])
            .Contains("$registerRuntimeTypes")
            .And.Contains("Outer$Secret");
        await Assert.That(files["app/probe.ts"]).DoesNotContain("Secret");

        var (exitCode, output) = await Support.StrictTypeCheck.Run(libraryFiles, files);

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task ALibraryMethodAsksTheFullNameOfAProgramClassThatTypeofReached()
    {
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

        var libraryFiles = TranspileHelper.Transpile(AcmeLibrary);
        var files = TranspileHelper.TranspileWithLibrary(AcmeLibrary, consumer);

        await Assert.That(files["app/dog.ts"]).Contains("static get $runtimeType()");

        const string driver = """
            import { Dog } from './app/dog.ts';
            import { Namer } from 'acme-lib/lib';

            console.log(Namer.fullNameOf(new Dog()));
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver, "acme-lib", libraryFiles))
            .IsEqualTo("App.Dog");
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

            namespace Lib
            {
                [Name("Renamed")]
                public class Original { }
            }
            """;

        const string consumer = """
            [assembly: TranspileAssembly]

            namespace App
            {
                public class Child : Lib.Original { }

                public static class Probe
                {
                    public static System.Type T() => typeof(Child);
                }
            }
            """;

        var libraryFiles = TranspileHelper.Transpile(library);
        var files = TranspileHelper.TranspileWithLibrary(library, consumer);

        await Assert.That(files["app/child.ts"]).Contains("static override readonly $typeName");

        var (exitCode, output) = await Support.StrictTypeCheck.Run(libraryFiles, files);

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    [Arguments("$runtimeType", "[Name(\"$runtimeType\")] public static int Link => 1;")]
    [Arguments("$typeName", "[Name(\"$typeName\")] public static int TypeName => 1;")]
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
            .That(diagnostics.Any(d => d.Message.Contains("'Widget$runtimeType'")))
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
}
