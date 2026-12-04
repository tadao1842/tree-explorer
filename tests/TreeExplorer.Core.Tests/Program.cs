using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using TreeExplorer.Core;

internal static class Program
{
    private static int Main()
    {
        var fixture = Path.Combine(Path.GetTempPath(), "TreeExplorer.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixture);
        var passed = 0;
        var failed = 0;
        void Check(string name, Action test)
        {
            try { test(); passed++; Console.WriteLine($"PASS {name}"); }
            catch (Exception ex) { failed++; Console.Error.WriteLine($"FAIL {name}: {ex.Message}"); }
        }
        void Equal<T>(T expected, T actual)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}, got {actual}");
        }
        void Match(string pattern, string path, bool directory, bool expected)
        {
            var rules = IgnoreRules.Empty.Append(fixture, pattern.Split('\n'));
            Equal(expected, rules.IsIgnored(Path.Combine(fixture, path.Replace('/', Path.DirectorySeparatorChar)), directory));
        }

        var cases = new (string Pattern, string Path, bool Dir, bool Expected)[]
        {
            ("*.log", "debug.log", false, true),
            ("*.log", "sub/debug.log", false, true),
            ("*.log", "debug.txt", false, false),
            ("*.log\n!keep.log", "keep.log", false, false),
            ("*.log\n!keep.log\nkeep.log", "keep.log", false, true),
            ("build/", "build", true, true),
            ("build/", "nested/build", true, true),
            ("build/", "build", false, false),
            ("/build/", "nested/build", true, false),
            ("/build/", "build", true, true),
            ("src/generated", "src/generated", true, true),
            ("src/generated", "other/src/generated", true, false),
            ("**/cache/", "cache", true, true),
            ("**/cache/", "a/b/cache", true, true),
            ("a/**/b", "a/b", false, true),
            ("a/**/b", "a/x/y/b", false, true),
            ("a/*/b", "a/x/y/b", false, false),
            ("a/**", "a/x/y", false, true),
            ("a/**", "a", true, false),
            ("file?.txt", "file1.txt", false, true),
            ("file?.txt", "file12.txt", false, false),
            ("[ab].txt", "b.txt", false, true),
            ("[0-9].txt", "5.txt", false, true),
            ("[!a].txt", "b.txt", false, true),
            ("[!a].txt", "a.txt", false, false),
            ("\\#literal", "#literal", false, true),
            ("\\!literal", "!literal", false, true),
            ("#comment", "#comment", false, false),
            ("", "file", false, false),
            (" ", "file", false, false),
            ("foo   ", "foo", false, true),
            ("with space.txt", "with space.txt", false, true),
            ("space\\ name", "space name", false, true),
            ("[broken", "[broken", false, false),
            ("[z-a]", "[z-a]", false, false),
            ("日本語/", "日本語", true, true),
            ("*.LOG", "debug.log", false, true),
            ("foo**bar", "foo/bar", false, false),
            ("foo**bar", "fooxbar", false, true),
            ("!", "anything", false, false),
            ("/", "anything", false, false)
        };
        foreach (var item in cases) Check($"pattern {item.Pattern.Replace('\n', '|')} -> {item.Path}", () => Match(item.Pattern, item.Path, item.Dir, item.Expected));

