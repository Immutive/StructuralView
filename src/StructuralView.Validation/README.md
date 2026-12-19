# Immutive.StructuralView.Validation

Validate an immutable snapshot with schema.Validate(model). Use DataAnnotations for individual values and StructureRule on static bool methods for related fields. The schema must expose the public members it validates. Metadata lookup uses reflection even with generated rule calls. Keep member metadata when trimming.

schema.Validate(model) で不変モデルを検証します。単項目には DataAnnotations、項目間には static bool メソッドの StructureRule を使います。対象の公開メンバーをスキーマに含めてください。ルール呼び出しを生成する場合もメタデータの取得には Reflection を使います。トリミング時はメンバー情報を保持してください。
