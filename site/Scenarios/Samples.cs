namespace Scenarios;

// Static references keep all examples reachable through trimming and native compilation.
// トリミングやネイティブコンパイル後も例を実行できるよう、直接参照する。
public static class Samples
{
    private static readonly Func<int, string>[] Examples =
    [
        Case01.Example.Run, Case02.Example.Run, Case03.Example.Run,
        Case04.Example.Run, Case05.Example.Run, Case06.Example.Run,
        Case07.Example.Run, Case08.Example.Run, Case09.Example.Run,
        Case10.Example.Run, Case11.Example.Run, Case12.Example.Run,
        Case13.Example.Run, Case14.Example.Run, Case15.Example.Run,
        Case16.Example.Run, Case17.Example.Run, Case18.Example.Run,
        Case19.Example.Run, Case20.Example.Run, Case21.Example.Run,
        Case22.Example.Run, Case23.Example.Run, Case24.Example.Run,
        Case25.Example.Run, Case26.Example.Run, Case27.Example.Run,
        Case28.Example.Run, Case29.Example.Run, Case30.Example.Run,
        Case31.Example.Run, Case32.Example.Run, Case33.Example.Run,
        Case34.Example.Run, Case35.Example.Run, Case36.Example.Run,
        Case37.Example.Run, Case38.Example.Run, Case39.Example.Run,
        Case40.Example.Run, Case41.Example.Run, Case42.Example.Run,
        Case43.Example.Run, Case44.Example.Run, Case45.Example.Run,
        Case46.Example.Run, Case47.Example.Run, Case48.Example.Run,
        Case49.Example.Run, Case50.Example.Run,
    ];

    public static string DesktopSource()
    {
        using var reader = new System.IO.StreamReader(typeof(Samples).Assembly.GetManifestResourceStream("DesktopExample")!);
        return reader.ReadToEnd();
    }

    public static int Count => Examples.Length;

    public static string Run(int number, int input)
    {
        if (number < 1 || number > Count) throw new ArgumentOutOfRangeException(nameof(number));
        if (input is < 1 or > 99) throw new ArgumentOutOfRangeException(nameof(input));
        return Examples[number - 1](input);
    }
}
