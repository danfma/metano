using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Members of a module-shaped class (containerless or emitted extension container).
/// Its members are module functions and variables, and the class itself may not exist in
/// the output, so the tree captures the member C# bound instead of the class.
/// </summary>
internal sealed partial class IrExpressionTreeExtractor
{
    private static readonly SymbolDisplayFormat QualifiedContainerName = new(
        typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces
    );

    private IrExprTreeNode? WalkQualifier(MemberAccessExpressionSyntax member) =>
        ModuleMemberOf(member) is { } bound
            ? CaptureModuleMember(member, bound)
            : Walk(member.Expression);

    private ISymbol? ModuleMemberOf(MemberAccessExpressionSyntax member)
    {
        if (_semantic.GetSymbolInfo(member.Expression).Symbol is not INamedTypeSymbol)
            return null;

        var bound = _semantic.GetSymbolInfo(member).Symbol;

        return
            bound
                is IMethodSymbol { IsStatic: true }
                    or IFieldSymbol { IsStatic: true }
                    or IPropertySymbol { IsStatic: true }
            && bound.ContainingType.DeclaresModuleFunctions(_target)
            ? bound
            : null;
    }

    /// <summary>
    /// Captures an object that holds <paramref name="bound"/> alone, under the name the
    /// tree reads, with the value the closure reads.
    /// </summary>
    private IrExprTreeNode? CaptureModuleMember(MemberAccessExpressionSyntax member, ISymbol bound)
    {
        if (bound is IMethodSymbol method && method.HasEmit())
        {
            LeaveToTheClosure(member, "[Emit] method");
            return null;
        }

        var key = bound.OriginalDefinition;

        return CaptureOnce(key, () =>
            new IrQueryableCapture(
                ModuleMemberCaptureName(key),
                WithoutSixtyFourBitConversion(_valueExtractor.Extract(member)),
                Type: null,
                MemberName: bound.Name,
                ReadsLive: bound is IPropertySymbol or IFieldSymbol { IsConst: false }
            )
        );
    }

    /// <summary>
    /// Drops the tree of a body it cannot describe. A target that reads trees reports
    /// that where the tree was asked for; the Dart target reads none.
    /// </summary>
    private void LeaveToTheClosure(SyntaxNode offending, string unsupportedKind)
    {
        if (_target is Metano.Annotations.TargetLanguage.Dart)
            _failed = true;
        else
            Bail(offending, unsupportedKind);
    }

    /// <summary>
    /// A name that depends on the member alone: lambdas walked apart may be merged into one
    /// stage, whose captures are matched by name. <c>$</c> keeps it apart from C# names. The
    /// assembly is part of it where two referenced projects declare a type of one full name.
    /// </summary>
    private string ModuleMemberCaptureName(ISymbol member)
    {
        var container = member
            .ContainingType.ToDisplayString(QualifiedContainerName)
            .Replace('.', '$');

        if (IsDeclaredByTwoAssemblies(member.ContainingType))
            container = $"{member.ContainingAssembly.Name.Replace('.', '$')}${container}";

        var overloads = member
            .ContainingType.GetMembers(member.Name)
            .Select(overload => overload.ToDisplayString())
            .Order(StringComparer.Ordinal)
            .ToList();

        var name = $"{container}${member.Name}";

        return overloads.Count > 1 ? $"{name}${overloads.IndexOf(member.ToDisplayString())}" : name;
    }

    private bool IsDeclaredByTwoAssemblies(INamedTypeSymbol type)
    {
        var outermost = type;

        while (outermost.ContainingType is { } container)
            outermost = container;

        var metadataName = outermost.ContainingNamespace.IsGlobalNamespace
            ? outermost.MetadataName
            : $"{outermost.ContainingNamespace.ToDisplayString()}.{outermost.MetadataName}";

        return _semantic.Compilation.GetTypesByMetadataName(metadataName).Length > 1;
    }
}
