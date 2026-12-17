using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Tests.IR;

/// <summary>
/// The contract every target reads off a receiver variable (#598):
/// <see cref="IrIdentifier.ReceiverRead"/> says where C# reads it relative to
/// the arguments that can assign it.
/// </summary>
public class IrReceiverReadTests
{
    private const string Members = """
        public class Engine
        {
            public int Single(int f, int d) => f + d;
        }

        public struct Gauge
        {
            public int Single(int f, int d) => f + d;
        }

        static int Id(object value) => 1;
        """;

    [Test]
    [Arguments("Engine t, Engine o", "t.Single(Id(t = o), 1)", IrReceiverRead.BeforeRebinding)]
    [Arguments("Gauge t, Gauge o", "t.Single(Id(t = o), 1)", IrReceiverRead.AfterRebinding)]
    [Arguments("Engine t, Engine o", "t.Single(Id(o), 1)", IrReceiverRead.Anywhere)]
    [Arguments("Engine t, Engine o", "t.Single(Id(o = t), 1)", IrReceiverRead.Anywhere)]
    public async Task DirectAssignment_DecidesTheReceiverRead(
        string parameters,
        string call,
        IrReceiverRead expected
    )
    {
        var method = $"int Run({parameters}) => {call};";

        await Assert.That(ReceiverOf(method).ReceiverRead).IsEqualTo(expected);
    }

    [Test]
    [Arguments("System.Action swap = () => t = o;")]
    [Arguments("void swap() => t = o;")]
    public async Task AssignmentByAFunction_CountsWhenAnArgumentRunsCode(string function)
    {
        var running = $$"""
            int Run(Engine t, Engine o)
            {
                {{function}}
                return t.Single(Id(swap), 1);
            }
            """;

        var constant = $$"""
            int Run(Engine t, Engine o)
            {
                {{function}}
                return t.Single(2, 1);
            }
            """;

        await Assert
            .That(ReceiverOf(running).ReceiverRead)
            .IsEqualTo(IrReceiverRead.BeforeRebinding);

        await Assert.That(ReceiverOf(constant).ReceiverRead).IsEqualTo(IrReceiverRead.Anywhere);
    }

    /// <summary>The variable the returned call of <c>Run</c> is made on.</summary>
    private static IrIdentifier ReceiverOf(string method)
    {
        var csharp = $$"""
            public class T
            {
                {{Members}}
                {{method}}
            }
            """;

        var compilation = IrTestHelper.Compile(csharp);
        var tree = compilation.SyntaxTrees.First();
        var model = compilation.GetSemanticModel(tree);

        var target = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Last();
        var extractor = new IrStatementExtractor(model, IrExtractionContext.Empty);
        var body = extractor.ExtractBody(target.Body, target.ExpressionBody, isVoid: false);
        var returned = body.Statements.OfType<IrReturnStatement>().Single();

        var call = (IrCallExpression)returned.Value!;

        return (IrIdentifier)((IrMemberAccess)call.Target).Target;
    }
}
