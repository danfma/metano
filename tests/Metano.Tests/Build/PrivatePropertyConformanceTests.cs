using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Metano.Tests.Build;

public partial class PropertyForwardingTests
{
    [Test]
    [Arguments("bun")]
    [Arguments("node")]
    public async Task PrivateSdkProperties_ForwardingConformanceRow_MatchesDotnet(string runtime)
    {
        var root = CreateIsolationRoot();

        try
        {
            var appRoot = Directory.CreateDirectory(Path.Combine(root, "App")).FullName;
            var libraryRoot = Directory.CreateDirectory(Path.Combine(root, "Library")).FullName;
            var project = Path.Combine(appRoot, "App.csproj");
            var generatorPath = Path.Combine(root, "PropertyRowGenerator.dll");

            var generator = CSharpCompilation.Create(
                "PropertyRowGenerator",
                [
                    CSharpSyntaxTree.ParseText(
                        """
                        using System.Linq;
                        using Microsoft.CodeAnalysis;
                        [Generator] public sealed class PropertyRowGenerator : IIncrementalGenerator
                        {
                            public void Initialize(IncrementalGeneratorInitializationContext context)
                            {
                                context.RegisterSourceOutput(context.CompilationProvider, (output, compilation) =>
                                {
                                    var value = (string)((IFieldSymbol)compilation.GetTypeByMetadataName("LibraryRow").GetMembers("Value").Single()).ConstantValue;
                                    output.AddSource("Probe.g.cs", "[Metano.Annotations.Transpile] public static class Probe { public static string Read() => "
                                        + Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(value, true) + "; }");
                                });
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

            var targets = Path.Combine(
                AppContext.BaseDirectory,
                "MetanoBuild/Metano.Build.Common.targets"
            );

            var compiler = Path.Combine(AppContext.BaseDirectory, "Metano.Compiler.TypeScript.dll");

            File.WriteAllText(
                project,
                $$"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType>
                    <StartupObject>ConsumerEntry</StartupObject><_PrivateSdkFlag>consumer</_PrivateSdkFlag>
                  </PropertyGroup>
                  <ItemGroup>
                    <CompilerVisibleProperty Include="_PrivateSdkFlag;StartupObject" />
                    <Analyzer Include="{{generatorPath}}" />
                    <ProjectReference Include="../Library/Library.csproj" />
                    <Reference Include="Metano"><HintPath>{{typeof(Metano.Annotations.TranspileAttribute).Assembly.Location}}</HintPath></Reference>
                  </ItemGroup>
                  <Import Project="{{targets}}" />
                  <Target Name="Forward" DependsOnTargets="_MetanoProjectProperties">
                    <Exec Command="dotnet &quot;{{compiler}}&quot; -p &quot;{{project}}&quot; -o out --skip-package-json @(_MetanoPropertyArg->'%(Argument)', ' ')" />
                  </Target>
                </Project>
                """
            );

            File.WriteAllText(
                Path.Combine(libraryRoot, "Library.csproj"),
                """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType>
                    <StartupObject>LibraryEntry</StartupObject><_PrivateSdkFlag>library</_PrivateSdkFlag>
                    <DefineConstants Condition="'$(_PrivateSdkFlag)' == 'library'">LIBRARY_DEFAULT</DefineConstants>
                  </PropertyGroup>
                </Project>
                """
            );

            File.WriteAllText(
                Path.Combine(libraryRoot, "Library.cs"),
                """
                public static class LibraryRow
                {
                    public const string Value =
                #if LIBRARY_DEFAULT
                        "library-default";
                #else
                        "consumer-override";
                #endif
                }
                public static class LibraryEntry { public static void Main() { } }
                """
            );

            File.WriteAllText(
                Path.Combine(appRoot, "Probe.cs"),
                """
                public static class ConsumerEntry { public static void Main() => System.Console.WriteLine(Probe.Read()); }
                """
            );

            var build = await RunDotnet(appRoot, ["build", project, "-maxcpucount:1", "-nologo"]);

            await Assert.That(build.ExitCode).IsEqualTo(0);

            var dotnet = await RunDotnet(appRoot, ["bin/Debug/net10.0/App.dll"]);

            await Assert.That(dotnet.ExitCode).IsEqualTo(0);
            await Assert.That(dotnet.Output.Trim()).IsEqualTo("library-default");

            var forwarded = await RunDotnet(
                appRoot,
                ["msbuild", project, "-t:Forward", "-maxcpucount:1", "-nologo"]
            );

            await Assert.That(forwarded.ExitCode).IsEqualTo(0);

            File.WriteAllText(
                Path.Combine(appRoot, "row.ts"),
                "import { Probe } from './out/probe.ts'; console.log(Probe.read());"
            );

            var bundle = await RunForwardingRuntime(
                appRoot,
                "bun",
                ["build", "row.ts", "--target=node", "--outfile=row.mjs"]
            );

            await Assert.That(bundle.ExitCode).IsEqualTo(0);

            var row = await RunForwardingRuntime(
                appRoot,
                runtime,
                [runtime == "bun" ? "row.ts" : "row.mjs"]
            );

            Console.WriteLine(
                $"B5.privateSdkForwarding {runtime}: {row.Output.Trim()} (.NET: {dotnet.Output.Trim()})"
            );

            await Assert.That(row.ExitCode).IsEqualTo(0);
            await Assert.That(row.Output.Trim()).IsEqualTo(dotnet.Output.Trim());
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static async Task<MsBuildRun> RunForwardingRuntime(
        string root,
        string runtime,
        string[] arguments
    )
    {
        var start = new System.Diagnostics.ProcessStartInfo(runtime, arguments)
        {
            WorkingDirectory = root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        using var process = System.Diagnostics.Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        return new MsBuildRun(process.ExitCode, await output + await error);
    }
}
