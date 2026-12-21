/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import type { ClassType } from "metano-runtime";
import {
  SerializerContext,
  type JsonWriteOptions,
  type TypeSpec,
} from "metano-runtime/system/json";
import { Priority } from "./priority.js";
import { TodoItem } from "./todo-item.js";

let JsonContext$class!: typeof JsonContext;

export const JsonContext$runtimeType: ClassType<JsonContext> = {
  kind: "class",
  name: "JsonContext",
  fullName: "SampleTodo.JsonContext",
  namespace: "SampleTodo",
  get ctor() {
    return JsonContext$class;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new JsonContext$class(),
  test: (v: unknown): v is JsonContext => v instanceof JsonContext$class,
};

export class JsonContext extends SerializerContext {
  static {
    JsonContext$class = JsonContext;
  }

  static readonly $typeName: string = "SampleTodo.JsonContext";
  private static readonly _default = /* @__PURE__ */ new JsonContext() as JsonContext;
  private _todoItem?: TypeSpec<TodoItem>;

  static get default(): JsonContext {
    return JsonContext._default;
  }

  protected override get writeOptions(): JsonWriteOptions {
    return { writeIndented: true };
  }

  get todoItem(): TypeSpec<TodoItem> {
    return (this._todoItem ??= this.createSpec({
      type: TodoItem,
      factory: (p: Record<string, unknown>) =>
        new TodoItem(p.title as string, p.completed as boolean, p.priority as Priority),
      properties: [
        {
          ts: "title",
          json: "title",
          type: { kind: "primitive" },
        },
        {
          ts: "completed",
          json: "completed",
          type: { kind: "primitive", typeName: "System.Boolean" },
        },
        {
          ts: "priority",
          json: "priority",
          type: { kind: "enum", values: Priority, typeName: "SampleTodo.Priority" },
        },
      ],
    }));
  }
}
