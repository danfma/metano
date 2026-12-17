using System.Text.Json;
using System.Text.Json.Serialization;

namespace Conformance;

public class FkBoth
{
    public string Name
    {
        get => field;
        set => field = value.Trim();
    } = " a ";
}

public class FkNoInitializer
{
    public string? Name
    {
        get => field;
        set => field = value?.Trim();
    }

    public int Count
    {
        get => field;
        set => field = value * 10;
    }
}

public class FkMixed
{
    string _other = "";

    public int Doubled
    {
        get => field * 2;
        set;
    } = 1;

    public string Trimmed
    {
        get;
        set => field = value.Trim();
    } = " b ";

    public string Upper
    {
        get => field.ToUpperInvariant();
    } = "c";

    public string Ignored
    {
        get;
        set => _other = value;
    } = "d";

    public string Other => _other;
}

public class FkGetOnlyWrites
{
    public static string Log = "";

    public FkGetOnlyWrites(string assigned)
    {
        Assigned = assigned;
        Total += 1;
        Bumps++;
        ++Bumps;
        Missing ??= "m";
        Missing ??= "n";
    }

    public int Total
    {
        get
        {
            Log += "g;";
            return field * 2;
        }
    } = 5;

    public int Bumps
    {
        get => field * 2;
    } = 5;

    public string? Missing
    {
        get => field == null ? null : "<" + field + ">";
    }

    public string Assigned
    {
        get => field + "!";
    }
}

public class FkGetOnlyCompound
{
    public string Seen = "";

    public FkGetOnlyCompound()
    {
        Text += "b";
        Ratio += 1;
        Ratio++;
        var before = Ratio++;
        var after = ++Ratio;
        Fallback ??= "x";
        var kept = Fallback ??= "y";
        var assigned = Blank ??= "m";
        Mask >>= 1;
        Letter++;
        Lifted++;
        Seen = before + " " + after + " " + kept + " " + assigned;
    }

    public string Text
    {
        get => field + "!";
    } = "a";

    public double Ratio
    {
        get => field * 2;
    } = 1.5;

    public string? Fallback
    {
        get => field ?? "dflt";
    }

    public string? Blank
    {
        get => field == null ? null : "<" + field + ">";
    }

    public int Mask
    {
        get => field + 1;
    } = 6;

    public char Letter
    {
        get => (char)(field + 1);
    } = 'a';

    public int? Lifted
    {
        get => field * 10;
    } = 1;
}

public class FkDeconstructed
{
    public FkDeconstructed() => (A, B) = (1, 2);

    public int A
    {
        get => field * 10;
    }

    public int B
    {
        get => field;
        set => field = value + 1;
    }
}

public class FkLazy
{
    public static int Built;

    public string Value => field ??= "v" + (++Built);

    public List<int> Items
    {
        get => field ??= new List<int>();
    }
}

public class FkCompound
{
    public int Counter
    {
        get => field;
        set => field = value;
    }

    public int Bump
    {
        get
        {
            field += 1;
            field++;
            return field;
        }
    }

    public void Raise()
    {
        Counter += 2;
        Counter++;
    }
}

public class FkInit
{
    public string Name
    {
        get => field;
        init => field = value.Trim();
    } = " x ";

    public int Size
    {
        get => field + 1;
        init;
    }
}

public record FkInitRecord
{
    public string Name
    {
        get => field;
        init => field = value.Trim();
    } = "";
}

public class FkStatic
{
    public static string Name
    {
        get => field;
        set => field = value.Trim();
    } = " s ";

    public static int Ticks
    {
        get => field + 1;
        set;
    }

    public static string Cached => field ??= "cached";
}

public class FkStaticCtor
{
    static FkStaticCtor()
    {
        Name = Name + "-cctor";
        Set = " " + Set + "-cctor ";
        Count += 1;
        Count++;
    }

    public static int Count
    {
        get => field * 2;
    } = 1;

    public static string Name
    {
        get => field + "?";
    } = "a";

    public static string Set
    {
        get => field;
        set => field = value.Trim();
    } = "b";
}

public class FkLog
{
    public static string Entries = "";

    public static string Note(string entry)
    {
        Entries += entry;

        return entry;
    }
}

