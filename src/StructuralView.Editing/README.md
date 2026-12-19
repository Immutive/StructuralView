# Immutive.StructuralView.Editing

Use the same version of Immutive.StructuralView and Immutive.StructuralView.Editing in the model project. Add [GenerateStructureEdits] alongside [GenerateStructureSchema]. Call Model.StructureSchema.BeginEdit(original), subscribe to Changed, and use the generated Fields. Each edit session has one serialized writer. Saving acknowledges a new immutable snapshot.

モデル側で同じバージョンの Immutive.StructuralView と Immutive.StructuralView.Editing を参照します。GenerateStructureSchema と GenerateStructureEdits を併記し、Model.StructureSchema.BeginEdit(original) で編集を始めます。Changed を購読して生成された Fields を操作します。更新は直列化し、保存成功時に新しい不変モデルを返します。
