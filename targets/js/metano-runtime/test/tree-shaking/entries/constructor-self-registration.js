// A concrete class derived from a referenced library class, as generated code emits it: its
// descriptor, the module-local guard and the prologue that registers the pair on the first `new`,
// before `super()`. The base class and its descriptor stand
// in for the library package.
import { registerRuntimeType } from "./system/reflection/constructor-descriptor.js";

class LibraryCommand {}

const LibraryCommand$runtimeType = {
  kind: "class",
  name: "LibraryCommand",
  fullName: "Lib.LibraryCommand",
  namespace: "Lib",
  get ctor() {
    return LibraryCommand;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new LibraryCommand(),
  test: (v) => v instanceof LibraryCommand,
};

let Command$registered = false;

const Command$runtimeType = {
  kind: "class",
  name: "Command",
  fullName: "App.Command",
  namespace: "App",
  get ctor() {
    return Command;
  },
  base: () => LibraryCommand$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new Command(),
  test: (v) => v instanceof Command,
};

export class Command extends LibraryCommand {
  constructor() {
    if (!Command$registered) {
      Command$registered = true;
      registerRuntimeType(Command, () => Command$runtimeType);
    }

    super();
  }
}
