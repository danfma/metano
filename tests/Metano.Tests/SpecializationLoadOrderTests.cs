using Metano.Tests.Support;

namespace Metano.Tests;

/// <summary>
/// Static state is built while its module loads, before the classes of an import cycle
/// exist and outside any constructor: it takes no type arguments (#724). Run under Node,
/// which does not hide the load order as Bun does.
/// </summary>
public class SpecializationLoadOrderTests
{
    [Test]
    public async Task AStaticStructFieldOverTheClassTypeParameter_LoadsItsModule()
    {
        var output = await RunUnderNode(
            """
            public struct Cell<T>
            {
                public T Value;
                public Cell(T value) { Value = value; }
                public bool Is(object o) => o is T;
            }

            public class Holder<T>
            {
                public static Cell<T> Field;
                public static Cell<T> Property { get; set; }
                public bool Own(object o) => o is T;
            }

            public static class Probe
            {
                public static string Run()
                {
                    Holder<int>.Field = new Cell<int>(1);
                    Holder<int>.Property = new Cell<int>(2);

                    return $"{Holder<int>.Field.Is(1)}|{Holder<int>.Property.Is(1)}";
                }
            }
            """
        );

        await Assert.That(output).IsEqualTo("True|True");
    }

    [Test]
    public async Task AStaticStructFieldInTheSameFileAsItsStruct_LoadsItsModule()
    {
        var output = await RunUnderNode(
            """
            [EmitInFile("pack")]
            public class Holder
            {
                public static Cell<int> Field;
            }

            [EmitInFile("pack")]
            public struct Cell<T>
            {
                public T Value;
                public Cell(T value) { Value = value; }
                public bool Is(object o) => o is T;
            }

            public static class Probe
            {
                public static string Run()
                {
                    Holder.Field = new Cell<int>(1);

                    return $"{Holder.Field.Is(1)}";
                }
            }
            """
        );

        await Assert.That(output).IsEqualTo("True");
    }

    [Test]
    public async Task AStaticStructFieldInAnImportCycle_LoadsItsModules()
    {
        var output = await RunUnderNode(
            """
            public struct Cell<T>
            {
                public T Value;
                public Cell(T value) { Value = value; }
                public bool Is(object o) => o is T;
                public static int Peek() => Holder.Count;
            }

            public class Holder
            {
                public static Cell<int> Field;
                public static int Count = 1;
            }

            public static class Probe
            {
                public static string Run()
                {
                    var count = Cell<int>.Peek();
                    Holder.Field = new Cell<int>(1);

                    return $"{count}|{Holder.Field.Is(1)}";
                }
            }
            """
        );

        await Assert.That(output).IsEqualTo("1|True");
    }

    /// <summary>A static or module field is built as before the specialization.</summary>
    [Test]
    public async Task StaticAndModuleStructFields_AreBuiltPureAndWithoutArguments()
    {
        var files = TranspileHelper.Transpile(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            public struct Cell<T>
            {
                public int Size;
                public bool Is(object o) => o is T;
            }

            public class Holder
            {
                public static Cell<int> Field;
            }

            [ExportedAsModule]
            public static class Variables
            {
                public static Cell<int> Variable;
            }
            """
        );

        await Assert.That(files["holder.ts"]).Contains("/* @__PURE__ */ new Cell<number>()");
        await Assert.That(files["variables.ts"]).Contains("/* @__PURE__ */ new Cell<number>()");
    }

    private static Task<string> RunUnderNode(string source) =>
        BunTestRunner.RunUnderNode(
            TranspileHelper.Transpile(
                "using Metano.Annotations;\n[assembly: TranspileAssembly]\n" + source
            ),
            "import { Probe } from './probe.ts';\nconsole.log(Probe.run());"
        );
}
