using System.Reflection;
using Metano.Annotations;
using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// <c>nint</c> / <c>nuint</c> are <c>long</c> / <c>ulong</c> (spec 012 DECIDED-2), so the
/// <c>IntPtr</c> / <c>UIntPtr</c> members <c>long</c> / <c>ulong</c> map reuse their
/// templates (FR-005 as amended by #560): <c>Equals</c>, <c>CompareTo</c>,
/// <c>ToString</c>, <c>Parse</c> / <c>TryParse</c> and the <c>INumber</c> statics. Two
/// overloads that differ only between <c>nint</c> and <c>long</c> share one runtime test,
/// which <c>MS0063</c> reports.
/// </summary>
public class NativeIntegerBclMappingTests
{
    private const string MembersSource = """
        using System;
        using System.Globalization;

        [Transpile]
        public static class NativeMembers
        {
            public static bool Equal(nint a, nint b, nuint u, nuint v, object o) =>
                a.Equals(b) && u.Equals(v) && a.Equals(o) && u.Equals(o);

            public static int Compare(nint a, nint b, nuint u, nuint v) =>
                a.CompareTo(b) + u.CompareTo(v);

            public static string Text(nint a, nuint u) =>
                a.ToString("N0") + u.ToString("X", CultureInfo.InvariantCulture) + a.ToString(CultureInfo.InvariantCulture) + u.ToString(CultureInfo.InvariantCulture);

            public static nint Parse(string s) =>
                nint.Parse(s)
                + nint.Parse(s, NumberStyles.HexNumber)
                + nint.Parse(s, CultureInfo.InvariantCulture)
                + nint.Parse(s, NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.InvariantCulture);

            public static nuint UParse(string s) =>
                nuint.Parse(s)
                + nuint.Parse(s, NumberStyles.Number)
                + nuint.Parse(s, CultureInfo.InvariantCulture)
                + nuint.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

            public static nint TryParse(string s) =>
                (nint.TryParse(s, out var a) ? a : -1)
                + (nint.TryParse(s, CultureInfo.InvariantCulture, out var b) ? b : -1)
                + (nint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var c) ? c : -1);

            public static nuint UTryParse(string s) =>
                (nuint.TryParse(s, out var a) ? a : 0)
                + (nuint.TryParse(s, CultureInfo.InvariantCulture, out var b) ? b : 0)
                + (nuint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var c) ? c : 0);

            public static nint Statics(nint a, nint b) =>
                nint.Abs(a) + nint.Max(a, b) + nint.Min(a, b) + nint.Sign(a) + nint.DivRem(a, b).Quotient;

            public static nuint UStatics(nuint u, nuint v) =>
                nuint.Max(u, v) + nuint.Min(u, v) + (nuint)nuint.Sign(u) + nuint.DivRem(u, v).Remainder;
        }
        """;

    [Test]
    public async Task NativeIntegerMembers_ReuseTheSixtyFourBitTemplates()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(MembersSource);

        await TranspileHelper.AssertGolden("native-integer-members.ts", files["native-members.ts"]);

