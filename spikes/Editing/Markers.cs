namespace Immutive.StructuralView
{
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class GenerateStructureEditsAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Constructor)]
    public sealed class StructureConstructorAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class StructureFactoryAttribute : Attribute { }
}
