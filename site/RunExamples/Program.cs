using System.Globalization;
using System.Text.Json;
using Scenarios;

// A copied Playground command reproduces the page language on any machine.
// 端末の設定が違っても、Playground からコピーしたコマンドはページと同じ言語で動く。
if (args is [_, _, "en-US" or "ja-JP"] && args[0] != "--check")
{
    CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(args[2]);
    args = args[..2];
}

if (args is [var number, var value] && int.TryParse(number, out int id) && id >= 1 && id <= Samples.Count &&
    int.TryParse(value, out int input) && input is >= 1 and <= 99)
{
    Console.WriteLine(Samples.Run(id, input));
    return 0;
}
if (args is not (["--check"] or ["--check", { Length: > 0 }]))
{
    Console.Error.WriteLine($"Usage: RunExamples <1..{Samples.Count}> <1..99> [en-US|ja-JP] | --check [output.json]");
    return 1;
}

// The same input should give the same answer after a different example or value.
// 別の値や例を実行した後も、元の入力なら同じ答えになることを確かめる。
var results = new Dictionary<string, Dictionary<string, string[]>>();
foreach (string culture in new[] { "en-US", "ja-JP" })
{
    CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
    var examples = results[culture] = new();
    for (int n = 1; n <= Samples.Count; n++)
    {
        string Run(int x)
        {
            try { return Samples.Run(n, x); }
            catch (Exception ex) { throw new InvalidOperationException($"Example {n:D2}({x})", ex); }
        }

        var first = Run(7);
        bool responds = false;
        var values = new string[99];
        for (int x = 1; x <= values.Length; x++)
        {
            var answer = Run(x);
            if (string.IsNullOrWhiteSpace(answer))
                throw new InvalidOperationException($"Empty result from example {n:D2}({x}).");
            CheckResult(n, x, answer);
            responds |= first != answer;
            values[x - 1] = answer.ReplaceLineEndings("\n");
        }
        if (!responds || first != Run(7))
            throw new InvalidOperationException($"Check input and repeatability for example {n:D2}.");
        examples.Add(n.ToString("D2", CultureInfo.InvariantCulture), values);
    }
    Console.WriteLine($"{culture} · {Samples.Count} examples passed.");
}
if (args is ["--check", var path])
{
    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
    using var output = File.Create(path);
    JsonSerializer.Serialize(output, results);
}
return 0;

// Check visible outcomes independently of the implementation displayed in the browser.
// ブラウザーに掲載する実装から独立して、利用者に見える結果を照合する。
static void CheckResult(int id, int input, string result)
{
    bool valid = id switch
    {
        32 => result.Contains($"Shipping fee   1,200.00 → 1,2{input:00}.00") &&
              result.Contains($"送料   1.200,00 → 1.2{input:00},00"),
        33 => result.Contains($"Zone{input}_Fee") && result.EndsWith("Cost = 1200", StringComparison.Ordinal),
        36 => result.Split("After order") is [var before, var after] &&
              before.IndexOf("10 → 11", StringComparison.Ordinal) < before.IndexOf("20 → 21", StringComparison.Ordinal) &&
              after.IndexOf("20 → 21", StringComparison.Ordinal) < after.IndexOf("10 → 11", StringComparison.Ordinal) &&
              !before.Contains("3 / Quantity") && after.Contains("3 / Quantity"),
        37 => result.Contains("Quote Estimate → Invoice Final price") &&
              result.Contains($"| {input} | {input} | Modified (Same rounded price)"),
        38 => result.Split('\n') is ["All", var values, var changes, "First only", var value, var change] &&
              values == $"Values   $.Quantities[0] = {input}, $.Quantities[1] = 4, $.Quantities[2] = 8" &&
              changes == $"Changes  $.Quantities[0] 0 → {input}, $.Quantities[2] 6 → 8" &&
              value == $"Values   $.Quantities[0] = {input}" && change == $"Changes  $.Quantities[0] 0 → {input}",
        40 => result.Split('\n').Length == 3 && result.Contains("Billing   Kyoto → Kyoto") &&
              result.Contains($"$.Lines[7].Price   100 → {input}") && result.Contains("$.Shipping.City   Kyoto → Nara"),
        41 => result == $"Definition   Shipments / [] / Quantities / []\nInput   $.Shipments[7].Quantities[1] = {input}",
        43 => result == $"{input}, 100, 101 → 101, 100, {input}   Reordered (Visible)\n" +
                        $"{input}, 101 → 101, {input}   Reordered (PartiallyVisible)\n" +
                        $"{input} → {input}   Reordered (Hidden)",
        45 when CultureInfo.CurrentUICulture.Name == "ja-JP" =>
            result.Contains($"*未投影* → {input} (変更)") && result.Contains("*非表示*") &&
            result.Contains("*欠損*") && result.Contains("*null*") && result.Contains("*空文字列*"),
        45 when CultureInfo.CurrentUICulture.Name == "en-US" =>
            result.Contains($"*Not projected* → {input} (Modified)") && result.Contains("*Hidden*") &&
            result.Contains("*Missing*") && result.Contains("*Null*") && result.Contains("*Empty string*"),
        50 when input < 20 => result == $"{input} < 20 · OK",
        50 => result == $"{input} ≥ 20 · " +
              (CultureInfo.CurrentUICulture.Name == "ja-JP" ? "終了は開始より後に指定してください" : "Start must precede end") +
              "\nInvalidRange · $/Start, $/End",
        _ => true
    };
    if (!valid) throw new InvalidOperationException($"Example {id:D2}({input}) displayed an unexpected result.\n{result}");
}