        Check("Rules do not escape their base directory", () =>
        {
            var rules = IgnoreRules.Empty.Append(Path.Combine(fixture, "sub"), new[] { "*" });
            Equal(false, rules.IsIgnored(Path.Combine(fixture, "outside.txt"), false));
        });
        Check("Nested rules override parent rules", () =>
        {
            var rules = IgnoreRules.Empty.Append(fixture, new[] { "*.log" })
                .Append(Path.Combine(fixture, "sub"), new[] { "!keep.log" });
            Equal(false, rules.IsIgnored(Path.Combine(fixture, "sub", "keep.log"), false));
            Equal(true, rules.IsIgnored(Path.Combine(fixture, "other", "keep.log"), false));
        });
        Check("Ignore scopes are immutable between siblings", () =>
        {
            var parent = IgnoreRules.Empty.Append(fixture, new[] { "*.log" });
            _ = parent.Append(Path.Combine(fixture, "sub"), new[] { "*.txt" });
            Equal(false, parent.IsIgnored(Path.Combine(fixture, "sub", "file.txt"), false));
        });
        Check("Directory integration: exclusions, negation and show ignored", () =>
        {
            var path = Path.Combine(fixture, "integration"); Directory.CreateDirectory(path);
            Directory.CreateDirectory(Path.Combine(path, "build"));
            File.WriteAllText(Path.Combine(path, ".treeignore"), "*.log\n!keep.log\nbuild/\n");
            foreach (var name in new[] { "app.log", "keep.log", "readme.txt" }) File.WriteAllText(Path.Combine(path, name), "hello");
            var normal = DirectoryReader.Read(path, IgnoreRules.Empty, false, false);
            Equal(3, normal.Entries.Count); Equal(2, normal.IgnoredCount);
            Equal(false, normal.Entries.Any(entry => entry.Name == "app.log"));
            var all = DirectoryReader.Read(path, IgnoreRules.Empty, true, false);
            Equal(5, all.Entries.Count); Equal(2, all.Entries.Count(entry => entry.IsIgnored));
            Equal(true, Directory.Exists(Path.Combine(path, "build")));
            Equal("hello", File.ReadAllText(Path.Combine(path, "app.log")));
        });
        Check("Hidden attributes are independent of ignore rules", () =>
        {
            var path = Path.Combine(fixture, "hidden"); Directory.CreateDirectory(path);
            var file = Path.Combine(path, "secret.txt"); File.WriteAllText(file, "fixture"); File.SetAttributes(file, FileAttributes.Hidden);
            Equal(0, DirectoryReader.Read(path, IgnoreRules.Empty, true, false).Entries.Count);
            Equal(1, DirectoryReader.Read(path, IgnoreRules.Empty, false, true).Entries.Count);
        });
        Check("Directory reading supports cancellation", () =>
        {
            using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
            try { DirectoryReader.Read(Path.Combine(fixture, "integration"), IgnoreRules.Empty, false, false, cancellation.Token); throw new Exception("Cancellation not honored"); }
            catch (OperationCanceledException) { }
        });
        Check("Top level selection removes duplicates and descendants", () =>
        {
            var parent = Path.Combine(fixture, "selected");
            var paths = PathSafety.TopLevelPaths(new[] { parent, parent.ToUpperInvariant(), Path.Combine(parent, "child"), Path.Combine(fixture, "selected-other") });
            Equal(2, paths.Length);
        });
        Check("Destination containment uses path boundaries", () =>
        {
            Equal(true, PathSafety.IsSameOrDescendant(Path.Combine(fixture, "folder", "child"), Path.Combine(fixture, "folder")));
            Equal(false, PathSafety.IsSameOrDescendant(Path.Combine(fixture, "folder-other"), Path.Combine(fixture, "folder")));
            Equal(false, PathSafety.IsSameOrDescendant(Path.Combine(fixture, "folder", "..", "other"), Path.Combine(fixture, "folder")));
        });
        foreach (var name in new[] { "..", ".", "../escape", "a/b", "a\\b", "CON", "nul.txt", "LPT1", "COM9.dat", "trailing.", "trailing ", "", "a:b", "a*b" })
            Check($"Reject unsafe name: {name}", () =>
            {
                try { PathSafety.ValidateName(fixture, name); throw new Exception("Unsafe name accepted"); }
                catch (IOException) { }
            });
        Check("Valid Japanese filename", () => Equal(Path.Combine(fixture, "新しいフォルダー"), PathSafety.ValidateName(fixture, "新しいフォルダー")));

