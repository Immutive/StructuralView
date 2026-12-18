namespace GeneratedSample
{
    [GenerateStructureSchema("ambiguous"), GenerateStructureEdits]
    internal sealed class Ambiguous
    {
        public int A { get; }
        public int B { get; }
        public Ambiguous(int a) => A = a;
        public Ambiguous(int a, int b) => (A, B) = (a, b);
    }
}
