using Metano.Compiler.IR;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// Remap only local declarations in fresh, unpublished lists exclusively owned by
/// the JSX prop rewrite. Never track a shared input-IR list or apply after publication.
/// </summary>
internal sealed class LocalFunctionCaptureRemap
{
    private readonly List<(List<IrStatement> Body, int Index)> _declarations = [];

    public void Track(List<IrStatement> body)
    {
        for (var index = 0; index < body.Count; index++)
        {
            if (body[index] is IrLocalFunctionStatement)
                _declarations.Add((body, index));
        }
    }

    public void Apply(IReadOnlySet<string> capturing)
    {
        foreach (var (body, index) in _declarations)
        {
            var local = (IrLocalFunctionStatement)body[index];
            body[index] = local with
            {
                UsesContainingInstance =
                    local.UsesContainingInstance && capturing.Contains(local.DeclarationId),
            };
        }
    }
}
