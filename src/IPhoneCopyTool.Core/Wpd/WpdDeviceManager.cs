using System.Runtime.InteropServices;
using IPhoneCopyTool.Core.Wpd.Interop;

namespace IPhoneCopyTool.Core.Wpd;

public static class WpdDeviceManager
{
    /// <summary>Zwraca wszystkie urządzenia WPD podłączone do komputera.</summary>
    public static IReadOnlyList<WpdDeviceInfo> GetDevices()
    {
        var manager = ComHelper.Create<IPortableDeviceManager>(WpdConstants.ClsidPortableDeviceManager);
        try
        {
            manager.RefreshDeviceList();

            uint count = 0;
            manager.GetDevices(null, ref count);
            if (count == 0)
            {
                return [];
            }

            var pointers = new IntPtr[count];
            manager.GetDevices(pointers, ref count);

            var devices = new List<WpdDeviceInfo>((int)count);
            for (var i = 0; i < count; i++)
            {
                string deviceId;
                try
                {
                    deviceId = Marshal.PtrToStringUni(pointers[i]) ?? string.Empty;
                }
                finally
                {
                    Marshal.FreeCoTaskMem(pointers[i]);
                }

                devices.Add(new WpdDeviceInfo(
                    deviceId,
                    TryRead((IntPtr b, ref uint l) => manager.GetDeviceFriendlyName(deviceId, b, ref l)),
                    TryRead((IntPtr b, ref uint l) => manager.GetDeviceManufacturer(deviceId, b, ref l)),
                    TryRead((IntPtr b, ref uint l) => manager.GetDeviceDescription(deviceId, b, ref l))));
            }

            return devices;
        }
        finally
        {
            ComHelper.Release(manager);
        }
    }

    private static string TryRead(SizedStringCall call)
    {
        try
        {
            return ComHelper.ReadSizedString(call);
        }
        catch (COMException)
        {
            return string.Empty;
        }
    }
}
