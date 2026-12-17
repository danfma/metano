namespace Metano.Compiler;

/// <summary>
/// The names of Metano's build state, the files written next to the output that describe a
/// run rather than the program. They hold absolute developer paths, so a target keeps them
/// out of what it publishes; every one starts with <see cref="Prefix"/> so that a single
/// <see cref="Pattern"/> covers them all (#789).
/// </summary>
public static class BuildStateFiles
{
    public const string Prefix = ".metano-";

    /// <summary>The glob matching every build-state file.</summary>
    public const string Pattern = Prefix + "*";

    internal const string Stamp = Prefix + "stamp";

    internal const string Diagnostics = Prefix + "diagnostics";
}
