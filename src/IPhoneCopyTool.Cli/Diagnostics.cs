using System.Runtime.InteropServices;
using IPhoneCopyTool.Core.Wpd;

namespace IPhoneCopyTool.Cli;

/// <summary>
/// Wykonuje kolejne wywołania WPD osobno i wypisuje wynik każdego z nich, w czterech wariantach:
/// wątek MTA/STA × dostęp READ/READ|WRITE. Niczego nie kopiuje i niczego nie zmienia.
/// </summary>
internal static class Diagnostics
{
    private static readonly Guid Folder = new("27E2E392-A111-48E0-AB0C-E17705A05F85");
    private static readonly Guid FunctionalObject = new("99ED0160-17FF-4C44-9D98-1D7A6F941921");

    public static int Run()
    {
        var apple = WpdDeviceManager.GetDevices().Where(d => d.IsApple).ToList();
        if (apple.Count == 0)
        {
            Console.Error.WriteLine("Nie wykryto iPhone'a.");
            return 1;
        }

        Console.WriteLine($"Urządzenie: {apple[0].FriendlyName} ({apple[0].Manufacturer})");
        foreach (var apartment in new[] { ApartmentState.MTA, ApartmentState.STA })
        {
            foreach (var requestWrite in new[] { false, true })
            {
                var thread = new Thread(() => Probe(apple[0].DeviceId, requestWrite));
                thread.SetApartmentState(apartment);
                thread.Start();
                thread.Join();
            }
        }

        return 0;
    }

    private static void Probe(string deviceId, bool requestWrite)
    {
        Console.WriteLine();
        Console.WriteLine($"=== wątek {Thread.CurrentThread.GetApartmentState()}, dostęp {(requestWrite ? "READ|WRITE" : "READ")} ===");

        if (!Step("Open", () => WpdDevice.OpenForDiagnostics(deviceId, requestWrite), out var device))
        {
            return;
        }

        using (device)
        {
            if (!Step($"EnumObjects({WpdDevice.RootObjectId})", () => device.GetChildIds(WpdDevice.RootObjectId), out var rootChildren))
            {
                return;
            }

            Console.WriteLine($"        obiektów: {rootChildren.Count}");
            foreach (var childId in rootChildren)
            {
                if (!Step($"GetValues({childId})", () => device.GetObject(childId), out var child))
                {
                    continue;
                }

                Console.WriteLine($"        '{child.Name}', typ {Describe(child.ContentType)}, rozmiar {child.Size?.ToString() ?? "brak"}");
                if (!child.IsContainer)
                {
                    continue;
                }

                if (!Step($"EnumObjects({childId})", () => device.GetChildIds(childId), out var items))
                {
                    continue;
                }

                Console.WriteLine($"        obiektów: {items.Count}");
                foreach (var itemId in items.Take(3))
                {
                    if (Step($"GetValues({itemId})", () => device.GetObject(itemId), out var item))
                    {
                        Console.WriteLine($"        '{item.Name}', typ {Describe(item.ContentType)}");
                    }
                }
            }
        }
    }

    private static bool Step<T>(string name, Func<T> action, out T result)
    {
        try
        {
            result = action();
            Console.WriteLine($"  OK    {name}");
            return true;
        }
        catch (COMException ex)
        {
            Console.WriteLine($"  BŁĄD  {name}: 0x{ex.HResult:X8} {ex.Message}");
            result = default!;
            return false;
        }
    }

    private static string Describe(Guid? contentType) =>
        contentType == Folder ? "folder"
        : contentType == FunctionalObject ? "magazyn"
        : contentType?.ToString() ?? "brak";
}
