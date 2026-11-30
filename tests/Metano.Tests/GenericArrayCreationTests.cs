using Metano.Compiler.Diagnostics;
using Metano.Tests.TreeShaking;

namespace Metano.Tests;

/// <summary>Spec 012 FR-004/036: sized and initialized generic arrays (#840).</summary>
public class GenericArrayCreationTests
{
    [Test]
    public async Task ReferenceArrays_AreExplicitlyTypedAndFilledWithNull()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public static class Arrays
            {
                public static T[] References<T>(int n) where T : class => new T[n];
                public static T[] NullableReferences<T>(int n) where T : class? => new T[n];
            }
            """
        );

        await Assert
            .That(files["arrays.ts"])
            .Contains("new Array<T>(arrayLength(n)).fill(null as unknown as T)");

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }

    [Test]
    public async Task ReifiedDefaults_UseTheExistingDescriptorWithoutClosures()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public static class Arrays
            {
                public static T[] Reified<T>(int n)
                {
                    var name = typeof(T).Name;
                    return new T[n];
                }
                public static T[] Values<T>(int n) where T : struct
                {
                    var name = typeof(T).Name;
                    return new T[n];
                }
            }
            [Transpile]
            public class Slots<T>
            {
                public Slots() { }
                public string Kind() => typeof(T).Name;
                public T[] Make(int n) => new T[n];
            }
            """
        );

        await Assert
            .That(files["arrays.ts"])
            .Contains("arrayWithDefaults<T>(arrayLength(n), T$type)");

        await Assert
            .That(files["slots.ts"])
            .Contains("arrayWithDefaults<T>(arrayLength(n), this.$typeArguments$Slots[0])");

        await Assert.That(files["arrays.ts"]).DoesNotContain("Array.from");

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }

    [Test]
    public async Task InitializersAndJaggedInitializers_KeepTheirValues()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public static class Arrays
            {
                public static T[] Values<T>(T a, T b) => new T[] { a, b };
                public static T[][] Jagged<T>(T a, T b) => new T[][] { new T[] { a }, new T[] { b } };
            }
            """
        );

        await Assert.That(files["arrays.ts"]).Contains("return [a, b];");
        await Assert.That(files["arrays.ts"]).Contains("return [\n      [a],\n      [b],\n    ];");

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }

    [Test]
    [Arguments("")]
    [Arguments("where T : notnull")]
    [Arguments("where T : struct")]
    [Arguments("where T : unmanaged")]
    public async Task WithoutAReifiedDefault_ReportsUnsupported(string constraint)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile]
            public static class Arrays
            {
                public static T[] Values<T>(int n) {{constraint}} => new T[n];
            }
            """
        );

        await Assert
            .That(diagnostics.Count(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEqualTo(1);
    }

    [Test]
    [Arguments("T[,]", "new T[1, 2]")]
    [Arguments("T[,]", "new T[1, 2] { { a, a } }")]
    [Arguments("T[][]", "new T[2][]")]
    public async Task UnsupportedRanks_ReportInsteadOfFlattening(string returnType, string creation)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile]
            public static class Arrays
            {
                public static {{returnType}} Values<T>(T a) where T : class => {{creation}};
            }
            """
        );

        await Assert
            .That(diagnostics.Count(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEqualTo(1);
    }
}
