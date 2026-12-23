namespace Metano.Tests;

/// <summary>
/// A runtime collection's type argument slot writes no read of a class type parameter: it
/// takes <c>UnknownType</c>, so the collection is built where no instance or
/// <c>$typeArgs</c> is at hand (#724).
/// </summary>
public class CollectionSlotInGenericClassTests
{
    [Test]
    public async Task ACollectionBuiltOutsideAnInstanceMember_Runs()
    {
        var (files, _) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Collections.Generic;
            [assembly: TranspileAssembly]

            public class Bag<T>
            {
                public static List<T> Shared = new List<T>();

                public int Count(List<object> asked) => asked is List<T> ? 1 : 0;

                public int Local()
                {
                    List<T> Fresh() => new List<T>();

                    return Fresh().Count;
                }
            }

            public static class Probe
            {
                public static string Run() =>
                    $"{Bag<int>.Shared.Count}|{new Bag<int>().Local()}";
            }
            """
        );

        var output = await Support.BunTestRunner.Run(
            files,
            "import { Probe } from './probe.ts';\nconsole.log(Probe.run());"
        );

        await Assert.That(output).IsEqualTo("0|0");
    }
}
