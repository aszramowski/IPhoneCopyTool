namespace IPhoneCopyTool.Core.Wpd;

/// <summary>Wyszukiwanie plików w drzewie folderów urządzenia.</summary>
public static class WpdTreeSearch
{
    /// <summary>
    /// Znajduje obiekt po ścieżce względnej wobec magazynu, np. "202602__/IMG_5272.JPG".
    /// Porównanie nazw bez rozróżniania wielkości liter.
    /// </summary>
    public static WpdObject? FindByPath(WpdDevice device, WpdObject root, string relativePath)
    {
        var current = root;
        foreach (var part in relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries))
        {
            var next = device.GetChildren(current.ObjectId)
                .FirstOrDefault(c => c.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
            if (next is null)
            {
                return null;
            }

            current = next;
        }

        return current;
    }

    /// <summary>
    /// Przechodzi drzewo w głąb i zwraca pierwszy znaleziony plik dla każdego z podanych rozszerzeń.
    /// Kończy, gdy znajdzie wszystkie.
    /// </summary>
    public static IReadOnlyDictionary<string, (WpdObject File, string Path)> FindFirstByExtension(
        WpdDevice device, WpdObject root, IEnumerable<string> extensions, CancellationToken cancellationToken)
    {
        var missing = new HashSet<string>(extensions, StringComparer.OrdinalIgnoreCase);
        var found = new Dictionary<string, (WpdObject, string)>(StringComparer.OrdinalIgnoreCase);
        var stack = new Stack<(WpdObject Folder, string Path)>();
        stack.Push((root, string.Empty));

        while (stack.Count > 0 && missing.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (folder, path) = stack.Pop();
            var children = device.GetChildren(folder.ObjectId);

            foreach (var child in children.Where(c => !c.IsContainer))
            {
                var extension = Path.GetExtension(child.Name);
                if (missing.Remove(extension))
                {
                    found[extension] = (child, Combine(path, child.Name));
                }
            }

            foreach (var child in children.Where(c => c.IsContainer).Reverse())
            {
                stack.Push((child, Combine(path, child.Name)));
            }
        }

        return found;
    }

    /// <summary>
    /// Zwraca wszystkie pliki z drzewa (w głąb, foldery i pliki alfabetycznie) ze ścieżkami
    /// względnymi wobec <paramref name="root"/>, rozdzielanymi znakiem '/'.
    /// </summary>
    /// <param name="folderScanned">Wywoływane po odczytaniu każdego folderu (ścieżka, liczba plików dotąd).</param>
    public static List<(WpdObject File, string Path)> GetAllFiles(WpdDevice device, WpdObject root,
        Action<string, int>? folderScanned, CancellationToken cancellationToken)
    {
        var files = new List<(WpdObject, string)>();
        var stack = new Stack<(WpdObject Folder, string Path)>();
        stack.Push((root, string.Empty));

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (folder, path) = stack.Pop();
            var children = device.GetChildren(folder.ObjectId)
                .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var child in children.Where(c => !c.IsContainer))
            {
                files.Add((child, Combine(path, child.Name)));
            }

            folderScanned?.Invoke(path.Length == 0 ? root.Name : path, files.Count);

            foreach (var child in children.Where(c => c.IsContainer).Reverse())
            {
                stack.Push((child, Combine(path, child.Name)));
            }
        }

        return files;
    }

    private static string Combine(string path, string name) => path.Length == 0 ? name : path + "/" + name;
}
