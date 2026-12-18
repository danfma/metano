namespace Metano.Tests;

/// <summary>
/// A local declared in one switch section and assigned or read in a later one
/// is declared ahead of the switch, so the later section never reaches a
/// section-level <c>let</c> in its temporal dead zone (#755).
/// </summary>
public class SwitchSharedLocalTests
{
    private const string Source = """
        [Transpile]
        public static class Picker
        {
            public static int Constant(int k)
            {
                switch (k)
                {
                    case 1:
                        int x = 1;
                        return x;
                    case 2:
                        x = 2;
                        return x;
                    default:
                        return 0;
                }
            }

            public static int Tested(object o)
            {
                switch (o)
                {
                    case null:
                        var y = 1;
                        return y;
                    case string:
                        y = 3;
                        return y;
                    default:
                        int local = 4;
                        return local;
                }
            }
        }
        """;

    [Test]
    public async Task LocalUsedInALaterSection_IsDeclaredAheadOfTheSwitch()
    {
        var output = TranspileHelper.Transpile(Source)["picker.ts"];

        await Assert
            .That(output)
            .IsEqualTo(
                """
                import { isString } from "metano-runtime";

                export class Picker {
                  private constructor() { }

                  static constant(k: number): number {
                    {
                      let x: number;

                      switch (k) {
                        case 1:
                          x = 1;

                          return x;
                        case 2:
                          x = 2;

                          return x;
                        default:
                          return 0;
                      }
                    }
                  }

                  static tested(o: Object): number {
                    {
                      let y: number;

                      switch (true) {
                        case o == null:
                          y = 1;

                          return y;
                        case isString(o):
                          y = 3;

                          return y;
                        default:
                          const local = 4;

                          return local;
                      }
                    }
                  }
                }

                """
            );
    }

