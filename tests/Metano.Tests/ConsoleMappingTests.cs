using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>The console members spec 012 FR-072 maps and the ones it leaves out.</summary>
public class ConsoleMappingTests
{
    /// <summary>
    /// <c>Console.Write</c> has no mapping: no browser console writes without
    /// ending the line, so the call reports instead of being given a behaviour
    /// that differs by host.
    /// </summary>
    [Test]
    [Arguments("long")]
    [Arguments("ulong")]
    [Arguments("string")]
    public async Task ConsoleWrite_ReportsMS0001(string type)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile]
            public class Output
            {
                public void Print({{type}} value) => Console.Write(value);
            }
            """
        );

        var unsupported = diagnostics.Single(d => d.Code == DiagnosticCodes.UnsupportedFeature);

        await Assert
            .That(unsupported.Message)
            .Contains("'System.Console.Write' has no declarative mapping");
    }
}
