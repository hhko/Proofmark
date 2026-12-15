using Proofmark.Choices;

namespace Proofmark;

/// <summary>T 값을 만드는 생성기. 명령형 <see cref="Drawer.Draw{T}"/>와 LINQ가 같은 생성기를 쓴다.</summary>
public sealed class Gen<T>
{
    public Gen<TResult> Select<TResult>(Func<T, TResult> selector) => throw new NotImplementedException();

    public Gen<TResult> SelectMany<TResult>(Func<T, Gen<TResult>> selector) => throw new NotImplementedException();

    public Gen<TResult> SelectMany<TNext, TResult>(Func<T, Gen<TNext>> selector, Func<T, TNext, TResult> resultSelector) => throw new NotImplementedException();

    public Gen<T> Where(Func<T, bool> predicate) => throw new NotImplementedException();
}

/// <summary>생성기에서 값을 하나씩 뽑는다. property와 <see cref="Gen.Compose{T}"/>의 본문이 받는다.</summary>
public sealed class Drawer
{
    internal Drawer(ChoiceSource source, int lane) => throw new NotImplementedException();

    public T Draw<T>(Gen<T> gen) => throw new NotImplementedException();
}

/// <summary>내장 생성기와 명령형 생성기.</summary>
public static class Gen
{
    public static Gen<T> Compose<T>(Func<Drawer, T> body) => throw new NotImplementedException();

    public static Gen<T> Const<T>(T value) => throw new NotImplementedException();

    public static Gen<bool> Bool() => throw new NotImplementedException();

    public static Gen<int> Int(int min, int max) => throw new NotImplementedException();

    public static Gen<long> Long(long min, long max) => throw new NotImplementedException();

    public static Gen<T> Element<T>(params T[] values) => throw new NotImplementedException();

    public static Gen<T> OneOf<T>(params Gen<T>[] gens) => throw new NotImplementedException();

    public static Gen<List<T>> List<T>(Gen<T> item, int minCount = 0, int maxCount = 32) => throw new NotImplementedException();
}
