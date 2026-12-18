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

// Operators (#867). The extractor lowers a Temporal operator to a call of its `op_` method, so
// these render like the named members above; an operator without a mapping (the DateTime to
// DateTimeOffset conversion, which depends on the local time zone) reports MS0076.
[assembly: MapMethod(
    typeof(DateTime),
    "op_Addition",
    JsTemplate = "addDateTimeTicks($0, durationTicks($1))",
    RuntimeImports = "addDateTimeTicks, durationTicks",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    "op_Addition",
    JsTemplate = "addDateTimeTicks($0, durationTicks($1))",
    RuntimeImports = "addDateTimeTicks, durationTicks",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(DateTime),
    "op_Subtraction",
    JsTemplate = "addDateTimeTicks($0, -durationTicks($1))",
    RuntimeImports = "addDateTimeTicks, durationTicks",
    WhenParameterTypes = [typeof(DateTime), typeof(TimeSpan)]
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    "op_Subtraction",
    JsTemplate = "addDateTimeTicks($0, -durationTicks($1))",
    RuntimeImports = "addDateTimeTicks, durationTicks",
    WhenParameterTypes = [typeof(DateTimeOffset), typeof(TimeSpan)]
)]
[assembly: MapMethod(
    typeof(DateTime),
    "op_Subtraction",
    JsTemplate = "durationFromTicks(dateTimeDifference($0, $1))",
    RuntimeImports = "durationFromTicks, dateTimeDifference",
    WhenParameterTypes = [typeof(DateTime), typeof(DateTime)]
)]
[assembly: MapMethod(
    typeof(DateTimeOffset),
    "op_Subtraction",
    JsTemplate = "durationFromTicks(dateTimeDifference($0, $1))",
    RuntimeImports = "durationFromTicks, dateTimeDifference",
    WhenParameterTypes = [typeof(DateTimeOffset), typeof(DateTimeOffset)]
)]
[assembly: MapMethod(
    typeof(TimeOnly),
    "op_Subtraction",
    JsTemplate = "subtractTimeOnly($0, $1)",
    RuntimeImports = "subtractTimeOnly",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(TimeSpan),
    "op_Addition",
    JsTemplate = "addTimeSpan($0, $1)",
    RuntimeImports = "addTimeSpan",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(TimeSpan),
    "op_Subtraction",
    JsTemplate = "addTimeSpan($0, $1, true)",
    RuntimeImports = "addTimeSpan",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(TimeSpan),
    "op_UnaryNegation",
    JsTemplate = "negateTimeSpan($0)",
    RuntimeImports = "negateTimeSpan",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(TimeSpan),
    "op_Multiply",
    JsTemplate = "scaleTimeSpan($0, $1)",
    RuntimeImports = "scaleTimeSpan",
    WhenParameterTypes = [typeof(TimeSpan), typeof(double)]
)]
[assembly: MapMethod(
    typeof(TimeSpan),
    "op_Multiply",
    JsTemplate = "multiplyByTimeSpan($0, $1)",
    RuntimeImports = "multiplyByTimeSpan",
    WhenParameterTypes = [typeof(double), typeof(TimeSpan)]
)]
[assembly: MapMethod(
    typeof(TimeSpan),
    "op_Division",
    JsTemplate = "scaleTimeSpan($0, $1, true)",
    RuntimeImports = "scaleTimeSpan",
    WhenParameterTypes = [typeof(TimeSpan), typeof(double)]
)]
[assembly: MapMethod(
    typeof(TimeSpan),
    "op_Division",
    JsTemplate = "timeSpanRatio($0, $1)",
    RuntimeImports = "timeSpanRatio",
    WhenParameterTypes = [typeof(TimeSpan), typeof(TimeSpan)]
)]
