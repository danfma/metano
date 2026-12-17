using System.Text.RegularExpressions;
using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// C# 14's <c>field</c> keyword (FR-119): the synthesized backing field is a private
/// member of the class, which holds the initializer and which the accessor bodies read
/// and write. The behaviour against .NET is covered by the <c>FieldKeywordProbes</c>
/// conformance rows; these tests cover the emitted shape and the diagnostics.
/// </summary>
public class FieldKeywordPropertyTests
{
    [Test]
    public async Task BothAccessors_ReadAndWriteTheBackingFieldThatHoldsTheInitializer()
    {
        var output = Transpiled(
            """
            [Transpile]
            public class Person
            {
                public string Name
                {
                    get => field;
                    set => field = value.Trim();
                } = " a ";
            }
            """,
            "person.ts"
        );

        var field = BackingFieldOf(output, "name", "Person");
        await Assert.That(output).Contains($"private {field}: string;");
        await Assert.That(output).Contains($"this.{field} = \" a \";");
        await Assert.That(output).Contains($"return this.{field};");
        await Assert.That(output).Contains($"this.{field} = value.trim();");
    }

    [Test]
    public async Task AutoSetterBesideAFieldGetter_WritesTheSameBackingField()
    {
        var output = Transpiled(
            """
            [Transpile]
            public class Counter
            {
                public int Count
                {
                    get => field + 1;
                    set;
                }
            }
            """,
            "counter.ts"
        );

        var field = BackingFieldOf(output, "count", "Counter");
        await Assert.That(output).Contains($"return (this.{field} + 1) | 0;");
        await Assert.That(output).Contains($"this.{field} = value;");
    }

    [Test]
    public async Task IteratorGetterOverField_MovesIntoAPrivateGeneratorMember()
    {
        var output = Transpiled(
            """
            using System.Collections.Generic;

            [Transpile]
            public class Bag
            {
                public IEnumerable<int> Items
                {
                    get
                    {
                        foreach (var item in field)
                            yield return item * 2;
                    }
                } = new List<int> { 1, 2 };
            }
            """,
            "bag.ts"
        );

        var field = BackingFieldOf(output, "items", "Bag");
        await Assert.That(output).Contains("private *items$iterator");
        await Assert.That(output).Contains("return this.items$iterator");
        await Assert.That(output).Contains($"of this.{field}");
    }

    [Test]
    public async Task ConstructorWriteToAGetOnlyProperty_WritesTheBackingField()
    {
        var output = Transpiled(
            """
            [Transpile]
            public class Tag
            {
                public Tag(string value) => Label = value;

                public string Label
                {
                    get => field.ToUpperInvariant();
                }
            }
            """,
            "tag.ts"
        );

        var field = BackingFieldOf(output, "label", "Tag");
        await Assert.That(output).Contains($"this.{field} = value;");
        await Assert.That(output).DoesNotContain("set label(");
    }

    [Test]
    public async Task RenamedProperty_KeepsItsAccessorsOverTheBackingField()
    {
        var output = Transpiled(
            """
            [Transpile]
            public class Person
            {
                [Name("title")]
                public string Name
                {
                    get => field;
                    set => field = value;
                } = "x";
            }
            """,
            "person.ts"
        );

        await Assert.That(output).Contains("get title(): string {");
        await Assert.That(output).Contains("return this.title$Person_");
        await Assert.That(output).DoesNotContain("Unsupported expression");
    }

    [Test]
    public async Task StaticPropertyWithAStaticConstructor_InitializesTheFieldLazily()
    {
        var output = Transpiled(
            """
            [Transpile]
            public class Config
            {
                public static string Name
                {
                    get => field;
                } = "n";

                static Config() => Name = Name + "!";
            }
            """,
            "config.ts"
        );

        var field = BackingFieldOf(output, "name", "Config");
        await Assert.That(output).Contains($"private static {field}: string;");
        await Assert.That(output).Contains($"Config.{field} = \"n\";");
        await Assert.That(output).Contains("private static set name(value: string)");
    }

