"""初期化を独立したプロセスで測り、全件・先頭停止の割り当て量と併記する。"""
from pathlib import Path
from statistics import median
from subprocess import check_output, run

root = Path(__file__).resolve().parent
run(["dotnet", "build", "-c", "Release", "-warnaserror"], check=True, cwd=root)
directory = Path("Release/net10.0")
for model in ("ArrayOrder", "ListOrder", "DictionaryOrder", "SetOrder", "ProductOrder"):
    source, = (root / "obj" / directory / "generated").rglob(model + ".StructureSchema.g.cs")
    print(model, source.stat().st_size, "B", len(source.read_text(encoding="utf-8").splitlines()), "lines")

print("input route init_us init_B full_B first_B items_calls hidden_calls full_price_calls quantity_calls")
for shape in ("array", "list", "dictionary", "set", "products"):
    for route in ("generated", "explicit", "reflection"):
        command = ["dotnet", root / "bin" / directory / "CollectionCosts.dll", shape, route]
        samples = [list(map(int, check_output(command, cwd=root).split())) for _ in range(3)]
        print(shape, route, *map(median, zip(*samples)), flush=True)
