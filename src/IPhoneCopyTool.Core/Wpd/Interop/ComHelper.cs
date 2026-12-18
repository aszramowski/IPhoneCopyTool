using System.Runtime.InteropServices;

namespace IPhoneCopyTool.Core.Wpd.Interop;

internal delegate void SizedStringCall(IntPtr buffer, ref uint length);

internal static class ComHelper
{
    public static T Create<T>(Guid clsid) where T : class
    {
        var type = Type.GetTypeFromCLSID(clsid, throwOnError: true)!;
        return (T)Activator.CreateInstance(type)!;
    }

    /// <summary>Zwalnia obiekt COM od razu, zamiast czekać na GC (ważne dla strumieni i uchwytów urządzenia).</summary>
    public static void Release(object? comObject)
    {
        if (comObject is not null && Marshal.IsComObject(comObject))
        {
            Marshal.ReleaseComObject(comObject);
        }
    }

    /// <summary>Odczytuje napis z metod WPD typu "podaj bufor i długość" (GetDeviceFriendlyName itp.).</summary>
    public static string ReadSizedString(SizedStringCall call)
    {
        uint length = 0;
        call(IntPtr.Zero, ref length);
        if (length == 0)
        {
            return string.Empty;
        }

        var buffer = Marshal.AllocHGlobal(checked((int)length * sizeof(char)));
        try
        {
            call(buffer, ref length);
            return Marshal.PtrToStringUni(buffer) ?? string.Empty;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
}
