namespace Metano.Tests.Build;

public partial class PropertyForwardingTests
{
    [Test]
    public async Task AutomaticForwarding_PreservesMultiTargetReferenceSelection()
    {
        var root = CreateIsolationRoot();

        try
        {
            var appRoot = Directory.CreateDirectory(Path.Combine(root, "App")).FullName;
            var libraryRoot = Directory.CreateDirectory(Path.Combine(root, "Lib")).FullName;
            var app = Path.Combine(appRoot, "App.csproj");

            var targets = Path.Combine(
                AppContext.BaseDirectory,
                "MetanoBuild/Metano.Build.Common.targets"
            );

            var compiler = Path.Combine(AppContext.BaseDirectory, "Metano.Compiler.TypeScript.dll");

            File.WriteAllText(
                Path.Combine(libraryRoot, "Lib.csproj"),
                """
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFrameworks>net8.0;net9.0</TargetFrameworks></PropertyGroup>
                </Project>
                """
            );

            File.WriteAllText(
                Path.Combine(libraryRoot, "Lib.cs"),
                """
                public static class Lib
                {
                #if NET9_0
                    public static string Net9Only() => "net9";
                #endif
                }
                """
            );

            File.WriteAllText(
                app,
                $$"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
                  <ItemGroup>
                    <ProjectReference Include="../Lib/Lib.csproj" />
                    <Reference Include="Metano"><HintPath>{{typeof(Metano.Annotations.TranspileAttribute).Assembly.Location}}</HintPath></Reference>
                  </ItemGroup>
                  <Import Project="{{targets}}" />
                  <Target Name="Forward" DependsOnTargets="_MetanoProjectProperties">
                    <Exec Command="dotnet &quot;{{compiler}}&quot; -p &quot;{{app}}&quot; -o out --skip-package-json @(_MetanoPropertyArg->'%(Argument)', ' ')" />
                  </Target>
                </Project>
                """
            );

            File.WriteAllText(
                Path.Combine(appRoot, "Probe.cs"),
                "[Metano.Annotations.Transpile] public static class Probe { public static string Read() => Lib.Net9Only(); }"
            );

            var build = await RunDotnet(appRoot, ["build", app, "-maxcpucount:1", "-nologo"]);

            await Assert.That(build.ExitCode).IsEqualTo(0);

            var forwarded = await RunDotnet(
                appRoot,
                ["msbuild", app, "-t:Forward", "-maxcpucount:1", "-nologo"]
            );

            await Assert.That(forwarded.ExitCode).IsEqualTo(0);
            await Assert.That(File.Exists(Path.Combine(appRoot, "out/probe.ts"))).IsTrue();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
