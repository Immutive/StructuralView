namespace GeneratedSample
{
    using Immutive.StructuralView.Editing;
    internal sealed record City(string? Name, int Code);
    internal sealed record Pair(City Home, City Work);

    public static class Probe
    {
        public static void Run()
        {
            var shared = new City("Kyoto", 3);
            var before = new Pair(shared, shared);
            static Scope<City> Home(Scope<Pair> s) => new(s.Original.Home, s.Position.Child(0));
            static Field<string?> Name(Scope<City> c) => c.Field(new Slot<City, string?>(0), c.Original.Name);
            static Field<int> Code(Scope<City> c) => c.Field(new Slot<City, int>(1), c.Original.Code);
            var session = new Session<Pair, Scope<City>>(before, Home, s =>
                new Pair(new City(Name(Home(s)).Value, Code(Home(s)).Value), s.Original.Work));
            var home = session.Fields;
            var name = Name(home);
            var code = Code(home);
            if (name.Value != "Kyoto" || session.HasChanges) throw new Exception("eager tree");
            name.Set(null);
            code.Set(0);
            if (!session.TryBuild(out var after, out _) || after.Home != new City(null, 0) ||
                !ReferenceEquals(shared, after.Work) || before.Home.Name != "Kyoto") throw new Exception("alias");
            code.Revert();
            if (!name.IsChanged || code.Value != 3) throw new Exception("sibling");
            name.Set("Kyoto");
            if (session.HasChanges) throw new Exception("prune");
            name.Set("Nara");
            home.Revert();
            if (name.Value != "Kyoto" || session.HasChanges) throw new Exception("group");
            code.Set(5);
            session.Revert();
            if (code.Value != 3 || !session.TryBuild(out after, out _) || !ReferenceEquals(before, after))
                throw new Exception("root");
        }
    }
}
