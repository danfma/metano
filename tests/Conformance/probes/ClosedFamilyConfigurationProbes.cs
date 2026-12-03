using Metano.Annotations;
using Metano.Annotations.TypeScript;

namespace Conformance;

[ClosedFamily("type")]
public closed record ConfiguredCommand;

public sealed record ConfiguredRegistered(string Kind) : ConfiguredCommand;

public static class ClosedFamilyConfigurationProbes
{
    [Emit("$0.type")]
    private static string Discriminant(ConfiguredCommand command) => "ConfiguredRegistered";

    public static string ConfiguredTagKeepsDomainKind()
    {
        var command = new ConfiguredRegistered("account");

        return Discriminant(command) + "|" + command.Kind;
    }
}
