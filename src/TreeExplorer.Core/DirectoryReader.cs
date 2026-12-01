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
        foreach (var item in new DirectoryInfo(path).EnumerateFileSystemInfos("*", SearchOption.TopDirectoryOnly))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var attributes = item.Attributes;
                var isDirectory = (attributes & FileAttributes.Directory) != 0;
                var hidden = (attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;
                var ignored = false;
                try { ignored = rules.IsIgnored(item.FullName, isDirectory); }
                catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
                { warning = ".treeignore の照合がタイムアウトしました。判定できなかった項目は表示しています。"; }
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
