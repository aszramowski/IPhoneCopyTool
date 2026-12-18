using System.Runtime.InteropServices;
using System.Text;
using IPhoneCopyTool.Cli;
using IPhoneCopyTool.Core.Transfer;

Console.OutputEncoding = Encoding.UTF8;

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
    Console.WriteLine();
    Console.WriteLine("Przerywanie po bieżącym bloku danych...");
};

if (args.Length == 0)
{
    Commands.PrintUsage();
    return 1;
}

try
{
    return args[0].ToLowerInvariant() switch
    {
        "detect" => Commands.Detect(),
        "diag" => Diagnostics.Run(),
        "list" => Commands.List(args.Skip(1).FirstOrDefault(), cts.Token),
        "copy-all" => Commands.CopyAll(args.Skip(1).ToArray(), cts.Token),
        "test-read" =>Commands.TestRead(args.Skip(1).ToArray(), cts.Token),
        _ => Commands.PrintUsage(),
    };
}
catch (OperationCanceledException)
{
    Console.WriteLine("Przerwano.");
    return 3;
}
catch (COMException ex)
{
    Console.Error.WriteLine($"Błąd WPD: {VerifiedFileReader.DescribeError(ex)}");
    Console.Error.WriteLine($"Wywołanie: {ex.TargetSite?.DeclaringType?.Name}.{ex.TargetSite?.Name}");
    Console.Error.WriteLine(Commands.HintFor(ex.HResult));
    return 1;
}
