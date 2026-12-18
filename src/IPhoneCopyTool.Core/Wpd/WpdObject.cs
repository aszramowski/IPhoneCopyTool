using IPhoneCopyTool.Core.Wpd.Interop;

namespace IPhoneCopyTool.Core.Wpd;

/// <summary>Obiekt na urządzeniu: magazyn (np. Internal Storage), folder albo plik.</summary>
/// <param name="ObjectId">Identyfikator WPD – ważny tylko w ramach jednej sesji z urządzeniem.</param>
/// <param name="Name">Nazwa pliku z rozszerzeniem (WPD_OBJECT_ORIGINAL_FILE_NAME) albo nazwa obiektu.</param>
/// <param name="ContentType">Typ zawartości WPD; null, gdy urządzenie go nie podało.</param>
/// <param name="Size">Rozmiar w bajtach (WPD_OBJECT_SIZE); null, gdy urządzenie go nie podało.</param>
public sealed record WpdObject(string ObjectId, string Name, Guid? ContentType, ulong? Size)
{
    public bool IsStorage => ContentType == WpdConstants.ContentTypeFunctionalObject;

    public bool IsFolder => ContentType == WpdConstants.ContentTypeFolder;

    /// <summary>Czy obiekt może mieć dzieci (magazyn albo folder).</summary>
    public bool IsContainer => IsStorage || IsFolder;
}
