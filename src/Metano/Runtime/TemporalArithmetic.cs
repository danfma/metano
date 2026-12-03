using Metano.Annotations;

// Calendar operations constrain month ends, and the helpers preserve .NET's year range.
[assembly: MapMethod(
    typeof(DateOnly),
    nameof(DateOnly.AddDays),
    JsTemplate = "addCalendarUnits($this, $0, \"days\")",
    RuntimeImports = "addCalendarUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateOnly),
    nameof(DateOnly.AddMonths),
    JsTemplate = "addCalendarUnits($this, $0, \"months\")",
    RuntimeImports = "addCalendarUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateOnly),
    nameof(DateOnly.AddYears),
    JsTemplate = "addCalendarUnits($this, $0, \"years\")",
    RuntimeImports = "addCalendarUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTime),
    nameof(DateTime.AddMonths),
    JsTemplate = "addCalendarUnits($this, $0, \"months\")",
    RuntimeImports = "addCalendarUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTime),
    nameof(DateTime.AddYears),
    JsTemplate = "addCalendarUnits($this, $0, \"years\")",
    RuntimeImports = "addCalendarUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    nameof(DateTimeOffset.AddMonths),
    JsTemplate = "addCalendarUnits($this, $0, \"months\")",
    RuntimeImports = "addCalendarUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    nameof(DateTimeOffset.AddYears),
    JsTemplate = "addCalendarUnits($this, $0, \"years\")",
    RuntimeImports = "addCalendarUnits",
    WhenArgCount = 1
)]

// Double amounts use DateTime's integral/fractional tick truncation, not Temporal's integer units.
[assembly: MapMethod(
    typeof(DateTime),
    nameof(DateTime.AddDays),
    JsTemplate = "addDateTimeUnits($this, $0, 864000000000)",
    RuntimeImports = "addDateTimeUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTime),
    nameof(DateTime.AddHours),
    JsTemplate = "addDateTimeUnits($this, $0, 36000000000)",
    RuntimeImports = "addDateTimeUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTime),
    nameof(DateTime.AddMinutes),
    JsTemplate = "addDateTimeUnits($this, $0, 600000000)",
    RuntimeImports = "addDateTimeUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTime),
    nameof(DateTime.AddSeconds),
    JsTemplate = "addDateTimeUnits($this, $0, 10000000)",
    RuntimeImports = "addDateTimeUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTime),
    nameof(DateTime.AddMilliseconds),
    JsTemplate = "addDateTimeUnits($this, $0, 10000)",
    RuntimeImports = "addDateTimeUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTime),
    nameof(DateTime.AddMicroseconds),
    JsTemplate = "addDateTimeUnits($this, $0, 10)",
    RuntimeImports = "addDateTimeUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    nameof(DateTimeOffset.AddDays),
    JsTemplate = "addDateTimeUnits($this, $0, 864000000000)",
    RuntimeImports = "addDateTimeUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    nameof(DateTimeOffset.AddHours),
    JsTemplate = "addDateTimeUnits($this, $0, 36000000000)",
    RuntimeImports = "addDateTimeUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    nameof(DateTimeOffset.AddMinutes),
    JsTemplate = "addDateTimeUnits($this, $0, 600000000)",
    RuntimeImports = "addDateTimeUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    nameof(DateTimeOffset.AddSeconds),
    JsTemplate = "addDateTimeUnits($this, $0, 10000000)",
    RuntimeImports = "addDateTimeUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    nameof(DateTimeOffset.AddMilliseconds),
    JsTemplate = "addDateTimeUnits($this, $0, 10000)",
    RuntimeImports = "addDateTimeUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    nameof(DateTimeOffset.AddMicroseconds),
    JsTemplate = "addDateTimeUnits($this, $0, 10)",
    RuntimeImports = "addDateTimeUnits",
    WhenArgCount = 1
)]

