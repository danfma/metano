using Metano.Compiler;
using Metano.Compiler.Extraction;
using Metano.Tests.IR;

namespace Metano.Tests;

/// <summary>
/// The count of a nested type's generic containers' type parameters (#915) has two readers:
/// the IR the extractor records (<c>ContainerTypeParameters</c>) and
/// <see cref="GenericContainers.ContainerArityOf"/>, which the descriptor's
/// <c>containerArity</c> and the slot's <c>slice(n)</c> take. They must not drift.
/// </summary>
public class ContainerArityTests
{
    private const string Source = """
        [Transpile]
        public class Outer<A>
        {
            [Transpile]
            public class Mid<B>
            {
                [Transpile]
                public class Inner<C> { public A X; public B Y; public C Z; }
            }

            [Transpile]
            public struct Cell { public A Item; }

            [Transpile]
            public struct Pair<U> { public A First; public U Second; }
        }

        [Transpile]
        public class Flat { }
        """;

    [Test]
    [Arguments("Outer`1+Mid`1+Inner`1", 2)]
    [Arguments("Outer`1+Cell", 1)]
    [Arguments("Outer`1+Pair`1", 1)]
    [Arguments("Outer`1+Mid`1", 1)]
    [Arguments("Outer`1", 0)]
    [Arguments("Flat", 0)]
    public async Task IrContainerCount_EqualsTheContainerArity(string metadataName, int expected)
    {
        var type = IrTestHelper.Compile(Source).GetTypeByMetadataName(metadataName)!;

        var irCount = IrClassExtractor.Extract(type).ContainerTypeParameters?.Count ?? 0;

        await Assert.That(GenericContainers.ContainerArityOf(type)).IsEqualTo(expected);
        await Assert.That(irCount).IsEqualTo(GenericContainers.ContainerArityOf(type));
    }
}
