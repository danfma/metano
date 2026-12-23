namespace Metano.Tests;

/// <summary>
/// Record equality of one closed type built in different places (#724), run as emitted:
/// the cells of <see cref="SpecializationEqualityMatrixProgram"/>.
/// </summary>
public class SpecializationEqualityMatrixTests
{
    [Test]
    public async Task OneClosedType_IsOneValue_WhereverItIsBuilt()
    {
        var files = TranspileHelper.Transpile(SpecializationEqualityMatrixProgram.Source());

        var output = await Support.BunTestRunner.Run(
            files,
            "import { Probe } from './probe.ts';\nconsole.log(Probe.run());"
        );

        await Assert.That(output.Trim()).IsEqualTo("839 cells");
    }
}
