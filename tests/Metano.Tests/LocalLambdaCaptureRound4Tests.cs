namespace Metano.Tests;

public class LocalLambdaCaptureRound4Tests
{
    [Test]
    public async Task ExpressionLambdaProperty_LocalKeepsLexicalThis()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile] public class Counter
            {
                public int Count = 7;
                public System.Func<System.Func<int>> F => () => () => { int L() => Count; return L(); };
            }
            """
        );

        await Assert
            .That(files["counter.ts"])
            .Contains("const l = (): number => {\n        return this.count;\n      };");
    }
}
