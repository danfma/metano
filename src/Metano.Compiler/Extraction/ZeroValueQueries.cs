using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

/// <summary>
/// What <see cref="DefaultValuePolicy.UnsetFieldsOf"/> asks of a type while it follows
/// a zero value: <see cref="MapType"/> maps a type to IR, and
/// <see cref="CarriesContainerArguments"/> tells whether a struct nested in generic
/// types reads its containers' type arguments through its descriptor (#915).
/// </summary>
internal sealed record ZeroValueQueries(
    Func<ITypeSymbol, IrTypeRef> MapType,
    Func<INamedTypeSymbol, bool> CarriesContainerArguments
);
