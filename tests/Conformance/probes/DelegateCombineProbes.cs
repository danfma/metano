using System;
using System.Collections.Generic;
using System.Text;

namespace Conformance;

/// <summary>Delegate combine, remove and invoke (#810).</summary>
public static class DelegateCombineProbes
{
    public static string IssueRepro()
    {
        var log = "";
        var h = new DelegateHolder();

        h.Handler += () => log += "a";
        h.Handler += () => log += "b";
        h.Handler?.Invoke();

        return log;
    }

    public static string LocalsAndCaptured()
    {
        var log = new StringBuilder();
        Action? all = null;
        Action first = () => log.Append('1');
        Action second = () => log.Append('2');

        all += first;
        all += second;
        all += first;
        all();
        log.Append('|');

        void Drop(Action handler) => all -= handler;

        Drop(first);
        all!();
        log.Append('|');
        Drop(second);
        Drop(first);
        log.Append(all == null);

        return log.ToString();
    }

    public static string CombineAndRemoveNulls()
    {
        var log = new StringBuilder();
        Action first = () => log.Append('1');
        Action? none = null;
        var fromNull = none + first;
        var withNull = first + none;
        var removeNull = first - none;
        var removeFromNull = none - first;
        var bothNull = none + none;

        fromNull!();
        withNull!();
        removeNull!();
        log.Append(removeFromNull == null);
        log.Append(bothNull == null);

        return log.ToString();
    }

    public static string RemovesTheLastContiguousSublist()
    {
        var log = new StringBuilder();
        Action a = () => log.Append('a');
        Action b = () => log.Append('b');
        Action c = () => log.Append('c');
        var list = a + b + c + a + b;
        var ab = a + b;
        var ac = a + c;

        var lastRemoved = list - ab;
        lastRemoved!();
        log.Append('|');
        var notContiguous = list - ac;
        notContiguous!();
        log.Append('|');
        var allRemoved = ab - ab;
        log.Append(allRemoved == null);
        log.Append('|');
        var middle = (a + b + c) - b;
        middle!();

        return log.ToString();
    }

    public static string StaticCombineAndRemove()
    {
        var log = new StringBuilder();
        Action a = () => log.Append('a');
        Action b = () => log.Append('b');
        Action c = () => log.Append('c');

        var two = (Action)Delegate.Combine(a, b);
        var three = (Action?)Delegate.Combine(a, b, c);
        var removed = (Action?)Delegate.Remove(three, b);

        two();
        log.Append('|');
        three!();
        log.Append('|');
        removed!();

        return log.ToString();
    }

    public static string InvocationReturnsTheLastValue()
    {
        var calls = new StringBuilder();

        Func<int, int>? twice = x =>
        {
            calls.Append('d');

            return x * 2;
        };

        Func<int, int> thrice = x =>
        {
            calls.Append('t');

            return x * 3;
        };

        twice += thrice;
        var last = twice(5);
        twice -= thrice;
        var first = twice!(5);

        return $"{last},{first},{calls}";
    }

    public static string CombinedDelegatesDoNotChange()
    {
        var log = new StringBuilder();
        var h = new DelegateHolder();
        Action b = () => log.Append('b');

        h.Handler += () => log.Append('a');
        h.Handler += b;
        var snapshot = h.Handler!;
        h.Handler += () => log.Append('c');
        h.Handler -= b;

        snapshot();
        log.Append('|');
        h.Handler!();

        return log.ToString();
    }

    public static string UnsubscribingDuringInvocation()
    {
        var log = new StringBuilder();
        var h = new DelegateHolder();
        Action? second = null;
        second = () => log.Append('2');

        h.Handler += () =>
        {
            log.Append('1');
            h.Handler -= second;
        };

        h.Handler += second;
        h.Handler!();
        log.Append('|');
        h.Handler!();

        return log.ToString();
    }

