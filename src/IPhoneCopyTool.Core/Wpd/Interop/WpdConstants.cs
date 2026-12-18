namespace IPhoneCopyTool.Core.Wpd.Interop;

/// <summary>Identyfikatory klas COM, właściwości i typów zawartości z PortableDevice.h.</summary>
internal static class WpdConstants
{
    // Klasy COM
    public static readonly Guid ClsidPortableDeviceManager = new("0AF10CEC-2ECD-4B92-9581-34F6AE0637F3");
    public static readonly Guid ClsidPortableDeviceFtm = new("F7C0039A-4762-488A-B4B3-760EF9A1BA9B");
    public static readonly Guid ClsidPortableDeviceValues = new("0C15D503-D017-47CE-9016-7B3F978721CC");
    public static readonly Guid ClsidPortableDeviceKeyCollection = new("DE2D022D-2480-43BE-97F0-D1FA2CF98F4F");

    /// <summary>Identyfikator obiektu głównego urządzenia (WPD_DEVICE_OBJECT_ID).</summary>
    public const string DeviceObjectId = "DEVICE";

    public const uint GenericRead = 0x80000000;
    public const uint GenericWrite = 0x40000000;

    /// <summary>Kod odpowiedzi MTP 0x2008 "Invalid StorageID" przekazany przez WPD jako HRESULT.</summary>
    public const int HResultInvalidStorageId = unchecked((int)0x80042008);
    public const uint StgmRead = 0x00000000;

    // WPD_CLIENT_INFORMATION_PROPERTIES_V1
    private static readonly Guid ClientInfoFmtId = new("204D9F0C-2292-4080-9F42-40664E70F859");
    public static readonly PropertyKey ClientName = new(ClientInfoFmtId, 2);
    public static readonly PropertyKey ClientMajorVersion = new(ClientInfoFmtId, 3);
    public static readonly PropertyKey ClientMinorVersion = new(ClientInfoFmtId, 4);
    public static readonly PropertyKey ClientRevision = new(ClientInfoFmtId, 5);
    public static readonly PropertyKey ClientDesiredAccess = new(ClientInfoFmtId, 9);

    // WPD_OBJECT_PROPERTIES_V1
    private static readonly Guid ObjectFmtId = new("EF6B490D-5CD8-437A-AFFC-DA8B60EE4A3C");
    public static readonly PropertyKey ObjectName = new(ObjectFmtId, 4);
    public static readonly PropertyKey ObjectContentType = new(ObjectFmtId, 7);
    public static readonly PropertyKey ObjectSize = new(ObjectFmtId, 11);
    public static readonly PropertyKey ObjectOriginalFileName = new(ObjectFmtId, 12);

    // WPD_RESOURCE_DEFAULT – główna zawartość pliku
    public static readonly PropertyKey ResourceDefault = new(new Guid("E81E79BE-34F0-41BF-B53F-F1A06AE87842"), 0);

    // Typy zawartości
    public static readonly Guid ContentTypeFolder = new("27E2E392-A111-48E0-AB0C-E17705A05F85");
    public static readonly Guid ContentTypeFunctionalObject = new("99ED0160-17FF-4C44-9D98-1D7A6F941921");
}
