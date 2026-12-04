using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
namespace TreeExplorer.Core
{
    public static class PathSafety
    {
        public static bool IsSameOrDescendant(string path, string parent)
        {
            var relative = PathUtilities.GetRelativePath(parent, path);
            return relative == "." || !Path.IsPathRooted(relative) && relative != ".." &&
                !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        }

        public static string[] TopLevelPaths(IEnumerable<string> paths)
        {
            // Hash ancestor lookups avoid comparing every selected pair (O(n^2)).
            // Trim separators except on volume/UNC roots, so folder and folder\ agree.
            var distinct = paths.Select(path =>
            {
                var full = Path.GetFullPath(path);
                var root = Path.GetPathRoot(full)!;
                return full.Length > root.Length ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) : full;
            }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var selected = new HashSet<string>(distinct, StringComparer.OrdinalIgnoreCase);
            return distinct.Where(path =>
            {
                for (var parent = Path.GetDirectoryName(path); parent != null; parent = Path.GetDirectoryName(parent))
                    if (selected.Contains(parent)) return false;
                return true;
            }).ToArray();
        }

        public static string ValidateName(string parent, string name)
        {
            if (string.IsNullOrWhiteSpace(name) || (name == "." || name == "..") || name.EndsWith(".", StringComparison.Ordinal) || name.EndsWith(" ", StringComparison.Ordinal) ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new IOException("有効なファイル名を入力してください。");
            var stem = name.Split('.')[0];
            if (System.Text.RegularExpressions.Regex.IsMatch(stem, @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                throw new IOException("この名前は Windows が予約しています。");
            return Path.Combine(parent, name);
        }
    }
}
