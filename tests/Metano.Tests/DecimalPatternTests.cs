namespace Metano.Tests;

/// <summary>
/// Constant and relational patterns over <c>decimal</c> compare by value
/// (#875): a <c>Decimal</c> is a runtime object, so <c>===</c> compares
/// references and <c>&lt;</c> compares its text. They call the value's
/// <c>eq</c> / <c>lt</c> / <c>lte</c> / <c>gt</c> / <c>gte</c> method, guarded against
/// <c>null</c> and non-<c>decimal</c> inputs. The conformance rows of
/// <c>DecimalPatternProbes</c> check the results against .NET.
/// </summary>
public class DecimalPatternTests
{
    [Test]
    public async Task ConstantPattern_ComparesByValue()
    {
        var output = TranspilePrices(
            """
            public static bool Zero(decimal v) => v is 0m;
            public static bool NotZero(decimal v) => v is not 0m;
            """
        );

        await Assert.That(output).Contains("return v.eq(new Decimal(\"0\"));");
        await Assert.That(output).Contains("return !v.eq(new Decimal(\"0\"));");
        await Assert.That(output).DoesNotContain("v === new Decimal(\"0\")");
    }

    [Test]
    public async Task RelationalPatterns_CallTheComparisonMethods()
    {
        var output = TranspilePrices(
            """
            public static bool Outside(decimal v) => v is < 0m or > 100m;
            public static bool Inside(decimal v) => v is >= 1m and <= 9m;
            """
        );

        await Assert
            .That(output)
            .Contains("return v.lt(new Decimal(\"0\")) || v.gt(new Decimal(\"100\"));");
        await Assert
            .That(output)
            .Contains("return v.gte(new Decimal(\"1\")) && v.lte(new Decimal(\"9\"));");
    }

    [Test]
    public async Task SwitchExpressionArms_CompareByValue()
    {
        var output = TranspilePrices(
            """
            public static string Kind(decimal v) => v switch { 0m => "zero", > 100m => "big", _ => "ok" };
            """
        );

        await Assert.That(output).Contains("v.eq(new Decimal(\"0\")) ? \"zero\"");
        await Assert.That(output).Contains("v.gt(new Decimal(\"100\")) ? \"big\"");
    }

    [Test]
    public async Task ConstantOnlySwitchStatement_UsesBooleanCaseTests()
    {
        var output = TranspilePrices(
            """
            public static int Code(decimal v)
            {
                switch (v)
                {
                    case 0m:
                        return 0;
                    case 1m:
                        return 1;
                    default:
                        return -1;
                }
            }
            """
        );

        await Assert.That(output).Contains("switch (true)");
        await Assert.That(output).Contains("case v.eq(new Decimal(\"0\")):");
        await Assert.That(output).DoesNotContain("case new Decimal(\"0\"):");
    }

    [Test]
    public async Task NullableInput_GuardsTheComparison()
    {
        var output = TranspilePrices(
            """
            public static bool Zero(decimal? v) => v is 0m;
            public static bool Big(decimal? v) => v is > 100m;
            """
        );

        await Assert.That(output).Contains("return v != null && v.eq(new Decimal(\"0\"));");
        await Assert.That(output).Contains("return v != null && v.gt(new Decimal(\"100\"));");
    }

    [Test]
    public async Task ObjectInput_TestsForDecimalFirst()
    {
        var output = TranspilePrices(
            """
            public static bool Zero(object o) => o is 0m;
            public static int Code(object o)
            {
                switch (o)
                {
                    case 0m:
                        return 0;
                    default:
                        return -1;
                }
            }
            """
        );

        await Assert.That(output).Contains("return isDecimal(o) && o.eq(new Decimal(\"0\"));");
        await Assert.That(output).Contains("case isDecimal(o) && o.eq(new Decimal(\"0\")):");
    }

    [Test]
    public async Task NamedConstant_ComparesByValue()
    {
        var output = TranspilePrices(
            """
            public const decimal Limit = 100m;
            public static bool AtLimit(decimal v) => v is Limit;
            public static bool ObjectAtLimit(object o) => o is Limit;
            """
        );

        await Assert.That(output).Contains("return v.eq(");
        await Assert.That(output).Contains("return isDecimal(o) && o.eq(");
        await Assert.That(output).DoesNotContain("v === ");
    }

    [Test]
    public async Task StructConstrainedTypeParameter_TestsForDecimalFirst()
    {
        var output = TranspilePrices(
            """
            public static bool Zero<T>(T t) where T : struct => t is 0m;
            public static bool Big<T>(T t) where T : struct => t is > 100m;
            """
        );

        await Assert.That(output).Contains("return isDecimal(t) && t.eq(new Decimal(\"0\"));");
        await Assert.That(output).Contains("return isDecimal(t) && t.gt(new Decimal(\"100\"));");
    }

    [Test]
    public async Task Dart_KeepsTheNativeComparison()
    {
        var (files, _) = DartTranspileHelper.Transpile(
            """
            [Transpile]
            public static class Prices
            {
                public static bool Zero(decimal? v) => v is 0m;
            }
            """
        );

        var dart = files["prices.dart"];

        await Assert.That(dart).DoesNotContain(".eq(");
        await Assert.That(dart).DoesNotContain("Decimal()");
    }

    [Test]
    public async Task NonDecimalPatterns_KeepTheNativeOperators()
    {
        var output = TranspilePrices(
            """
            public static bool Small(int v) => v is > 0 and < 10;
            public static bool Zero(double v) => v is 0.0;
            """
        );

        await Assert.That(output).Contains("return v > 0 && v < 10;");
        await Assert.That(output).Contains("return v === 0;");
    }

    private static string TranspilePrices(string members) =>
        TranspileHelper.Transpile(
            $$"""
            [Transpile]
            public static class Prices
            {
            {{members}}
            }
            """
        )["prices.ts"];
}
