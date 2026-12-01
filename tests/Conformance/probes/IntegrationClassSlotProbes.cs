namespace Conformance;

public static class IntegrationClassSlotProbes
{
    public static string LocalArrayDefaults()
    {
        var numbers = new IntegrationArrayBox<int>().Run(3);
        var flags = new IntegrationArrayBox<bool>().Run(2);

        return numbers.Length + ":" + numbers[0] + ":" + flags.Length + ":" + flags[1];
    }
}

public class IntegrationArrayBox<T>
{
    public T[] Run(int length)
    {
        T[] Make() => new T[length];
        T[] Outer() => Make();

        return Outer();
    }
}
