using Metano.Compiler.IR;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The TypeScript names of an event's accessors: <c>name$add</c> and
/// <c>name$remove</c>.
/// </summary>
internal static class EventAccessorNames
{
    public static string Of(string eventName, IrEventSubscriptionKind kind) =>
        kind switch
        {
            IrEventSubscriptionKind.Add => $"{eventName}$add",
            IrEventSubscriptionKind.Remove => $"{eventName}$remove",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
}
