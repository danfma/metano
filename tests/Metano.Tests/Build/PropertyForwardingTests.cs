using System.Diagnostics;
using System.Xml.Linq;
using Metano.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Metano.Tests.Build;

public partial class PropertyForwardingTests
{
    [Test]
    public async Task PropertyParser_PreservesValuesAndUsesLastCaseInsensitiveName()
    {
        var properties = MsBuildPropertyParser.Parse(["Style=A", "style=B=C; D", "Empty="]);

        await Assert.That(properties["Style"]).IsEqualTo("B=C; D");
        await Assert.That(properties["Empty"]).IsEqualTo("");
        await Assert.That(properties.Count).IsEqualTo(2);
    }

    [Test]
    [Arguments("Style")]
    [Arguments("=B")]
    [Arguments("bad name=B")]
    public async Task PropertyParser_RejectsMalformedFlags(string property)
    {
        await Assert.That(() => MsBuildPropertyParser.Parse([property])).Throws<FormatException>();
    }

    [Test]
    public async Task GeneratorSeesDefaultsStandaloneAndOuterPropertiesThroughExec()
    {
        var root = Directory
            .CreateDirectory(
                Path.Combine(
                    Directory.GetCurrentDirectory(),
                    "tests/Metano.Tests/obj/property-forwarding-" + Guid.NewGuid().ToString("N")
                )
            )
            .FullName;

        try
        {
            await VerifyGeneratorProperties(root);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task VerifyGeneratorProperties(string root)
    {
        var generator = CSharpCompilation.Create(
            "StyleGenerator",
            [
                CSharpSyntaxTree.ParseText(
                    """
                    using Microsoft.CodeAnalysis;
                    [Generator]
                    public sealed class StyleGenerator : IIncrementalGenerator
                    {
                        public void Initialize(IncrementalGeneratorInitializationContext context)
                        {
                            var style = context.AnalyzerConfigOptionsProvider.Select((options, _) =>
                            {
                                options.GlobalOptions.TryGetValue("build_property.Style", out var value);
                                options.GlobalOptions.TryGetValue("build_property.Extra", out var extra);
                                return (value ?? "missing") + "/" + (extra ?? "missing");
                            });
                            context.RegisterSourceOutput(style, (output, value) => output.AddSource("Probe.g.cs",
                                "[Metano.Annotations.Transpile] public static class Probe { public static string Read() => "
                                + Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(value, true) + "; }"));
                        }
                    }
                    """
                ),
            ],
            [
                .. TranspileHelper.BaseReferences,
                MetadataReference.CreateFromFile(typeof(Compilation).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(CSharpCompilation).Assembly.Location),
            ],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );

        var generatorPath = Path.Combine(root, "StyleGenerator.dll");
        var emitted = generator.Emit(generatorPath);

        await Assert.That(emitted.Success).IsTrue();

        var targets = Path.Combine(AppContext.BaseDirectory, "MetanoBuild");
        var compiler = Path.Combine(AppContext.BaseDirectory, "Metano.Compiler.TypeScript.dll");
        var dart = Path.Combine(AppContext.BaseDirectory, "Metano.Compiler.Dart.dll");
        var project = Path.Combine(root, "App.csproj");
        var style = "B 'single' \"double\" $HOME `echo injected`; & | \\";

        var document = new XDocument(
            new XElement(
                "Project",
                new XAttribute("Sdk", "Microsoft.NET.Sdk"),
                new XElement(
                    "PropertyGroup",
                    new XElement("TargetFramework", "net10.0"),
                    new XElement("Style", "B"),
                    new XElement("Quoted", style),
                    new XElement("Extra", "default"),
                    new XElement("MetanoForwardedProperties", "Extra;Configuration;Quoted")
                ),
                new XElement(
                    "ItemGroup",
                    new XElement("Analyzer", new XAttribute("Include", generatorPath)),
                    new XElement(
                        "Reference",
                        new XAttribute("Include", "Metano"),
                        new XElement(
                            "HintPath",
                            typeof(Metano.Annotations.TranspileAttribute).Assembly.Location
                        )
                    ),
                    new XElement(
                        "CompilerVisibleProperty",
                        new XAttribute("Include", "Style;Extra")
                    )
                ),
                new XElement(
                    "Import",
                    new XAttribute("Project", Path.Combine(targets, "Metano.Build.Common.targets"))
                ),
                new XElement(
                    "Target",
                    new XAttribute("Name", "Forward"),
                    new XAttribute("DependsOnTargets", "_MetanoProjectProperties"),
                    new XElement(
                        "Exec",
                        new XAttribute(
                            "Command",
                            "python3 collect.py @(_MetanoPropertyArg->'%(Argument)', ' ')"
                        )
                    ),
                    new XElement(
                        "Exec",
                        new XAttribute(
                            "Command",
                            $"dotnet \"{compiler}\" -p \"{project}\" -o out --skip-package-json @(_MetanoPropertyArg->'%(Argument)', ' ')"
                        )
                    )
                )
            )
        );

        document.Save(project);

        File.WriteAllText(
            Path.Combine(root, "collect.py"),
            "import json, sys\nwith open('arguments.json', 'w') as output: json.dump(sys.argv[1:], output)\n"
        );

        var restore = await RunDotnet(
            root,
            ["msbuild", project, "-t:Restore", "-maxcpucount:1", "-nologo"]
        );

        await Assert.That(restore.ExitCode).IsEqualTo(0);

        var defaults = await RunDotnet(
            root,
            [compiler, "-p", project, "-o", "defaults", "--skip-package-json"]
        );

        await Assert.That(defaults.ExitCode).IsEqualTo(0);

        await Assert
            .That(File.ReadAllText(Path.Combine(root, "defaults/probe.ts")))
            .Contains("\"B/default\"");

        // Both CLIs accept repeated flags and the workspace re-runs the generator with them.
        var standalone = await RunDotnet(
            root,
            [
                compiler,
                "-p",
                project,
                "-o",
                "standalone",
                "--skip-package-json",
                "--property",
                "Style=A",
                "--property",
                "Extra=CLI",
            ]
        );

        await Assert.That(standalone.ExitCode).IsEqualTo(0);

        await Assert
            .That(File.ReadAllText(Path.Combine(root, "standalone/probe.ts")))
            .Contains("\"A/CLI\"");

        var dartRun = await RunDotnet(
            root,
            [dart, "-p", project, "-o", "dart", "--property", "Style=A", "--property", "Extra=CLI"]
        );

        await Assert.That(dartRun.ExitCode).IsEqualTo(0);

        await Assert
            .That(File.ReadAllText(Path.Combine(root, "dart/probe.dart")))
            .Contains("A/CLI");

        var forwarded = await RunDotnet(
            root,
            ["msbuild", project, "-t:Forward", "-p:Extra=outer", "-maxcpucount:1", "-nologo"]
        );

        await Assert.That(forwarded.ExitCode).IsEqualTo(0);

        await Assert
            .That(File.ReadAllText(Path.Combine(root, "out/probe.ts")))
            .Contains("\"B/outer\"");

        var forwardedArguments = System.Text.Json.JsonSerializer.Deserialize<string[]>(
            File.ReadAllText(Path.Combine(root, "arguments.json"))
        )!;

        await Assert.That(forwardedArguments).Contains("Quoted=" + style);
    }

    private static async Task<MsBuildRun> RunDotnet(string root, string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);
        await process.WaitForExitAsync(timeout.Token);

        var combined = await output + await error;
        Console.WriteLine(combined);
        return new MsBuildRun(process.ExitCode, combined);
    }
}
