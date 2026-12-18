using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// Delegate combine and remove (FR-124, #810). What the emitted code prints is
/// covered by the <c>DelegateCombineProbes</c> conformance rows.
/// </summary>
public class DelegateCombineTranspileTests
{
    [Test]
    public async Task CompoundOnStorage_CallsTheRuntimeHelpers()
    {
        var output = TranspileUses(
            """
            public sealed class Holder
            {
                public Action? Field;

                public static Action? Shared;

                public Action? Auto { get; set; }
            }

            public sealed class Uses
            {
                public void Run(Holder holder, Action?[] slots, Action a)
                {
                    holder.Field += a;
                    holder.Auto -= a;
                    Holder.Shared += a;
                    slots[0] += a;
                    Action? local = null;
                    local += a;
                }
            }
            """
        );

        await Assert.That(output).Contains("holder.field = delegateAdd(holder.field, a);");
        await Assert.That(output).Contains("holder.auto = delegateRemove(holder.auto, a);");
        await Assert.That(output).Contains("Holder.shared = delegateAdd(Holder.shared, a);");
        await Assert.That(output).Contains("slots[0] = delegateAdd(slots[0] as");
        await Assert.That(output).Contains("local = delegateAdd(local, a);");
        await Assert.That(output).DoesNotContain("holder.field +=");
        await Assert.That(output).DoesNotContain("holder.auto -=");
        await Assert.That(output).DoesNotContain("local +=");
    }

    [Test]
    public async Task CompoundThroughACallReceiver_EvaluatesItOnce()
    {
        var output = TranspileUses(
            """
            public sealed class Holder
            {
                public Action? Field;

                public Holder Next() => this;
            }

            public sealed class Uses
            {
                public void Run(Holder holder, Action a) => holder.Next().Field += a;
            }
            """
        );

        await Assert.That(output).Contains("receiver$temp$0 = holder.next();");

        await Assert
            .That(output)
            .Contains("receiver$temp$0.field = delegateAdd(receiver$temp$0.field, a);");
    }

    [Test]
    public async Task Removal_IsAssertedOnlyWhereCSharpTypesItNonNullable()
    {
        var output = TranspileUses(
            """
            public sealed class Uses
            {
                public void Run(Action a, Action b)
                {
                    Action strict = a;
                    strict -= b;
                    Action? loose = a;
                    loose += b;
                    loose -= b;
                }
            }
            """
        );

        await Assert.That(output).Contains("strict = delegateRemove(strict, b)!;");
        await Assert.That(output).Contains("loose = delegateRemove(loose, b);");
    }

    [Test]
    public async Task OperatorsAndDelegateMethods_CallTheRuntimeHelpers()
    {
        var output = TranspileUses(
            """
            public sealed class Uses
            {
                public void Run(Action a, Action b, Action c)
                {
                    var sum = a + b;
                    var difference = sum - a;
                    var combined = (Action?)Delegate.Combine(a, b, c);
                    var removed = (Action?)Delegate.Remove(combined, b);
                    var none = Delegate.Combine();
                }
            }
            """
        );

        await Assert.That(output).Contains("delegateAdd(a, b)");
        await Assert.That(output).Contains("delegateRemove(sum, a)");
        await Assert.That(output).Contains("delegateAdd(delegateAdd(a, b), c)");
        await Assert.That(output).Contains("delegateRemove(combined, b)");
        await Assert.That(output).Contains("const none = null;");
    }

    [Test]
    public async Task InstanceMethodGroups_BindOneDelegatePerReceiverAndMethod()
    {
        var output = TranspileUses(
            """
            public sealed class Listener
            {
                public void Hear() { }
            }

            public sealed class Uses
            {
                public void Run(Listener listener)
                {
                    Action single = listener.Hear;
                    var combined = (Action?)Delegate.Combine(listener.Hear, listener.Hear);
                }
            }
            """
        );

        await Assert.That(output).Contains("const single = delegateBind(listener, listener.hear);");

        await Assert
            .That(output)
            .Contains(
                "delegateAdd(delegateBind(listener, listener.hear), delegateBind(listener, listener.hear))"
            );
    }

    [Test]
    public async Task EventSubscriptions_CallTheAccessorsInEveryPosition()
    {
        var output = TranspileUses(
            """
            public class Source
            {
                public event Action? Raised;
            }

            public sealed class Uses : Source
            {
                public void Run(Uses? other, Action a)
                {
                    Raised += a;
                    this.Raised -= a;
                    base.Raised += a;
                    other?.Raised += a;
                }
            }
            """
        );

        await Assert.That(output).Contains("this.raised$add(a);");
        await Assert.That(output).Contains("this.raised$remove(a);");
        await Assert.That(output).Contains("super.raised$add(a);");
        await Assert.That(output).Contains("other != null && other.raised$add(a);");
    }

