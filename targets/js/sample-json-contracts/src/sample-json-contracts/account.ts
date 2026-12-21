/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import type { ClassType } from "metano-runtime";

export const Account$runtimeType: ClassType<Account> = {
  kind: "class",
  name: "Account",
  fullName: "SampleJsonContracts.Account",
  namespace: "SampleJsonContracts",
  get ctor() {
    return Account;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new Account(),
  test: (v: unknown): v is Account => v instanceof Account,
};

export class Account {
  static readonly $typeName: string = "SampleJsonContracts.Account";
  declare name: string;

  /** @internal */
  declare version: number;

  /** @internal */
  declare id: string;

  declare hits: number;

  constructor() {
    this.name = "";
    this.version = 0;
    this.id = "";
    this.hits = 0;
  }
}
