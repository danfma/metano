using Metano.Compiler;
using Metano.Compiler.TypeScript;

namespace Metano.Tests;

/// <summary>
/// The comments of a C# block that holds no statement say why it is empty, so the
/// TypeScript output keeps them inside the empty block (#815).
/// </summary>
public class EmptyBlockCommentTests
{
    [Test]
    public async Task EmptyCatch_KeepsTheBlockComment()
    {
        var ts = Transpile(
            """
            public void Run()
            {
                try { Work(); } catch (Exception) { /* best effort: ignore */ }
            }
            """
        );

        await Assert.That(ts).Contains("    } catch {\n      /* best effort: ignore */\n    }\n");
    }

    [Test]
    public async Task EmptyCatch_KeepsTheLineCommentsAboveTheClosingBrace()
    {
        var ts = Transpile(
            """
            public void Run()
            {
                try
                {
                    Work();
                }
                catch (Exception) // the probe may fail
                {
                    // best effort
                    // nothing to report
                }
            }
            """
        );

        await Assert
            .That(ts)
            .Contains("    } catch {\n      // best effort\n      // nothing to report\n    }\n");
    }

    [Test]
    public async Task EmptyBlock_ReindentsAMultiLineComment()
    {
        var ts = Transpile(
            """
            public void Run()
            {
                try
                {
                    Work();
                }
                catch
                {
                    /*
                     * Ignored:
                     *   the caller retries.
                     */
                }
            }
            """
        );

        await Assert
            .That(ts)
            .Contains(
                "    } catch {\n"
                    + "      /*\n"
                    + "       * Ignored:\n"
                    + "       *   the caller retries.\n"
                    + "       */\n"
                    + "    }\n"
            );
    }

    [Test]
    public async Task EmptyBlock_KeepsADocumentationStyleComment()
    {
        var ts = Transpile(
            """
            public void Run()
            {
                /// nothing to do yet
                /// (see the ticket)
            }
            """
        );

        await Assert
            .That(ts)
            .Contains(
                "  run(): void {\n    /// nothing to do yet\n    /// (see the ticket)\n  }\n"
            );
    }

    [Test]
    public async Task EmptyBlock_LeavesPreprocessorDirectivesOut()
    {
        var ts = Transpile(
            """
            public void Run()
            {
                #region noise
                #if NEVER
                // disabled
                #endif
                // kept
                #endregion
            }
            """
        );

        await Assert.That(ts).Contains("  run(): void {\n    // kept\n  }\n");
    }

    [Test]
    public async Task TryAndFinally_KeepTheirComments()
    {
        var ts = Transpile(
            """
            public void Run()
            {
                try { /* nothing to try */ }
                finally { /* nothing to release */ }
            }
            """
        );

        await Assert
            .That(ts)
            .Contains(
                "    try {\n      /* nothing to try */\n    } finally {\n"
                    + "      /* nothing to release */\n    }\n"
            );
    }

    [Test]
    public async Task IfAndElse_KeepTheirComments()
    {
        var ts = Transpile(
            """
            public void Run(bool ready)
            {
                if (ready) { /* already done */ }
                else { /* not yet */ }
            }
            """
        );

        await Assert
            .That(ts)
            .Contains(
                "    if (ready) {\n      /* already done */\n    } else {\n      /* not yet */\n    }\n"
            );
    }

    [Test]
    public async Task NestedAndCheckedBlocks_KeepTheirComments()
    {
        var ts = Transpile(
            """
            public void Run()
            {
                { /* a scope of its own */ }
                checked { ; /* nothing to check */ }
            }
            """
        );

        await Assert.That(ts).Contains("    {\n      /* a scope of its own */\n    }\n");
        await Assert.That(ts).Contains("    {\n      /* nothing to check */\n    }\n");
    }