    [Test]
    public async Task EventOfABclInterface_CallsTheImplementersAccessors()
    {
        var output = TranspileUses(
            """
            public sealed class Uses
            {
                public void Run(
                    System.ComponentModel.INotifyPropertyChanged source,
                    System.ComponentModel.PropertyChangedEventHandler handler
                )
                {
                    source.PropertyChanged += handler;
                }
            }
            """
        );

        await Assert.That(output).Contains("source.propertyChanged$add(handler);");
    }

    [Test]
    public async Task DelegateExtensionProperty_CombinesThroughItsAccessors()
    {
        var output = TranspileUses(
            """
            public sealed class Holder
            {
                public Action? Field;
            }

            public static class HolderExtensions
            {
                extension(Holder holder)
                {
                    public Action? Handler
                    {
                        get => holder.Field;
                        set => holder.Field = value;
                    }
                }
            }

            public sealed class Uses
            {
                public void Run(Holder holder, Action a) => holder.Handler += a;
            }
            """
        );

        await Assert
            .That(output)
            .Contains("handler$set(holder, delegateAdd(handler$get(holder), a));");
    }

    [Test]
    public async Task DelegateEquality_CallsTheRuntimeComparison()
    {
        var output = TranspileUses(
            """
            public sealed class Uses
            {
                public Action? Handler;

                public void Run(Action a, Action? b, Delegate general, object boxed)
                {
                    var same = a == b;
                    var different = Handler != a;
                    var called = a.Equals(b);
                    var widened = general.Equals(a);
                    var byReference = general == a;
                    var tuples = (a, 1) == (b, 1);
                    var none = b == null;
                    var reference = (object)a == boxed;
                }

                public void Tick() { }

                public bool Has(Action a) => a == Tick;
            }
            """
        );

        await Assert.That(output).Contains("const same = delegateEquals(a, b);");
        await Assert.That(output).Contains("const different = !delegateEquals(this.handler, a);");
        await Assert.That(output).Contains("const called = delegateEquals(a, b);");
        await Assert.That(output).Contains("const widened = delegateEquals(general, a);");
        // C# binds a Delegate-typed operand's == to object reference equality.
        await Assert.That(output).Contains("const byReference = general === a;");
        await Assert.That(output).Contains("delegateEquals(a, b) && 1 === 1");
        await Assert.That(output).Contains("const none = b == null;");
        await Assert.That(output).Contains("delegateEquals(a, delegateBind(this, this.tick))");
        await Assert.That(output).Contains("const reference = a === boxed;");
    }

    [Test]
    public async Task RecordDelegateFields_CompareThroughTheDefaultEquality()
    {
        var output = TranspileUses(
            """
            public sealed record Uses(Action Callback, Func<int, int>? Select);
            """
        );

        await Assert
            .That(output)
            .Contains("defaultEquals(this.callback, other.callback)")
            .And.Contains("defaultEquals(this.select, other.select)");
    }

    [Test]
    public async Task TupleElements_CompareAsDelegatesOnlyWhenBothSidesAreDelegateTypes()
    {
        var output = TranspileUses(
            """
            public sealed class Uses
            {
                public void Run(Action a, object boxed, Delegate general)
                {
                    var mixed = (a, 1) == (boxed, 1);
                    var widened = (general, 1) == (a, 1);
                }
            }
            """
        );

        await Assert.That(output).DoesNotContain("delegateEquals(");
    }

    [Test]
    public async Task ModuleFunctionsAndOverloads_EmitTheDelegateOperations()
    {
        var result = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            public sealed class Source
            {
                public event Action? Raised;
            }

            public sealed class Listener
            {
                public void Hear() { }
            }

            [ExportedAsModule]
            public static class Wiring
            {
                public static void Hook(Source source, Listener listener) =>
                    source.Raised += listener.Hear;

                public static bool Same(Action a, Action b) => a == b;
            }

            public sealed class Uses
            {
                public void Run(Listener listener)
                {
                    Action heard = listener.Hear;
                }

                public void Run(int times, Action a, Action b)
                {
                    var both = a + b;
                }
            }
            """
        );

        await Assert
            .That(result["wiring.ts"])
            .Contains("source.raised$add(delegateBind(listener, listener.hear));")
            .And.Contains("return delegateEquals(a, b);");

        await Assert
            .That(result["uses.ts"])
            .Contains("delegateBind(listener, listener.hear)")
            .And.Contains("delegateAdd(a, b)");
    }

    [Test]
    public async Task ExtensionMethodGroups_ReportAnError()
    {
        var errors = ErrorsOf(
            """
            using System.Linq;

            [assembly: TranspileAssembly]

            public sealed class Target;

            public static class Extensions
            {
                public static void Classic(this Target target) { }

                extension(Target target)
                {
                    public void InBlock() { }
                }
            }

            public sealed class Uses
            {
                public void Run(Target target, int[] numbers, Action a)
                {
                    a += target.Classic;
                    Action block = target.InBlock;
                    Func<bool> bcl = numbers.Any;
                    Action<Target> unbound = Extensions.Classic;
                    target.Classic();
                }
            }
            """
        );

        const string Reason =
            "is not supported: a method group over an extension method is not lowered; pass a lambda that calls it.";

        await Assert
            .That(errors)
            .IsEquivalentTo([
                $"'target.Classic' {Reason}",
                $"'target.InBlock' {Reason}",
                $"'numbers.Any' {Reason}",
            ]);
    }

    [Test]
    public async Task GetInvocationList_ReportsAnUnmodeledMember()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            public sealed class Uses
            {
                public int Count(Action a) => a.GetInvocationList().Length;
            }
            """
        );