public class FkStaticOrder
{
    public static string First = FkLog.Note("a");

    public static string Second
    {
        get => field;
    } = FkLog.Note("b");

    public static string Third = FkLog.Note("c");

    static FkStaticOrder() => FkLog.Note("d");
}

public struct FkStruct
{
    public string Name
    {
        get => field;
        set => field = value;
    }

    public int Number
    {
        get => field + 1;
        set;
    }
}

public struct FkStructCtor
{
    public FkStructCtor() { }

    public int Number
    {
        get => field + 1;
        set => field = value * 2;
    } = 4;

    public string Label
    {
        get => field;
    } = "l";
}

public record struct FkRecordStruct
{
    public string Name
    {
        get => field?.ToUpperInvariant() ?? "";
        set => field = value;
    }
}

public record FkRecord
{
    public string Value
    {
        get => field.ToUpperInvariant();
        set => field = value;
    } = "";
}

public record FkSetterRecord
{
    public static int Sets;

    public string Name
    {
        get => field;
        set
        {
            Sets++;
            field = value.Trim();
        }
    } = "";
}

public record FkPositional(string Name)
{
    public string Name
    {
        get => field;
        set => field = value.Trim();
    } = Name;
}

public record FkPositionalGetOnly(string Name)
{
    public string Name
    {
        get => field + "~";
    } = Name;
}

public class FkPrimary(string seed, int size)
{
    public string Seed
    {
        get => field;
        set => field = value.Trim();
    } = seed + "-seed";

    public int Size
    {
        get => field * 2;
    } = size;

    public string Both
    {
        get => field;
    } = "both";

    public int SizeAgain => size;
}

public class FkBase
{
    public virtual string Name
    {
        get => field;
        set => field = value + "!";
    } = "base";

    public string Read() => Name;
}

public class FkDerived : FkBase
{
    public override string Name
    {
        get => "d:" + field;
        set => field = value + "?";
    } = "derived";

    public string BaseName() => base.Name;

    public void SetBase(string value) => base.Name = value;
}

public abstract class FkShape
{
    public FkShape() => Sides = 4;

    public abstract string Label { get; set; }

    public virtual int Sides
    {
        get => field;
    } = 3;
}

public class FkSquare : FkShape
{
    public override string Label
    {
        get => field ?? "square";
        set => field = value;
    }
}

public interface IFkNamed
{
    string Name { get; set; }
}

public interface IFkTitled
{
    string Title { get; }
}

public class FkNamed : IFkNamed, IFkTitled
{
    public string Name
    {
        get => field;
        set => field = value.Trim();
    } = "n";

    string IFkTitled.Title
    {
        get => field + ".";
    } = "t";
}

public record FkTitledRecord : IFkTitled
{
    string IFkTitled.Title
    {
        get => field.ToUpperInvariant();
    } = "t";
}

public record FkAutoTitledRecord : IFkTitled
{
    string IFkTitled.Title { get; } = "auto";
}

public class FkBox<T>
{
    public List<T> Items
    {
        get => field ??= new List<T>();
    }

    public T? Last
    {
        get;
        set
        {
            field = value;
            Items.Add(value!);
        }
    }
}

public class FkCaptures
{
    public string Joined
    {
        get => string.Join(",", new[] { "a", "b" }.Select(x => x + field));
    } = "-";

    public int? Length
    {
        get => field;
        set => field = value;
    }

    public string Text
    {
        get => field?.Trim() ?? "none";
        set => field = value;
    }
}

public record FkJson
{
    public string Name
    {
        get => field;
        set => field = value.Trim();
    } = "j";

    public int Hits
    {
        get => field + 100;
        set;
    }
}

public class FkIterator
{
    public static string Log = "";

    public IEnumerable<int> Doubles
    {
        get
        {
            Log += "run;";

            foreach (var item in field)
                yield return item * 2;
        }
        set;
    } = new List<int> { 1, 2 };

    public static IEnumerable<int> Shared
    {
        get
        {
            foreach (var item in field)
                yield return item + 1;
        }
    } = new List<int> { 3 };
}

[JsonSerializable(typeof(FkJson))]
public partial class FkJsonContext : JsonSerializerContext;

