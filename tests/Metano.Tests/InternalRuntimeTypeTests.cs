namespace Metano.Tests;

/// <summary>
/// An internal class derived from a public class owns its runtime type descriptor and
/// its interface members stay public API (#819).
/// </summary>
public class InternalRuntimeTypeTests
{
    private const string Source = """
        [assembly: TranspileAssembly]
        [assembly: EmitPackage("probe-pkg")]

        public abstract class OwnerNode
        {
            internal void Dispose() { }
        }

        internal abstract class EffectNode : OwnerNode, IDisposable
        {
            void IDisposable.Dispose() => Dispose();
        }

        internal sealed class SplitEffect<T> : EffectNode { }

        public interface IWork { void Run(); int Size { get; } }
        public interface IWork2 { void Go(); }
        internal sealed class Job : IWork
        {
            void IWork.Run() { }
            int IWork.Size => 1;
        }
        internal class Job2 : IWork2
        {
            public void Go() { }
        }
        public static class Reactivity
        {
            public static IDisposable Effect<T>() => new SplitEffect<T>();
            public static IWork Make() => new Job();
            public static IWork2 Make2() => new Job2();
        }
        """;

    [Test]
    public async Task InternalDescendantOfAPublicClass_OwnsItsDescriptorWithItsInterfaces()
    {
        var result = TranspileHelper.Transpile(Source);

        await Assert
            .That(result["split-effect.ts"])
            .Contains("export const SplitEffect$runtimeType: ClassType<SplitEffect<unknown>>")
            .And.Contains("base: () => EffectNode$runtimeType,")
            .And.Contains("() => IDisposable$runtimeType,")
            .And.Contains("typeParameters: [\"T\"],");

        await Assert
            .That(result["effect-node.ts"])
            .Contains("export const EffectNode$runtimeType: ClassType<EffectNode>")
            .And.Contains("() => IDisposable$runtimeType,");

        await Assert
            .That(result["job.ts"])
            .Contains("static readonly $interfaces: readonly string[] = [\"IWork\"];");
    }

    [Test]
    public async Task InternalTypes_StayOutOfTheBarrel()
    {
        var result = TranspileHelper.Transpile(Source);

        await Assert
            .That(result["index.ts"])
            .DoesNotContain("EffectNode")
            .And.DoesNotContain("SplitEffect")
            .And.DoesNotContain("Job");
    }

    [Test]
    public async Task InheritedClaimingMember_StaysInternalAndTheForwarderIsPublishedOnTheImplementingClass()
    {
        var result = TranspileHelper.Transpile(Source);

        await Assert
            .That(result["owner-node.ts"])
            .Contains("/** @internal */\n  dispose(): void {");

        await Assert
            .That(result["effect-node.ts"])
            .Contains("override dispose(): void {")
            .And.Contains("super.dispose();");
    }

    [Test]
    public async Task SiblingSubclassOfTheClaimingMember_ExposesNoPublicMember()
    {
        var result = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            public abstract class OwnerNode { internal void Dispose() { } }
            internal abstract class EffectNode : OwnerNode, IDisposable
            {
                void IDisposable.Dispose() => Dispose();
            }
            public abstract class ComputedNode : OwnerNode { }
            public sealed class Computed<T> : ComputedNode { }
            internal sealed class SplitEffect<T> : EffectNode { }
            public static class Reactivity
            {
                public static IDisposable Effect<T>() => new SplitEffect<T>();
            }
            """
        );

        await Assert
            .That(result["owner-node.ts"])
            .Contains("/** @internal */\n  dispose(): void {");

        await Assert.That(result["computed-node.ts"]).DoesNotContain("dispose");
        await Assert.That(result["computed.ts"]).DoesNotContain("dispose");
        await Assert.That(result["effect-node.ts"]).Contains("override dispose(): void {");
    }

    [Test]
    public async Task PublicClaimingMember_KeepsTheForwarderDropped()
    {
        var result = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            public abstract class OwnerNode { public void Dispose() { } }
            public sealed class EffectNode : OwnerNode, IDisposable
            {
                void IDisposable.Dispose() => Dispose();
            }
            """
        );

