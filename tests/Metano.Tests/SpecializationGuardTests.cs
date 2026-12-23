using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// The narrow conditions of the specialization lowering (#724) that no program of the other
/// suites depends on: each test fails when its condition is dropped.
/// </summary>
public class SpecializationGuardTests
{
    /// <summary>
    /// The zero value of a field is read where the field is declared, whose enclosing symbol is
    /// the nested type itself, which holds no descriptor of its container's <c>T</c>.
    /// </summary>
    [Test]
    public async Task AFieldOfANestedType_DeclaredOverAContainerParameter_StaysOpen()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            public struct Plain<TValue>
            {
                public TValue Value;
                public bool Holds(object value) => value is TValue;
            }

            public sealed class Outer<T>
            {
                public bool Is(object value) => value is T;

                public sealed class Inner
                {
                    public Plain<T> Kept;
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Select(d => d.Code))
            .DoesNotContain(DiagnosticCodes.UnreifiableTypeParameter);


        await Assert.That(files["outer.ts"]).Contains("this.kept = new Plain<T>();");
    }

    [Test]
    public async Task ACastInAnInstanceMemberOfANestedType_IsReportedOnlyAsUnreifiable()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            public sealed class Outer<T>
            {
                public sealed class Inner
                {
                    public T Cast(object value) => (T)value;
                }
            }
            """
        );

        var codes = diagnostics.Select(d => d.Code).ToList();

        await Assert.That(codes).Contains(DiagnosticCodes.UnreifiableTypeParameter);
        await Assert.That(codes).DoesNotContain(DiagnosticCodes.UncheckedCast);
    }
}
