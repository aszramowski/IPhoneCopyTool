namespace IPhoneCopyTool.Core.Transfer;

public enum VerifiedReadStatus
{
    /// <summary>Plik skopiowany, rozmiar i SHA-256 zgodne, przeniesiony do lokalizacji docelowej.</summary>
    Verified,

    /// <summary>Plik docelowy już istniał – nic nie nadpisano.</summary>
    DestinationExists,

    /// <summary>Kopiowanie albo weryfikacja nie powiodły się; plik tymczasowy usunięto.</summary>
    Failed,

    /// <summary>
    /// Dane mają ten sam SHA-256 co poprzednio skopiowany plik; nie przeniesiono do celu,
    /// plik tymczasowy usunięto. Wymaga ponownej próby.
    /// </summary>
    SameAsPrevious,
}

/// <param name="ExpectedSize">Rozmiar podany przez urządzenie (WPD_OBJECT_SIZE).</param>
/// <param name="BytesRead">Bajty faktycznie odczytane ze strumienia WPD.</param>
/// <param name="Sha256">SHA-256 pliku lokalnego (hex); tylko dla <see cref="VerifiedReadStatus.Verified"/>.</param>
/// <param name="LocalPath">Ścieżka pliku docelowego.</param>
/// <param name="Error">Opis błędu; dla <see cref="VerifiedReadStatus.Failed"/> i <see cref="VerifiedReadStatus.SameAsPrevious"/>.</param>
public sealed record VerifiedReadResult(
    VerifiedReadStatus Status,
    string FileName,
    ulong? ExpectedSize,
    long BytesRead,
    string? Sha256,
    string LocalPath,
    string? Error,
    TimeSpan Duration);
