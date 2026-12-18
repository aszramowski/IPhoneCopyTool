using System.Diagnostics;
using IPhoneCopyTool.Core.Transfer;

namespace IPhoneCopyTool.Cli;

/// <summary>
/// Wypisuje przebieg kopiowania. Pliki pominięte nie dostają osobnej linii (przy wznawianiu byłoby
/// ich tysiące) – widać je w liczniku; pominięte z innym rozmiarem są wypisywane zawsze.
/// </summary>
internal sealed class ConsoleCopyObserver : ICopyObserver
{
    private readonly Stopwatch _sinceLastPrint = Stopwatch.StartNew();
    private ulong? _currentSize;
    private bool _progressLineOpen;
    private int _skipped;

    public void FolderScanned(string path, int filesSoFar)
    {
        if (_sinceLastPrint.ElapsedMilliseconds < 300)
        {
            return;
        }

        _sinceLastPrint.Restart();
        Console.Write($"\rSkanowanie: {filesSoFar:N0} plików, folder {Truncate(path, 40),-40}");
    }

    public void QueueBuilt(int fileCount, ulong totalBytes)
    {
        Console.WriteLine();
        Console.WriteLine($"W kolejce: {fileCount:N0} plików, {totalBytes / 1024.0 / 1024 / 1024:0.00} GB");
        Console.WriteLine();
    }

    public void FileStarted(int index, int total, CopyQueueItem item)
    {
        _currentSize = item.File.Size;
        _sinceLastPrint.Restart();
    }

    public void FileProgress(long bytesRead)
    {
        if (_sinceLastPrint.ElapsedMilliseconds < 500)
        {
            return;
        }

        _sinceLastPrint.Restart();
        _progressLineOpen = true;
        var percent = _currentSize is > 0 ? $" ({bytesRead * 100.0 / _currentSize.Value:0.0}%)" : string.Empty;
        Console.Write($"\r  ... {bytesRead:N0} B{percent}   ");
    }

    public void AttemptFailed(CopyQueueItem item, int attempt, int maxAttempts, string error)
    {
        CloseProgressLine();
        Console.WriteLine($"  próba {attempt}/{maxAttempts} nieudana: {item.RelativePath}: {error}");
    }

    public void FileFinished(int index, int total, CopyItemResult result)
    {
        CloseProgressLine();
        var position = $"[{index + 1}/{total}]";
        switch (result.Outcome)
        {
            case CopyItemOutcome.Copied:
                Console.WriteLine($"{position} OK      {result.Item.RelativePath}  ({result.Item.File.Size:N0} B)");
                break;
            case CopyItemOutcome.Skipped:
                _skipped++;
                if (_sinceLastPrint.ElapsedMilliseconds >= 500)
                {
                    _sinceLastPrint.Restart();
                    Console.Write($"\r{position} pomijanie istniejących... (pominięto {_skipped:N0})   ");
                    _progressLineOpen = true;
                }

                break;
            case CopyItemOutcome.SkippedSizeMismatch:
                _skipped++;
                Console.WriteLine($"{position} POMINIĘTO, INNY ROZMIAR  {result.Item.RelativePath}: {result.Detail}");
                break;
            default:
                Console.WriteLine($"{position} BŁĄD    {result.Item.RelativePath}: {result.Detail}");
                break;
        }
    }

    public static void PrintSummary(CopySummary s)
    {
        Console.WriteLine();
        Console.WriteLine($"Czas:                        {s.Duration:hh\\:mm\\:ss}");
        Console.WriteLine($"Plików w kolejce:            {s.Total:N0}");
        Console.WriteLine($"Skopiowanych:                {s.Copied:N0} ({s.BytesCopied / 1024.0 / 1024:0.0} MB)");
        Console.WriteLine($"Pominiętych (istniały):      {s.Skipped:N0}");
        Console.WriteLine($"Pominiętych, inny rozmiar:   {s.SkippedSizeMismatch:N0}");
        Console.WriteLine($"Błędów:                      {s.Failed:N0}");
        Console.WriteLine($"Nieprzetworzonych:           {s.NotProcessed:N0}");
        if (s.StopReason is not null)
        {
            Console.WriteLine($"PRZERWANO: {s.StopReason}");
        }

        Console.WriteLine($"Raport:                      {s.ReportPath}");
    }

    private void CloseProgressLine()
    {
        if (_progressLineOpen)
        {
            Console.WriteLine();
            _progressLineOpen = false;
        }
    }

    private static string Truncate(string text, int max) => text.Length <= max ? text : "..." + text[^(max - 3)..];
}
