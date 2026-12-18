using System.Collections.Concurrent;

namespace Metano.Packaging.Dependencies;

/// <summary>
/// Records the cross-package npm dependencies a run's emitted code requires, keyed by
/// package name and pre-formatted to a version specifier. Every entry lands in the
/// run-wide requirements; while a file group is being transformed inside
/// <see cref="BeginGroup"/>, the entry is also attributed to that group so the per-group
/// cache (ADR-0023) can persist it and restore it when the group is reused (#299).
/// </summary>
/// <remarks>
/// Thread-safe: the per-group transform loop fans out across worker threads. The group
/// attribution flows through an <see cref="AsyncLocal{T}"/>, so each worker records into
/// the group it is transforming. Requirements of one package merge commutatively
/// (<see cref="PackageRequirement"/>), so the result does not depend on the order the
/// workers record in.
/// </remarks>
public sealed class CrossPackageDependencyLedger
{
    private readonly ConcurrentDictionary<string, PackageRequirement> _all = new(
        StringComparer.Ordinal
    );

    private readonly AsyncLocal<ConcurrentDictionary<string, PackageRequirement>?> _currentGroup =
        new();

    /// <summary>The packages declared at more than one version, by package name.</summary>
    public IReadOnlyList<PackageVersionConflict> Conflicts =>
        [
            .. _all.Where(entry => entry.Value.HasConflictingDeclarations)
                .OrderBy(entry => entry.Key, StringComparer.Ordinal)
                .Select(entry => entry.Value.ConflictFor(entry.Key)),
        ];

    /// <summary>
    /// A copy of the version written for every dependency recorded or restored so far.
    /// </summary>
    public IReadOnlyDictionary<string, string> SnapshotWrittenVersions() =>
        _all.ToDictionary(
            entry => entry.Key,
            entry => entry.Value.WrittenVersion.Value,
            StringComparer.Ordinal
        );

    /// <summary>Records a version declared in C#.</summary>
    public void RecordDeclared(string packageName, string version) =>
        Require(packageName, PackageRequirement.Declared(version));

    /// <summary>
    /// Records the version the transpiler itself requires, which a declared one overrides.
    /// </summary>
    public void RecordBuiltIn(string packageName, string version) =>
        Require(packageName, PackageRequirement.BuiltIn(version));

    /// <summary>
    /// Adds the dependencies a reused group recorded on the run that produced it, so the
    /// run-wide map matches what transforming that group would have recorded.
    /// </summary>
    /// <remarks>
    /// The restored versions are current because the per-group cache fingerprint covers
    /// every dependency version the IR declares, so a version bump discards the cache.
    /// </remarks>
    public void Restore(IReadOnlyDictionary<string, PackageRequirement> dependencies)
    {
        foreach (var (packageName, requirement) in dependencies)
            Merge(_all, packageName, requirement);
    }

    /// <summary>
    /// Attributes every dependency recorded on the current execution flow to a new group
    /// until the returned recording is disposed.
    /// </summary>
    public GroupRecording BeginGroup()
    {
        var recording = new GroupRecording(this, _currentGroup.Value);
        _currentGroup.Value = recording.Entries;

        return recording;
    }

    private void Require(string packageName, PackageRequirement requirement)
    {
        Merge(_all, packageName, requirement);

        if (_currentGroup.Value is { } group)
            Merge(group, packageName, requirement);
    }

    private static void Merge(
        ConcurrentDictionary<string, PackageRequirement> requirements,
        string packageName,
        PackageRequirement requirement
    ) =>
        requirements.AddOrUpdate(packageName, requirement, (_, existing) =>
            existing.Merge(requirement)
        );

    /// <summary>The dependencies attributed to one file group.</summary>
    public sealed class GroupRecording : IDisposable
    {
        private readonly CrossPackageDependencyLedger _ledger;
        private readonly ConcurrentDictionary<string, PackageRequirement>? _enclosingGroup;

        internal GroupRecording(
            CrossPackageDependencyLedger ledger,
            ConcurrentDictionary<string, PackageRequirement>? enclosingGroup
        )
        {
            _ledger = ledger;
            _enclosingGroup = enclosingGroup;
        }

        internal ConcurrentDictionary<string, PackageRequirement> Entries { get; } =
            new(StringComparer.Ordinal);

        /// <summary>
        /// An ordinal-sorted copy of the dependencies recorded so far, so the per-group
        /// cache serializes them independently of worker-thread scheduling.
        /// </summary>
        public IReadOnlyDictionary<string, PackageRequirement> SnapshotDependencies() =>
            new SortedDictionary<string, PackageRequirement>(Entries, StringComparer.Ordinal);

        public void Dispose() => _ledger._currentGroup.Value = _enclosingGroup;
    }
}
