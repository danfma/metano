namespace Metano.Tests.Build;

public class ProgrammaticPropertyOptionTests
{
    [Test]
    [Arguments("Metano.Compiler.TypeScript")]
    [Arguments("Metano.Compiler.Dart")]
    public async Task PublicTranspileOption_AcceptsDocumentedPropertyArray(string assemblyName)
    {
        var commands = System
            .Reflection.Assembly.Load(assemblyName)
            .GetTypes()
            .Single(type => type.Name == "Commands");

        var property = commands
            .GetMethod("Transpile")!
            .GetParameters()
            .Single(parameter => parameter.Name == "property");

        await Assert.That(property.ParameterType).IsEqualTo(typeof(string[]));
    }
}

public partial class PropertyForwardingTests
{
    [Test]
    [NotInParallel]
    [Arguments("Metano.Compiler.TypeScript", "ts")]
    [Arguments("Metano.Compiler.Dart", "dart")]
    public async Task ProgrammaticCommands_PassDocumentedValuesWithoutJson(
        string assemblyName,
        string extension
    )
    {
        if (!Microsoft.Build.Locator.MSBuildLocator.IsRegistered)
            Microsoft.Build.Locator.MSBuildLocator.RegisterDefaults();

        var root = CreateIsolationRoot();

        try
        {
            var project = Path.Combine(root, "App.csproj");

            File.WriteAllText(
                project,
                $$"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net10.0</TargetFramework>
                    <DefineConstants Condition="'$(Style)' == 'API'">FROM_API</DefineConstants>
                  </PropertyGroup>
                  <ItemGroup>
                    <Reference Include="Metano"><HintPath>{{typeof(Metano.Annotations.TranspileAttribute).Assembly.Location}}</HintPath></Reference>
                  </ItemGroup>
                </Project>
                """
            );

            File.WriteAllText(
                Path.Combine(root, "Probe.cs"),
                """
                [Metano.Annotations.Transpile] public static class Probe
                {
                    public static string Read() =>
                #if FROM_API
                        "from-api";
                #else
                        "default";
                #endif
                }
                """
            );

            var restore = await RunDotnet(
                root,
                ["msbuild", project, "-t:Restore", "-maxcpucount:1", "-nologo"]
            );

            await Assert.That(restore.ExitCode).IsEqualTo(0);

            var commands = System
                .Reflection.Assembly.Load(assemblyName)
                .GetTypes()
                .Single(type => type.Name == "Commands");

            var method = commands.GetMethod("Transpile")!;
            var output = Path.Combine(root, "out");

            var arguments = method
                .GetParameters()
                .Select(parameter =>
                    parameter.Name switch
                    {
                        "project" => (object)project,
                        "output" => output,
                        "skipPackageJson" => true,
                        "property" => parameter.ParameterType == typeof(string[])
                            ? new[] { "Style=API" }
                            : (object)"Style=API",
                        _ => parameter.DefaultValue,
                    }
                )
                .ToArray();

            await (Task)method.Invoke(Activator.CreateInstance(commands), arguments)!;

            await Assert
                .That(File.ReadAllText(Path.Combine(output, "probe." + extension)))
                .Contains("from-api");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