    [Test]
    public async Task StaticClassProperty_IsAnAccessorPairOverAStaticBackingField()
    {
        var output = Transpiled(
            """
            [Transpile]
            public static class Settings
            {
                public static string Name
                {
                    get => field;
                    set => field = value;
                } = "n";
            }
            """,
            "settings.ts"
        );

        var field = BackingFieldOf(output, "name", "Settings");
        await Assert.That(output).Contains($"private static {field}: string = \"n\";");
        await Assert.That(output).Contains($"return Settings.{field};");
        await Assert.That(output).Contains($"Settings.{field} = value;");
    }

    [Test]
    public async Task PlainObject_KeepsTheMemberAndWarnsThatItsAccessorsDoNotRun()
    {
        var (result, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile, PlainObject]
            public record Draft
            {
                public string Title
                {
                    get => field;
                    set => field = value.Trim();
                } = "";
            }
            """
        );

        await Assert.That(result["draft.ts"]).Contains("title?: string;");
        await Assert.That(SingleUnsupported(diagnostics).Message).Contains("'Draft.Title'");
    }

    [Test]
    public async Task CompoundWritesToAGetOnlyProperty_ReadThroughTheGetter()
    {
        var output = Transpiled(
            """
            [Transpile]
            public class Totals
            {
                public Totals()
                {
                    Text += "b";
                    Ratio++;
                    Name ??= "x";
                    Any += 1;
                }

                public string Text
                {
                    get => field + "!";
                } = "a";

                public double Ratio
                {
                    get => field * 2;
                }

                public string? Name
                {
                    get => field ?? "none";
                }

                public dynamic Any
                {
                    get => field;
                } = 1;
            }
            """,
            "totals.ts"
        );

        var text = BackingFieldOf(output, "text", "Totals");
        var ratio = BackingFieldOf(output, "ratio", "Totals");
        var name = BackingFieldOf(output, "name", "Totals");
        var any = BackingFieldOf(output, "any", "Totals");
        await Assert.That(output).Contains($"this.{text} = (this.text ?? \"\") + \"b\";");
        await Assert.That(output).Contains($"this.{ratio} = this.ratio + 1;");
        await Assert.That(output).Contains($"this.name ?? (this.{name} = \"x\")");
        await Assert.That(output).Contains($"this.{any} = this.any + 1;");
    }

    [Test]
    public async Task RecordWithAnExplicitImplementation_ComparesItUnderTheInterfaceName()
    {
        var output = Transpiled(
            """
            public interface ITitled
            {
                string Title { get; }
            }

            [Transpile]
            public record Titled : ITitled
            {
                string ITitled.Title
                {
                    get => field + ".";
                } = "t";
            }
            """,
            "titled.ts"
        );

        var field = BackingFieldOf(output, "title", "Titled");
        await Assert.That(output).Contains($"this.{field} === other.{field}");
        await Assert.That(output).DoesNotContain("ITitled.Title");
    }

    [Test]
    public async Task RecordEquality_SkipsAnExplicitImplementationTheTargetDrops()
    {
        var result = TranspileHelper.Transpile(
            """
            [Ignore]
            public interface IHidden
            {
                int Code { get; set; }
            }

            [Transpile]
            public record Tag(string Name) : IHidden
            {
                int IHidden.Code { get; set; }
            }
            """
        );

        await Assert.That(result["tag.ts"]).Contains("this.name === other.name");
        await Assert.That(result["tag.ts"]).DoesNotContain("code");
    }

    [Test]
    public async Task AccessorsOverADeclaredField_AreNotFieldBacked()
    {
        var (result, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile, PlainObject]
            public record Draft
            {
                private string _title = "";

                public string Title
                {
                    get => _title;
                    set => _title = value;
                }
            }

            [Transpile]
            public class Holder
            {
                private int _count;

                public int Count
                {
                    get => _count;
                    set => _count = value;
                }
            }
            """
        );

