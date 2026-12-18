using IPhoneCopyTool.Core.Transfer;
using IPhoneCopyTool.Core.Wpd;

namespace IPhoneCopyTool.Cli;

internal static class Commands
{
    private static readonly TimeSpan StorageTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan StoragePollInterval = TimeSpan.FromSeconds(3);

    public static int PrintUsage()
    {
        Console.WriteLine("""
            IPhoneCopyTool – etapy 1–3 (wykrywanie, przeglądanie, test GetStream)

            Użycie:
              IPhoneCopyTool.Cli detect
                  Lista urządzeń WPD; urządzenia Apple oznaczone [Apple].

              IPhoneCopyTool.Cli diag
                  Diagnostyka: każde wywołanie WPD osobno, w wariantach MTA/STA i READ/READ|WRITE.

              IPhoneCopyTool.Cli list [folder]
                  Bez argumentu: foldery w Internal Storage.
                  Z argumentem (np. 202602__): pliki w tym folderze z rozmiarami.

              IPhoneCopyTool.Cli copy-all --out <folder>
                  Kopiuje całe Internal Storage folder po folderze, z zachowaniem struktury, plik po pliku,
                  z weryfikacją rozmiaru i SHA-256 (do 3 prób na plik).
                  Pliki istniejące o niezerowym rozmiarze są pomijane, puste (0 B) kopiowane ponownie.
                  W folderze docelowym: manifest.txt i raport_RRRRMMDD_GGMMSS.txt.

              IPhoneCopyTool.Cli test-read [--out <katalog>] [ścieżka ...]
                  Kopiuje i weryfikuje pojedyncze pliki (rozmiar + SHA-256).
                  Bez ścieżek: pierwszy znaleziony .JPG i pierwszy .MOV.
                  Ścieżka względem Internal Storage, np. 202602__/IMG_5272.JPG
                  Domyślny katalog: %TEMP%\IPhoneCopyTool-test
            """);
        return 1;
    }

    public static int Detect()
    {
        var devices = WpdDeviceManager.GetDevices();
        if (devices.Count == 0)
        {
            Console.WriteLine("Nie wykryto żadnego urządzenia WPD.");
            return 1;
        }

        foreach (var d in devices)
        {
            Console.WriteLine($"{(d.IsApple ? "[Apple] " : "        ")}{d.FriendlyName}  ({d.Manufacturer}; {d.Description})");
            Console.WriteLine($"        {d.DeviceId}");
        }

        return devices.Any(d => d.IsApple) ? 0 : 1;
    }

    public static int List(string? folder, CancellationToken cancellationToken)
    {
        using var device = OpenIPhone();
        if (device is null)
        {
            return 1;
        }

        var storage = WaitForStorage(device, cancellationToken);
        if (storage is null)
        {
            return 1;
        }

        var parent = folder is null ? storage : WpdTreeSearch.FindByPath(device, storage, folder);
        if (parent is null)
        {
            Console.Error.WriteLine($"Nie znaleziono folderu: {folder}");
            return 1;
        }

        var children = device.GetChildren(parent.ObjectId);
        var folders = children.Where(c => c.IsContainer).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var files = children.Where(c => !c.IsContainer).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();

        foreach (var f in folders)
        {
            Console.WriteLine($"[DIR]  {f.Name}");
        }

        foreach (var f in files)
        {
            Console.WriteLine($"{FormatSize(f.Size),14}  {f.Name}");
        }

        var missingSize = files.Count(f => f.Size is null);
        Console.WriteLine();
        Console.WriteLine($"{parent.Name}: folderów {folders.Count}, plików {files.Count}" +
                          (missingSize > 0 ? $", bez rozmiaru {missingSize}" : string.Empty));
        return 0;
    }

    public static int TestRead(string[] args, CancellationToken cancellationToken)
    {
        var outputDirectory = Path.Combine(Path.GetTempPath(), "IPhoneCopyTool-test");
        var paths = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--out" && i + 1 < args.Length)
            {
                outputDirectory = args[++i];
            }
            else
            {
                paths.Add(args[i]);
            }
        }

        using var device = OpenIPhone();
        if (device is null)
        {
            return 1;
        }

        var storage = WaitForStorage(device, cancellationToken);
        if (storage is null)
        {
            return 1;
        }

        var targets = new List<(WpdObject File, string Path)>();
        if (paths.Count == 0)
        {
            Console.WriteLine("Szukam pierwszego pliku .JPG i .MOV...");
            var found = WpdTreeSearch.FindFirstByExtension(device, storage, [".JPG", ".MOV"], cancellationToken);
            foreach (var extension in new[] { ".JPG", ".MOV" })
            {
                if (found.TryGetValue(extension, out var hit))
                {
                    targets.Add(hit);
                }
                else
                {
                    Console.WriteLine($"Nie znaleziono pliku {extension}.");
                }
            }
        }
        else
        {
            foreach (var path in paths)
            {
                var file = WpdTreeSearch.FindByPath(device, storage, path);
                if (file is null || file.IsContainer)
                {
                    Console.Error.WriteLine($"Nie znaleziono pliku: {path}");
                    return 1;
                }

                targets.Add((file, path));
            }
        }

