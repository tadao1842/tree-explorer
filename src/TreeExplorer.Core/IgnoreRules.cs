using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Text.RegularExpressions;

namespace TreeExplorer.Core
{
    /// <summary>Immutable, ordered .treeignore rules scoped to the displayed root.</summary>
    public sealed class IgnoreRules
    {
        private readonly Rule[] rules;
        public static IgnoreRules Empty { get; } = new IgnoreRules(Array.Empty<Rule>());
        private IgnoreRules(Rule[] rules) => this.rules = rules;

        public IgnoreRules Append(string basePath, IEnumerable<string> lines)
        {
            var parsed = lines.Select(line => Rule.Parse(basePath, line)).OfType<Rule>();
            return new IgnoreRules(rules.Concat(parsed).ToArray());
        }

        public IgnoreRules ReadDirectory(string directory)
        {
            var file = Path.Combine(directory, ".treeignore");
            return File.Exists(file) ? Append(directory, File.ReadAllLines(file)) : this;
        }

        // Call on each level before entering it. Like gitignore, an excluded parent
        // cannot be rescued by a negation in an unvisited child directory.
        public bool IsIgnored(string fullPath, bool isDirectory)
        {
            var ignored = false;
            foreach (var rule in rules)
                if (rule.Matches(fullPath, isDirectory)) ignored = !rule.Negated;
            return ignored;
        }

        private sealed class Rule
        {
            public string BasePath { get; }
            public Regex Pattern { get; }
            public bool DirectoryOnly { get; }
            public bool Negated { get; }

            public Rule(string basePath, Regex pattern, bool directoryOnly, bool negated)
            {
                BasePath = basePath;
                Pattern = pattern;
                DirectoryOnly = directoryOnly;
                Negated = negated;
            }
            public bool Matches(string path, bool isDirectory)
            {
                if (DirectoryOnly && !isDirectory) return false;
                var relative = PathUtilities.GetRelativePath(BasePath, path).Replace('\\', '/');
                if (relative == ".." || relative.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(relative)) return false;
                return Pattern.IsMatch(relative);
            }

            public static Rule? Parse(string basePath, string source)
            {
                // Only unescaped trailing spaces are ignored.
                var end = source.Length;
                while (end > 0 && source[end - 1] == ' ')
                {
                    var escapes = 0;
                    for (var j = end - 2; j >= 0 && source[j] == '\\'; j--) escapes++;
                    if (escapes % 2 == 1) break;
                    end--;
                }
                var text = source.Substring(0, end);
                if (text.Length == 0 || text[0] == '#') return null;
                var negated = text[0] == '!';
                if (negated) text = text.Substring(1);
                if (text.Length == 0) return null;
                var directoryOnly = text.EndsWith("/", StringComparison.Ordinal);
                if (directoryOnly) text = text.Substring(0, text.Length - 1);
                var anchored = text.Contains('/');
                text = text.TrimStart('/');
                if (text.Length == 0) return null;
                var expression = (anchored ? "^" : "(?:^|/)") + Glob(text) + "$";
                return new Rule(Path.GetFullPath(basePath),
                    new Regex(expression, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)),
                    directoryOnly, negated);
            }

            private static string Glob(string pattern)
            {
                var result = new StringBuilder();
                for (var i = 0; i < pattern.Length; i++)
                {
                    var ch = pattern[i];
                    if (ch == '\\' && i + 1 < pattern.Length)
                    {
                        result.Append(Regex.Escape(pattern[++i].ToString()));
                    }
                    else if (ch == '*')
                    {
                        var start = i;
                        while (i + 1 < pattern.Length && pattern[i + 1] == '*') i++;
                        var wholeSegment = i > start && (start == 0 || pattern[start - 1] == '/') &&
                            (i + 1 == pattern.Length || pattern[i + 1] == '/');
                        if (wholeSegment && i + 1 < pattern.Length)
                        {
                            result.Append("(?:[^/]+/)*");
                            i++;
                        }
                        else result.Append(wholeSegment ? ".*" : "[^/]*");
                    }
                    else if (ch == '?') result.Append("[^/]");
                    else if (ch == '[')
                    {
                        var close = pattern.IndexOf(']', i + 1);
                        if (close > i + 1)
                        {
                            var content = pattern.Substring(i + 1, close - i - 1);
                            var negate = (content[0] == '!' || content[0] == '^');
                            if (negate) content = content.Substring(1);
                            if (content.Length == 0) return @"[^\s\S]";
                            var characterClass = "[" + (negate ? "^/" : "") + content.Replace("\\", "\\\\").Replace("[", "\\[") + "]";
                            try { _ = new Regex(characterClass); result.Append(characterClass); i = close; }
                            catch (ArgumentException) { return @"[^\s\S]"; }
                        }
                        else return @"[^\s\S]";
                    }
                    else result.Append(Regex.Escape(ch.ToString()));
                }
                return result.ToString();
            }
        }
    }
}
