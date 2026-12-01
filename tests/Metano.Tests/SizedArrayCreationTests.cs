using Metano.Tests.TreeShaking;

namespace Metano.Tests;

/// <summary>
/// <c>new T[n]</c> fills every slot with the element type's default, so the
/// TypeScript array is typed as its element and filled with a value of that
/// type; a generic element can instead use its reified default (#840).
/// </summary>
public class SizedArrayCreationTests
{
    private const string Source = """
        [Transpile]
        public enum Rank : long { First = 1 }

        [Transpile]
        public enum Level { Low, High }

        [Transpile]
        public class Arrays
        {
            public decimal[] Decimals(int n) => new decimal[n];
            public Rank[] Ranks() => new Rank[2];
            public Level[] Levels() => new Level[2];
            public T[] References<T>(int n) where T : class => new T[n];
        }
        """;

    [Test]
    public async Task DecimalElements_AreTypedAsDecimal()
    {
        var arrays = TranspileHelper.Transpile(Source)["arrays.ts"];

        await Assert
            .That(arrays)
            .Contains("return new Array<Decimal>(arrayLength(n)).fill(new Decimal(\"0\"));");
    }

    [Test]
    public async Task EnumWithoutAZeroMember_FillsATypedZero()
    {
        var arrays = TranspileHelper.Transpile(Source)["arrays.ts"];

        // `Rank : long` holds `bigint`s, so its zero is `0n` (#701).
        await Assert.That(arrays).Contains("return new Array<Rank>(2).fill(0n as Rank);");
        await Assert.That(arrays).Contains("return new Array<Level>(2).fill(Level.Low);");
    }

    [Test]
    public async Task ReferenceTypeParameterElements_FillNull()
    {
        var arrays = TranspileHelper.Transpile(Source)["arrays.ts"];

        await Assert
            .That(arrays)
            .Contains("return new Array<T>(arrayLength(n)).fill(null as unknown as T);");
    }

    /// <summary>
    /// A length the compiler folds to a non-negative constant cannot fail
    /// .NET's check, so it skips the runtime's <c>arrayLength</c> even when
    /// written as a named constant.
    /// </summary>
    [Test]
    public async Task ConstantLength_SkipsTheLengthCheck()
    {
        var arrays = TranspileHelper.Transpile(
            """
            [Transpile]
            public class Arrays
            {
                private const int Size = 3;

                public int[] Named() => new int[Size];

                public int[] Folded() => new int[Size * 2];
            }
            """
        )["arrays.ts"];

        await Assert.That(arrays).DoesNotContain("arrayLength");
        await Assert.That(arrays).Contains("return new Array<number>(Arrays.size).fill(0);");
    }

    /// <summary>
    /// <c>default(T)</c> is <c>0</c> for <c>T = int</c> and <c>null</c> for a
    /// class, so an unconstrained (or <c>struct</c>) type-parameter element
    /// reifies its own default rather than sharing one assumed value (#840).
    /// </summary>
    [Test]
    [Arguments("")]
    [Arguments("where T : struct")]
    public async Task ValueOrUnconstrainedTypeParameterElements_ReifyDefaults(string constraint)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile]
            public class Arrays
            {
                public T[] Slots<T>(int n) {{constraint}} => new T[n];
            }
            """
        );

        await Assert.That(diagnostics).IsEmpty();

        await Assert
            .That(files["arrays.ts"])
            .Contains("arrayWithDefaults<T>(arrayLength(n), T$type)");

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }
}