        await Assert.That(result["draft.ts"]).Contains("export interface Draft {");
        await Assert.That(result["draft.ts"]).DoesNotContain("$Draft_");
        await Assert.That(result["holder.ts"]).DoesNotContain("$Holder_");

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();
    }

    [Test]
    public async Task ClassWithOnlyStaticBackingFields_NeedsNoToJson()
    {
        var output = Transpiled(
            """
            [Transpile]
            public class Defaults
            {
                public static string Name
                {
                    get => field;
                } = "n";
            }
            """,
            "defaults.ts"
        );

        await Assert.That(output).Contains("private static name$Defaults_");
        await Assert.That(output).DoesNotContain("toJSON");
    }

    [Test]
    public async Task PlainObject_ReportsAStaticFieldBackedPropertyItLeavesOut()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile, PlainObject]
            public record Draft
            {
                public static string Prefix
                {
                    get => field;
                    set => field = value.Trim();
                } = " p ";
            }
            """
        );

        await Assert.That(SingleUnsupported(diagnostics).Message).Contains("no static property");
    }

    [Test]
    public async Task LibraryImageWithTwoWrittenAccessors_IsNotSeenAsStorageByTheConsumer()
    {
        // Known limitation (FR-119): a referenced binary shows no syntax, no private
        // field and no [CompilerGenerated] accessor for such a property, so the
        // consumer does not know the base class declares a toJSON to override.

        var result = TranspileHelper.TranspileWithLibraryImage(
            """
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("lib")]

            namespace Lib;

            public class LibBase
            {
                public int Seen
                {
                    get => field;
                    set => field = value;
                }
            }
            """,
            """
            [assembly: TranspileAssembly]

            namespace App;

            public class Consumer : Lib.LibBase
            {
                public int Own
                {
                    get => field;
                    set => field = value;
                }
            }
            """
        );

        await Assert.That(result["app/consumer.ts"]).Contains("  toJSON(): unknown {");
        await Assert.That(result["app/consumer.ts"]).DoesNotContain("override toJSON");
    }

    [Test]
    public async Task DartTarget_ReportsAFieldBackedPropertyAndStubsItsGetter()
    {
        var (files, diagnostics) = DartTranspileHelper.Transpile(
            """
            [Transpile]
            public class Person
            {
                public string Name
                {
                    get => field;
                    set => field = value.Trim();
                } = "";
            }
            """
        );

        var output = files.Values.Single(content => content.Contains("class Person"));
        await Assert.That(output).Contains("get name => throw UnimplementedError();");
        await Assert.That(output).DoesNotContain("this.name");

        await Assert
            .That(diagnostics.Select(d => d.Message))
            .Contains(message =>
                message.Contains("'Person.Name' has a compiler-synthesized backing field")
            );
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ConsumerClass_OfALibraryImageWithAMixedProperty_OverridesToJson(
        bool referenceAssembly
    )
    {
        var library = """
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("lib")]

            namespace Lib;

            public class LibBase
            {
                public int Seen
                {
                    get => field;
                    set;
                }
            }
            """;

        var consumer = """
            [assembly: TranspileAssembly]

            namespace App;

            public class Consumer : Lib.LibBase
            {
                public int Own
                {
                    get => field;
                    set => field = value;
                }
            }
            """;

        var result = TranspileHelper.TranspileWithLibraryImage(
            library,
            consumer,
            referenceAssembly
        );

        await Assert.That(result["app/consumer.ts"]).Contains("  override toJSON(): unknown {");
    }

    private static string Transpiled(string source, string fileName)
    {
        var (result, diagnostics) = TranspileHelper.TranspileWithDiagnostics(source);

        if (diagnostics.Count > 0)
            throw new InvalidOperationException(
                string.Join(Environment.NewLine, diagnostics.Select(d => d.Message))
            );

        return result[fileName];
    }

    private static string BackingFieldOf(string output, string property, string className)
    {
        var match = Regex.Match(output, $@"\b{property}\${className}_[0-9a-z]+");

        return match.Success
            ? match.Value
            : throw new InvalidOperationException(
                $"No backing field of '{className}.{property}' in:{Environment.NewLine}{output}"
            );
    }

    private static MetanoDiagnostic SingleUnsupported(
        IReadOnlyList<MetanoDiagnostic> diagnostics
    ) => diagnostics.Single(d => d.Code == DiagnosticCodes.UnsupportedFeature);
}
