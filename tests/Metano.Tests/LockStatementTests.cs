using System.Text.RegularExpressions;
using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// A <c>lock</c> statement lowers to the check C# runs on its gate followed by
/// its body: the generated code runs on a single thread, so no lock is taken
/// (#783).
/// </summary>
public class LockStatementTests
{
    private const string Source = """
        using System.Collections.Generic;
        using System.Threading;

        [Transpile]
        public class Gate
        {
            private static readonly object Shared = new();

            private readonly object _sync = new();
            private readonly Lock _lock = new();
            private int _reads;

            public int Count;

            public int Add()
            {
                lock (_sync) Count++;

                lock (_lock)
                {
                    Count++;
                }

                lock (this)
                {
                    lock (Shared)
                    {
                        Count++;
                    }
                }

                lock (typeof(Gate))
                {
                    return Count;
                }
            }

            public int Evaluations()
            {
                lock (Next()) { }

                return _reads;
            }

            public void Monitored(object? gate)
            {
                lock (gate!)
                {
                    Count = 100;
                }
            }

            public void Scoped(Lock? gate)
            {
                lock (gate!)
                {
                    Count = 200;
                }
            }

            public void Optional(Lock? gate)
            {
                lock (gate)
                {
                    Count = 300;
                }
            }

            public IEnumerable<int> Items()
            {
                lock (_sync)
                {
                    yield return 1;
                    yield return 2;
                }
            }

            public int DeclaredInTheGate()
            {
                var total = 0;

                lock (Find(out var first))
                {
                    total += first;
                }

                lock (Find(out var second))
                {
                    total += second;
                }

                // C# keeps a variable the gate declares in scope after the statement.
                return total + first + second;
            }

            public int Labeled()
            {
                var total = 0;

                retry:
                lock (Find(out var found))
                {
                    total += found;
                }

                return total + found;
            }

            private object Next()
            {
                _reads++;

                return _sync;
            }

            private object Find(out int found)
            {
                found = 7;

                return _sync;
            }
        }
        """;

    [Test]
    public async Task Lock_ChecksTheGateForNull_ByGateKind()
    {
        var output = TranspileHelper.Transpile(Source)["gate.ts"];

        await Assert.That(output).Contains("if (this._sync == null) {");
        await Assert.That(output).Contains("throw new ArgumentNullException();");
        await Assert.That(output).Contains("if (this._lock == null) {");
        await Assert.That(output).Contains("throw new NullReferenceException();");
        await Assert.That(output).Contains("declare private readonly _lock: Lock;");
        await Assert.That(output).DoesNotContain("this == null");
        await Assert.That(output).DoesNotContain("Gate == null");
        await Assert.That(output).DoesNotContain("TODO");
    }

    [Test]
    public async Task Lock_ReportsANote_ForEveryStatement()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(Source);

        var lockStatements = Regex.Count(Source, @"\block \(");

        await Assert.That(diagnostics.Count).IsEqualTo(lockStatements);

