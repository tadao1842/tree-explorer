namespace TreeExplorer.Core;

public sealed record Entry(string FullPath, string Name, bool IsDirectory, bool IsLink,
    bool IsHidden, bool IsIgnored, DateTime Modified, long Size);
public sealed record DirectorySnapshot(IReadOnlyList<Entry> Entries, IgnoreRules Rules, int IgnoredCount, string? Warning);

public static class DirectoryReader
{
    public static DirectorySnapshot Read(string path, IgnoreRules inherited, bool showIgnored, bool showHidden, CancellationToken token = default)
    {
        var rules = inherited;
        string? warning = null;
        try { rules = rules.ReadDirectory(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { warning = $".treeignore を読み込めません: {ex.Message}"; }
        var entries = new List<Entry>();
        var ignoredCount = 0;
        var options = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = 0, ReturnSpecialDirectories = false };
        foreach (var item in new DirectoryInfo(path).EnumerateFileSystemInfos("*", options))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var attributes = item.Attributes;
                var isDirectory = (attributes & FileAttributes.Directory) != 0;
                var hidden = (attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;
                var ignored = rules.IsIgnored(item.FullName, isDirectory);
                if (ignored) ignoredCount++;
                if (ignored && !showIgnored || hidden && !showHidden) continue;
                entries.Add(new Entry(item.FullName, item.Name, isDirectory,
                    (attributes & FileAttributes.ReparsePoint) != 0, hidden, ignored,
                    item.LastWriteTime, item is FileInfo file ? file.Length : 0));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { warning = $"一部の項目を読み込めません: {ex.Message}"; }
        }
        return new DirectorySnapshot(entries, rules, ignoredCount, warning);
    }
}
