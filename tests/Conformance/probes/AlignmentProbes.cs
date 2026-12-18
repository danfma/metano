namespace Conformance;

/// <summary>
/// Interpolation alignments written as constants narrower than <c>int</c>,
/// which C# converts to <c>int</c> and which were dropped before #515.
/// </summary>
public static class AlignmentProbes
{
    public static string NarrowConstantAlignments()
    {
        const short Width = 6;
        const byte Narrow = 4;
        var count = 42;
        var total = -7L;
        var name = "ab";

        return $"[{count, Width}][{count, (sbyte)-6}][{name, Narrow}][{total, Width:D3}][{total, (short)-6}][{count, '\u0006'}]";
    }
}
