namespace Metano.Tests;

/// <summary>Runs unchanged on origin/main to establish A3's pre-wave dispatcher shape.</summary>
public class ReviewRound3StaticInheritanceTests
{
    [Test]
    public async Task A3_StaticOnlyGroup_InheritsTheStaticDispatcher()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public class Parent
            {
                public static string Run(int x) => "int";
                public static string Run(string x) => "string";
            }
            [Transpile]
            public class Child : Parent
            {
                public static string Run(bool b) => "bool";
            }
            [Transpile]
            public static class Calls
            {
                public static string Call() => Child.Run(1) + Child.Run("x") + Child.Run(true);
            }
            """
        );

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(files["child.ts"]).Contains("static override run(");
        await Assert.That(files["child.ts"]).Contains("super.run(");

        var (code, output) = await TreeShaking.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(code).IsEqualTo(0);
    }
}
