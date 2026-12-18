// System.Threading.Lock → the `metano-runtime` `Lock` class (#783), which only serves as the gate
// of a `lock` statement. Its members stay unmapped.

using Metano.Annotations;

[assembly: ExportFromBcl(
    typeof(System.Threading.Lock),
    ExportedName = "Lock",
    FromPackage = "metano-runtime"
)]
[assembly: MapMethod(
    typeof(System.Threading.Lock),
    MapMethodAttribute.ConstructorName,
    JsTemplate = "new Lock()",
    RuntimeImports = "Lock"
)]
