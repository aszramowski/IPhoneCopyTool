namespace IPhoneCopyTool.Core.Transfer;

public enum VerifiedReadStatus
{
    /// <summary>Plik skopiowany, rozmiar i SHA-256 zgodne, przeniesiony do lokalizacji docelowej.</summary>
    Verified,

    /// <summary>Plik docelowy już istniał – nic nie nadpisano.</summary>
    DestinationExists,

    /// <summary>Kopiowanie albo weryfikacja nie powiodły się; plik tymczasowy usunięto.</summary>
    Failed,
}

/// <param name="ExpectedSize">Rozmiar podany przez urządzenie (WPD_OBJECT_SIZE).</param>
/// <param name="BytesRead">Bajty faktycznie odczytane ze strumienia WPD.</param>
/// <param name="Sha256">SHA-256 pliku lokalnego (hex); tylko dla <see cref="VerifiedReadStatus.Verified"/>.</param>
/// <param name="LocalPath">Ścieżka pliku docelowego.</param>
/// <param name="Error">Opis błędu; tylko dla <see cref="VerifiedReadStatus.Failed"/>.</param>
public sealed record VerifiedReadResult(
    VerifiedReadStatus Status,
    string FileName,
    ulong? ExpectedSize,
    long BytesRead,
    string? Sha256,
    string LocalPath,
    string? Error,
    TimeSpan Duration);
