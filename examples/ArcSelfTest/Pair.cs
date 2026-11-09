namespace ArcSelfTest;

public readonly struct Pair<A, B>
{
    public readonly A First;
    public readonly B Second;

    public Pair(A first, B second)
    {
        First = first;
        Second = second;
    }

    public Pair<B, A> Swap()
    {
        return new Pair<B, A>(Second, First);
    }
}