        await Assert
            .That(string.Join("\n", diagnostics.Select(d => d.Message)))
            .IsEqualTo(
                "'MulticastDelegate.GetInvocationList' is not supported: the runtime does not hand out a delegate's invocation list."
            );
    }

    [Test]
    public async Task UnloweredShapes_ReportAnError()
    {
        var errors = ErrorsOf(
            """
            using System.Collections.ObjectModel;

            [assembly: TranspileAssembly]

            public sealed class Source
            {
                public static event Action? Shared;

                public static void Hook(Action a) => Shared += a;
            }

            public sealed class Uses
            {
                public void Run(Action a, ObservableCollection<int> numbers, dynamic bag)
                {
                    bag.Handler += a;
                    object sum = a + bag;
                    Source.Shared -= a;
                    numbers.CollectionChanged += (sender, args) => { };
                    var spread = Delegate.Combine(new Delegate?[] { a, a });
                    var same = bag == null || a?.Equals(a) == true;
                    var named = Delegate.Remove(value: a, source: a);
                }
            }
            """
        );

        await Assert
            .That(errors)
            .IsEquivalentTo([
                "'Shared += a' is not supported: static events are not lowered.",
                "'bag.Handler += a' is not supported: a delegate operation on 'dynamic' is not lowered.",
                "'a + bag' is not supported: a delegate operation on 'dynamic' is not lowered.",
                "'Source.Shared -= a' is not supported: static events are not lowered.",
                "'numbers.CollectionChanged += (sender, args) => { }' is not supported: only an event of a transpiled class or of an interface is lowered.",
                "'Delegate.Combine(new Delegate?[] { a, a })' is not supported: pass the delegates one by one, in order and without names.",
                "'.Equals(a)' is not supported: test for null, then call Equals.",
                "'Delegate.Remove(value: a, source: a)' is not supported: pass the delegates one by one, in order and without names.",
            ]);
    }

    [Test]
    public async Task DartTarget_ReportsEveryDelegateOperation()
    {
        var (_, diagnostics) = TranspileHelper.TranspileDart(
            """
            using System;
            using Metano.Annotations;

            [Transpile]
            public class Uses
            {
                public event Action? Raised;

                public Action? Handler;

                public void Run(Uses? other, Action a)
                {
                    Handler += a;
                    Raised -= a;
                    other?.Handler += a;
                    var sum = a + a;
                    var combined = Delegate.Combine(a, a);
                }
            }
            """
        );

        var reported = diagnostics
            .Where(d => d.Severity == MetanoDiagnosticSeverity.Error)
            .Select(d => d.Message)
            .ToList();

        await Assert
            .That(reported)
            .IsEquivalentTo([
                "'Handler += a' is not supported: this target has no multicast delegates.",
                "'Raised -= a' is not supported: this target has no multicast delegates.",
                "'.Handler += a' is not supported: this target has no multicast delegates.",
                "'a + a' is not supported: this target has no multicast delegates.",
                "'Delegate.Combine(a, a)' is not supported: this target has no multicast delegates.",
            ]);
    }

    [Test]
    public async Task DartTarget_KeepsItsNativeDelegateEquality()
    {
        var (files, diagnostics) = TranspileHelper.TranspileDart(
            """
            using System;
            using Metano.Annotations;

            [Transpile]
            public class Uses
            {
                public bool Same(Action a, Action b) => a == b && !a.Equals(b);
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert.That(string.Join("\n", files.Values)).Contains("a == b && !a.equals(b)");
    }

    private static string TranspileUses(string source)
    {
        var result = TranspileHelper.Transpile("[assembly: TranspileAssembly]\n" + source);

        return result["uses.ts"];
    }

    private static List<string> ErrorsOf(string source)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(source);

        return diagnostics
            .Where(d => d.Severity == MetanoDiagnosticSeverity.Error)
            .Select(d => d.Message)
            .ToList();
    }
}
