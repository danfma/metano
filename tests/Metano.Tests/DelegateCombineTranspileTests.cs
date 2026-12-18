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
            .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
            .Count();

        await Assert.That(reported).IsEqualTo(5);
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
