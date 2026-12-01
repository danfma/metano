using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class StaticallySatisfiedPatternTests
{
    [Test]
    public async Task DelegatePropertyPatterns_BindWithoutRuntimeTests()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            [Transpile] public class Probe
            {
                public static bool Run(Action? action)
                {
                    if (action is { } bound) { bound(); return true; }
                    return action is not null;
                }
                public static bool Typed(Action? action) => action is Action { };
                public static bool Bound(Action? action)
                {
                    if (action is Action bound) { bound(); return true; }
                    return false;
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnanswerableRuntimeTypeTest))
            .IsEmpty();

        await Assert.That(files["probe.ts"]).Contains("action != null");
        await Assert.That(files["probe.ts"]).Contains("bound = action");
        await Assert.That(files["probe.ts"]).DoesNotContain("DelegateTypeTest");
    }

    [Test]
    public async Task RealDelegateNarrowing_StillReportsMs0045()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            [Transpile] public class Probe
            {
                public static bool Run(object value) => value is Action { };
            }
            """
        );

        await Assert
            .That(diagnostics.Any(d => d.Code == DiagnosticCodes.UnanswerableRuntimeTypeTest))
            .IsTrue();
    }

    [Test]
    public async Task SatisfiedBasePattern_KeepsNullGuardDespiteFlowState()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile] public class Parent { public int Value; }
            [Transpile] public class Child : Parent { }
            [Transpile] public class Probe
            {
                public static bool Run(Child child) => child is Parent { Value: 1 };
            }
            """
        );

        await Assert.That(files["probe.ts"]).Contains("child != null && child.value === 1");
        await Assert.That(files["probe.ts"]).DoesNotContain("instanceof");
    }
}
