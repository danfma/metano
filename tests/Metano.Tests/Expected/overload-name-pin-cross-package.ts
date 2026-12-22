import { Money, discountFlat, discountMPercent } from "lib/lib";
import { Decimal } from "metano-runtime/system/decimal";

export class Register {
  total(): Money {
    return Money.fromCents(150).addCents(25).addOther(Money.fromAmount(new Decimal("1")));
  }

  sale(m: Money): Money {
    return discountFlat(discountMPercent(m, 10), Money.fromCents(5));
  }
}
