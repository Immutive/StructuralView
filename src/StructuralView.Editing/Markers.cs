namespace Immutive.StructuralView;

/// <summary>Generate typed editing alongside the model's structure schema.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class GenerateStructureEditsAttribute : Attribute;

/// <summary>Select the constructor used to rebuild the immutable value.</summary>
[AttributeUsage(AttributeTargets.Constructor)]
public sealed class StructureConstructorAttribute : Attribute;

/// <summary>Select a static factory receiving the original instance before the editable values.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class StructureFactoryAttribute : Attribute;
