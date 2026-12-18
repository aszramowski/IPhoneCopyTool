using System.Diagnostics;
using System.Runtime.InteropServices;
using IPhoneCopyTool.Core.Wpd;

namespace IPhoneCopyTool.Core.Transfer;

/// <summary>
/// Kopiuje całą zawartość magazynu do folderu docelowego folder po folderze: odczytuje listę
/// folderów najwyższego poziomu, a potem dla każdego z nich odczytuje listę plików i od razu je
/// kopiuje, jeden naraz, każdy z weryfikacją <see cref="VerifiedFileReader"/>.
/// </summary>
/// <remarks>
/// Nie skanujemy całego urządzenia z góry: iPhone odpowiada na zapytanie o właściwości każdego
/// pliku osobno i powoli, więc pełny skan kilkunastu tysięcy plików trwa wiele minut i byłby
/// powtarzany przy każdym wznowieniu.
/// </remarks>
/// <remarks>
/// Reguła pomijania: plik docelowy, który istnieje i ma niezerowy rozmiar, jest pomijany i nigdy
/// nadpisywany. Jeśli jego rozmiar różni się od źródła, trafia do raportu jako rozbieżność.
/// Plik docelowy o rozmiarze 0 B jest kopiowany ponownie.
/// </remarks>
public sealed class DeviceCopier
{
    private readonly VerifiedFileReader _reader = new();

    /// <summary>SHA-256 ostatnio skopiowanego pliku – do wykrywania nieaktualnych danych z urządzenia.</summary>
    private string? _lastCopiedSha256;

    public CopySummary Run(WpdDevice device, WpdObject storage, CopyOptions options, ICopyObserver observer,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var root = Path.GetFullPath(options.DestinationRoot);
        var tempDirectory = Path.Combine(root, VerifiedFileReader.TempDirectoryName);

        using var log = new CopyLog(root, DateTime.Now);
        var counts = new Dictionary<CopyItemOutcome, int>();
        long bytesCopied = 0;
        var foldersTotal = 0;
        var foldersCompleted = 0;
        var foldersFailed = 0;
        string? stopReason = null;
        _lastCopiedSha256 = null;

        try
        {
            var units = GetFolderUnits(device, storage, cancellationToken);
            foldersTotal = units.Count;
            observer.FoldersFound(foldersTotal);
            log.Line($"Folderów: {foldersTotal}");

            for (var folderIndex = 0; folderIndex < units.Count && stopReason is null; folderIndex++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var unit = units[folderIndex];
                observer.FolderStarted(folderIndex, foldersTotal, unit.Name);

                var items = ListWithRetries(device, storage, unit, options, observer, log, cancellationToken,
                    out var listingLostConnection);
                if (listingLostConnection)
                {
                    stopReason = "Utracono połączenie z iPhone'em.";
                    break;
                }

                if (items is null)
                {
                    foldersFailed++;
                    continue;
                }

                var folderBytes = items.Aggregate(0UL, (sum, i) => sum + (i.File.Size ?? 0));
                observer.FolderListed(items.Count, folderBytes);
                log.Line($"Folder {folderIndex + 1}/{foldersTotal} {unit.Name}: {items.Count} plików, {folderBytes:N0} B");

                for (var index = 0; index < items.Count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var item = items[index];
                    var finalPath = ToLocalPath(root, item.RelativePath);

                    var existing = CheckExisting(finalPath, item.File.Size);
                    CopyItemResult result;
                    if (existing is not null)
                    {
                        result = new CopyItemResult(item, existing.Value.Outcome, 0, existing.Value.Detail);
                    }
                    else
                    {
                        observer.FileStarted(index, items.Count, item);
                        result = CopyWithRetries(device, storage, item, finalPath, tempDirectory, options, observer, log,
                            cancellationToken, out var lostConnection);
                        if (result.Outcome == CopyItemOutcome.Copied)
                        {
                            bytesCopied += (long)(item.File.Size ?? 0);
                        }

                        if (lostConnection)
                        {
                            stopReason = "Utracono połączenie z iPhone'em.";
                        }
                    }

                    counts[result.Outcome] = counts.GetValueOrDefault(result.Outcome) + 1;
                    if (result.Outcome is CopyItemOutcome.Failed or CopyItemOutcome.SkippedSizeMismatch)
                    {
                        log.Line($"{Label(result.Outcome)}  {item.RelativePath}: {result.Detail}");
                    }

                    observer.FileFinished(index, items.Count, result);

                    if (stopReason is not null)
                    {
                        break;
                    }
                }

                if (stopReason is null)
                {
                    foldersCompleted++;
                }
            }
        }
        catch (OperationCanceledException)
        {
            stopReason = "Przerwane przez użytkownika.";
        }
        catch (COMException ex)
        {
            stopReason = $"Błąd WPD: {VerifiedFileReader.DescribeError(ex)}";
        }

        var summary = new CopySummary(
            foldersTotal,
            foldersCompleted,
            foldersFailed,
            counts.GetValueOrDefault(CopyItemOutcome.Copied),
            counts.GetValueOrDefault(CopyItemOutcome.Skipped),
            counts.GetValueOrDefault(CopyItemOutcome.SkippedSizeMismatch),
            counts.GetValueOrDefault(CopyItemOutcome.Failed),
            bytesCopied,
            stopwatch.Elapsed,
            stopReason,
            log.ReportPath);
        log.Summary(summary);
        return summary;
    }

