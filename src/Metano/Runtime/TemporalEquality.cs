using Metano.Annotations;

// Typed Equals overloads compare the same components as Temporal's native equals.
// Object overloads still need type/null checks; DateTimeOffset compares instants,
// whereas ZonedDateTime.equals also compares the zone, so neither is mapped here.
[assembly: MapMethod(
    typeof(DateOnly),
    nameof(DateOnly.Equals),
    JsMethod = "equals",
    WhenParameterTypes = [typeof(DateOnly)]
)]
[assembly: MapMethod(
    typeof(TimeOnly),
    nameof(TimeOnly.Equals),
    JsMethod = "equals",
    WhenParameterTypes = [typeof(TimeOnly)]
)]
[assembly: MapMethod(
    typeof(DateTime),
    nameof(DateTime.Equals),
    JsMethod = "equals",
    WhenParameterTypes = [typeof(DateTime)]
)]

// `==` / `!=` (#867). `valueEquals` is null-safe, as lifted equality is, and compares a
// Duration by its length. A DateTimeOffset compares instants, which `valueEquals` (through
// ZonedDateTime.equals, sensitive to the zone) does not.
[assembly: MapMethod(
    typeof(DateOnly),
    "op_Equality",
    JsTemplate = "valueEquals($0, $1)",
    RuntimeImports = "valueEquals",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(DateOnly),
    "op_Inequality",
    JsTemplate = "!valueEquals($0, $1)",
    RuntimeImports = "valueEquals",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(TimeOnly),
    "op_Equality",
    JsTemplate = "valueEquals($0, $1)",
    RuntimeImports = "valueEquals",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(TimeOnly),
    "op_Inequality",
    JsTemplate = "!valueEquals($0, $1)",
    RuntimeImports = "valueEquals",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(DateTime),
    "op_Equality",
    JsTemplate = "valueEquals($0, $1)",
    RuntimeImports = "valueEquals",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(DateTime),
    "op_Inequality",
    JsTemplate = "!valueEquals($0, $1)",
    RuntimeImports = "valueEquals",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(TimeSpan),
    "op_Equality",
    JsTemplate = "valueEquals($0, $1)",
    RuntimeImports = "valueEquals",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(TimeSpan),
    "op_Inequality",
    JsTemplate = "!valueEquals($0, $1)",
    RuntimeImports = "valueEquals",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    "op_Equality",
    JsTemplate = "dateTimeOffsetEquals($0, $1)",
    RuntimeImports = "dateTimeOffsetEquals",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    "op_Inequality",
    JsTemplate = "!dateTimeOffsetEquals($0, $1)",
    RuntimeImports = "dateTimeOffsetEquals",
    WhenArgCount = 2
)]
