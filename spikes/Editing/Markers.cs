namespace Immutive.StructuralView
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class GenerateStructureEditsAttribute : Attribute { public bool Form { get; set; } }
    [AttributeUsage(AttributeTargets.Constructor)]
    public sealed class StructureConstructorAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class StructureFactoryAttribute : Attribute { }
}