    /// <summary>
    /// Decyzja o pominięciu: null – plik trzeba skopiować (nie istnieje albo ma 0 B);
    /// w przeciwnym razie wynik pominięcia.
    /// </summary>
    public static (CopyItemOutcome Outcome, string? Detail)? CheckExisting(string finalPath, ulong? sourceSize)
    {
        var info = new FileInfo(finalPath);
        if (!info.Exists || info.Length == 0)
        {
            return null;
        }

        if (sourceSize is { } size && (ulong)info.Length != size)
        {
            return (CopyItemOutcome.SkippedSizeMismatch,
                $"plik docelowy ma {info.Length:N0} B, a na iPhonie {size:N0} B – pozostawiono bez zmian");
        }

        return (CopyItemOutcome.Skipped, null);
    }

    /// <summary>Zamienia ścieżkę z iPhone'a ("folder/plik") na ścieżkę lokalną, usuwając znaki niedozwolone w Windows.</summary>
    public static string ToLocalPath(string root, string relativePath)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var parts = relativePath
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => new string(p.Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray()).TrimEnd(' ', '.'))
            .Select(p => p.Length == 0 ? "_" : p);
        return Path.Combine([root, .. parts]);
    }

    /// <summary>
    /// Jednostki pracy: pliki leżące bezpośrednio w magazynie (jeśli są) oraz każdy folder najwyższego
    /// poziomu razem z podfolderami. Listy plików są odczytywane dopiero przy rozpoczęciu jednostki.
    /// </summary>
    private static List<FolderUnit> GetFolderUnits(WpdDevice device, WpdObject storage, CancellationToken cancellationToken)
    {
        var children = device.GetChildren(storage.ObjectId);
        var units = new List<FolderUnit>();

        var rootFiles = children
            .Where(c => !c.IsContainer)
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .Select(c => new CopyQueueItem(c, c.Name))
            .ToList();
        if (rootFiles.Count > 0)
        {
            units.Add(new FolderUnit("(katalog główny)", () => rootFiles));
        }

        foreach (var folder in children.Where(c => c.IsContainer).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
        {
            units.Add(new FolderUnit(folder.Name, () => WpdTreeSearch
                .GetAllFiles(device, folder, null, cancellationToken)
                .Select(f => new CopyQueueItem(f.File, folder.Name + "/" + f.Path))
                .ToList()));
        }

        return units;
    }

    private sealed record FolderUnit(string Name, Func<List<CopyQueueItem>> ListFiles);

    /// <summary>
    /// Odczyt listy plików folderu z ponawianiem. Null – nie udało się (folder zostaje pominięty
    /// w tym uruchomieniu i trafia do raportu).
    /// </summary>
    private static List<CopyQueueItem>? ListWithRetries(WpdDevice device, WpdObject storage, FolderUnit unit,
        CopyOptions options, ICopyObserver observer, CopyLog log, CancellationToken cancellationToken,
        out bool lostConnection)
    {
        lostConnection = false;
        for (var attempt = 1; attempt <= options.MaxAttempts; attempt++)
        {
            try
            {
                return unit.ListFiles();
            }
            catch (COMException ex)
            {
                var error = VerifiedFileReader.DescribeError(ex);
                observer.FolderListFailed(attempt, options.MaxAttempts, error);
                log.Line($"lista folderu, próba {attempt}/{options.MaxAttempts} nieudana  {unit.Name}: {error}");

                if (!device.IsReachable(storage.ObjectId))
                {
                    lostConnection = true;
                    return null;
                }

                if (attempt < options.MaxAttempts)
                {
                    cancellationToken.WaitHandle.WaitOne(options.EffectiveRetryDelay);
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }
        }

        log.Line($"BŁĄD FOLDERU  {unit.Name}: nie udało się odczytać listy plików – folder pominięty w tym uruchomieniu.");
        return null;
    }

    private CopyItemResult CopyWithRetries(WpdDevice device, WpdObject storage, CopyQueueItem item, string finalPath,
        string tempDirectory, CopyOptions options, ICopyObserver observer, CopyLog log,
        CancellationToken cancellationToken, out bool lostConnection)
    {
        lostConnection = false;
        if (item.File.Size is null)
        {
            return new CopyItemResult(item, CopyItemOutcome.Failed, 0,
                "iPhone nie podał rozmiaru pliku – nie da się zweryfikować kopii.");
        }

        var progress = new Progress(observer);
        string? lastError = null;
        var sameAsPreviousSeen = false;
        for (var attempt = 1; attempt <= options.MaxAttempts; attempt++)
        {
            // Po jednym odrzuceniu z powodu identycznego SHA-256 kolejna próba już tego nie sprawdza:
            // jeśli ponowny odczyt da ten sam wynik, to prawdziwy duplikat (np. ten sam film zapisany dwa razy).
            var read = _reader.Read(device, item.File, finalPath, tempDirectory, progress,
                options.EffectiveStallTimeout, cancellationToken,
                rejectIfSha256: sameAsPreviousSeen ? null : _lastCopiedSha256);

            switch (read.Status)
            {
                case VerifiedReadStatus.Verified:
                    if (sameAsPreviousSeen && string.Equals(read.Sha256, _lastCopiedSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        log.Line($"UWAGA  {item.RelativePath}: treść identyczna z poprzednim plikiem, potwierdzona ponownym odczytem – zapisano jako duplikat.");
                    }

                    _lastCopiedSha256 = read.Sha256;
                    log.Verified(item.RelativePath, read.BytesRead, read.Sha256!);
                    return new CopyItemResult(item, CopyItemOutcome.Copied, attempt, null);
                case VerifiedReadStatus.DestinationExists:
                    return new CopyItemResult(item, CopyItemOutcome.Skipped, attempt, null);
                case VerifiedReadStatus.SameAsPrevious:
                    sameAsPreviousSeen = true;
                    break;
            }

            lastError = read.Error;
            observer.AttemptFailed(item, attempt, options.MaxAttempts, read.Error ?? "nieznany błąd");
            log.Line($"próba {attempt}/{options.MaxAttempts} nieudana  {item.RelativePath}: {read.Error}");

            if (!device.IsReachable(storage.ObjectId))
            {
                lostConnection = true;
                return new CopyItemResult(item, CopyItemOutcome.Failed, attempt, lastError);
            }

            if (attempt < options.MaxAttempts)
            {
                cancellationToken.WaitHandle.WaitOne(options.EffectiveRetryDelay);
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        return new CopyItemResult(item, CopyItemOutcome.Failed, options.MaxAttempts, lastError);
    }

    private static string Label(CopyItemOutcome outcome) => outcome switch
    {
        CopyItemOutcome.Failed => "BŁĄD",
        CopyItemOutcome.SkippedSizeMismatch => "INNY ROZMIAR",
        _ => outcome.ToString(),
    };

    private sealed class Progress(ICopyObserver observer) : IProgress<long>
    {
        public void Report(long value) => observer.FileProgress(value);
    }
}