[assembly: MapMethod(
    typeof(DateTime),
    nameof(DateTime.AddTicks),
    JsTemplate = "addDateTimeTicks($this, $0)",
    RuntimeImports = "addDateTimeTicks",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    nameof(DateTimeOffset.AddTicks),
    JsTemplate = "addDateTimeTicks($this, $0)",
    RuntimeImports = "addDateTimeTicks",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(DateTime),
    nameof(DateTime.Add),
    JsTemplate = "addDateTimeTicks($this, durationTicks($0))",
    RuntimeImports = "addDateTimeTicks, durationTicks",
    WhenParameterTypes = [typeof(TimeSpan)]
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    nameof(DateTimeOffset.Add),
    JsTemplate = "addDateTimeTicks($this, durationTicks($0))",
    RuntimeImports = "addDateTimeTicks, durationTicks",
    WhenParameterTypes = [typeof(TimeSpan)]
)]
[assembly: MapMethod(
    typeof(DateTime),
    nameof(DateTime.Subtract),
    JsTemplate = "addDateTimeTicks($this, -durationTicks($0))",
    RuntimeImports = "addDateTimeTicks, durationTicks",
    WhenParameterTypes = [typeof(TimeSpan)]
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    nameof(DateTimeOffset.Subtract),
    JsTemplate = "addDateTimeTicks($this, -durationTicks($0))",
    RuntimeImports = "addDateTimeTicks, durationTicks",
    WhenParameterTypes = [typeof(TimeSpan)]
)]
[assembly: MapMethod(
    typeof(DateTime),
    nameof(DateTime.Subtract),
    JsTemplate = "durationFromTicks(dateTimeDifference($this, $0))",
    RuntimeImports = "durationFromTicks, dateTimeDifference",
    WhenParameterTypes = [typeof(DateTime)]
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    nameof(DateTimeOffset.Subtract),
    JsTemplate = "durationFromTicks(dateTimeDifference($this, $0))",
    RuntimeImports = "durationFromTicks, dateTimeDifference",
    WhenParameterTypes = [typeof(DateTimeOffset)]
)]

// The overloads with an out wrappedDays argument remain unsupported.
[assembly: MapMethod(
    typeof(TimeOnly),
    nameof(TimeOnly.Add),
    JsTemplate = "addTimeOnly($this, $0)",
    RuntimeImports = "addTimeOnly",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(TimeOnly),
    nameof(TimeOnly.AddHours),
    JsTemplate = "addTimeOnlyUnits($this, $0, 36000000000)",
    RuntimeImports = "addTimeOnlyUnits",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(TimeOnly),
    nameof(TimeOnly.AddMinutes),
    JsTemplate = "addTimeOnlyUnits($this, $0, 600000000)",
    RuntimeImports = "addTimeOnlyUnits",
    WhenArgCount = 1
)]

[assembly: MapMethod(
    typeof(TimeSpan),
    nameof(TimeSpan.Add),
    JsTemplate = "addTimeSpan($this, $0)",
    RuntimeImports = "addTimeSpan",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(TimeSpan),
    nameof(TimeSpan.Subtract),
    JsTemplate = "addTimeSpan($this, $0, true)",
    RuntimeImports = "addTimeSpan",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(TimeSpan),
    nameof(TimeSpan.Negate),
    JsTemplate = "negateTimeSpan($this)",
    RuntimeImports = "negateTimeSpan",
    WhenArgCount = 0
)]
[assembly: MapMethod(
    typeof(TimeSpan),
    nameof(TimeSpan.Duration),
    JsTemplate = "absoluteTimeSpan($this)",
    RuntimeImports = "absoluteTimeSpan",
    WhenArgCount = 0
)]
[assembly: MapMethod(
    typeof(TimeSpan),
    nameof(TimeSpan.Multiply),
    JsTemplate = "scaleTimeSpan($this, $0)",
    RuntimeImports = "scaleTimeSpan",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(TimeSpan),
    nameof(TimeSpan.Divide),
    JsTemplate = "scaleTimeSpan($this, $0, true)",
    RuntimeImports = "scaleTimeSpan",
    WhenParameterTypes = [typeof(double)]
)]
[assembly: MapMethod(
    typeof(TimeSpan),
    nameof(TimeSpan.Divide),
    JsTemplate = "timeSpanRatio($this, $0)",
    RuntimeImports = "timeSpanRatio",
    WhenParameterTypes = [typeof(TimeSpan)]
)]
