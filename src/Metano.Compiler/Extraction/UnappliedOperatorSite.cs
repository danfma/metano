namespace Metano.Compiler.Extraction;

/// <summary>
/// Where C# applies a user-defined operator that the IR has no call for.
/// </summary>
public enum UnappliedOperatorSite
{
    /// <summary>A captured expression tree, which keeps an operator as its token.</summary>
    ExpressionTree,

    /// <summary>
    /// The conversion of an element of a tuple or of a spread, which keeps the element as
    /// it is.
    /// </summary>
    ElementConversion,
}
