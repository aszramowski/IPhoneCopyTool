using System.Runtime.InteropServices;
using IPhoneCopyTool.Core.Wpd.Interop;
using IStream = System.Runtime.InteropServices.ComTypes.IStream;

namespace IPhoneCopyTool.Core.Wpd;

/// <summary>
/// Sesja z urządzeniem WPD otwartym wyłącznie do odczytu (GENERIC_READ).
/// Nie jest bezpieczna wątkowo – używać z jednego wątku, jeden transfer naraz.
/// </summary>
public sealed class WpdDevice : IDisposable
{
    private const int MinimumReadBufferSize = 256 * 1024;

    private readonly IPortableDevice _device;
    private readonly IPortableDeviceContent _content;
    private readonly IPortableDeviceProperties _properties;
    private readonly IPortableDeviceResources _resources;
    private readonly IPortableDeviceKeyCollection _objectKeys;
    private bool _disposed;

    private WpdDevice(string deviceId, IPortableDevice device, IPortableDeviceContent content,
        IPortableDeviceProperties properties, IPortableDeviceResources resources, IPortableDeviceKeyCollection objectKeys)
    {
        DeviceId = deviceId;
        _device = device;
        _content = content;
        _properties = properties;
        _resources = resources;
        _objectKeys = objectKeys;
    }

    public string DeviceId { get; }

    /// <summary>Otwiera urządzenie tylko do odczytu.</summary>
    /// <exception cref="COMException">
    /// 0x80070005 (E_ACCESSDENIED) zwykle oznacza zablokowanego iPhone'a albo brak zgody "Ufaj temu komputerowi".
    /// </exception>
    public static WpdDevice OpenReadOnly(string deviceId) => Open(deviceId, WpdConstants.GenericRead);

    /// <summary>
    /// Tylko do diagnostyki: pozwala porównać zachowanie sterownika przy żądaniu READ i READ|WRITE.
    /// Nawet z READ|WRITE program nie może niczego zmienić – interfejsy COM w tym projekcie
    /// nie mają metod zapisu ani usuwania.
    /// </summary>
    public static WpdDevice OpenForDiagnostics(string deviceId, bool requestWriteAccess) =>
        Open(deviceId, requestWriteAccess ? WpdConstants.GenericRead | WpdConstants.GenericWrite : WpdConstants.GenericRead);

    /// <summary>Identyfikator obiektu głównego urządzenia (rodzic magazynów).</summary>
    public const string RootObjectId = WpdConstants.DeviceObjectId;

    /// <summary>Identyfikatory bezpośrednich dzieci obiektu, bez odczytu ich właściwości.</summary>
    public IReadOnlyList<string> GetChildIds(string parentObjectId)
    {
        ThrowIfDisposed();
        return EnumerateChildIds(parentObjectId);
    }

    private static WpdDevice Open(string deviceId, uint desiredAccess)
    {
        var clientInfo = ComHelper.Create<IPortableDeviceValues>(WpdConstants.ClsidPortableDeviceValues);
        var device = ComHelper.Create<IPortableDevice>(WpdConstants.ClsidPortableDeviceFtm);
        IPortableDeviceContent? content = null;
        IPortableDeviceProperties? properties = null;
        IPortableDeviceResources? resources = null;
        IPortableDeviceKeyCollection? keys = null;
        var opened = false;
        try
        {
            var key = WpdConstants.ClientName;
            clientInfo.SetStringValue(ref key, "IPhoneCopyTool");
            key = WpdConstants.ClientMajorVersion;
            clientInfo.SetUnsignedIntegerValue(ref key, 1);
            key = WpdConstants.ClientMinorVersion;
            clientInfo.SetUnsignedIntegerValue(ref key, 0);
            key = WpdConstants.ClientRevision;
            clientInfo.SetUnsignedIntegerValue(ref key, 0);
            key = WpdConstants.ClientDesiredAccess;
            clientInfo.SetUnsignedIntegerValue(ref key, desiredAccess);

            device.Open(deviceId, clientInfo);
            opened = true;

            device.Content(out content);
            content.Properties(out properties);
            content.Transfer(out resources);

            keys = ComHelper.Create<IPortableDeviceKeyCollection>(WpdConstants.ClsidPortableDeviceKeyCollection);
            foreach (var k in new[] { WpdConstants.ObjectName, WpdConstants.ObjectOriginalFileName,
                         WpdConstants.ObjectContentType, WpdConstants.ObjectSize })
            {
                var copy = k;
                keys.Add(ref copy);
            }

            return new WpdDevice(deviceId, device, content, properties, resources, keys);
        }
        catch
        {
            ComHelper.Release(keys);
            ComHelper.Release(resources);
            ComHelper.Release(properties);
            ComHelper.Release(content);
            if (opened)
            {
                try { device.Close(); } catch (COMException) { }
            }
            ComHelper.Release(device);
            throw;
        }
        finally
        {
            ComHelper.Release(clientInfo);
        }
    }

