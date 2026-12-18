/**
 * `System.Threading.Lock` (.NET 9). The generated code runs on a single thread, so it only serves
 * as the gate of a `lock` statement; the class keeps the type's identity for type tests, overload
 * dispatch and `GetType()`.
 */
export class Lock {
  /** Keeps TypeScript from treating any object as a `Lock`. */
  declare readonly isThreadingLock: true;
}