        if (targets.Count == 0)
        {
            return 1;
        }

        Directory.CreateDirectory(outputDirectory);
        Console.WriteLine($"Katalog testowy: {outputDirectory}");
        Console.WriteLine();

        var reader = new VerifiedFileReader();
        var allVerified = true;
        foreach (var (file, path) in targets)
        {
            Console.WriteLine($"{path}  (rozmiar źródłowy: {FormatSize(file.Size)})");
            var progress = new ConsoleProgress(file.Size);
            var result = reader.Read(device, file, outputDirectory, progress, cancellationToken);
            progress.Finish();
            PrintResult(result);
            allVerified &= result.Status == VerifiedReadStatus.Verified;
        }

        return allVerified ? 0 : 2;
    }

    public static int CopyAll(string[] args, CancellationToken cancellationToken)
    {
        string? destination = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--out" && i + 1 < args.Length)
            {
                destination = args[++i];
            }
        }

        if (string.IsNullOrWhiteSpace(destination))
        {
            Console.Error.WriteLine("Podaj folder docelowy: copy-all --out <folder>");
            return 1;
        }

        using var device = OpenIPhone();
        if (device is null)
        {
            return 1;
        }

        var storage = WaitForStorage(device, cancellationToken);
        if (storage is null)
        {
            return 1;
        }

        Console.WriteLine($"Folder docelowy: {Path.GetFullPath(destination)}");
        Console.WriteLine("Pliki istniejące o niezerowym rozmiarze są pomijane. Ctrl+C przerywa; ponowne uruchomienie wznawia.");
        Console.WriteLine();

        var summary = new DeviceCopier().Run(device, storage, new CopyOptions(destination), new ConsoleCopyObserver(),
            cancellationToken);
        ConsoleCopyObserver.PrintSummary(summary);

        if (summary.StopReason is not null)
        {
            return 3;
        }

        return summary.Failed > 0 || summary.SkippedSizeMismatch > 0 || summary.FoldersFailed > 0 ? 2 : 0;
    }

    public static string HintFor(int hresult) => (uint)hresult switch
    {
        0x80070005 => "Wskazówka: odblokuj iPhone'a i potwierdź „Ufaj temu komputerowi”, potem spróbuj ponownie.",
        0x8007048F or 0x8007001F => "Wskazówka: urządzenie zostało odłączone albo przestało odpowiadać.",
        0x80042008 => "Wskazówka: iPhone odrzuca odczyt magazynu (MTP Invalid StorageID). Odblokuj go i nie pozwól mu się zablokować w trakcie pracy; jeśli nie pomoże – odłącz kabel, podłącz ponownie i potwierdź „Ufaj”.",
        0x80070490 =>"Wskazówka: obiekt nie istnieje (mógł zostać usunięty albo urządzenie odświeżyło zawartość).",
        _ => string.Empty,
    };

    private static WpdDevice? OpenIPhone()
    {
        var apple = WpdDeviceManager.GetDevices().Where(d => d.IsApple).ToList();
        if (apple.Count == 0)
        {
            Console.Error.WriteLine("Nie wykryto iPhone'a. Podłącz go kablem USB i odblokuj.");
            return null;
        }

        if (apple.Count > 1)
        {
            Console.WriteLine($"Wykryto {apple.Count} urządzenia Apple – używam pierwszego.");
        }

        Console.WriteLine($"Otwieram (tylko odczyt): {apple[0].FriendlyName}");
        return WpdDevice.OpenReadOnly(apple[0].DeviceId);
    }

    private static WpdObject? WaitForStorage(WpdDevice device, CancellationToken cancellationToken)
    {
        var storage = device.WaitForStorage(StorageTimeout, StoragePollInterval, Console.WriteLine, cancellationToken);
        if (storage is null)
        {
            Console.Error.WriteLine($"Internal Storage nie pojawił się w ciągu {StorageTimeout.TotalSeconds:0} s.");
        }

        return storage;
    }

    private static void PrintResult(VerifiedReadResult r)
    {
        switch (r.Status)
        {
            case VerifiedReadStatus.Verified:
                var seconds = Math.Max(r.Duration.TotalSeconds, 0.001);
                Console.WriteLine($"  OK      {r.BytesRead} B w {r.Duration.TotalSeconds:0.0} s ({r.BytesRead / seconds / 1024 / 1024:0.0} MB/s)");
                Console.WriteLine($"  SHA-256 {r.Sha256}");
                Console.WriteLine($"  Plik    {r.LocalPath}");
                break;
            case VerifiedReadStatus.DestinationExists:
                Console.WriteLine($"  POMINIĘTO – plik już istnieje i nie został zmieniony: {r.LocalPath}");
                break;
            default:
                Console.WriteLine($"  BŁĄD    {r.Error}");
                Console.WriteLine($"          odczytano {r.BytesRead} B z {FormatSize(r.ExpectedSize)}");
                break;
        }

        Console.WriteLine();
    }

    private static string FormatSize(ulong? size) => size is null ? "brak rozmiaru" : $"{size:N0} B";
}