    public static string PropertiesEvaluateTheReceiverOnce()
    {
        var factory = new DelegateHolderFactory();
        var log = new StringBuilder();
        Action a = () => log.Append('a');

        factory.Next().Auto += a;
        factory.Next().Explicit += a;
        factory.Next().Explicit += a;
        factory.Next().Explicit -= a;
        factory.Next().Handler += a;
        factory.Shared.Auto!();
        factory.Shared.Explicit!();
        factory.Shared.Handler!();

        return $"{log},{factory.Created},{factory.Shared.Reads},{factory.Shared.Writes}";
    }

    public static string StaticMembers()
    {
        var log = new StringBuilder();
        Action a = () => log.Append('a');
        Action b = () => log.Append('b');

        DelegateRegistry.Field = null;
        DelegateRegistry.Property = null;
        DelegateRegistry.Field += a;
        DelegateRegistry.Field += b;
        DelegateRegistry.Property += b;
        DelegateRegistry.Property += a;
        DelegateRegistry.Property -= b;
        DelegateRegistry.Field!();
        DelegateRegistry.Property!();

        return log.ToString();
    }

    public static string ElementsAndIndexers()
    {
        var log = new StringBuilder();
        Action a = () => log.Append('a');
        Action b = () => log.Append('b');
        var array = new Action?[2];
        var list = new List<Action?> { null };
        var map = new Dictionary<string, Action?> { ["k"] = a };
        var index = 0;

        array[index++] += a;
        array[0] += b;
        list[0] += b;
        list[0] += a;
        map["k"] += b;
        map["k"] -= a;
        array[0]!();
        log.Append('|');
        list[0]!();
        log.Append('|');
        map["k"]!();

        return $"{log},{index}";
    }

    public static string NullConditionalTargets()
    {
        var log = new StringBuilder();
        Action a = () => log.Append('a');
        DelegateHolder? missing = null;
        DelegateHolder? present = new DelegateHolder();

        missing?.Handler += a;
        present?.Handler += a;
        present?.Handler += a;
        present?.Handler -= a;
        present!.Handler!();

        return $"{log},{missing == null}";
    }

    public static string MethodGroupsAreEqualByTargetAndMethod()
    {
        var log = new StringBuilder();
        var first = new DelegateListener(log, "1");
        var second = new DelegateListener(log, "2");
        Action? all = null;

        all += first.Hear;
        all += second.Hear;
        all += DelegateListener.Shout;
        all -= first.Hear;
        all -= DelegateListener.Shout;
        all!();

        Action x = first.Hear;
        Action y = first.Hear;
        Action z = second.Hear;

        return $"{log},{x == y},{x != y},{x == z}";
    }

    public static string MulticastEquality()
    {
        var log = new StringBuilder();
        Action a = () => log.Append('a');
        Action b = () => log.Append('b');
        var left = a + b;
        var right = a + b;
        var reversed = b + a;

        return $"{left == right},{left != reversed},{left == a}";
    }

    public static string LocalFunctionsAreEqual()
    {
        var log = new StringBuilder();

        void Mark() => log.Append('m');

        Action? all = null;
        all += Mark;
        all += Mark;
        all -= Mark;
        all!();

        return log.ToString();
    }

    public static string EventsFromOutside()
    {
        var log = new StringBuilder();
        var source = new DelegateSource();
        var listener = new DelegateListener(log, "1");
        Action b = () => log.Append('b');

        source.Raised += listener.Hear;
        source.Raised += b;
        source.Raised += b;
        source.Raise();
        log.Append('|');
        source.Raised -= listener.Hear;
        source.Raised -= b;
        source.Raise();
        log.Append('|');
        source.Raised -= b;
        source.Raise();

        return log.ToString();
    }

    public static string EventsInsideTheDeclaringType()
    {
        var log = new StringBuilder();
        var source = new DelegateSource();

        source.SubscribeItself(log);
        source.Raise();
        log.Append('|');
        source.UnsubscribeItself();
        source.Raise();

        return log.ToString();
    }

    public static string NullConditionalEvents()
    {
        var log = new StringBuilder();
        DelegateSource? missing = null;
        DelegateSource? present = new DelegateSource();
        Action a = () => log.Append('a');

        missing?.Raised += a;
        present?.Raised += a;
        present?.Raise();

        return log.ToString();
    }

