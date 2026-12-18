// Declarative BCL → JavaScript mappings for System.Threading.Tasks.Task.
//
// Task<T> and Task lower to JS Promise<T> and Promise<void> respectively. The static
// factory methods on Task become equivalent calls on Promise, or on the runtime when
// .NET's argument checks have to be kept.

using Metano.Annotations;

// Task.CompletedTask → Promise.resolve()
[assembly: MapProperty(typeof(Task), nameof(Task.CompletedTask), JsTemplate = "Promise.resolve()")]

// Task.FromResult(x) → Promise.resolve(x)
[assembly: MapMethod(typeof(Task), nameof(Task.FromResult), JsTemplate = "Promise.resolve($0)")]

// Task.Delay(int) and Task.Delay(TimeSpan) → the runtime delay, which rejects what
// .NET rejects. The overloads that take a CancellationToken or a TimeProvider stay
// unmapped and report MS0001 (FR-120).
[assembly: MapMethod(
    typeof(Task),
    nameof(Task.Delay),
    WhenParameterTypes = [typeof(int)],
    JsTemplate = "taskDelay($0)",
    RuntimeImports = "taskDelay"
)]
[assembly: MapMethod(
    typeof(Task),
    nameof(Task.Delay),
    WhenParameterTypes = [typeof(TimeSpan)],
    JsTemplate = "taskDelayTimeSpan($0)",
    RuntimeImports = "taskDelayTimeSpan"
)]
