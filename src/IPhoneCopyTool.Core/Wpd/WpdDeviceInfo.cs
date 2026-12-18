namespace IPhoneCopyTool.Core.Wpd;

/// <summary>Urządzenie widoczne w Windows Portable Devices.</summary>
public sealed record WpdDeviceInfo(string DeviceId, string FriendlyName, string Manufacturer, string Description)
{
    /// <summary>Apple ma identyfikator dostawcy USB 05AC.</summary>
    public bool IsApple =>
        DeviceId.Contains("vid_05ac", StringComparison.OrdinalIgnoreCase)
        || Manufacturer.Contains("Apple", StringComparison.OrdinalIgnoreCase);
}
