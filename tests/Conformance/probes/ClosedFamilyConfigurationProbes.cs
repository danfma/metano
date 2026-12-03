using System.Text.Json.Serialization;
using Metano.Annotations;
using Metano.Annotations.TypeScript;

namespace Conformance;

[ClosedFamily("type")]
public closed record ConfiguredCommand;

public sealed record ConfiguredRegistered(string Kind) : ConfiguredCommand;

[ClosedFamily("__proto__")]
public closed record PrototypeConfiguredCommand;

public sealed record PrototypeConfiguredRegistered : PrototypeConfiguredCommand;

[ClosedFamily("tag")]
[JsonPolymorphic(TypeDiscriminatorPropertyName = "__proto__")]
[JsonDerivedType(typeof(PrototypeWireRegistered), "registered")]
public closed record PrototypeWireCommand;

public sealed record PrototypeWireRegistered : PrototypeWireCommand;

public static class ClosedFamilyConfigurationProbes
{
    [Emit("$0.type")]
    private static string Discriminant(ConfiguredCommand command) => "ConfiguredRegistered";

    public static string ConfiguredTagKeepsDomainKind()
    {
        var command = new ConfiguredRegistered("account");

        return Discriminant(command) + "|" + command.Kind;
    }

    public static string PrototypeConfigurationFallsBack() =>
        FallbackDiscriminant(new PrototypeConfiguredRegistered());

    public static string PrototypeWireNameSuppressesAccessor() =>
        HasObjectPrototype(new PrototypeWireRegistered()) ? "prototype" : "tag";

    [Emit("$0.kind")]
    private static string FallbackDiscriminant(PrototypeConfiguredCommand command) =>
        "PrototypeConfiguredRegistered";

    [Emit("Reflect.get($0, \"__proto__\") === Object.getPrototypeOf($0)")]
    private static bool HasObjectPrototype(PrototypeWireCommand command) => true;
}
