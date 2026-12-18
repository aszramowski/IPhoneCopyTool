using System.Runtime.InteropServices;

namespace IPhoneCopyTool.Core.Wpd.Interop;

/// <summary>Odpowiednik struktury PROPERTYKEY z Windows SDK.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey
{
    public Guid FormatId;
    public uint PropertyId;

    public PropertyKey(Guid formatId, uint propertyId)
    {
        FormatId = formatId;
        PropertyId = propertyId;
    }
}
