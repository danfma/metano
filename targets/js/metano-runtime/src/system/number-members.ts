/**
 * Members of the .NET numeric types that JavaScript numbers do not have
 * (`int.CompareTo`, `double.CompareTo`), with .NET's results.
 */
/**
 * `int.CompareTo(int)`, `uint.CompareTo(uint)`, `double.CompareTo(double)`: `-1`, `0` or `1`.
 * For a double, `NaN` is less than every other number and equal to itself, and `-0` equals `0`.
 */
export function compareNumber(value: number, other: number): number {
  if (Number.isNaN(value)) {
    return Number.isNaN(other) ? 0 : -1;
  }

  if (Number.isNaN(other)) {
    return 1;
  }

  return value < other ? -1 : value > other ? 1 : 0;
}