        await Assert
            .That(diagnostics.Select(d => (d.Code, d.Severity)).Distinct())
            .IsEquivalentTo([(DiagnosticCodes.LockStatementErased, MetanoDiagnosticSeverity.Info)]);
    }

    [Test]
    public async Task Lock_PassesTsgo()
    {
        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            TranspileHelper.Transpile(Source),
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task Lock_RunsTheBody_AndThrowsAsDotNetOnANullGate()
    {
        var output = await Support.BunTestRunner.Run(
            TranspileHelper.Transpile(Source),
            """
            import { Lock } from "metano-runtime";
            import { Gate } from "./gate.ts";

            const gate = new Gate();

            const failure = (run: () => void) => {
              try {
                run();

                return "none";
              } catch (error) {
                const { name, message, paramName } = error as Error & { paramName?: string | null };

                return `${name}: ${message} [paramName=${paramName}]`;
              }
            };

            console.log(
              [
                `add=${gate.add()}`,
                `gateEvaluations=${gate.evaluations()}`,
                `monitorGate=${failure(() => gate.monitored(null))}`,
                `lockGate=${failure(() => gate.scoped(null))}`,
                `optionalNullGate=${failure(() => gate.optional(null))}`,
                `countAfterNullGates=${gate.count}`,
                `optionalGate=${(gate.optional(new Lock()), gate.count)}`,
                `items=${[...gate.items()].join()}`,
                `declaredInTheGate=${gate.declaredInTheGate()}`,
                `labeled=${gate.labeled()}`,
              ].join("\n"),
            );
            """
        );

        await Assert
            .That(output)
            .IsEqualTo(
                """
                add=3
                gateEvaluations=1
                monitorGate=ArgumentNullException: Value cannot be null. [paramName=null]
                lockGate=NullReferenceException: Object reference not set to an instance of an object. [paramName=undefined]
                optionalNullGate=NullReferenceException: Object reference not set to an instance of an object. [paramName=undefined]
                countAfterNullGates=3
                optionalGate=300
                items=1,2
                declaredInTheGate=28
                labeled=14
                """
            );
    }

    [Test]
    public async Task Lock_OverAGateBoundToATemporary_ChecksTheTemporary()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public class Holder
            {
                public int Value;
            }

            [Transpile]
            public static class Gate
            {
                public static int Run()
                {
                    lock (new Holder { Value = 4 })
                    {
                        return 4;
                    }
                }
            }
            """
        );

        await Assert.That(files["gate.ts"]).Contains("throw new ArgumentNullException();");

        var (exitCode, typeCheck) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(typeCheck).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        var output = await Support.BunTestRunner.Run(
            files,
            """
            import { Gate } from "./gate.ts";

            console.log(Gate.run());
            """
        );

        await Assert.That(output).IsEqualTo("4");
    }

    [Test]
    public async Task LockType_KeepsItsIdentity_InTypeTestsAndOverloads()
    {
        var files = TranspileHelper.Transpile(
            """
            using System.Threading;

            [Transpile]
            public class Probe
            {
                public static string Describe(Lock value) => "lock";

                public static string Describe(object value) => "object";

                public static string Run()
                {
                    object plain = new Probe();
                    var gate = new Lock();

                    return string.Join(
                        ";",
                        $"overloadOfObject={Describe(plain)}",
                        $"overloadOfLock={Describe(gate)}",
                        $"patternOfObject={Pick(plain)}",
                        $"patternOfLock={Pick(gate)}",
                        $"asLockIsNull={(plain as Lock) == null}",
                        $"typeName={gate.GetType().Name}"
                    );
                }

                private static string Pick(object value) =>
                    value switch
                    {
                        Lock => "is-lock",
                        _ => "other",
                    };
            }
            """
        );

        var (exitCode, typeCheck) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(typeCheck).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        var output = await Support.BunTestRunner.Run(
            files,
            """
            import { Lock } from "metano-runtime";
            import { Probe } from "./probe.ts";

            console.log(
              [
                ...Probe.run().split(";"),
                `dispatchedObject=${Probe.describe(new Object())}`,
                `dispatchedLock=${Probe.describe(new Lock())}`,
              ].join("\n"),
            );
            """
        );

        await Assert
            .That(output)
            .IsEqualTo(
                """
                overloadOfObject=object
                overloadOfLock=lock
                patternOfObject=other
                patternOfLock=is-lock
                asLockIsNull=True
                typeName=Lock
                dispatchedObject=object
                dispatchedLock=lock
                """
            );
    }

    [Test]
    public async Task ExportOfAnotherPackage_IsNotTestedByItsClrName()
    {
        // The `instanceof` that tells a `Lock` overload apart is for the classes of
        // `metano-runtime`, which export the CLR name; another package may not.
        var output = TranspileHelper.Transpile(
            """
            [assembly: ExportFromBcl(typeof(Random), ExportedName = "Rng", FromPackage = "rng-lib")]

            [Transpile]
            public class Probe
            {
                public static string Describe(Random value) => "random";

                public static string Describe(object value) => "object";
            }
            """
        )["probe.ts"];

        await Assert.That(output).DoesNotContain("instanceof Random");
    }

    [Test]
    public async Task LockTypeMembers_AreReported_ButItsConstructorIsNot()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Threading;

            [Transpile]
            public class Gate
            {
                private readonly Lock _lock = new Lock();

                public bool Use()
                {
                    _lock.Enter();
                    _lock.Exit();

                    return _lock.IsHeldByCurrentThread;
                }
            }
            """
        );

        var reason =
            "' is not supported: a System.Threading.Lock only serves as the gate of a 'lock' "
            + "statement.";

        await Assert
            .That(diagnostics.Select(d => (d.Code, d.Message)))
            .IsEquivalentTo([
                (DiagnosticCodes.UnsupportedFeature, "'Lock.Enter" + reason),
                (DiagnosticCodes.UnsupportedFeature, "'Lock.Exit" + reason),
                (DiagnosticCodes.UnsupportedFeature, "'Lock.IsHeldByCurrentThread" + reason),
            ]);
    }

    [Test]
    public async Task DartTarget_ChecksTheGate_AndKeepsTheBody()
    {
        var (files, diagnostics) = TranspileHelper.TranspileDart(
            """
            using Metano.Annotations;

            [Transpile]
            public class Gate
            {
                private readonly object _sync = new();

                public int Count;

                public void Add()
                {
                    lock (_sync)
                    {
                        Count++;
                    }

                    lock (this)
                    {
                        Count++;
                    }
                }
            }
            """
        );

        var gate = files["gate.dart"];

        await Assert.That(gate).Contains("ArgumentError.checkNotNull(this._sync);");
        await Assert.That(gate).DoesNotContain("checkNotNull(this)");
        await Assert.That(gate).DoesNotContain("TODO");

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.LockStatementErased).Count())
            .IsEqualTo(2);
    }
}
