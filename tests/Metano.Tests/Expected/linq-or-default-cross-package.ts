import { List } from "metano-runtime/system/collections";
import type { ClassType } from "metano-runtime";
import { lastOrDefault, linq } from "metano-runtime/system/linq";
import { Stage } from "@acme/domain/acme/domain";

export const Pipeline$runtimeType: ClassType<Pipeline> = {
  kind: "class",
  name: "Pipeline",
  fullName: "App.Pipeline",
  namespace: "App",
  get ctor() { return Pipeline; },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new Pipeline(),
  test: (v: unknown): v is Pipeline => v instanceof Pipeline,
};

export class Pipeline {
  static readonly $typeName: string = "App.Pipeline";

  current(xs: List<Stage>): Stage {
    return linq(xs, lastOrDefault(undefined, Stage.Draft));
  }
}