        var relativeCases = new (string Base, string Path, string Expected)[]
        {
            (@"C:\work", @"C:\work", "."),
            (@"C:\work\", @"C:\work\src\main.cs", @"src\main.cs"),
            (@"C:\WORK", @"c:\work\file.txt", "file.txt"),
            (@"C:\", @"C:\work\file.txt", @"work\file.txt"),
            (@"C:\work", @"C:\", ".."),
            (@"C:\work", @"C:\work-other\file.txt", @"..\work-other\file.txt"),
            (@"C:\work\src", @"C:\work\docs\notes.txt", @"..\docs\notes.txt"),
            (@"C:\work", @"C:\work\sub\..\file.txt", "file.txt"),
            (@"C:\work", @"D:\work\file.txt", @"D:\work\file.txt"),
            (@"\\server\share\base", @"\\server\share\base\file.txt", "file.txt"),
            (@"\\server\share\base", @"\\server\other\file.txt", @"\\server\other\file.txt"),
            (@"C:\work", @"C:\work\日本語 #100%\file.txt", @"日本語 #100%\file.txt"),
            (@"C:\work", "C:/work/folder/file.txt", @"folder\file.txt")
        };
        foreach (var item in relativeCases)
            Check($"Relative path: {item.Base} -> {item.Path}", () => Equal(item.Expected, PathUtilities.GetRelativePath(item.Base, item.Path)));
        Check("Regex timeout preserves files in the displayed directory", () =>
        {
            var path = Path.Combine(fixture, "timeout"); Directory.CreateDirectory(path);
            File.WriteAllText(Path.Combine(path, ".treeignore"), string.Concat(Enumerable.Repeat("*a", 30)) + "b");
            var name = new string('a', 48) + ".txt";
            File.WriteAllText(Path.Combine(path, name), "keep me");
            var snapshot = DirectoryReader.Read(path, IgnoreRules.Empty, false, false);
            Equal(true, snapshot.Entries.Any(entry => entry.Name == name));
            Equal(true, snapshot.Warning != null);
            Equal("keep me", File.ReadAllText(Path.Combine(path, name)));
        });

        // Cross-check real Git using temporary .gitignore files. Git is not an app dependency.
        Check("Git differential: standard patterns", () =>
        {
            var repo = "";
            (int Code, string Output) Git(params string[] arguments)
            {
                var start = new ProcessStartInfo("git") { WorkingDirectory = repo, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
                start.Arguments = string.Join(" ", arguments.Select(QuoteArgument));
                using var process = Process.Start(start)!;
                var output = process.StandardOutput.ReadToEnd(); var error = process.StandardError.ReadToEnd(); process.WaitForExit();
                if (process.ExitCode > 1) throw new Exception(error);
                return (process.ExitCode, output);
            }
            var index = 0;
            foreach (var item in cases)
            {
                repo = Path.Combine(fixture, "git-reference", (++index).ToString()); Directory.CreateDirectory(repo);
                Git("init", "--quiet"); Git("config", "core.ignorecase", "true");
                var candidate = Path.Combine(repo, item.Path.Replace('/', Path.DirectorySeparatorChar));
                if (item.Dir) Directory.CreateDirectory(candidate);
                else { Directory.CreateDirectory(Path.GetDirectoryName(candidate)!); File.WriteAllText(candidate, "fixture"); }
                File.WriteAllText(Path.Combine(repo, ".gitignore"), item.Pattern + "\n");
                var result = Git("check-ignore", "--no-index", "--quiet", "--", item.Path);
                if (item.Expected != (result.Code == 0)) throw new Exception($"Git disagrees: {item.Pattern.Replace('\n', '|')} -> {item.Path}; Git ignored = {result.Code == 0}");
            }
        });

        BatchOperationTests.Run(fixture, Check);

        Console.WriteLine($"\n{passed} passed; {failed} failed. Fixtures: {fixture}");
        // Leave fixtures for diagnosing failures; CI/temp directory cleanup owns them.
        return failed == 0 ? 0 : 1;

    }

    // Windows CRT quoting for ProcessStartInfo.Arguments (.NET Framework has no ArgumentList).
    static string QuoteArgument(string argument)
    {
        var result = new System.Text.StringBuilder("\"");
        var backslashes = 0;
        foreach (var ch in argument)
        {
            if (ch == '\\') { backslashes++; continue; }
            result.Append('\\', ch == '"' ? backslashes * 2 + 1 : backslashes);
            result.Append(ch);
            backslashes = 0;
        }
        return result.Append('\\', backslashes * 2).Append('"').ToString();
    }
}