        await Assert.That(UnsupportedFeaturesExceptTheProvider(diagnostics)).IsEmpty();
    }

    [Test]
    public async Task NativeIntegerMembers_TypeCheckStrictly()
    {
        var (files, _) = TranspileHelper.TranspileWithDiagnostics(MembersSource);

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    /// <summary>
    /// <c>Convert</c> has no <c>IntPtr</c> / <c>UIntPtr</c> overloads: C# binds a native
    /// integer to the <c>long</c> / <c>ulong</c> one, whose mapping already applies.
    /// </summary>
    [Test]
    public async Task Convert_OfANativeInteger_BindsTheSixtyFourBitOverload()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public static class NativeConverts
            {
                public static int Narrow(nint a) => Convert.ToInt32(a);
                public static ulong Wide(nuint u) => Convert.ToUInt64(u);
                public static double Floating(nint a) => Convert.ToDouble(a);
            }
            """
        );

        var file = files["native-converts.ts"];

        await Assert.That(file).Contains("return Number(convertNarrow(a, \"Int32\"));");
        await Assert.That(file).Contains("static wide(u: bigint): bigint {\n    return u;");
        await Assert.That(file).Contains("return Number(a);");
        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
    }

    /// <summary>
    /// The constant <c>NumberStyles</c> of a native-integer parser folds and is checked
    /// against the 64-bit parser, as <c>long.Parse</c>'s is (FR-038).
    /// </summary>
    [Test]
    public async Task UnsupportedStyle_OnANativeIntegerParser_ReportsMS0066()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Globalization;

            [Transpile]
            public static class NativeStyles
            {
                public static nint Parse(string s) => nint.Parse(s, NumberStyles.AllowExponent);
            }
            """
        );

        var report = await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedInt64Format))
            .HasSingleItem();

        await Assert
            .That(report.Message)
            .StartsWith("NumberStyles value 128 is not supported for 64-bit integers");

        await Assert.That(files["native-styles.ts"]).Contains("return parseInt64(s, 128);");
    }

    /// <summary>
    /// <c>M(nint)</c> and <c>M(long)</c> (or <c>M(nuint)</c> and <c>M(ulong)</c>) lower to
    /// the same <c>bigint</c> runtime test, so the dispatcher keeps the first and
    /// <c>MS0063</c> names the one it leaves out; a C# call still binds its own fast path.
    /// </summary>
    [Test]
    [Arguments("nint", "long", "Int64", "IntPtr")]
    [Arguments("nuint", "ulong", "UInt64", "UIntPtr")]
    public async Task NativeAndSixtyFourBitOverloads_ReportTheSharedRuntimeTest(
        string native,
        string sixtyFourBit,
        string sixtyFourBitSuffix,
        string nativeSuffix
    )
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile]
            public class Overloads
            {
                public int M({{native}} a) => 1;
                public int M({{sixtyFourBit}} a) => 2;
                public int Call({{sixtyFourBit}} a) => M(a);
            }
            """
        );

        var report = await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.AmbiguousRuntimeDispatch))
            .HasSingleItem();

        await Assert
            .That(report.Message)
            .IsEqualTo(
                $"Overload 'Overloads.M({sixtyFourBit})' has the same runtime test as "
                    + $"'Overloads.M({native})' in the TypeScript dispatcher 'm', which "
                    + "therefore leaves it out. C# call sites bind to it directly; hand-written "
                    + $"TypeScript must call 'm{sixtyFourBitSuffix}'."
                    + ShadowedDispatchOverloadTests.PinRemedy
            );

        var file = files["overloads.ts"];

        await Assert.That(file).Contains($"return this.m{nativeSuffix}(a);");
        await Assert.That(file).Contains($"return this.m{sixtyFourBitSuffix}(a);");
    }

    /// <summary>The same collision in a module-function group is reported too.</summary>
    [Test]
    public async Task NativeAndSixtyFourBitModuleFunctions_ReportTheSharedRuntimeTest()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile, ExportedAsModule]
            public static class Functions
            {
                public static int M(long a) => 1;
                public static int M(nint a) => 2;
            }
            """
        );

        var report = await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.AmbiguousRuntimeDispatch))
            .HasSingleItem();

        await Assert
            .That(report.Message)
            .StartsWith(
                "Overload 'Functions.M(nint)' has the same runtime test as 'Functions.M(long)'"
            );
    }

    /// <summary>
    /// A member with no <c>long</c> / <c>ulong</c> template to reuse stays unmapped (FR-005):
    /// one <c>MS0001</c> names it, at each call. <c>ToPointer</c> is listed too, but needs an
    /// <c>unsafe</c> context this fixture does not enable.
    /// </summary>
    [Test]
    [Arguments("nint", "ToInt32")]
    [Arguments("nint", "ToInt64")]
    [Arguments("nuint", "ToUInt32")]
    [Arguments("nuint", "ToUInt64")]
    [Arguments("System.IntPtr", "ToInt32")]
    public async Task MemberWithoutASixtyFourBitTemplate_ReportsMS0001(string type, string member)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile]
            public static class NativeUnmapped
            {
                public static object Narrow({{type}} value) => value.{{member}}();
            }
            """
        );

        var report = await Assert.That(UnsupportedFeatures(diagnostics)).HasSingleItem();

        await Assert
            .That(report.Message)
            .Contains($".{member}' is not supported: nint and nuint are modeled as long and ulong");
    }

    /// <summary>
    /// Every declarative mapping of a <c>long</c> / <c>ulong</c> member has a
    /// <c>nint</c> / <c>nuint</c> twin with the same template (FR-005): a new <c>long</c>
    /// mapping without its twin fails here instead of leaving the native integer unmapped.
    /// </summary>
    [Test]
    public async Task EverySixtyFourBitMemberMapping_HasANativeIntegerTwin()
    {
        var mappings =
            typeof(MapMethodAttribute).Assembly.GetCustomAttributes<MapMethodAttribute>();

        var nativeShapes = mappings
            .Where(mapping => NativeIntegerOf(mapping.DeclaringType) is null)
            .Select(ShapeOf)
            .ToHashSet();

        var missingTwins = mappings
            .Where(mapping => NativeIntegerOf(mapping.DeclaringType) is not null)
            .Select(mapping => ShapeOf(mapping, NativeIntegerOf))
            .Where(shape => !nativeShapes.Contains(shape))
            .ToList();

        await Assert.That(missingTwins).IsEmpty();
    }

    /// <summary>
    /// The <c>MS0001</c> reports other than the provider argument's
    /// (<c>CultureInfo.InvariantCulture</c>), which is dropped unevaluated but still reported.
    /// </summary>
    private static List<MetanoDiagnostic> UnsupportedFeaturesExceptTheProvider(
        IEnumerable<MetanoDiagnostic> diagnostics
    ) =>
        UnsupportedFeatures(diagnostics)
            .Where(d => !d.Message.Contains("CultureInfo", StringComparison.Ordinal))
            .ToList();

    /// <summary>The native twin of <c>long</c> / <c>ulong</c>; <c>null</c> for any other type.</summary>
    private static Type? NativeIntegerOf(Type type) =>
        type == typeof(long) ? typeof(nint)
        : type == typeof(ulong) ? typeof(nuint)
        : null;

    private static string ShapeOf(MapMethodAttribute mapping) => ShapeOf(mapping, _ => null);

    /// <summary>
    /// A mapping's selector and template as text, with each type <paramref name="twin"/>
    /// answers replaced by its twin.
    /// </summary>
    private static string ShapeOf(MapMethodAttribute mapping, Func<Type, Type?> twin)
    {
        var parameters = mapping.WhenParameterTypes?.Select(type => (twin(type) ?? type).Name);

        return string.Join(
            "|",
            (twin(mapping.DeclaringType) ?? mapping.DeclaringType).Name,
            mapping.CSharpMethod,
            string.Join(",", parameters ?? []),
            mapping.WhenArgCount,
            mapping.JsTemplate,
            mapping.RuntimeImports
        );
    }

    private static List<MetanoDiagnostic> UnsupportedFeatures(
        IEnumerable<MetanoDiagnostic> diagnostics
    ) => diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature).ToList();
}
