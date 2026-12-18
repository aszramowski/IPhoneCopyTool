using IPhoneCopyTool.Core.Wpd;

namespace IPhoneCopyTool.Core.Transfer;

/// <param name="DestinationRoot">Folder docelowy; struktura folderów z iPhone'a jest w nim odtwarzana.</param>
/// <param name="MaxAttempts">Maksymalna liczba prób dla jednego pliku.</param>
/// <param name="RetryDelay">Przerwa między próbami.</param>
/// <param name="StallTimeout">Limit czasu bez nowych danych z urządzenia dla jednego pliku.</param>
public sealed record CopyOptions(
    string DestinationRoot,
    int MaxAttempts = 3,
    TimeSpan? RetryDelay = null,
    TimeSpan? StallTimeout = null)
{
    public TimeSpan EffectiveRetryDelay => RetryDelay ?? TimeSpan.FromSeconds(3);

    public TimeSpan EffectiveStallTimeout => StallTimeout ?? TimeSpan.FromSeconds(60);
}

/// <summary>Plik w kolejce: obiekt na urządzeniu i jego ścieżka względem Internal Storage.</summary>
public sealed record CopyQueueItem(WpdObject File, string RelativePath);

public enum CopyItemOutcome
{
    /// <summary>Skopiowany i zweryfikowany (rozmiar + SHA-256).</summary>
    Copied,

    /// <summary>Plik docelowy istnieje i ma niezerowy rozmiar zgodny ze źródłem.</summary>
    Skipped,

    /// <summary>
    /// Plik docelowy istnieje i ma niezerowy rozmiar, ale inny niż źródło – pominięty
    /// zgodnie z regułą, ale zapisany w raporcie do sprawdzenia.
    /// </summary>
    SkippedSizeMismatch,

    /// <summary>Wszystkie próby nieudane.</summary>
    Failed,
}

/// <param name="Detail">Opis błędu albo rozbieżności; null dla <see cref="CopyItemOutcome.Copied"/> i <see cref="CopyItemOutcome.Skipped"/>.</param>
public sealed record CopyItemResult(CopyQueueItem Item, CopyItemOutcome Outcome, int Attempts, string? Detail);

/// <param name="StopReason">Powód przerwania kolejki; null, gdy przeszła w całości.</param>
public sealed record CopySummary(
    int Total,
    int Copied,
    int Skipped,
    int SkippedSizeMismatch,
    int Failed,
    int NotProcessed,
    long BytesCopied,
    TimeSpan Duration,
    string? StopReason,
    string ReportPath);

/// <summary>Powiadomienia o przebiegu kopiowania (konsola, później Windows Forms).</summary>
public interface ICopyObserver
{
    void FolderScanned(string path, int filesSoFar);

    void QueueBuilt(int fileCount, ulong totalBytes);

    void FileStarted(int index, int total, CopyQueueItem item);

    void FileProgress(long bytesRead);

    void AttemptFailed(CopyQueueItem item, int attempt, int maxAttempts, string error);

    void FileFinished(int index, int total, CopyItemResult result);
}
