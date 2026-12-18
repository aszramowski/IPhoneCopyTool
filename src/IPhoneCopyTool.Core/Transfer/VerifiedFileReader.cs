using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using IPhoneCopyTool.Core.Wpd;

namespace IPhoneCopyTool.Core.Transfer;

/// <summary>
/// Kopiuje jeden plik z urządzenia i potwierdza poprawność, zanim uzna go za skopiowany:
/// 1. zapis do pliku tymczasowego w katalogu tymczasowym,
/// 2. porównanie liczby odczytanych bajtów i długości pliku z rozmiarem źródłowym,
/// 3. porównanie SHA-256 danych ze strumienia z SHA-256 pliku odczytanego z dysku,
/// 4. przeniesienie do lokalizacji docelowej.
/// Istniejący plik docelowy o niezerowym rozmiarze nigdy nie jest nadpisywany; pusty (0 B) jest
/// zastępowany nową, zweryfikowaną kopią.
/// </summary>
public sealed class VerifiedFileReader
{
    public const string TempDirectoryName = "_TRANSFER_TEMP";
    private const string TempExtension = ".partial";

    /// <summary>Kopiuje plik do <paramref name="destinationDirectory"/> pod jego własną nazwą.</summary>
    public VerifiedReadResult Read(WpdDevice device, WpdObject file, string destinationDirectory,
        IProgress<long>? progress, CancellationToken cancellationToken) =>
        Read(device, file, Path.Combine(destinationDirectory, file.Name),
            Path.Combine(destinationDirectory, TempDirectoryName), progress, null, cancellationToken);

    /// <param name="finalPath">Pełna ścieżka pliku docelowego.</param>
    /// <param name="tempDirectory">Katalog na pliki .partial (najlepiej na tym samym dysku co cel).</param>
    /// <param name="stallTimeout">Limit czasu bez nowych danych z urządzenia; null – bez limitu.</param>
    /// <param name="rejectIfSha256">
    /// SHA-256 (hex) poprzednio skopiowanego pliku. Jeśli nowa kopia ma identyczny skrót, nie jest
    /// przenoszona do celu, a wynik to <see cref="VerifiedReadStatus.SameAsPrevious"/> – sterownik
    /// iPhone'a potrafi zwrócić dane poprzedniego pliku zamiast bieżącego.
    /// </param>
    public VerifiedReadResult Read(WpdDevice device, WpdObject file, string finalPath, string tempDirectory,
        IProgress<long>? progress, TimeSpan? stallTimeout, CancellationToken cancellationToken,
        string? rejectIfSha256 = null)
    {
        var stopwatch = Stopwatch.StartNew();

        var replaceEmpty = false;
        if (File.Exists(finalPath))
        {
            if (new FileInfo(finalPath).Length > 0)
            {
                return Result(VerifiedReadStatus.DestinationExists, 0, null, null);
            }

            replaceEmpty = true;
        }

        if (file.Size is null)
        {
            return Result(VerifiedReadStatus.Failed, 0, null,
                "Urządzenie nie podało rozmiaru pliku – nie da się zweryfikować kopii.");
        }

        Directory.CreateDirectory(tempDirectory);
        var tempPath = Path.Combine(tempDirectory, Path.GetFileName(finalPath) + TempExtension);

        long bytesRead = 0;
        try
        {
            byte[] streamHash;
            using (var sha = SHA256.Create())
            using (var fileStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024))
            {
                using (var hashingStream = new CryptoStream(fileStream, sha, CryptoStreamMode.Write, leaveOpen: true))
                {
                    bytesRead = device.ReadContent(file.ObjectId, hashingStream, progress, cancellationToken, stallTimeout);
                    hashingStream.FlushFinalBlock();
                    // Odczyt przed Dispose strumienia – CryptoStream może zwolnić transformację.
                    streamHash = sha.Hash!;
                }

                fileStream.Flush(flushToDisk: true);
            }

            var expected = file.Size.Value;
            if ((ulong)bytesRead != expected)
            {
                return Fail($"Odczytano {bytesRead} B, a urządzenie podaje {expected} B.");
            }

            var lengthOnDisk = new FileInfo(tempPath).Length;
            if ((ulong)lengthOnDisk != expected)
            {
                return Fail($"Plik tymczasowy ma {lengthOnDisk} B, oczekiwano {expected} B.");
            }

            byte[] diskHash;
            using (var check = File.OpenRead(tempPath))
            {
                diskHash = SHA256.HashData(check);
            }

            if (!CryptographicOperations.FixedTimeEquals(streamHash, diskHash))
            {
                return Fail("SHA-256 pliku na dysku różni się od SHA-256 danych odczytanych z urządzenia.");
            }

            var sha256 = Convert.ToHexString(diskHash);
            if (rejectIfSha256 is not null && string.Equals(sha256, rejectIfSha256, StringComparison.OrdinalIgnoreCase))
            {
                DeleteTemp(tempPath);
                return Result(VerifiedReadStatus.SameAsPrevious, bytesRead, null,
                    "Dane identyczne (SHA-256) z poprzednio skopiowanym plikiem – możliwe nieaktualne dane z urządzenia.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);
            if (replaceEmpty && File.Exists(finalPath) && new FileInfo(finalPath).Length == 0)
            {
                File.Move(tempPath, finalPath, overwrite: true);
            }
            else
            {
                File.Move(tempPath, finalPath, overwrite: false);
            }

            return Result(VerifiedReadStatus.Verified, bytesRead, sha256, null);
        }
        catch (OperationCanceledException)
        {
            DeleteTemp(tempPath);
            throw;
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or TimeoutException)
        {
            return Fail(DescribeError(ex));
        }

        VerifiedReadResult Fail(string error)
        {
            DeleteTemp(tempPath);
            return Result(VerifiedReadStatus.Failed, bytesRead, null, error);
        }

        VerifiedReadResult Result(VerifiedReadStatus status, long read, string? sha, string? error) =>
            new(status, file.Name, file.Size, read, sha, finalPath, error, stopwatch.Elapsed);
    }

    public static string DescribeError(Exception ex) => ex is COMException com
        ? $"{com.Message} (HRESULT 0x{com.HResult:X8})"
        : ex.Message;

    private static void DeleteTemp(string tempPath)
    {
        try
        {
            File.Delete(tempPath);
        }
        catch (IOException)
        {
            // Plik .partial nigdy nie jest uznawany za kopię – można go zostawić.
        }
    }
}
