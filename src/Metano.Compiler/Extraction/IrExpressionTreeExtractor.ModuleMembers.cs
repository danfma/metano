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
            Bail(member, "[Emit] method");
            return null;
        }

        var key = bound.OriginalDefinition;

        if (!_captures.TryGetValue(key, out var existing))
        {
            var value = WithoutSixtyFourBitConversion(_valueExtractor.Extract(member));

            existing = new IrQueryableCapture(
                ModuleMemberCaptureName(key),
                value,
                Type: null,
                MemberName: bound.Name
            );

            _captures[key] = existing;
            _captureOrder.Add(existing);
        }

        return new IrExprCapture(existing.Name, existing.Type);
    }

    /// <summary>
    /// A name that depends on the member alone: lambdas walked apart may be merged into one
    /// stage, whose captures are matched by name. <c>$</c> keeps it apart from C# names.
    /// </summary>
    private static string ModuleMemberCaptureName(ISymbol member)
    {
        var container = member
            .ContainingType.ToDisplayString(QualifiedContainerName)
            .Replace('.', '$');

        var overloads = member
            .ContainingType.GetMembers(member.Name)
            .Select(overload => overload.ToDisplayString())
            .Order(StringComparer.Ordinal)
            .ToList();

        var name = $"{container}${member.Name}";

        return overloads.Count > 1 ? $"{name}${overloads.IndexOf(member.ToDisplayString())}" : name;
    }
}
