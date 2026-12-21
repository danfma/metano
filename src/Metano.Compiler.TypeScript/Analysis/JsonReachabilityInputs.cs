using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Analysis;

/// <summary>
/// What the serializer contexts add to runtime type reachability (spec 011 FR-028, D31):
/// the collection types of their contracts, whose element and argument types the context's
/// descriptors name. The contract classes themselves add nothing: a spec constructs a class
/// through its constructor and never reads its descriptor.
/// </summary>
internal sealed record JsonReachabilityInputs(IReadOnlyList<ITypeSymbol> CollectionTypes);
