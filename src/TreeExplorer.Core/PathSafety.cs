namespace TreeExplorer.Core;

public static class PathSafety
{
    public static bool IsSameOrDescendant(string path, string parent)
    {
        var relative = Path.GetRelativePath(Path.GetFullPath(parent), Path.GetFullPath(path));
        return relative == "." || !Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    public static string[] TopLevelPaths(IEnumerable<string> paths)
    {
        var distinct = paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return distinct.Where(path => !distinct.Any(other =>
            !path.Equals(other, StringComparison.OrdinalIgnoreCase) && IsSameOrDescendant(path, other))).ToArray();
    }

    public static string ValidateName(string parent, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.EndsWith('.') || name.EndsWith(' ') ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new IOException("有効なファイル名を入力してください。");
        var stem = name.Split('.')[0];
        if (System.Text.RegularExpressions.Regex.IsMatch(stem, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            throw new IOException("この名前は Windows が予約しています。");
        return Path.Combine(parent, name);
    }
}
