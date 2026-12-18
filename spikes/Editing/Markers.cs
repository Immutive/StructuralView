namespace Immutive.StructuralView
{
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class GenerateStructureEditsAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Constructor)]
    internal sealed class StructureConstructorAttribute : Attribute { }
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class StructureFactoryAttribute : Attribute { }
}
