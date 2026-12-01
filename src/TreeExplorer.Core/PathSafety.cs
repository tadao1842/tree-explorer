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
            var distinct = paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return distinct.Where(path => !distinct.Any(other =>
                !path.Equals(other, StringComparison.OrdinalIgnoreCase) && IsSameOrDescendant(path, other))).ToArray();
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
