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
