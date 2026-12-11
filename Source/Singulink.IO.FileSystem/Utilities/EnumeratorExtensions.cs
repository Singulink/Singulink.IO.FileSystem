using System.Collections;

namespace Singulink.IO.Utilities;

internal static class EnumeratorExtensions
{
    public static EnumerableEnumerator<TEnumerator> AsEnumerable<TEnumerator>(this TEnumerator enumerator) where TEnumerator : IEnumerator
    {
        return new EnumerableEnumerator<TEnumerator>(enumerator);
    }
}

internal readonly ref struct EnumerableEnumerator<TEnumerator>(TEnumerator enumerator)
    where TEnumerator : allows ref struct
{
    private readonly TEnumerator _enumerator = enumerator;

    public TEnumerator GetEnumerator() => _enumerator;
}
