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
            .Contains("getRuntimeTypeRegistering(o, () => [")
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
            .And.Contains("export const Dog$runtimeType")
            .And.DoesNotContain("get $runtimeType");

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
}
