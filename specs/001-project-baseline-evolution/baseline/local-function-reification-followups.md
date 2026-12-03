# Local-function reification follow-up (#722 / #851)

FR-056 / FR-099 ([#782](https://github.com/danfma/metano/issues/782)) intentionally
limit the additional default and typed recursive-pattern triggers to local functions,
including lambdas nested inside them. The following independent C# shapes are the
follow-up inventory for #722 / #851, not supported shapes or claims of verified
runtime failures.

Compile each member below **separately** in this wrapper, with the usual
`using System; using Metano.Annotations;` imports. Do not combine the local
control with another case: a sibling trigger can reify the whole class and hide
the gap.

```csharp
[Transpile] public class Box<T>
{
    // Insert exactly one member from the cases below.
}
```

## Default expressions and literals

```csharp
public T Method() => default(T);
public T Lambda() => ((Func<T>)(() => default(T)))();
```

Repeat independently with `default` instead of `default(T)`. For `new Box<int>()`,
.NET returns `0`; for `Box<bool>`, `false`. With no other trigger, the current
descriptor-free target path emits `null`. Reference-constrained defaults are a
control: add `where T : class` to the wrapper and expect `null`, without reification.

## Boxing the default

```csharp
public object? Method() => default(T);
public object? Lambda() => ((Func<object?>)(() => default(T)))();
```

For `Box<int>`, .NET returns boxed `0`, not `null`. Local-function reification
supports the control below, not these standalone shapes:

```csharp
public object? Local() { object? Make() => default(T); return Make(); }
```

## Typed recursive patterns

```csharp
public bool Method(object value) => value is T { };
public bool Lambda(object value) => ((Func<bool>)(() => value is T { }))();
```

For `Box<int>`, compare inputs `1`, `"wrong"`, and `null`: .NET returns
`true`, `false`, and `false`. Inspect the emitted descriptor and repeat with
`Box<string>`; do not infer correctness from a non-null check alone.

## Generic-struct defaults (#851)

Use this additional declaration and insert each member separately in `Box<T>`:

```csharp
[Transpile] public struct Inner<U>
{
    public U Value;
    public bool Is(object value) => value is U;
}
// Independent Box<T> members:
public Inner<T> Method() => default;
public Inner<T> Lambda() => ((Func<Inner<T>>)(() => default))();
```

For `Box<int>`, inspect `.Value` (expected `0`) and `.Is(1)` (expected `true`)
and `.Is("wrong")` (expected `false`). Both zero-value construction and the
descriptor passed to the struct need comparison against .NET.

## Previously identified standalone-lambda scope candidates

These remain unverified standalone-lambda follow-ups, not supported local-function shapes:

```csharp
// Constructor case in Box<T>, with no other trigger:
public T[] Items;
public Box() { Func<T[]> f = () => new T[1]; Items = f(); }

// Separate static-method case in Box<T>:
public static T[] Make() { Func<T[]> f = () => new T[1]; return f(); }

// Separate instance-method case, using Inner<U> above:
public Inner<T> Make() => ((Func<Inner<T>>)(() => default))();
```

For the arrays compare the first element for `int`/`bool`, including the static
root's descriptor transport. For the struct compare the value and type tests
above. No issue mutation is part of this inventory.
