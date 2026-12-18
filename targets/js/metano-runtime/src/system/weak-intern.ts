/**
 * The value `cache` holds for `key`, created on the first request and held
 * weakly: the same key yields the same value for as long as anyone holds it.
 */
export function internWeakly<K extends object, V extends object>(
  cache: WeakMap<K, WeakRef<V>>,
  key: K,
  create: () => V,
): V {
  const existing = cache.get(key)?.deref();

  if (existing !== undefined) {
    return existing;
  }

  const created = create();
  cache.set(key, new WeakRef(created));

  return created;
}
