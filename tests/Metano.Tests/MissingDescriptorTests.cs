using Metano.Tests.Support;

namespace Metano.Tests;

/// <summary>
/// Calls that pass no hidden descriptor (a reduced extension call, a call to an internal
/// member of another package through <c>InternalsVisibleTo</c>) still run where the callee wraps it for <c>T?</c> (#724). Passing the
/// descriptor there is a defect of its own; these pin that the wrapper does not throw.
/// </summary>
public class MissingDescriptorTests
{
    [Test]
    public async Task ReducedExtensionCall_BuildsOverNullableOfTheMissingDescriptor()
    {
        var files = TranspileHelper.Transpile(
            """
            using System.Collections.Generic;
            using Metano.Annotations;
            [assembly: TranspileAssembly]

            public record Key<T>(string Name)
            {
                public bool Is(object o) => o is T;
            }

            public static class Ext
            {
                public static Key<T?> ToKey<T>(this T v) where T : struct => new Key<T?>("a");
                public static Key<List<T?>> ToListKey<T>(this T v) where T : struct => new Key<List<T?>>("l");
                public static bool DefaultsToNull<T>(this T v) where T : struct => default(T?) == null;
                public static Key<T> ToPlain<T>(this T v) => new Key<T>("a");
            }

            public static class Probe
            {
                public static string Run() =>
                    $"{5.ToKey().Name}|{Ext.ToKey(5).Name}|{5.ToKey<int>().Name}|{5.ToListKey().Name}|{5.DefaultsToNull()}|{5.ToPlain().Equals(new Key<int>("a"))}|{new Key<int>("a").Equals(5.ToPlain())}";
            }
            """
        );

        var output = await BunTestRunner.Run(
            files,
            "import { Probe } from './probe.ts';\nconsole.log(Probe.run());"
        );

        await Assert.That(output.Trim()).IsEqualTo("a|a|a|l|True|True|True");
    }

    [Test]
    public async Task CallIntoAnotherPackage_BuildsOverNullableOfTheMissingDescriptor()
    {
        const string library = """
            using System.Runtime.CompilerServices;
            using Metano.Annotations;
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("kit")]
            [assembly: InternalsVisibleTo("TestConsumer")]

            namespace Kit;

            public record Key<T>(string Name)
            {
                public bool Is(object o) => o is T;
            }

            public static class Keys
            {
                internal static Key<T?> Of<T>(string name) where T : struct => new Key<T?>(name);
            }
            """;

        const string consumer = """
            using Kit;
            using Metano.Annotations;
            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static string Run() => Keys.Of<int>("a").Name;
            }
            """;

        var output = await ReferencedProjects.RunUse(consumer, images: false, [("kit", library)]);

        await Assert.That(output.Trim()).IsEqualTo("a");
    }
}