public static class FieldKeywordProbes
{
    public static string IteratorGetter()
    {
        FkIterator.Log = "";
        var x = new FkIterator();
        var pending = x.Doubles;
        var before = FkIterator.Log;
        var first = string.Join(",", pending);
        x.Doubles = new List<int> { 5 };

        return "["
            + before
            + "] "
            + first
            + " "
            + string.Join(",", x.Doubles)
            + " "
            + string.Join(",", FkIterator.Shared)
            + " "
            + FkIterator.Log;
    }

    public static string BothAccessors()
    {
        var x = new FkBoth();
        var initial = x.Name;
        x.Name = "  b ";

        return "[" + initial + "][" + x.Name + "]";
    }

    public static string NoInitializer()
    {
        var x = new FkNoInitializer();
        var initial = (x.Name == null) + " " + x.Count;
        x.Name = " n ";
        x.Count = 2;

        return initial + " [" + x.Name + "] " + x.Count;
    }

    public static string MixedAccessors()
    {
        var x = new FkMixed();
        var initial = x.Doubled + "|" + x.Trimmed + "|" + x.Upper + "|" + x.Ignored;
        x.Doubled = 4;
        x.Trimmed = "  z ";
        x.Ignored = "e";

        return initial + " > " + x.Doubled + "|" + x.Trimmed + "|" + x.Ignored + x.Other;
    }

    public static string GetOnlyWritesInConstructor()
    {
        FkGetOnlyWrites.Log = "";
        var x = new FkGetOnlyWrites("q");

        return x.Total
            + " "
            + x.Bumps
            + " "
            + x.Missing
            + " "
            + x.Assigned
            + " "
            + FkGetOnlyWrites.Log;
    }

    public static string GetOnlyCompoundWritesInConstructor()
    {
        var x = new FkGetOnlyCompound();

        return x.Seen
            + " "
            + x.Text
            + " "
            + x.Ratio
            + " "
            + x.Fallback
            + " "
            + x.Blank
            + " "
            + x.Mask
            + " "
            + x.Letter
            + " "
            + x.Lifted;
    }

    public static string DeconstructionInConstructor()
    {
        var x = new FkDeconstructed();

        return x.A + "," + x.B;
    }

    public static string LazyGetter()
    {
        FkLazy.Built = 0;
        var x = new FkLazy();
        var values = x.Value + x.Value + new FkLazy().Value;
        x.Items.Add(1);

        return values + " " + x.Items.Count + " " + FkLazy.Built;
    }

    public static string CompoundWrites()
    {
        var x = new FkCompound();
        x.Raise();

        return x.Counter + " " + x.Bump + " " + x.Bump;
    }

    public static string InitAccessors()
    {
        var defaults = new FkInit();
        var set = new FkInit { Name = "  y  ", Size = 4 };
        var record = new FkInitRecord { Name = "  r " };
        var copy = record with { Name = " s " };

        return "["
            + defaults.Name
            + "]["
            + set.Name
            + "]"
            + defaults.Size
            + " "
            + set.Size
            + " ["
            + record.Name
            + "]["
            + copy.Name
            + "]";
    }

    public static string StaticAccessors()
    {
        var initial = FkStatic.Name;
        FkStatic.Name = "  t ";
        FkStatic.Ticks = 5;
        FkStatic.Ticks += 1;

        return "[" + initial + "][" + FkStatic.Name + "] " + FkStatic.Ticks + " " + FkStatic.Cached;
    }

    public static string StaticConstructorWrites() =>
        "[" + FkStaticCtor.Name + "][" + FkStaticCtor.Set + "]" + FkStaticCtor.Count;

    public static string StaticInitializationOrder()
    {
        FkLog.Note("before ");
        var value = FkStaticOrder.Second;

        return FkLog.Entries + " " + value;
    }

    public static string StructDefaults()
    {
        var zero = default(FkStruct);
        var made = new FkStruct { Name = "s", Number = 4 };

        return (zero.Name == null)
            + " "
            + zero.Number
            + " "
            + made.Name
            + made.Number
            + " "
            + made.Equals(new FkStruct { Name = "s", Number = 4 });
    }

