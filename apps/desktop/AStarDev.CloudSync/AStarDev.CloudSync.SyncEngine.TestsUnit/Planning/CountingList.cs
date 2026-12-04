using System.Collections;

namespace AStarDev.CloudSync.SyncEngine.TestsUnit;

internal sealed class CountingList<T>(IReadOnlyList<T> inner) : IReadOnlyList<T>
{
    public int Reads { get; private set; }

    public int Count => inner.Count;

    public T this[int index]
    {
        get
        {
            Reads++;

            return inner[index];
        }
    }

    public IEnumerator<T> GetEnumerator()
    {
        for (var index = 0; index < Count; index++) yield return this[index];
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