    public static string CombinedDelegatesInRecordsAndLists()
    {
        var log = new StringBuilder();
        Action a = () => log.Append('a');
        Action b = () => log.Append('b');
        var pair = new DelegatePair(a + b);
        var same = new DelegatePair(a + b);
        var list = new List<Action> { (a + b)! };

        return $"{pair == same},{list.Contains((a + b)!)},{list.Remove((a + b)!)}";
    }

    public static string EqualityOfStoredAndFreshDelegates()
    {
        var log = new StringBuilder();
        var first = new DelegateListener(log, "1");
        var second = new DelegateListener(log, "2");
        Action a = () => log.Append('a');
        Action stored = first.Hear;
        var combined = a + first.Hear;
        Delegate? general = stored;
        Action? none = null;

        return $"{stored == first.Hear},{stored != second.Hear},{stored.Equals(first.Hear)},"
            + $"{Equals(stored, first.Hear)},{general!.Equals((Action)first.Hear)},"
            + $"{combined!.Equals(a + first.Hear)},{(combined, 1) == (a + first.Hear, 1)},"
            + $"{(object)stored == (object)first.Hear},{none == null},{stored == none}";
    }

    public static string CollectionsFindEqualDelegates()
    {
        var log = new StringBuilder();
        var first = new DelegateListener(log, "1");
        var second = new DelegateListener(log, "2");
        var list = new List<Action> { first.Hear, second.Hear };
        var set = new HashSet<Action> { first.Hear };
        var map = new Dictionary<Action, int> { [first.Hear] = 1, [second.Hear] = 2 };
        var array = new Action[] { first.Hear, second.Hear };
        var pair = new DelegatePair(first.Hear);

        var found = list.IndexOf(second.Hear);
        var removed = list.Remove(first.Hear);
        var again = set.Add(first.Hear);
        var value = map[second.Hear];
        var inArray = Array.IndexOf(array, second.Hear);
        var records = pair == new DelegatePair(first.Hear);

        return $"{found},{removed},{list.Count},{again},{set.Contains(first.Hear)},"
            + $"{value},{inArray},{records}";
    }

    public static string ManySubscribersLeaveInOrder()
    {
        var calls = 0;
        var handlers = new List<Action>();

        for (var i = 0; i < 500; i++)
        {
            handlers.Add(() => calls++);
        }

        Action? all = null;

        foreach (var handler in handlers)
        {
            all += handler;
        }

        all!();

        foreach (var handler in handlers)
        {
            all -= handler;
        }

        return $"{calls},{all == null}";
    }
}

public sealed class DelegateHolder
{
    private Action? _explicit;

    public Action? Handler;

    public Action? Auto { get; set; }

    public int Reads { get; private set; }

    public int Writes { get; private set; }

    public Action? Explicit
    {
        get
        {
            Reads++;

            return _explicit;
        }
        set
        {
            Writes++;
            _explicit = value;
        }
    }
}

public sealed class DelegateHolderFactory
{
    public DelegateHolder Shared { get; } = new();

    public int Created { get; private set; }

    public DelegateHolder Next()
    {
        Created++;

        return Shared;
    }
}

public static class DelegateRegistry
{
    public static Action? Field;

    public static Action? Property { get; set; }
}

public sealed class DelegateListener(StringBuilder log, string name)
{
    public void Hear() => log.Append(name);

    public static void Shout() { }
}

public sealed class DelegateSource
{
    private Action? _own;

    public event Action? Raised;

    public void Raise() => Raised?.Invoke();

    public void SubscribeItself(StringBuilder log)
    {
        _own = () => log.Append('s');
        Raised += _own;
        this.Raised += _own;
        Raised += () => log.Append('x');
    }

    public void UnsubscribeItself()
    {
        Raised -= _own;
        this.Raised -= _own;
    }
}

public sealed record DelegatePair(Action? Both);