        await Assert.That(result["effect-node.ts"]).DoesNotContain("dispose()");
        await Assert.That(result["owner-node.ts"]).DoesNotContain("@internal");
    }

    [Test]
    public async Task ClaimingMemberOnTheImplementingClass_IsTheOnePublicMember()
    {
        var result = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            public class Effect : IDisposable
            {
                internal void Dispose() { }
                void IDisposable.Dispose() => Dispose();
            }
            """
        );

        await Assert.That(result["effect.ts"]).Contains("  dispose(): void {");
        await Assert.That(result["effect.ts"]).DoesNotContain("@internal");
    }

    [Test]
    public async Task InternalMemberNoPublicContractRelies_StaysInternal()
    {
        var result = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            public class Plain
            {
                internal void Dispose() { }
                internal void Other() { }
            }

            public class Owner : Plain, IDisposable
            {
                void IDisposable.Dispose() => Dispose();
            }
            """
        );

        await Assert.That(result["plain.ts"]).Contains("/** @internal */\n  dispose(): void {");
        await Assert.That(result["plain.ts"]).Contains("/** @internal */\n  other(): void {");
        await Assert.That(result["owner.ts"]).Contains("override dispose(): void {");
    }

    [Test]
    public async Task PrivateProtectedClaimingMember_StaysInternalAndTheForwarderIsPublic()
    {
        var result = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            public class Owner
            {
                private protected string ToString(string? format, IFormatProvider? provider) => "x";
            }

            public sealed class Effect : Owner, IFormattable
            {
                string IFormattable.ToString(string? format, IFormatProvider? provider) =>
                    ToString(format, provider);
            }
            """
        );

        await Assert.That(result["owner.ts"]).Contains("/** @internal */\n  protected toString(");

        await Assert
            .That(result["effect.ts"])
            .Contains("override toString(")
            .And.Contains("super.toString(format, provider)");
    }

    [Test]
    public async Task InternalDescendantOfAnInternalBase_GetsNoDescriptorInAPackage()
    {
        var result = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("probe-pkg")]

            internal class WorkBase { public virtual int Run() => 1; }
            internal sealed class WorkDerived : WorkBase { public override int Run() => 2; }
            public static class Use { public static int Run() => new WorkDerived().Run(); }
            """
        );

        await Assert.That(result["work-base.ts"]).DoesNotContain("$runtimeType");
        await Assert.That(result["work-derived.ts"]).DoesNotContain("$runtimeType");
    }

    [Test]
    public async Task InternalDescendantWithoutEmitPackage_ListsTheTestedInterface()
    {
        var result = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            public abstract class OwnerNode { internal void Dispose() { } }
            internal abstract class EffectNode : OwnerNode, IDisposable
            {
                void IDisposable.Dispose() => Dispose();
            }
            internal sealed class SplitEffect<T> : EffectNode { }

            public static class Reactivity
            {
                public static IDisposable Effect<T>() => new SplitEffect<T>();
                public static bool Is(object o) => o is IDisposable;
            }
            """
        );

        await Assert
            .That(result["split-effect.ts"])
            .Contains(
                "static override readonly $interfaces: readonly string[] = [\"System.IDisposable\"];"
            );
        await Assert
            .That(result["effect-node.ts"])
            .Contains("static readonly $interfaces: readonly string[] = [\"System.IDisposable\"];");
    }

    [Test]
    public async Task InternalClassWithNoAncestor_GetsNoDescriptorInAPackage()
    {
        var result = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("probe-pkg")]

            internal sealed class Blob { public int Size => 1; }
            public static class Use { public static int Size() => new Blob().Size; }
            """
        );

        await Assert.That(result["blob.ts"]).DoesNotContain("$runtimeType");
    }

    [Test]
    public async Task UserInterfaceExplicitForwarder_ReportsConflictAndKeepsTheClaimInternal()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            public interface IRunner { void Run(); }
            public class Base { internal void Run() { } }
            public class Derived : Base, IRunner
            {
                void IRunner.Run() => Run();
            }
            """
        );

        await Assert.That(diagnostics.Select(d => d.Code)).Contains("MS0031");
        await Assert.That(files["base.ts"]).Contains("/** @internal */\n  run(): void {");
    }
}
