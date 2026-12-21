/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import type { ClassType } from "metano-runtime";
import { SerializerContext, type TypeSpec } from "metano-runtime/system/json";
import { Stats } from "./stats.js";

export const KebabCaseJsonContext$runtimeType: ClassType<KebabCaseJsonContext> = {
  kind: "class",
  name: "KebabCaseJsonContext",
  fullName: "SampleJsonContracts.KebabCaseJsonContext",
  namespace: "SampleJsonContracts",
  get ctor() {
    return KebabCaseJsonContext;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new KebabCaseJsonContext(),
  test: (v: unknown): v is KebabCaseJsonContext => v instanceof KebabCaseJsonContext,
};

export class KebabCaseJsonContext extends SerializerContext {
  static readonly $typeName: string = "SampleJsonContracts.KebabCaseJsonContext";
  private static readonly _default =
    /* @__PURE__ */ new KebabCaseJsonContext() as KebabCaseJsonContext;
  private _stats?: TypeSpec<Stats>;

  static get default(): KebabCaseJsonContext {
    return KebabCaseJsonContext._default;
  }

  get stats(): TypeSpec<Stats> {
    return (this._stats ??= this.createSpec({
      type: Stats,
      factory: (p: Record<string, unknown>) =>
        new Stats(p.count as number, p.ratio as number, p.userName as string),
      properties: [
        {
          ts: "count",
          json: "count",
          type: { kind: "primitive", numberType: "System.Int32" },
        },
        {
          ts: "ratio",
          json: "ratio",
          type: { kind: "primitive", numberType: "System.Double" },
        },
        {
          ts: "userName",
          json: "user-name",
          type: { kind: "primitive" },
        },
      ],
    }));
  }
}
