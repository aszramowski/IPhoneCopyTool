using System.Text;

namespace IPhoneCopyTool.Core.Transfer;

/// <summary>
/// Pliki w folderze docelowym:
/// - manifest.txt – dopisywany wpis dla każdej zweryfikowanej kopii (czas, ścieżka, rozmiar, SHA-256);
///   służy do późniejszej kontroli, NIE jest podstawą do pomijania plików;
/// - raport_RRRRMMDD_GGMMSS.txt – błędy, rozbieżności rozmiarów i podsumowanie jednego uruchomienia.
/// Zapis od razu na dysk, żeby nic nie zginęło przy przerwaniu programu.
/// </summary>
internal sealed class CopyLog : IDisposable
{
    public const string ManifestFileName = "manifest.txt";

    private readonly StreamWriter _manifest;
    private readonly StreamWriter _report;

    public CopyLog(string destinationRoot, DateTime startedAt)
    {
        Directory.CreateDirectory(destinationRoot);
        var manifestPath = Path.Combine(destinationRoot, ManifestFileName);
        var isNewManifest = !File.Exists(manifestPath);
        _manifest = new StreamWriter(manifestPath, append: true, new UTF8Encoding(false)) { AutoFlush = true };
        if (isNewManifest)
        {
            _manifest.WriteLine("czas\tścieżka\trozmiar\tsha256");
        }

        ReportPath = Path.Combine(destinationRoot, $"raport_{startedAt:yyyyMMdd_HHmmss}.txt");
        _report = new StreamWriter(ReportPath, append: false, new UTF8Encoding(false)) { AutoFlush = true };
        _report.WriteLine($"Kopiowanie rozpoczęte {startedAt:yyyy-MM-dd HH:mm:ss}");
        _report.WriteLine($"Folder docelowy: {destinationRoot}");
        _report.WriteLine();
    }

    public string ReportPath { get; }

    public void Verified(string relativePath, long size, string sha256) =>
        _manifest.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\t{relativePath}\t{size}\t{sha256}");

    public void Line(string text) => _report.WriteLine($"{DateTime.Now:HH:mm:ss}  {text}");

    public void Summary(CopySummary summary)
    {
        _report.WriteLine();
        _report.WriteLine($"Zakończono {DateTime.Now:yyyy-MM-dd HH:mm:ss} po {summary.Duration:hh\\:mm\\:ss}");
        _report.WriteLine($"Folderów ukończonych:        {summary.FoldersCompleted}/{summary.FoldersTotal}");
        _report.WriteLine($"Folderów z błędem listy:     {summary.FoldersFailed}");
        _report.WriteLine($"Skopiowanych:                {summary.Copied} ({summary.BytesCopied:N0} B)");
        _report.WriteLine($"Pominiętych (istniały):      {summary.Skipped}");
        _report.WriteLine($"Pominiętych, inny rozmiar:   {summary.SkippedSizeMismatch}");
        _report.WriteLine($"Błędów:                      {summary.Failed}");
        if (summary.StopReason is not null)
        {
            _report.WriteLine($"PRZERWANO: {summary.StopReason}");
        }
    }

    public void Dispose()
    {
        _manifest.Dispose();
        _report.Dispose();
    }
}
