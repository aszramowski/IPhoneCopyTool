using System.Runtime.InteropServices;
using IStream = System.Runtime.InteropServices.ComTypes.IStream;

namespace IPhoneCopyTool.Core.Wpd.Interop;

// Deklaracje interfejsów COM z PortableDeviceApi.idl / PortableDeviceTypes.idl.
// Kolejność metod MUSI odpowiadać kolejności w vtable z IDL. Interfejs może kończyć się
// wcześniej (metody za ostatnią zadeklarowaną nie są wywoływane), ale nie może pomijać
// metod w środku.
//
// Celowo NIE deklarujemy metod zapisujących ani usuwających (Delete, SetValues,
// CreateObject..., Move, Copy, CreateResource) – program fizycznie nie może zmienić
// danych na iPhonie.

[ComImport]
[Guid("A1567595-4C2F-4574-A6FA-ECEF917B9A40")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPortableDeviceManager
{
    // LPArray jest konieczne: bez niego tablica w interfejsie COM jest domyślnie przekazywana
    // jako SAFEARRAY, a natywna metoda oczekuje LPWSTR* – kończy się to uszkodzeniem pamięci
    // (ExecutionEngineException).
    void GetDevices([In, Out, MarshalAs(UnmanagedType.LPArray)] IntPtr[]? pnpDeviceIds, ref uint count);
    void RefreshDeviceList();
    void GetDeviceFriendlyName([MarshalAs(UnmanagedType.LPWStr)] string pnpDeviceId, IntPtr buffer, ref uint length);
    void GetDeviceDescription([MarshalAs(UnmanagedType.LPWStr)] string pnpDeviceId, IntPtr buffer, ref uint length);
    void GetDeviceManufacturer([MarshalAs(UnmanagedType.LPWStr)] string pnpDeviceId, IntPtr buffer, ref uint length);
}

[ComImport]
[Guid("625E2DF8-6392-4CF0-9AD1-3CFA5F17775C")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPortableDevice
{
    void Open([MarshalAs(UnmanagedType.LPWStr)] string pnpDeviceId, IPortableDeviceValues clientInfo);
    void SendCommand(uint flags, IPortableDeviceValues parameters, out IPortableDeviceValues results);
    void Content(out IPortableDeviceContent content);
    void Capabilities([MarshalAs(UnmanagedType.IUnknown)] out object capabilities);
    void Cancel();
    void Close();
}

[ComImport]
[Guid("6A96ED84-7C73-4480-9938-BF5AF477D426")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPortableDeviceContent
{
    void EnumObjects(uint flags, [MarshalAs(UnmanagedType.LPWStr)] string parentObjectId,
        IPortableDeviceValues? filter, out IEnumPortableDeviceObjectIDs enumObjectIds);
    void Properties(out IPortableDeviceProperties properties);
    void Transfer(out IPortableDeviceResources resources);
}

[ComImport]
[Guid("10ECE955-CF41-4728-BFA0-41EEDF1BBF19")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IEnumPortableDeviceObjectIDs
{
    /// <summary>Zwraca S_OK (0) lub S_FALSE (1), gdy pobrano mniej obiektów niż żądano.</summary>
    [PreserveSig]
    int Next(uint count, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] IntPtr[] objectIds, out uint fetched);
}

[ComImport]
[Guid("7F6D695C-03DF-4439-A809-59266BEEE3A6")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPortableDeviceProperties
{
    void GetSupportedProperties([MarshalAs(UnmanagedType.LPWStr)] string objectId, out IPortableDeviceKeyCollection keys);
    void GetPropertyAttributes([MarshalAs(UnmanagedType.LPWStr)] string objectId, ref PropertyKey key, out IPortableDeviceValues attributes);
    void GetValues([MarshalAs(UnmanagedType.LPWStr)] string objectId, IPortableDeviceKeyCollection? keys, out IPortableDeviceValues values);
}

[ComImport]
[Guid("FD8878AC-D841-4D17-891C-E6829CDB6934")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPortableDeviceResources
{
    void GetSupportedResources([MarshalAs(UnmanagedType.LPWStr)] string objectId, out IPortableDeviceKeyCollection keys);
    void GetResourceAttributes([MarshalAs(UnmanagedType.LPWStr)] string objectId, ref PropertyKey key, out IPortableDeviceValues attributes);
    void GetStream([MarshalAs(UnmanagedType.LPWStr)] string objectId, ref PropertyKey key, uint mode,
        ref uint optimalBufferSize, out IStream stream);
}

[ComImport]
[Guid("DADA2357-E0AD-492E-98DB-DD61C53BA353")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPortableDeviceKeyCollection
{
    void GetCount(out uint count);
    void GetAt(uint index, out PropertyKey key);
    void Add(ref PropertyKey key);
}

[ComImport]
[Guid("6848F6F2-3155-4F86-B6F5-263EEEAB3143")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPortableDeviceValues
{
    void GetCount(out uint count);
    void GetAt(uint index, out PropertyKey key, IntPtr value);
    void SetValue(ref PropertyKey key, IntPtr value);
    void GetValue(ref PropertyKey key, IntPtr value);
    void SetStringValue(ref PropertyKey key, [MarshalAs(UnmanagedType.LPWStr)] string value);
    void GetStringValue(ref PropertyKey key, [MarshalAs(UnmanagedType.LPWStr)] out string value);
    void SetUnsignedIntegerValue(ref PropertyKey key, uint value);
    void GetUnsignedIntegerValue(ref PropertyKey key, out uint value);
    void SetSignedIntegerValue(ref PropertyKey key, int value);
    void GetSignedIntegerValue(ref PropertyKey key, out int value);
    void SetUnsignedLargeIntegerValue(ref PropertyKey key, ulong value);
    void GetUnsignedLargeIntegerValue(ref PropertyKey key, out ulong value);
    void SetSignedLargeIntegerValue(ref PropertyKey key, long value);
    void GetSignedLargeIntegerValue(ref PropertyKey key, out long value);
    void SetFloatValue(ref PropertyKey key, float value);
    void GetFloatValue(ref PropertyKey key, out float value);
    void SetErrorValue(ref PropertyKey key, int value);
    void GetErrorValue(ref PropertyKey key, out int value);
    void SetKeyValue(ref PropertyKey key, ref PropertyKey value);
    void GetKeyValue(ref PropertyKey key, out PropertyKey value);
    void SetBoolValue(ref PropertyKey key, int value);
    void GetBoolValue(ref PropertyKey key, out int value);
    void SetIUnknownValue(ref PropertyKey key, [MarshalAs(UnmanagedType.IUnknown)] object value);
    void GetIUnknownValue(ref PropertyKey key, [MarshalAs(UnmanagedType.IUnknown)] out object value);
    void SetGuidValue(ref PropertyKey key, ref Guid value);
    void GetGuidValue(ref PropertyKey key, out Guid value);
}
