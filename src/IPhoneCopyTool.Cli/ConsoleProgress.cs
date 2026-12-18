using System.Diagnostics;

namespace IPhoneCopyTool.Cli;

/// <summary>
/// Postęp w jednej linii konsoli, odświeżany najwyżej co 500 ms. Synchroniczny – w odróżnieniu od
/// <see cref="Progress{T}"/> nie przenosi wywołań na inny wątek, więc wypisy nie mieszają się.
/// </summary>
internal sealed class ConsoleProgress(ulong? expectedSize) : IProgress<long>
{
    private readonly Stopwatch _sinceLastPrint = Stopwatch.StartNew();
    private bool _printed;

    public void Report(long value)
    {
        if (_sinceLastPrint.ElapsedMilliseconds < 500)
        {
            return;
        }

        _sinceLastPrint.Restart();
        _printed = true;
        var percent = expectedSize is > 0 ? $" ({value * 100.0 / expectedSize.Value:0.0}%)" : string.Empty;
        Console.Write($"\r  ... {value:N0} B{percent}   ");
    }

    public void Finish()
    {
        if (_printed)
        {
            Console.WriteLine();
        }
    }
}