    /// <summary>Zwraca bezpośrednie dzieci obiektu (dla <see cref="WpdConstants.DeviceObjectId"/> – magazyny).</summary>
    public IReadOnlyList<WpdObject> GetChildren(string parentObjectId)
    {
        ThrowIfDisposed();
        var result = new List<WpdObject>();
        foreach (var id in EnumerateChildIds(parentObjectId))
        {
            result.Add(GetObject(id));
        }

        return result;
    }

    /// <summary>Odczytuje właściwości jednego obiektu.</summary>
    public WpdObject GetObject(string objectId)
    {
        ThrowIfDisposed();
        _properties.GetValues(objectId, _objectKeys, out var values);
        try
        {
            var originalFileName = TryGetString(values, WpdConstants.ObjectOriginalFileName);
            var name = TryGetString(values, WpdConstants.ObjectName);
            return new WpdObject(
                objectId,
                !string.IsNullOrEmpty(originalFileName) ? originalFileName : name ?? objectId,
                TryGetGuid(values, WpdConstants.ObjectContentType),
                TryGetUInt64(values, WpdConstants.ObjectSize));
        }
        finally
        {
            ComHelper.Release(values);
        }
    }

    /// <summary>
    /// Czeka, aż urządzenie udostępni magazyn (Internal Storage). iPhone pokazuje go dopiero
    /// po odblokowaniu i zaakceptowaniu "Ufaj temu komputerowi", czasem z opóźnieniem.
    /// </summary>
    /// <remarks>
    /// iPhone wystawia pod DEVICE kilka magazynów (np. s10002, s10003, s10004), z których tylko jeden
    /// – Internal Storage – jest dostępny. Pozostałe odrzucają odczyt właściwości kodem MTP
    /// "Invalid StorageID" (0x80042008), dlatego są pomijane, tak jak robi to Eksplorator Windows.
    /// Magazyn uznajemy za gotowy dopiero wtedy, gdy udało się wyliczyć jego zawartość.
    /// </remarks>
    /// <returns>Magazyn albo null, jeśli nie pojawił się w zadanym czasie.</returns>
    public WpdObject? WaitForStorage(TimeSpan timeout, TimeSpan pollInterval, Action<string>? log, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var storages = GetAvailableStorages();
                if (storages.Count > 0)
                {
                    var storage = storages.FirstOrDefault(s => s.Name.Equals("Internal Storage", StringComparison.OrdinalIgnoreCase))
                                  ?? storages[0];
                    EnumerateChildIds(storage.ObjectId);
                    return storage;
                }
            }
            catch (COMException ex) when (ex.HResult == WpdConstants.HResultInvalidStorageId)
            {
                log?.Invoke("Magazyn odrzuca odczyt (Invalid StorageID, 0x80042008) – iPhone jest prawdopodobnie zablokowany.");
            }

            if (DateTime.UtcNow >= deadline)
            {
                return null;
            }