    [Test]
    public async Task Loops_KeepTheirComments()
    {
        var ts = Transpile(
            """
            public void Run(List<int> list, int[] array, string text, bool more)
            {
                while (more) { /* while */ }
                do { /* do */ } while (more);
                for (var i = 0; i < 3; i++) { /* for */ }
                foreach (var item in list) { /* list */ }
                foreach (var item in array) { /* array */ }
                foreach (var letter in text) { /* text */ }
            }
            """
        );

        await Assert.That(ts).Contains("    while (more) {\n      /* while */\n    }\n");
        await Assert.That(ts).Contains("    do {\n      /* do */\n    } while (more);\n");
        await Assert.That(ts).Contains("i++) {\n      /* for */\n    }\n");
        await Assert.That(ts).Contains("const item = $a[$i]!;\n        /* list */\n      }\n");
        await Assert.That(ts).Contains("      /* array */\n    }\n");
        await Assert.That(ts).Contains("const letter = $s[$i]!;\n        /* text */\n      }\n");
    }

    [Test]
    public async Task MemberBodies_KeepTheirComments()
    {
        var ts = Transpile(
            """
            private int _count;

            public Probe() { /* constructed lazily */ }

            public int Count
            {
                get => _count;
                set { /* read only for now */ }
            }

            public void Run()
            {
                Action later = () => { /* lambda */ };

                void Local() { /* local function */ }

                later();
                Local();
            }
            """
        );

        await Assert.That(ts).Contains("    this._count = 0;\n    /* constructed lazily */\n  }\n");
        await Assert.That(ts).Contains("{\n    /* read only for now */\n  }\n");
        await Assert.That(ts).Contains("() => {\n      /* lambda */\n    };\n");
        await Assert.That(ts).Contains("{\n      /* local function */\n    }\n");
    }

    [Test]
    public async Task CatchChain_KeepsTheCommentOfEachEmptyArm()
    {
        var ts = Transpile(
            """
            public void Run(bool retry)
            {
                try
                {
                    Work();
                }
                catch (InvalidOperationException)
                {
                    // expected
                }
                catch (ArgumentException error) when (retry)
                {
                    /* retried by the caller */
                }
            }
            """
        );

        await Assert.That(ts).Contains("{\n        // expected\n      } else if (");
        await Assert.That(ts).Contains("{\n        /* retried by the caller */\n      } else {\n");
    }

    [Test]
    public async Task FilteredCatchWithoutVariable_KeepsItsComment()
    {
        var ts = Transpile(
            """
            public void Run(bool retry)
            {
                try { Work(); }
                catch (Exception) when (retry) { /* swallowed */ }
            }
            """
        );

        await Assert.That(ts).Contains("{\n        /* swallowed */\n      } else {\n");
    }

    [Test]
    public async Task UsingBody_KeepsItsComment()
    {
        var ts = Transpile(
            """
            public void Run(IDisposable resource)
            {
                using (resource) { /* held for the duration */ }
            }
            """
        );

        await Assert
            .That(ts)
            .Contains("using $using0 = resource;\n      /* held for the duration */\n    }\n");
    }

    [Test]
    public async Task BlockWithStatements_IsEmittedAsBefore()
    {
        var ts = Transpile(
            """
            public void Run()
            {
                // leading
                Work(); // trailing
            }
            """
        );

        await Assert.That(ts).Contains("  run(): void {\n    this.work();\n  }\n");
    }

    [Test]
    public async Task JsxRenderBody_KeepsItsComment()
    {
        var files = TranspileHelper.TranspileJsx(
            """
            using Metano.Annotations;
            using Metano.TypeScript.SolidJs;
            using Metano.TypeScript.SolidJs.Web;

            [Transpile]
            public sealed record Panel : JsxComponent
            {
                public bool Quiet { get; init; }

                public override JsxElement Render()
                {
                    if (Quiet) { /* nothing to prepare */ }

                    return new Html.Div { Children = [Text("ready")] };
                }
            }
            """
        );

        await Assert
            .That(files["panel.tsx"])
            .Contains("if (props$quiet) {\n    /* nothing to prepare */\n  }\n");
    }

