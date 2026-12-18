using System.Globalization;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The formatting and parsing side of spec 012's 64-bit BCL mappings
/// (FR-037, FR-038): an interpolation hole over a <c>long</c> or
/// <c>ulong</c> (and <c>nint</c> / <c>nuint</c>) with a format or an
/// alignment calls <c>formatInt64</c>, and <c>MS0066</c> warns, at the
/// source the core recorded, about a constant format or <c>NumberStyles</c>
/// the runtime does not implement.
/// The supported sets mirror <c>metano-runtime</c>'s <c>int64-format.ts</c>
/// and <c>int64-parsing.ts</c>.
/// <para>
/// TODO(#662): the core reports the other numbers' unsupported formats as
/// MS0001 (<see cref="TsFormatStrings"/>); unifying the two diagnostics drops
/// this report.
/// </para>
/// </summary>
internal static class Int64Formatting
{
    private const string Int64TypeName = "long";

    private const string UInt64TypeName = "ulong";

    private const string NativeIntTypeName = "nint";

    private const string NativeUIntTypeName = "nuint";

    /// <summary>The styles <c>int64-parsing.ts</c> implements.</summary>
    private static readonly HashSet<NumberStyles> SupportedNumberStyles =
    [
        NumberStyles.Integer,
        NumberStyles.HexNumber,
        NumberStyles.Integer | NumberStyles.AllowThousands,
        NumberStyles.Number,
    ];

    /// <summary>
    /// <c>formatInt64(value, format, alignment)</c> for a hole over a
    /// <c>long</c> or <c>ulong</c> (or their nullable forms) with a format or
    /// an alignment, reporting <c>MS0066</c> for an unsupported constant
    /// format; <c>null</c> for any other hole.
    /// </summary>
    public static TsExpression? TryFormatHole(IrInterpolationExpression hole, TsExpression value)
    {
        var formatsItself =
            hole.NumericKind is IrNumericKind.Int64 or IrNumericKind.UInt64 && hole.HasClause;

        if (!formatsItself)
            return null;

        ReportIfUnsupportedFormat(hole.FormatSpecifier, hole.Span);

        TsExpression format = hole.FormatSpecifier is { } specifier
            ? new TsStringLiteral(specifier)
            : new TsLiteral("null");

        TsExpression[] arguments = hole.Alignment is { } alignment
            ? [value, format, new TsLiteral(alignment.ToString(CultureInfo.InvariantCulture))]
            : [value, format];

        return Int64TsExpressions.RuntimeCall(Int64RuntimeHelpers.FormatInt64, arguments);
    }

    /// <summary>
    /// Reports <c>MS0066</c>, at the argument, for the constant format of a
    /// 64-bit <c>ToString(format)</c>, or the constant <c>NumberStyles</c> of an
    /// integer <c>Parse</c> / <c>TryParse</c>, that the runtime does not
    /// implement. The parsers of 32 bits or fewer (<c>number-parsing.ts</c>)
    /// share the 64-bit grammar (#668); their unsupported formats are the
    /// core's MS0001.
    /// </summary>
    public static void ReportUnsupportedFormatOrStyle(IrCallExpression call)
    {
        switch (call.ConstantTextOption)
        {
            case IrConstantFormatString option when IsSixtyFourBitMember(call.Origin):
                ReportIfUnsupportedFormat(option.Format, option.Span);
                break;
            case IrConstantNumberStyles option:
                ReportIfUnsupportedStyle(option, IntegerFamilyOf(call.Origin));
                break;
        }
    }

    private static bool IsSixtyFourBitMember(IrMemberOrigin? origin) =>
        origin?.DeclaringTypeFullName
            is Int64TypeName
                or UInt64TypeName
                or NativeIntTypeName
                or NativeUIntTypeName;

    private static string IntegerFamilyOf(IrMemberOrigin? origin) =>
        IsSixtyFourBitMember(origin) ? "64-bit integers" : "integers";

    private static void ReportIfUnsupportedFormat(string? format, IrSourceSpan? span)
    {
        if (format is null || !IsUnsupportedFormat(format))
            return;

        Report(
            $"Format '{format}' is not supported for 64-bit integers in TypeScript; the call "
                + "throws NotSupportedException at run time (spec 012 FR-037).",
            span
        );
    }

    /// <summary>
    /// A valid .NET format that <c>formatInt64</c> rejects, by the integer
    /// rule of <see cref="TsFormatStrings.FormatsInteger"/>. An invalid
    /// standard letter (<c>Q</c>) is not reported: .NET throws
    /// <c>FormatException</c> for it too.
    /// </summary>
    private static bool IsUnsupportedFormat(string format) =>
        !TsFormatStrings.FormatsInteger(format);

    private static void ReportIfUnsupportedStyle(IrConstantNumberStyles style, string integerFamily)
    {
        if (SupportedNumberStyles.Contains(style.Styles))
            return;

        Report(
            $"NumberStyles value {(int)style.Styles} is not supported for {integerFamily} in TypeScript; "
                + "the call throws NotSupportedException at run time (spec 012 FR-038).",
            style.Span
        );
    }

    private static void Report(string message, IrSourceSpan? span) =>
        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UnsupportedInt64Format,
                message,
                span is null ? null : IrSourceSpanLocations.ToLocation(span)
            )
        );
}
