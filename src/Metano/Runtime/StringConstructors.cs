// Declarative BCL → JavaScript mappings for the constructors of `System.String` (#695). A
// `char` is a one-code-unit string and a `char[]` a JS array of them, so `new string(chars)`
// joins the array and `new string(c, count)` repeats the char. Without a mapping the call
// printed `new Object(chars)`. The pointer overloads and the range overload
// `new string(chars, start, length)` stay unmapped and report MS0001.

using Metano.Annotations;

[assembly: MapMethod(
    typeof(string),
    MapMethodAttribute.ConstructorName,
    JsTemplate = "$0.join(\"\")",
    WhenParameterTypes = [typeof(char[])]
)]
[assembly: MapMethod(
    typeof(string),
    MapMethodAttribute.ConstructorName,
    JsTemplate = "$0.repeat($1)",
    WhenParameterTypes = [typeof(char), typeof(int)]
)]

// `new string(span)` over a `ReadOnlySpan<char>`: the span is the string it views (spec 011
// FR-059), so the string is the argument itself. The extractor reports a span over chars that
// are not a string (a `char[]`, a `Span<char>`) before the call.
[assembly: MapMethod(
    typeof(string),
    MapMethodAttribute.ConstructorName,
    JsTemplate = "$0",
    WhenParameterTypes = [typeof(ReadOnlySpan<char>)]
)]
