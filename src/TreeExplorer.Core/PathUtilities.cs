using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
namespace TreeExplorer.Core
{
    /// <summary>Windows relative paths without URI conversion or newer runtime APIs.</summary>
    public static class PathUtilities
    {
        public static string GetRelativePath(string basePath, string path)
        {
            var origin = Path.GetFullPath(basePath);
            var target = Path.GetFullPath(path);
            var originRoot = Path.GetPathRoot(origin);
            var targetRoot = Path.GetPathRoot(target);
            if (!string.Equals(originRoot, targetRoot, StringComparison.OrdinalIgnoreCase)) return target;
            char[] separators = new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };
            var originParts = origin.Substring(originRoot.Length).Split(separators, StringSplitOptions.RemoveEmptyEntries);
            var targetParts = target.Substring(targetRoot.Length).Split(separators, StringSplitOptions.RemoveEmptyEntries);
            var shared = 0;
            while (shared < originParts.Length && shared < targetParts.Length &&
                   string.Equals(originParts[shared], targetParts[shared], StringComparison.OrdinalIgnoreCase)) shared++;
            var result = string.Join(Path.DirectorySeparatorChar.ToString(),
                Enumerable.Repeat("..", originParts.Length - shared).Concat(targetParts.Skip(shared)));
            return result.Length == 0 ? "." : result;
        }
    }
}
