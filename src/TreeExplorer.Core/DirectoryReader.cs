using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
namespace TreeExplorer.Core
{
    public sealed class Entry
    {
        public string FullPath { get; }
        public string Name { get; }
        public bool IsDirectory { get; }
        public bool IsLink { get; }
        public bool IsHidden { get; }
        public bool IsIgnored { get; }
        public DateTime Modified { get; }
        public long Size { get; }

        public Entry(string fullPath, string name, bool isDirectory, bool isLink, bool isHidden, bool isIgnored, DateTime modified, long size)
        {
            FullPath = fullPath;
            Name = name;
            IsDirectory = isDirectory;
            IsLink = isLink;
            IsHidden = isHidden;
            IsIgnored = isIgnored;
            Modified = modified;
            Size = size;
        }
    }
    public sealed class DirectorySnapshot
    {
        public IReadOnlyList<Entry> Entries { get; }
        public IgnoreRules Rules { get; }
        public int IgnoredCount { get; }
        public string? Warning { get; }

        public DirectorySnapshot(IReadOnlyList<Entry> entries, IgnoreRules rules, int ignoredCount, string? warning)
        {
            Entries = entries;
            Rules = rules;
            IgnoredCount = ignoredCount;
            Warning = warning;
        }
    }

    public static class DirectoryReader
    {
        public static DirectorySnapshot Read(string path, IgnoreRules inherited, bool showIgnored, bool showHidden, CancellationToken token = default)
        {
            var rules = inherited;
            string? warning = null;
            try { rules = rules.ReadDirectory(path); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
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
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                { warning = $"一部の項目を読み込めません: {ex.Message}"; }
            }
            return new DirectorySnapshot(entries, rules, ignoredCount, warning);
        }
    }
}
