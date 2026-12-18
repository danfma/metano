using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// The <c>TimeSpan</c> totals and multi-unit factories, the <c>DateTimeOffset</c> reads,
/// the <c>Math</c> constants, the <c>Convert</c> conversions from a string and the
/// <c>Temporal</c> import of value-only uses (baseline FR-054, #686). Their values are
/// checked against .NET by the <c>TimeConvertMathProbes</c> conformance rows.
/// </summary>
public class TimeConvertMathMappingTests
{
    private const string PolyfillImport = "import { Temporal } from \"@js-temporal/polyfill\";";

    [Test]
    public async Task TimeSpanTotals_LowerToTickDivisions()
    {
        var (output, diagnostics) = Transpile(
            """
            public static double Days(TimeSpan t) => t.TotalDays;
            public static double Hours(TimeSpan t) => t.TotalHours;
            public static double Minutes(TimeSpan t) => t.TotalMinutes;
            public static double Seconds(TimeSpan t) => t.TotalSeconds;
            public static double Milliseconds(TimeSpan t) => t.TotalMilliseconds;
            public static double Microseconds(TimeSpan t) => t.TotalMicroseconds;
            public static double Nanoseconds(TimeSpan t) => t.TotalNanoseconds;
            """
        );

        await Assert.That(output).Contains("(Number(durationTicks(t)) / 864_000_000_000)");
        await Assert.That(output).Contains("(Number(durationTicks(t)) / 36_000_000_000)");
        await Assert.That(output).Contains("(Number(durationTicks(t)) / 600_000_000)");
        await Assert.That(output).Contains("(Number(durationTicks(t)) / 10_000_000)");
        await Assert.That(output).Contains("return timeSpanTotalMilliseconds(t);");
        await Assert.That(output).Contains("(Number(durationTicks(t)) / 10)");
        await Assert.That(output).Contains("(Number(durationTicks(t)) * 100)");
        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    public async Task TimeSpanMultiUnitFactories_LowerToTheComponentSumHelper()
    {
        var (output, diagnostics) = Transpile(
            """
            public static TimeSpan DaysHours() => TimeSpan.FromDays(1, 2);
            public static TimeSpan DaysToMicroseconds() => TimeSpan.FromDays(1, 2, 3, 4, 5, 6);
            public static TimeSpan HoursMinutes() => TimeSpan.FromHours(2, 30);
            public static TimeSpan MinutesSeconds() => TimeSpan.FromMinutes(1, 30);
            public static TimeSpan SecondsToMicroseconds() => TimeSpan.FromSeconds(1, 500, 7);
            public static TimeSpan MillisecondsMicroseconds() => TimeSpan.FromMilliseconds(1, 500);
            public static TimeSpan Named() => TimeSpan.FromSeconds(seconds: 1, microseconds: 5);
            """
        );

        await Assert.That(output).Contains("return timeSpanFromParts(1, 2, 0, 0);");
        await Assert.That(output).Contains("return timeSpanFromParts(1, 2, 3n, 4n, 5n, 6n);");
        await Assert.That(output).Contains("return timeSpanFromParts(0, 2, 30n, 0);");
        await Assert.That(output).Contains("return timeSpanFromParts(0, 0, 1n, 30n);");
        await Assert.That(output).Contains("return timeSpanFromParts(0, 0, 0, 1n, 500n, 7n);");
        await Assert.That(output).Contains("return timeSpanFromParts(0, 0, 0, 0, 1n, 500n);");
        await Assert.That(output).Contains("return timeSpanFromParts(0, 0, 0, 1n, 0n, 5n);");
        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    public async Task DateTimeOffsetReads_LowerToTheOffsetHelpers()
    {
        var (output, diagnostics) = Transpile(
            """
            public static long Seconds(DateTimeOffset o) => o.ToUnixTimeSeconds();
            public static long Milliseconds(DateTimeOffset o) => o.ToUnixTimeMilliseconds();
            public static TimeSpan Offset(DateTimeOffset o) => o.Offset;
            public static DateTime Utc(DateTimeOffset o) => o.UtcDateTime;
            """
        );

        await Assert.That(output).Contains("return dateTimeOffsetUnixSeconds(o);");
        await Assert.That(output).Contains("return dateTimeOffsetUnixMilliseconds(o);");
        await Assert.That(output).Contains("return dateTimeOffsetUtcOffset(o);");
        await Assert.That(output).Contains("return o.withTimeZone(\"UTC\").toPlainDateTime();");
        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    public async Task MathConstants_LowerToTheJavaScriptConstants()
    {
        var (output, diagnostics) = Transpile(
            """
            public static double Pi() => Math.PI;
            public static double E() => Math.E;
            public static double Tau() => Math.Tau;
            """
        );

        await Assert.That(output).Contains("return Math.PI;");
        await Assert.That(output).Contains("return Math.E;");
        await Assert.That(output).Contains("return (2 * Math.PI);");
        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    [Arguments("sbyte", "ToSByte", "convertStringToSByte")]
    [Arguments("byte", "ToByte", "convertStringToByte")]
    [Arguments("short", "ToInt16", "convertStringToInt16")]
    [Arguments("ushort", "ToUInt16", "convertStringToUInt16")]
    [Arguments("int", "ToInt32", "convertStringToInt32")]
    [Arguments("uint", "ToUInt32", "convertStringToUInt32")]
    [Arguments("float", "ToSingle", "convertStringToSingle")]
    [Arguments("double", "ToDouble", "convertStringToDouble")]
    [Arguments("bool", "ToBoolean", "convertStringToBoolean")]
    public async Task ConvertFromString_LowersToTheNullTolerantParser(
        string type,
        string method,
        string helper
    )
    {
        var (output, diagnostics) = Transpile(
            $$"""
            public static {{type}} Read(string s) => Convert.{{method}}(s);
            """
        );

        await Assert.That(output).Contains($"return {helper}(s);");
        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    [Arguments("sbyte", "ToSByte", "convertStringToSByte")]
    [Arguments("byte", "ToByte", "convertStringToByte")]
    [Arguments("short", "ToInt16", "convertStringToInt16")]
    [Arguments("ushort", "ToUInt16", "convertStringToUInt16")]
    [Arguments("int", "ToInt32", "convertStringToInt32")]
    [Arguments("uint", "ToUInt32", "convertStringToUInt32")]
    [Arguments("bool", "ToBoolean", "convertStringToBoolean")]
    public async Task ConvertIntegerOrBooleanWithProvider_DropsTheProvider(
        string type,
        string method,
        string helper
    )
    {
        var (output, diagnostics) = Transpile(
            $$"""
            public static {{type}} Read(string s, IFormatProvider provider) =>
                Convert.{{method}}(s, provider);
            """
        );

        await Assert.That(output).Contains($"return {helper}(s);");
        await Assert.That(diagnostics).IsEmpty();
    }

    // The culture changes how a fraction reads ("1,5" is 1.5 in de-DE), so the
    // invariant parser must not answer for these overloads.
    [Test]
    [Arguments("float", "ToSingle", "convertStringToSingle")]
    [Arguments("double", "ToDouble", "convertStringToDouble")]
    public async Task ConvertFloatingPointWithProvider_StaysUnmapped(
        string type,
        string method,
        string helper
    )
    {
        var (output, diagnostics) = Transpile(
            $$"""
            public static {{type}} Read(string s, IFormatProvider provider) =>
                Convert.{{method}}(s, provider);
            """
        );

        await Assert.That(output).DoesNotContain(helper);
        await Assert
            .That(diagnostics.Select(d => d.Code))
            .Contains(DiagnosticCodes.UnsupportedFeature);
    }

    // No signature spells a Temporal type, so only the emitted value names the polyfill.
    [Test]
    [Arguments(
        """
            public static bool Earlier()
            {
                var a = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
                var b = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
                return a < b;
            }
            """
    )]
    [Arguments(
        """
            public static double Now() => DateTimeOffset.UtcNow.Offset.TotalMinutes;
            """
    )]
    public async Task TemporalValueWithoutATemporalSignature_ImportsThePolyfill(string members)
    {
        var (output, _) = Transpile(members);

        await Assert.That(output).Contains(PolyfillImport);
    }

    [Test]
    public async Task TemporalValueBesideATemporalSignature_ImportsThePolyfillOnce()
    {
        var (output, _) = Transpile(
            """
            public static bool IsPast(DateTimeOffset at) => at < DateTimeOffset.UtcNow;
            """
        );

        await Assert.That(CountOf(output, PolyfillImport)).IsEqualTo(1);
    }

    // The user's binding of the name keeps it: the polyfill must not replace it.
    [Test]
    public async Task ImportedTypeNamedTemporal_KeepsItsOwnModule()
    {
        var files = TranspileHelper.Transpile(
            """
            [Import(name: "Temporal", from: "host-clock")]
            public static class Temporal
            {
                public static int Ticks() => throw new System.NotSupportedException();
            }

            [Transpile]
            public static class Clock
            {
                public static int Read() => Temporal.Ticks();
            }
            """
        );

        await Assert.That(files["clock.ts"]).Contains("from \"host-clock\";");
        await Assert.That(files["clock.ts"]).DoesNotContain("@js-temporal/polyfill");
    }

    // A mapping template means the polyfill, which cannot share a module with the
    // user's binding of the name: two `Temporal` imports would not load.
    [Test]
    [Arguments("""[Import(name: "Temporal", from: "host-clock")]""")]
    [Arguments("[Transpile]")]
    public async Task PolyfillTemplateBesideAUserTemporal_ReportsTheNameClash(string binding)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System;

            {{binding}}
            public static class Temporal
            {
                public static int Ticks() => 1;
            }

            [Transpile]
            public static class Clock
            {
                public static int Read() => Temporal.Ticks();

                public static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            }
            """
        );

        await Assert
            .That(diagnostics.Select(d => d.Code))
            .Contains(DiagnosticCodes.ImportedNameClash);
        await Assert.That(files["clock.ts"]).DoesNotContain("@js-temporal/polyfill");
    }

    [Test]
    public async Task PolyfillTemplateInTheTemporalTypeItself_ReportsTheNameClash()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;

            [Transpile]
            public static class Temporal
            {
                public static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            }
            """
        );

        await Assert
            .That(diagnostics.Select(d => d.Code))
            .Contains(DiagnosticCodes.ImportedNameClash);
        await Assert.That(files["temporal.ts"]).DoesNotContain("@js-temporal/polyfill");
    }

    // The clash is decided per module: a `Temporal` another file binds is no obstacle.
    [Test]
    [Arguments("""[Import(name: "Temporal", from: "host-clock")]""")]
    [Arguments("[Transpile]")]
    public async Task PolyfillTemplateApartFromAUserTemporal_ImportsThePolyfill(string binding)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System;

            {{binding}}
            public static class Temporal
            {
                public static int Ticks() => 1;
            }

            [Transpile]
            public static class Reader
            {
                public static int Read() => Temporal.Ticks();
            }

            [Transpile]
            public static class Clock
            {
                public static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            }
            """
        );

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(files["clock.ts"]).Contains(PolyfillImport);
        await Assert.That(files["reader.ts"]).Contains("import { Temporal }");
        await Assert.That(files["reader.ts"]).DoesNotContain("@js-temporal/polyfill");
    }

    [Test]
    public async Task ProjectTypeNamedTemporal_KeepsItsOwnImport()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public static class Temporal
            {
                public static int Ticks() => 1;
            }

            [Transpile]
            public static class Clock
            {
                public static int Read() => Temporal.Ticks();
            }
            """
        );

        await Assert.That(files["clock.ts"]).Contains("import { Temporal }");
        await Assert.That(files["clock.ts"]).DoesNotContain("@js-temporal/polyfill");
    }

    private static (string Output, IReadOnlyList<MetanoDiagnostic> Diagnostics) Transpile(
        string members
    )
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System;
            using System.Globalization;

            [Transpile]
            public static class Members
            {
            {{members}}
            }
            """
        );

        return (files["members.ts"], diagnostics);
    }

    private static int CountOf(string text, string fragment) => text.Split(fragment).Length - 1;
}
