// Declarative BCL → JavaScript mappings for asynchronous sequences (#625).
//
// An IAsyncEnumerable<T> lowers to a JS AsyncIterable<T>, so `GetAsyncEnumerator()` is its
// `[Symbol.asyncIterator]()`. The CancellationToken argument has no counterpart and is
// dropped. `CancellationToken.None` is the absent token.

using System.Collections.Generic;
using System.Threading;
using Metano.Annotations;

[assembly: MapMethod(
    typeof(IAsyncEnumerable<>),
    nameof(IAsyncEnumerable<int>.GetAsyncEnumerator),
    JsTemplate = "$this[Symbol.asyncIterator]()"
)]
[assembly: MapProperty(
    typeof(CancellationToken),
    nameof(CancellationToken.None),
    JsTemplate = "undefined"
)]
