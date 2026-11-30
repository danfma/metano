using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Metano.Tests.Build;

public partial class PropertyForwardingTests
{
    [Test]
    public async Task AutomaticForwarding_ExcludesIdentityReservedPathsAndEmptyValues()
    {
        var root = CreateIsolationRoot();

        try
        {
            var project = Path.Combine(root, "App.csproj");

            var targets = Path.Combine(
                AppContext.BaseDirectory,
                "MetanoBuild/Metano.Build.Common.targets"
            );

            File.WriteAllText(
                project,
                $$"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                    <RootNamespace>ConsumerIdentity</RootNamespace>
                    <GeneratedFilesOutputPath>{{root}}/generated</GeneratedFilesOutputPath>
                    <Style>custom</Style>
                    <_PrivateSdkFlag>consumer</_PrivateSdkFlag>
                    <StartupObject>ConsumerEntry</StartupObject>
                    <MetanoForwardedProperties>ExplicitEmpty;Empty;Style</MetanoForwardedProperties>
                  </PropertyGroup>
                  <ItemGroup>
                    <CompilerVisibleProperty Include="MSBuildProjectDirectory;ProjectDir;RootNamespace;TargetFrameworkIdentifier;TargetFrameworkVersion;EntryPointFilePath;GeneratedFilesOutputPath;Empty;ImplicitEmpty;Style;_PrivateSdkFlag;StartupObject" />
                  </ItemGroup>
                  <Import Project="{{targets}}" />
                  <Target Name="Forward" DependsOnTargets="_MetanoProjectProperties">
                    <Exec Command="python3 collect.py @(_MetanoPropertyArg->'%(Argument)', ' ')" />
                  </Target>
                </Project>
                """
            );

            WriteArgumentCollector(root);

            var result = await RunDotnet(
                root,
                ["msbuild", project, "-t:Forward", "-maxcpucount:1", "-nologo"]
            );

            await Assert.That(result.ExitCode).IsEqualTo(0);

            var arguments = ReadForwardedArguments(root);

            await Assert.That(arguments).Contains("Configuration=Debug");
            await Assert.That(arguments).Contains("Platform=AnyCPU");
            await Assert.That(arguments).Contains("TargetFramework=net10.0");
            await Assert.That(arguments).Contains("Style=custom");
            await Assert.That(arguments).Contains("ExplicitEmpty=");
            await Assert.That(arguments).Contains("Empty=");

            await Assert
                .That(arguments.Any(argument => argument.StartsWith("ImplicitEmpty=")))
                .IsFalse();

            await Assert
                .That(
                    arguments
                        .Where(argument => argument.Contains('='))
                        .Select(argument => argument.Split('=')[0])
                )
                .IsEquivalentTo([
                    "Configuration",
                    "Platform",
                    "TargetFramework",
                    "Style",
                    "ExplicitEmpty",
                    "Empty",
                ]);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task ReferencedProjectGenerator_KeepsItsNamespaceAndNonemptyDefaults()
    {
        var root = CreateIsolationRoot();

        try
        {
            var libraryRoot = Directory.CreateDirectory(Path.Combine(root, "Library")).FullName;
            var appRoot = Directory.CreateDirectory(Path.Combine(root, "App")).FullName;
            var generatorPath = Path.Combine(root, "IdentityGenerator.dll");

            var generator = CSharpCompilation.Create(
                "IdentityGenerator",
                [
                    CSharpSyntaxTree.ParseText(
                        """
                        using Microsoft.CodeAnalysis;
                        [Generator] public sealed class IdentityGenerator : IIncrementalGenerator
                        {
                            public void Initialize(IncrementalGeneratorInitializationContext context)
                            {
                                var identity = context.AnalyzerConfigOptionsProvider.Select((options, _) =>
                                {
                                    options.GlobalOptions.TryGetValue("build_property.RootNamespace", out var name);
                                    options.GlobalOptions.TryGetValue("build_property.LibraryOption", out var value);
                                    return (name ?? "Missing") + ":" + (value ?? "Missing");
                                });
                                context.RegisterSourceOutput(identity, (output, value) => output.AddSource("Identity.g.cs",
                            "namespace " + (value.EndsWith(":library-default") ? value.Split(':')[0] : "WrongOption") + "; public static class GeneratedIdentity { public static string Read() => "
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

            await Assert.That(generator.Emit(generatorPath).Success).IsTrue();

            var library = Path.Combine(libraryRoot, "Library.csproj");

            new XDocument(
                new XElement(
                    "Project",
                    new XAttribute("Sdk", "Microsoft.NET.Sdk"),
                    new XElement(
                        "PropertyGroup",
                        new XElement("TargetFramework", "net10.0"),
                        new XElement("RootNamespace", "LibraryIdentity"),
                        new XElement("LibraryOption", "library-default")
                    ),
                    new XElement(
                        "ItemGroup",
                        new XElement("Analyzer", new XAttribute("Include", generatorPath)),
                        new XElement(
                            "CompilerVisibleProperty",
                            new XAttribute("Include", "LibraryOption")
                        )
                    )
                )
            ).Save(library);

            var app = Path.Combine(appRoot, "App.csproj");

            var targets = Path.Combine(
                AppContext.BaseDirectory,
                "MetanoBuild/Metano.Build.Common.targets"
            );

            var compiler = Path.Combine(AppContext.BaseDirectory, "Metano.Compiler.TypeScript.dll");

            new XDocument(
                new XElement(
                    "Project",
                    new XAttribute("Sdk", "Microsoft.NET.Sdk"),
                    new XElement(
                        "PropertyGroup",
                        new XElement("TargetFramework", "net10.0"),
                        new XElement("RootNamespace", "ConsumerIdentity")
                    ),
                    new XElement(
                        "ItemGroup",
                        new XElement("ProjectReference", new XAttribute("Include", library)),
                        new XElement(
                            "CompilerVisibleProperty",
                            new XAttribute("Include", "LibraryOption")
                        ),
                        new XElement(
                            "Reference",
                            new XAttribute("Include", "Metano"),
                            new XElement(
                                "HintPath",
                                typeof(Metano.Annotations.TranspileAttribute).Assembly.Location
                            )
                        )
                    ),
                    new XElement("Import", new XAttribute("Project", targets)),
                    new XElement(
                        "Target",
                        new XAttribute("Name", "Forward"),
                        new XAttribute("DependsOnTargets", "_MetanoProjectProperties"),
                        new XElement(
                            "Exec",
                            new XAttribute(
                                "Command",
                                $"dotnet \"{compiler}\" -p \"{app}\" -o out --skip-package-json @(_MetanoPropertyArg->'%(Argument)', ' ')"
                            )
                        )
                    )
                )
            ).Save(app);

            File.WriteAllText(
                Path.Combine(appRoot, "Probe.cs"),
                "[Metano.Annotations.Transpile] public static class Probe { public static string Read() => LibraryIdentity.GeneratedIdentity.Read(); }"
            );

            var build = await RunDotnet(appRoot, ["build", app, "-maxcpucount:1", "-nologo"]);
            await Assert.That(build.ExitCode).IsEqualTo(0);

            var forwarded = await RunDotnet(
                appRoot,
                ["msbuild", app, "-t:Forward", "-maxcpucount:1", "-nologo"]
            );

            await Assert.That(forwarded.ExitCode).IsEqualTo(0);
            await Assert.That(File.Exists(Path.Combine(appRoot, "out/probe.ts"))).IsTrue();
            await Assert.That(forwarded.Output).DoesNotContain("ConsumerIdentity:Missing");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateIsolationRoot() =>
        Directory
            .CreateDirectory(
                Path.Combine(
                    AppContext.BaseDirectory,
                    "property-isolation-" + Guid.NewGuid().ToString("N")
                )
            )
            .FullName;

    private static void WriteArgumentCollector(string root) =>
        File.WriteAllText(
            Path.Combine(root, "collect.py"),
            "import json, sys\nwith open('arguments.json', 'w') as output: json.dump(sys.argv[1:], output)\n"
        );

    private static string[] ReadForwardedArguments(string root) =>
        System.Text.Json.JsonSerializer.Deserialize<string[]>(
            File.ReadAllText(Path.Combine(root, "arguments.json"))
        )!;
}