    public static string StructConstructors()
    {
        var zero = default(FkStructCtor);
        var made = new FkStructCtor();
        var number = made.Number;
        made.Number = 3;

        return zero.Number
            + " "
            + (zero.Label == null)
            + " "
            + number
            + made.Label
            + " "
            + made.Number;
    }

    public static string RecordStructEquality()
    {
        var lower = new FkRecordStruct { Name = "a" };
        var upper = new FkRecordStruct { Name = "A" };
        var same = new FkRecordStruct { Name = "a" };
        var changed = lower with { Name = "z" };

        return changed.Name
            + " "
            + lower.Name
            + upper.Name
            + " "
            + (lower == upper)
            + " "
            + (lower == same)
            + " "
            + (lower.GetHashCode() == same.GetHashCode())
            + " ["
            + default(FkRecordStruct).Name
            + "]";
    }

    public static string RecordEqualityReadsStorage()
    {
        var lower = new FkRecord { Value = "a" };
        var upper = new FkRecord { Value = "A" };

        return (lower == upper)
            + " "
            + (lower == new FkRecord { Value = "a" })
            + " "
            + lower.Value
            + " "
            + lower;
    }

    public static string RecordWithCopiesStorage()
    {
        FkSetterRecord.Sets = 0;
        var source = new FkSetterRecord { Name = "  a " };
        var copy = source with { };
        var changed = source with { Name = " b " };

        return copy.Name + changed.Name + " " + FkSetterRecord.Sets + " " + (source == copy);
    }

    public static string PositionalRecords()
    {
        var record = new FkPositional("  p ");
        var initial = record.Name;
        var changed = record with { Name = "  q " };
        var getOnly = new FkPositionalGetOnly("g");

        return "["
            + initial
            + "]["
            + changed.Name
            + "] "
            + (record == new FkPositional("  p "))
            + " "
            + getOnly.Name
            + " "
            + record
            + " "
            + getOnly;
    }

    public static string PrimaryConstructorInitializers()
    {
        var x = new FkPrimary(" k ", 3);
        var initial = x.Seed;
        x.Seed = " m ";

        return "[" + initial + "][" + x.Seed + "] " + x.Size + " " + x.Both + " " + x.SizeAgain;
    }

    public static string VirtualAndOverride()
    {
        var x = new FkDerived();
        FkBase seen = x;
        var initial = x.Name + "|" + x.BaseName() + "|" + seen.Read();
        seen.Name = "a";
        x.SetBase("b");

        return initial + " > " + x.Name + "|" + x.BaseName() + "|" + new FkBase().Name;
    }

    public static string AbstractAndVirtualGetOnly()
    {
        FkShape x = new FkSquare();
        var initial = x.Label + x.Sides;
        x.Label = "rect";

        return initial + " " + x.Label + x.Sides;
    }

    public static string InterfaceImplementations()
    {
        var x = new FkNamed();
        IFkNamed named = x;
        named.Name = "  m ";

        return x.Name + " " + ((IFkTitled)x).Title;
    }

    public static string ExplicitImplementationRecordEquality()
    {
        var first = new FkTitledRecord();
        var second = new FkTitledRecord();

        return (first == second)
            + " "
            + (first.GetHashCode() == second.GetHashCode())
            + " "
            + ((IFkTitled)first).Title
            + " "
            + (new FkAutoTitledRecord() == new FkAutoTitledRecord())
            + " "
            + first;
    }

    public static string GenericClass()
    {
        var x = new FkBox<int> { Last = 1 };
        x.Last = 2;

        return x.Items.Count + " " + x.Last + " " + new FkBox<string>().Items.Count;
    }

    public static string CapturesAndNullables()
    {
        var x = new FkCaptures();
        var initial = x.Joined + " " + (x.Length == null) + " " + x.Text;
        x.Length = 3;
        x.Text = " t ";

        return initial + " > " + x.Length + " " + x.Text;
    }

    public static string JsonRoundTrip()
    {
        var value = new FkJson { Name = " n ", Hits = 1 };
        var json = JsonSerializer.Serialize(value, FkJsonContext.Default.FkJson);

        var back = JsonSerializer.Deserialize(
            "{\"Name\":\"  z \",\"Hits\":2}",
            FkJsonContext.Default.FkJson
        )!;

        return json + " [" + back.Name + "] " + back.Hits;
    }
}
