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
    private int _skippedInFolder;
    private string _folderLabel = string.Empty;

    public void FoldersFound(int folderCount)
    {
        Console.WriteLine($"Folderów do przetworzenia: {folderCount}");
    }

    public void FolderStarted(int folderIndex, int folderCount, string folderName)
    {
        CloseProgressLine();
        _folderLabel = $"{folderIndex + 1}/{folderCount}";
        _skippedInFolder = 0;
        Console.WriteLine();
        Console.Write($"Folder {_folderLabel}: {folderName} – odczyt listy plików...");
    }

    public void FolderListFailed(int attempt, int maxAttempts, string error)
    {
        Console.WriteLine();
        Console.Write($"  odczyt listy, próba {attempt}/{maxAttempts} nieudana: {error}");
        if (attempt < maxAttempts)
        {
            Console.Write(" – ponawiam...");
        }
        else
        {
            Console.WriteLine();
            Console.Write("  FOLDER POMINIĘTY w tym uruchomieniu (zapisano w raporcie).");
        }
    }

    public void FolderListed(int fileCount, ulong totalBytes)
    {
        Console.WriteLine($" {fileCount:N0} plików, {totalBytes / 1024.0 / 1024:0.0} MB");
        _sinceLastPrint.Restart();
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
        var position = $"[{_folderLabel}] [{index + 1}/{total}]";
        if (result.Outcome == CopyItemOutcome.Skipped)
        {
            // Jedna nadpisywana linia zamiast linii na każdy pominięty plik.
            _skippedInFolder++;
            if (index + 1 == total || _sinceLastPrint.ElapsedMilliseconds >= 500)
            {
                _sinceLastPrint.Restart();
                Console.Write($"\r{position} pominięto istniejących: {_skippedInFolder:N0}   ");
                _progressLineOpen = true;
            }

            return;
        }

        CloseProgressLine();
        switch (result.Outcome)
        {
            case CopyItemOutcome.Copied:
                Console.WriteLine($"{position} OK      {result.Item.RelativePath}  ({result.Item.File.Size:N0} B)");
                break;
            case CopyItemOutcome.SkippedSizeMismatch:
                Console.WriteLine($"{position} POMINIĘTO, INNY ROZMIAR  {result.Item.RelativePath}: {result.Detail}");
                break;
            default:
                Console.WriteLine($"{position} BŁĄD    {result.Item.RelativePath}: {result.Detail}");
                break;
        }

        _sinceLastPrint.Restart();
    }

    public static void PrintSummary(CopySummary s)
    {
        Console.WriteLine();
        Console.WriteLine();
        Console.WriteLine($"Czas:                        {s.Duration:hh\\:mm\\:ss}");
        Console.WriteLine($"Folderów ukończonych:        {s.FoldersCompleted}/{s.FoldersTotal}");
        Console.WriteLine($"Folderów z błędem listy:     {s.FoldersFailed}");
        Console.WriteLine($"Skopiowanych:                {s.Copied:N0} ({s.BytesCopied / 1024.0 / 1024:0.0} MB)");
        Console.WriteLine($"Pominiętych (istniały):      {s.Skipped:N0}");
        Console.WriteLine($"Pominiętych, inny rozmiar:   {s.SkippedSizeMismatch:N0}");
        Console.WriteLine($"Błędów:                      {s.Failed:N0}");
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
}