            log?.Invoke("Magazyn jeszcze niedostępny – odblokuj iPhone'a i potwierdź „Ufaj temu komputerowi”...");
            cancellationToken.WaitHandle.WaitOne(pollInterval);
        }
    }

    private List<WpdObject> GetAvailableStorages()
    {
        var storages = new List<WpdObject>();
        foreach (var id in EnumerateChildIds(WpdConstants.DeviceObjectId))
        {
            try
            {
                var candidate = GetObject(id);
                if (candidate.IsStorage)
                {
                    storages.Add(candidate);
                }
            }
            catch (COMException ex) when (ex.HResult == WpdConstants.HResultInvalidStorageId)
            {
                // Magazyn wystawiony przez urządzenie, ale niedostępny – pomijamy.
            }
        }

        return storages;
    }

    /// <summary>
    /// Kopiuje zawartość pliku (WPD_RESOURCE_DEFAULT przez IPortableDeviceResources::GetStream)
    /// do strumienia docelowego.
    /// </summary>
    /// <param name="stallTimeout">
    /// Jeśli przez tyle czasu nie przyjdzie żaden blok danych, transfer jest anulowany
    /// (IPortableDevice::Cancel) i zgłaszany jest <see cref="TimeoutException"/>. Chroni przed
    /// zawieszeniem na pojedynczym pliku. Null – bez limitu.
    /// </param>
    /// <returns>Liczba bajtów faktycznie odczytanych z urządzenia.</returns>
    public long ReadContent(string objectId, Stream destination, IProgress<long>? progress,
        CancellationToken cancellationToken, TimeSpan? stallTimeout = null)
    {
        ThrowIfDisposed();
        long lastActivity = Environment.TickCount64;
        var stalled = 0;
        using var watchdog = stallTimeout is { } limit
            ? new Timer(_ =>
            {
                if (Environment.TickCount64 - Interlocked.Read(ref lastActivity) > (long)limit.TotalMilliseconds
                    && Interlocked.Exchange(ref stalled, 1) == 0)
                {
                    try { _device.Cancel(); } catch (COMException) { }
                }
            }, null, 1000, 1000)
            : null;

        IStream? stream = null;
        var bytesReadPointer = Marshal.AllocHGlobal(sizeof(int));
        long total = 0;
        try
        {
            var resourceKey = WpdConstants.ResourceDefault;
            uint optimalBufferSize = 0;
            _resources.GetStream(objectId, ref resourceKey, WpdConstants.StgmRead, ref optimalBufferSize, out stream);

            var buffer = new byte[Math.Max((int)optimalBufferSize, MinimumReadBufferSize)];
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Volatile.Read(ref stalled) == 1)
                {
                    throw StallException(stallTimeout!.Value, total);
                }

                stream.Read(buffer, buffer.Length, bytesReadPointer);
                var bytesRead = Marshal.ReadInt32(bytesReadPointer);
                if (bytesRead <= 0)
                {
                    return total;
                }

                Interlocked.Exchange(ref lastActivity, Environment.TickCount64);
                destination.Write(buffer, 0, bytesRead);
                total += bytesRead;
                progress?.Report(total);
            }
        }
        catch (COMException) when (Volatile.Read(ref stalled) == 1)
        {
            throw StallException(stallTimeout!.Value, total);
        }
        finally
        {
            Marshal.FreeHGlobal(bytesReadPointer);
            ComHelper.Release(stream);
        }
    }

    /// <summary>
    /// Sprawdza, czy urządzenie nadal odpowiada, wyliczając zawartość magazynu.
    /// False oznacza utratę połączenia (odłączony kabel, zablokowany telefon itp.).
    /// </summary>
    public bool IsReachable(string storageObjectId)
    {
        ThrowIfDisposed();
        try
        {
            EnumerateChildIds(storageObjectId);
            return true;
        }
        catch (COMException)
        {
            return false;
        }
    }

    private static TimeoutException StallException(TimeSpan limit, long total) =>
        new($"Brak danych z urządzenia przez {limit.TotalSeconds:0} s (odczytano {total} B) – transfer anulowany.");

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ComHelper.Release(_objectKeys);
        ComHelper.Release(_resources);
        ComHelper.Release(_properties);
        ComHelper.Release(_content);
        try
        {
            _device.Close();
        }
        catch (COMException)
        {
            // Urządzenie mogło zostać odłączone – nie ma czego zamykać.
        }

        ComHelper.Release(_device);
    }

    private List<string> EnumerateChildIds(string parentObjectId)
    {
        _content.EnumObjects(0, parentObjectId, null, out var enumerator);
        try
        {
            var batch = new IntPtr[64];
            var ids = new List<string>();
            while (true)
            {
                var hr = enumerator.Next((uint)batch.Length, batch, out var fetched);
                for (var i = 0; i < fetched; i++)
                {
                    try
                    {
                        ids.Add(Marshal.PtrToStringUni(batch[i]) ?? string.Empty);
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(batch[i]);
                    }
                }

                if (hr < 0)
                {
                    Marshal.ThrowExceptionForHR(hr);
                }

                if (hr != 0 || fetched == 0)
                {
                    return ids;
                }
            }
        }
        finally
        {
            ComHelper.Release(enumerator);
        }
    }

    private static string? TryGetString(IPortableDeviceValues values, PropertyKey key)
    {
        try
        {
            values.GetStringValue(ref key, out var value);
            return value;
        }
        catch (COMException)
        {
            return null;
        }
    }

    private static Guid? TryGetGuid(IPortableDeviceValues values, PropertyKey key)
    {
        try
        {
            values.GetGuidValue(ref key, out var value);
            return value;
        }
        catch (COMException)
        {
            return null;
        }
    }

    private static ulong? TryGetUInt64(IPortableDeviceValues values, PropertyKey key)
    {
        try
        {
            values.GetUnsignedLargeIntegerValue(ref key, out var value);
            return value;
        }
        catch (COMException)
        {
            return null;
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);
}
