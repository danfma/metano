using Metano.Annotations;

// Timeout.Infinite → -1, and Timeout.InfiniteTimeSpan → the TimeSpan of -1 ms: the
// delays that never elapse.
[assembly: MapProperty(
    typeof(System.Threading.Timeout),
    nameof(System.Threading.Timeout.Infinite),
    JsTemplate = "-1"
)]
[assembly: MapProperty(
    typeof(System.Threading.Timeout),
    nameof(System.Threading.Timeout.InfiniteTimeSpan),
    JsTemplate = "timeSpanFromMilliseconds(-1)",
    RuntimeImports = "timeSpanFromMilliseconds"
)]