    [Test]
    public async Task EmptyBlocks_MatchTheCompiledGolden()
    {
        var ts = Transpile(
            """
            public void Run(List<int> list, bool retry)
            {
                try
                {
                    Work();
                }
                catch (InvalidOperationException)
                {
                    // expected while the host starts
                }
                catch (Exception) when (retry)
                {
                    /*
                     * Retried by the caller.
                     */
                }

                foreach (var item in list)
                {
                    // only the enumeration matters
                }

                do { /* one probe */ } while (retry);

                Action later = () => { /* nothing later */ };
                later();
            }
            """
        );

        await TranspileHelper.AssertGolden("empty-block-comments.ts", ts);
    }

    [Test]
    public async Task FormFeedInALineComment_DoesNotEndTheComment()
    {
        var ts = Transpile("public void Run()\n{\n    // keep going\fprocess.exit(1);\n}");

        await Assert.That(ts).Contains("    // keep going\fprocess.exit(1);\n  }\n");
    }

    [Test]
    public async Task CommentAfterCode_KeepsTheRelativeIndentationOfItsLines()
    {
        var ts = Transpile(
            """
            public void Run()
            {
                try { Work(); } catch (Exception) { /* cases:
                  first
                    nested */ }
            }
            """
        );

        await Assert
            .That(ts)
            .Contains("    } catch {\n      /* cases:\n      first\n        nested */\n    }\n");
    }

    [Test]
    public async Task StaticConstructor_KeepsItsComment()
    {
        var ts = Transpile("static Probe() { /* nothing to warm up */ }");

        await Assert
            .That(ts)
            .Contains("() => {\n    /* nothing to warm up */\n  }) as () => void;");
    }

    [Test]
    public async Task OverloadedConstructor_ParameterNamedInACommentIsNotBound()
    {
        var ts = Transpile(
            """
            public Probe(int code) { _code = code; }

            public Probe(string name, int retries)
            {
                while (name.Length > 0) { /* retries are handled upstream */ }
            }

            private int _code;
            """
        );

        await Assert.That(ts).Contains("/* retries are handled upstream */");
        await Assert.That(ts).DoesNotContain("const retries");
    }

    [Test]
    public async Task CommentedOutUsing_NeedsNoDisposalHelpers()
    {
        var ts = Transpile(
            """
            public void Run()
            {
                /*
                using Json = System.Text.Json;
                */
            }
            """
        );

        var needsHelpers = DisposalHelpersPeerDependency.IsNeededBy([
            new GeneratedFile("probe.ts", ts),
        ]);

        await Assert.That(ts).Contains("using Json = System.Text.Json;");
        await Assert.That(needsHelpers).IsFalse();
    }

    [Test]
    public async Task HelperMarkerCharacters_SurviveInAComment()
    {
        var ts = Transpile("public void Run()\n{\n    // a\uE000b\uE001c\n}");

        await Assert.That(ts).Contains("    // a\uE000b\uE001c\n");
    }

    [Test]
    public async Task PrivateUseCharacters_InAStringLiteralSurvive()
    {
        var ts = Transpile(
            """
            public string Icon()
            {
                return "\uE002\uE003";
            }
            """
        );

        await Assert.That(ts).Contains("return \"\\ue002\uE003\";");
    }

    [Test]
    public async Task DartTarget_IsUnaffected()
    {
        var (files, diagnostics) = DartTranspileHelper.Transpile(
            """
            [Transpile]
            public class Probe
            {
                public void Run(bool ready)
                {
                    if (ready) { /* already done */ }
                }
            }
            """
        );

        var dart = files.Values.Single();

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(dart).Contains("if (ready) {");
        await Assert.That(dart).DoesNotContain("already done");
    }

    private static string Transpile(string members)
    {
        var files = TranspileHelper.Transpile(
            $$"""
            using System.Collections.Generic;

            [Transpile]
            public class Probe
            {
                public void Work() { Console.WriteLine(); }

                {{members}}
            }
            """
        );

        return files["probe.ts"];
    }
}
