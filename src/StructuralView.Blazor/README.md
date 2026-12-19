# Immutive.StructuralView.Blazor

Reference Immutive.StructuralView and Immutive.StructuralView.Editing in the model project and opt into GenerateStructureSchema and GenerateStructureEdits. Reference Immutive.StructuralView.Blazor in the UI. Pass a generated session to StructureEditor or use Schema, Value and OnCommit. Return the accepted immutable snapshot, or null to preserve the draft.

モデル側でスキーマと編集の生成を指定します。UI 側で本パッケージを参照し、StructureEditor に既存のセッション、または Schema・Value・OnCommit を渡します。保存成功時は承認済みモデル、拒否時は null を返します。
