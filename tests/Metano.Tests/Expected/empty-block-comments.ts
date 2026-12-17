import { List, throwModified } from "metano-runtime/system/collections";
import { toException, tryFilter } from "metano-runtime";
import { InvalidOperationException } from "metano-runtime/system/exceptions/invalid-operation-exception";

export class Probe {
  work(): void {
    Console.writeLine();
  }

  run(list: List<number>, retry: boolean): void {
    try {
      this.work();
    } catch (e$) {
      const e0 = toException(e$);
      if (e0 instanceof InvalidOperationException) {
        // expected while the host starts
      } else if (tryFilter(() => retry)) {
        /*
         * Retried by the caller.
         */
      } else {
        throw e$;
      }
    }
    {
      const $c = typeof __METANO_CHECKS__ === "undefined" || __METANO_CHECKS__;
      const $l = list;
      const $a = $l._items;
      const $n = $a.length;
      const $v = $c ? $l._version : 0;
      for (let $i = 0; ; $i++) {
        if ($c && ($l._version !== $v || $a.length !== $n)) throwModified();
        if ($i === $n) break;
        const item = $a[$i]!;
        // only the enumeration matters
      }
    }
    do {
      /* one probe */
    } while (retry);
    const later = () => {
      /* nothing later */
    };
    later();
  }
}
