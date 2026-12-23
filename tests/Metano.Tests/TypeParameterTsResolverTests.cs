using Metano.Compiler.IR;
using Metano.Compiler.TypeScript;
using Metano.Compiler.TypeScript.Analysis;
using Metano.Compiler.TypeScript.AST;
using Metano.Compiler.TypeScript.Bridge;

namespace Metano.Tests;

/// <summary>
/// Unit tests for Group G's scope-aware <see cref="TypeParameterTsResolver"/>
/// and the construction shapes around it (spec 011 W5-5(g)).
/// </summary>
public class TypeParameterTsResolverTests
{
    private static string PrintExpression(TsExpression expression) =>
        new Printer()
            .Print(
                new TsSourceFile(
                    "test.ts",
                    [new TsTopLevelStatement(new TsExpressionStatement(expression))]
                )
            )
            .Trim();

    [Test]
    public async Task MethodScope_ResolvesToHiddenParameter()
    {
        var scope = TsTypeParameterScope.FromBindings([
            new TsTypeParameterBinding(
                "T",
                TsTypeParameterScopeKind.Method,
                0,
                HiddenParameterName: "T$type"
            ),
        ]);

        var resolved = TypeParameterTsResolver.ResolveParameter("T", scope);

        await Assert.That(resolved).IsNotNull();
        await Assert.That(PrintExpression(resolved!)).IsEqualTo("T$type;");
        await Assert.That(TypeParameterTsResolver.ResolveParameter("U", scope)).IsNull();
    }

    [Test]
    public async Task InstanceScope_ReadsThePrototypeArguments()
    {
        var scope = TsTypeParameterScope.ForInstance("Pair", ["TFirst", "TSecond"]);

        var first = TypeParameterTsResolver.ResolveParameter("TFirst", scope);
        var second = TypeParameterTsResolver.ResolveParameter("TSecond", scope);

        await Assert
            .That(PrintExpression(first!))
            .IsEqualTo("typeArgumentOf<TFirst>(this, Pair, 0);");

        await Assert
            .That(PrintExpression(second!))
            .IsEqualTo("typeArgumentOf<TSecond>(this, Pair, 1);");
    }

    [Test]
    public async Task ConstructorScope_ResolvesWithUnknownTypeDefault()
    {
        var scope = TsTypeParameterScope.ForConstructor(["T"]);

        var resolved = TypeParameterTsResolver.ResolveParameter("T", scope);

        await Assert.That(PrintExpression(resolved!)).IsEqualTo("($typeArgs?.[0] ?? UnknownType);");
    }

    [Test]
    [Arguments(IrTypeParameterScope.Instance)]
    [Arguments(IrTypeParameterScope.Constructor)]
    public async Task ClassTypeParameterWithoutABinding_Throws(IrTypeParameterScope scope) =>
        await Assert
            .That(() =>
                TypeParameterTsResolver.Resolve(
                    new IrTypeParameterRef("T") { Scope = scope },
                    TsTypeParameterScope.Empty
                )
            )
            .Throws<InvalidOperationException>()
            .WithMessageContaining("'T'");

    [Test]
    public async Task CollectionDescriptor_ResolvesReifiedTypeParameterArgument()
    {
        var scope = TsTypeParameterScope.ForInstance("Box", ["T"]);

        var listOfT = new IrCollectionTypeRef(
            IrCollectionKind.List,
            [new IrTypeParameterRef("T")],
            [IrVariance.Invariant]
        );

        var resolved = TypeParameterTsResolver.ResolveTypeRef(
            listOfT,
            "type argument",
            RuntimeTypeReachabilityResult.Empty,
            scope
        );

        await Assert
            .That(PrintExpression(resolved!))
            .IsEqualTo("listType(typeArgumentOf<T>(this, Box, 0));");
    }

    [Test]
    public async Task TypeArgumentsConstant_ReadsTheClassBeingConstructed()
    {
        var constant = IrToTsClassBridge.BuildTypeArgumentsConstant(
            new TsIdentifier("Box"),
            [new IrTypeParameter("T")]
        );

        var printed = new Printer()
            .Print(new TsSourceFile("box.ts", [new TsTopLevelStatement(constant)]))
            .Trim();

        await Assert
            .That(printed)
            .IsEqualTo(
                "const $typeArgs = typeArgumentsOf<readonly [RuntimeType<T>]>(new.target, Box);"
            );
    }

    [Test]
    public async Task SpecializationAsNewTarget_KeepsItsParentheses()
    {
        var construction = new TsNewExpression(
            new TsCallExpression(
                new TsIdentifier("specializeClass"),
                [new TsIdentifier("Box"), new TsArrayLiteral([new TsIdentifier("Int32Type")])]
            ),
            [],
            [new TsNumberType()]
        );

        await Assert
            .That(PrintExpression(construction))
            .IsEqualTo("new (specializeClass(Box, [Int32Type]))<number>();");
    }
}