    [Test]
    public async Task LocalUsedInALaterSection_PassesTsgo()
    {
        var files = TranspileHelper.Transpile(Source);

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    private const string OutVarSource = """
        [Transpile]
        public static class Parser
        {
            public static string Read(int k)
            {
                switch (k)
                {
                    case 1:
                        int.TryParse("5", out var p);
                        return "o" + p;
                    default:
                        p = 9;
                        return "o" + p;
                }
            }
        }
        """;

    [Test]
    public async Task OutVarUsedInALaterSection_IsDeclaredAheadOfTheSwitch()
    {
        var output = TranspileHelper.Transpile(OutVarSource)["parser.ts"];

        await Assert
            .That(output)
            .Contains(
                """
                    {
                      let p: number;

                      switch (k) {
                        case 1:
                          [, p] = tryParseInt32("5");

                          return "o" + p;
                        default:
                          p = 9;

                          return "o" + p;
                      }
                    }
                """
            );
    }

    [Test]
    public async Task OutVarUsedInALaterSection_PassesTsgo()
    {
        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            TranspileHelper.Transpile(OutVarSource),
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    private const string UsedResultSource = """
        [Transpile]
        public static class Lookup
        {
            static bool TryGet(string s, out int value)
            {
                value = s.Length;
                return s.Length > 2;
            }

            public static string InCondition(int k, string s)
            {
                switch (k)
                {
                    case 1:
                        if (int.TryParse(s, out var p))
                            return "ok" + p;

                        return "no" + p;
                    default:
                        p = 9;
                        return "d" + p;
                }
            }

            public static string InLocal(int k, string s)
            {
                switch (k)
                {
                    case 1:
                        var ok = TryGet(s, out var q);
                        return ok + ":" + q;
                    default:
                        q = 9;
                        return "d" + q;
                }
            }
        }
        """;

    [Test]
    public async Task OutCallWithAUsedResult_KeepsTheResultWhenHoisted()
    {
        var output = TranspileHelper.Transpile(UsedResultSource)["lookup.ts"];

        await Assert.That(output).Contains("let $found0: boolean;");
        await Assert.That(output).Contains("[$found0, p] = tryParseInt32(s);");
        await Assert.That(output).Contains("let ok: boolean;");
        await Assert.That(output).Contains("[ok, q] = Lookup.tryGet(s);");

        var (exitCode, typeCheck) = await Support.StrictTypeCheck.Run(
            TranspileHelper.Transpile(UsedResultSource),
            new Dictionary<string, string>()
        );

        await Assert.That(typeCheck).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    private const string SharedDeclarationSource = """
        [Transpile]
        public record Point(int X, int Y);

        [Transpile]
        public static class Sharing
        {
            static (int, int) Pair() => (1, 2);
            static (int, (int, int)) Deep() => (1, (2, 3));

            public static int Nested(int v)
            {
                switch (v)
                {
                    case 1:
                        var (a, (b, c)) = Deep();
                        return a + b + c;
                    case 2:
                        b = 7;
                        return b;
                    default:
                        return 0;
                }
            }

            public static int Mixed(int v)
            {
                int m = 0;

                switch (v)
                {
                    case 1:
                        (m, var z) = Pair();
                        return m + z;
                    case 2:
                        z = 4;
                        return z + m;
                    default:
                        return 0;
                }
            }

            public static int Positional(int v)
            {
                switch (v)
                {
                    case 1:
                        var (x, y) = new Point(3, 4);
                        return x + y;
                    case 2:
                        y = 9;
                        return y;
                    default:
                        return 0;
                }
            }

            public static int Typed(int v)
            {
                switch (v)
                {
                    case 1:
                        (int g, int h) = Pair();
                        return g + h;
                    case 2:
                        h = 6;
                        return h;
                    default:
                        return 0;
                }
            }

            public static int ReadByALabel(int v)
            {
                switch (v)
                {
                    case 1:
                        const int Limit = 10;
                        return Limit;
                    case Limit:
                        return 2;
                    case > Limit:
                        return 1;
                    case 3 when v < Limit:
                        return 3;
                    default:
                        return 0;
                }
            }
        }
        """;

    [Test]
    public async Task DeconstructedLocalUsedInALaterSection_IsDeclaredAheadOfTheSwitch()
    {
        var output = TranspileHelper.Transpile(SharedDeclarationSource)["sharing.ts"];

        await Assert
            .That(output)
            .Contains(
                """
                          [
                            a,
                            [b, c],
                          ] = Sharing.deep();
                """
            );

        await Assert.That(output).Contains("[$part0, z] = Sharing.pair();");
        await Assert.That(output).Contains("({ x, y } = new Point(3, 4));");
        await Assert.That(output).Contains("[g, h] = Sharing.pair();");
    }

    [Test]
    public async Task LocalReadByALaterLabel_IsDeclaredAheadOfTheSwitch()
    {
        var output = TranspileHelper.Transpile(SharedDeclarationSource)["sharing.ts"];

        var declaration = output.IndexOf("const limit = 10;", StringComparison.Ordinal);
        var switchHead = output.IndexOf("switch (true)", StringComparison.Ordinal);

        await Assert.That(declaration).IsNotEqualTo(-1);
        await Assert.That(declaration).IsLessThan(switchHead);
    }

    [Test]
    public async Task SharedDeclarations_PassTsgo()
    {
        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            TranspileHelper.Transpile(SharedDeclarationSource),
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task SharedDeclarations_RunAsOnDotNet()
    {
        var output = await Support.BunTestRunner.Run(
            TranspileHelper.Transpile(SharedDeclarationSource),
            """
            import { Sharing } from "./sharing.ts";

            const run = (section: (v: number) => number, ...values: number[]) =>
              values.map(section).join();

            console.log(
              [
                `nested=${run(Sharing.nested, 1, 2, 0)}`,
                `mixed=${run(Sharing.mixed, 1, 2, 0)}`,
                `positional=${run(Sharing.positional, 1, 2, 0)}`,
                `typed=${run(Sharing.typed, 1, 2, 0)}`,
                `readByALabel=${run(Sharing.readByALabel, 1, 10, 11, 3, 0)}`,
              ].join("\n"),
            );
            """
        );

        await Assert
            .That(output)
            .IsEqualTo(
                """
                nested=6,7,0
                mixed=3,4,0
                positional=7,9,0
                typed=3,6,0
                readByALabel=10,2,1,3,0
                """
            );
    }

    [Test]
    public async Task UnsharedDeconstruction_StaysADeclarationInItsSection()
    {
        var output = TranspileHelper.Transpile(
            """
            [Transpile]
            public static class Sharing
            {
                static (int, int) Pair() => (1, 2);

                public static int Alone(int v)
                {
                    switch (v)
                    {
                        case 1:
                            var (p, q) = Pair();
                            return p + q;
                        default:
                            return 0;
                    }
                }
            }
            """
        )["sharing.ts"];

        await Assert.That(output).Contains("const [p, q] = Sharing.pair();");
    }
}
