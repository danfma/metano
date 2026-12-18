using Metano.Packaging.Dependencies;

namespace Metano.Tests.Caching;

/// <summary>
/// Issue #299: reused groups restore cached dependencies while transformed groups record
/// fresh ones on other worker threads, so the outcome must not depend on their order.
/// </summary>
public class CrossPackageDependencyLedgerTests
{
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RestoredAndRecordedVersions_MergeToTheHighest_InEitherOrder(bool restoreFirst)
    {
        var ledger = new CrossPackageDependencyLedger();

        if (restoreFirst)
        {
            ledger.Restore(Restored("@acme/shared", "1.2.3"));
            ledger.RecordDeclared("@acme/shared", "2.0.0");
        }
        else
        {
            ledger.RecordDeclared("@acme/shared", "2.0.0");
            ledger.Restore(Restored("@acme/shared", "1.2.3"));
        }

        await Assert.That(ledger.SnapshotWrittenVersions()["@acme/shared"]).IsEqualTo("2.0.0");
    }

    [Test]
    public async Task SnapshotDependencies_ListsGroupEntriesInOrdinalOrder()
    {
        var ledger = new CrossPackageDependencyLedger();

        var snapshot = RecordedGroup(ledger);
        ledger.RecordDeclared("outside-group", "1.0.0");

        await Assert.That(string.Join(",", snapshot.Keys)).IsEqualTo("@acme/shared,decimal.js,zod");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DeclaredVersion_BeatsTheBuiltInOne_InEitherOrder(bool builtInFirst)
    {
        var ledger = new CrossPackageDependencyLedger();

        if (builtInFirst)
        {
            ledger.RecordBuiltIn("@acme/shared", "^9.0.0");
            ledger.RecordDeclared("@acme/shared", "^1.0.0");
        }
        else
        {
            ledger.RecordDeclared("@acme/shared", "^1.0.0");
            ledger.RecordBuiltIn("@acme/shared", "^9.0.0");
        }

        await Assert.That(ledger.SnapshotWrittenVersions()["@acme/shared"]).IsEqualTo("^1.0.0");
        await Assert.That(ledger.Conflicts).IsEmpty();
    }

    [Test]
    [Arguments("^1.9.0", "^1.10.0", "^1.10.0,^1.9.0", "^1.10.0")]
    [Arguments("^1.10.0", "^1.9.0", "^1.10.0,^1.9.0", "^1.10.0")]
    [Arguments("^1.0.0-beta", "^1.0.0", "^1.0.0,^1.0.0-beta", "^1.0.0")]
    [Arguments("workspace:*", "^0.1.0", "^0.1.0,workspace:*", "^0.1.0")]
    public async Task ConflictingDeclaredVersions_ResolveToTheHighest_InEitherOrder(
        string first,
        string second,
        string highestFirst,
        string expectedWritten
    )
    {
        var ledger = new CrossPackageDependencyLedger();

        ledger.RecordDeclared("@acme/shared", first);
        ledger.RecordDeclared("@acme/shared", second);

        var conflict = ledger.Conflicts.Single();

        await Assert.That(string.Join(",", conflict.DeclaredVersions)).IsEqualTo(highestFirst);

        await Assert
            .That(ledger.SnapshotWrittenVersions()["@acme/shared"])
            .IsEqualTo(conflict.WrittenVersion.Value);

        await Assert.That(conflict.WrittenVersion.Value).IsEqualTo(expectedWritten);
    }

    private static IReadOnlyDictionary<string, PackageRequirement> RecordedGroup(
        CrossPackageDependencyLedger ledger
    )
    {
        using var recording = ledger.BeginGroup();

        ledger.RecordDeclared("zod", "^3.0.0");
        ledger.RecordDeclared("@acme/shared", "1.2.3");
        ledger.RecordDeclared("decimal.js", "^10.0.0");

        return recording.SnapshotDependencies();
    }

    private static Dictionary<string, PackageRequirement> Restored(
        string packageName,
        string version
    ) => new() { [packageName] = PackageRequirement.Declared(version) };
}
