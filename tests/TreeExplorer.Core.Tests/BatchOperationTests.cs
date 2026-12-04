using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using TreeExplorer;
using TreeExplorer.Core;

internal static class BatchOperationTests
{
    public static void Run(string fixture, Action<string, Action> check)
    {
        var root = Path.Combine(fixture, "batch");
        var target = Path.Combine(root, "target");
        Directory.CreateDirectory(target);
        var parent = Path.Combine(root, "parent");
        Directory.CreateDirectory(parent);
        var child = Path.Combine(parent, "child.txt");
        File.WriteAllText(child, "child");
        var other = Path.Combine(root, "other.txt");
        File.WriteAllText(other, "other");

        check("Batch selection: ancestors, case, separators, siblings and order", () =>
        {
            var sibling = parent + "2";
            var actual = PathSafety.TopLevelPaths(new[] { child, sibling, parent + "\\", parent.ToUpperInvariant(), other });
            Require(actual.SequenceEqual(new[] { sibling, parent, other }), "Selection normalized incorrectly");
            Require(PathSafety.TopLevelPaths(new[] { child, Path.GetPathRoot(root)! }).Length == 1, "Volume root did not cover child");
            Require(PathSafety.TopLevelPaths(new[] { @"\\server\share\folder\a", @"\\server\share\" }).Length == 1, "UNC root did not cover child");
        });
        check("Batch selection: 10000 siblings and descendants", () =>
        {
            var paths = Enumerable.Range(0, 10000).Select(i => Path.Combine(root, "folder" + i)).ToArray();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var actual = PathSafety.TopLevelPaths(paths.SelectMany(path => new[] { Path.Combine(path, "child"), path }));
            Require(actual.SequenceEqual(paths), "Large selection lost items or retained descendants");
            Console.WriteLine($"  20000 selected paths normalized in {watch.ElapsedMilliseconds} ms");
        });
        check("Batch move: one execution for mixed selection", () =>
        {
            var batch = new FakeBatch();
            BatchFileOperations.Transfer(new[] { child, parent, other, other }, target, true, () => batch);
            Require(batch.Calls.SequenceEqual(new[] { "move:" + parent, "move:" + other, "perform", "dispose" }), "Move was not batched");
        });
        check("Batch recycle: one execution, no parent/child duplicates", () =>
        {
            var batch = new FakeBatch();
            BatchFileOperations.Recycle(new[] { child, parent, other }, () => batch);
            Require(batch.Calls.SequenceEqual(new[] { "recycle:" + parent, "recycle:" + other, "perform", "dispose" }), "Delete was not batched");
        });
        check("Batch move: invalid later source cannot partially execute", () =>
        {
            var created = false;
            Throws<IOException>(() => BatchFileOperations.Transfer(new[] { other, parent }, parent, true, () => { created = true; return new FakeBatch(); }));
            Require(!created, "Started operation before validating all sources");
        });
        check("Batch: empty selection and same-folder move do nothing", () =>
        {
            IFileOperationBatch Unexpected() => throw new Exception("Unexpected batch");
            BatchFileOperations.Transfer(new[] { other }, root, true, Unexpected);
            BatchFileOperations.Transfer(new string[0], root, false, Unexpected);
            BatchFileOperations.Recycle(new string[0], Unexpected);
        });
        check("Batch: queue failure disposes without executing earlier items", () =>
        {
            var batch = new FakeBatch { FailQueueAt = 2 };
            Throws<IOException>(() => BatchFileOperations.Transfer(new[] { parent, other }, target, true, () => batch));
            Require(!batch.Calls.Contains("perform") && batch.Calls.Last() == "dispose", "Partial execution or leaked operation");
        });
        check("Batch copy: existing same-folder copy gets next available name", () =>
        {
            File.WriteAllText(Path.Combine(root, "other - コピー.txt"), "existing");
            var batch = new FakeBatch();
            BatchFileOperations.Transfer(new[] { other, parent }, root, false, () => batch);
            Require(batch.Names.SequenceEqual(new[] { "other - コピー (2).txt", "parent - コピー" }), "Copy names changed or overwrite existing files");
            Require(batch.Calls.Count(call => call == "perform") == 1, "Copies not batched");
        });
        check("Batch: cancellation and errors propagate, operation disposed", () =>
        {
            var batch = new FakeBatch { Cancel = true };
            Throws<OperationCanceledException>(() => BatchFileOperations.Recycle(new[] { other }, () => batch));
            Require(batch.Calls.Last() == "dispose", "Cancelled operation leaked");
            ShellFileOperation.CheckCompletion(0, false);
            Throws<OperationCanceledException>(() => ShellFileOperation.CheckCompletion(0, true));
            Throws<OperationCanceledException>(() => ShellFileOperation.CheckCompletion(unchecked((int)0x800704C7), false));
            Throws<UnauthorizedAccessException>(() => ShellFileOperation.CheckCompletion(unchecked((int)0x80070005), false));
        });
        check("Shell flags preserve recycling and permanent-delete warnings", () =>
        {
            Require((ShellFileOperation.OperationFlags & 0x00084000) == 0x00084000, "Recycle/safety flags missing");
            Require((ShellFileOperation.OperationFlags & (0x10 | 0x400)) == 0, "Confirmation/error UI suppressed");
        });
        check("Native shell: batch copy/move contents and queued-delete disposal", () => OnSta(() =>
        {
            var source = Path.Combine(root, "native-source");
            var copy = Path.Combine(root, "native-copy");
            var moved = Path.Combine(root, "native-moved");
            Directory.CreateDirectory(source); Directory.CreateDirectory(copy); Directory.CreateDirectory(moved);
            var paths = Enumerable.Range(0, 32).Select(i => Path.Combine(source, "item" + i + ".txt")).ToList();
            foreach (var path in paths) File.WriteAllText(path, Path.GetFileName(path));
            var folder = Path.Combine(source, "日本語 folder");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "nested.txt"), "nested");
            paths.Add(folder);
            IFileOperationBatch Native() => new ShellFileOperation(IntPtr.Zero);
            BatchFileOperations.Transfer(paths.ToArray(), copy, false, Native);
            Require(Directory.GetFileSystemEntries(copy).Length == 33 && paths.All(path => File.Exists(path) || Directory.Exists(path)), "Copy changed source or missed items");
            BatchFileOperations.Transfer(Directory.GetFileSystemEntries(copy), moved, true, Native);
            Require(Directory.GetFileSystemEntries(copy).Length == 0, "Move left source items");
            foreach (var path in paths.Take(32)) Require(File.ReadAllText(Path.Combine(moved, Path.GetFileName(path))) == Path.GetFileName(path), "Content differs");
            Require(File.ReadAllText(Path.Combine(moved, "日本語 folder", "nested.txt")) == "nested", "Folder content differs");
            BatchFileOperations.Transfer(new[] { paths[0], folder }, source, false, Native);
            Require(File.ReadAllText(Path.Combine(source, "item0 - コピー.txt")) == "item0.txt", "Same-folder file copy failed");
            Require(File.ReadAllText(Path.Combine(source, "日本語 folder - コピー", "nested.txt")) == "nested", "Same-folder directory copy failed");
            // Validate the native delete queue without sending test files to the user's Recycle Bin.
            using (var queued = Native()) foreach (var path in paths) queued.Recycle(path);
            Require(paths.All(path => File.Exists(path) || Directory.Exists(path)), "Queue changed disk before Perform");
        }));
    }

    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }
    private static void OnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { action(); } catch (Exception ex) { failure = ex; } }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(45))) throw new TimeoutException("Native shell test did not finish; check for an unexpected dialog");
        if (failure != null) throw new Exception("Native shell failed", failure);
    }
    private sealed class FakeBatch : IFileOperationBatch
    {
        public readonly List<string> Calls = new List<string>();
        public readonly List<string?> Names = new List<string?>();
        public int FailQueueAt;
        public bool Cancel;
        public void Transfer(string source, string target, string? name, bool move)
        {
            Calls.Add((move ? "move:" : "copy:") + source); Names.Add(name);
            if (Calls.Count == FailQueueAt) throw new IOException("queue failure");
        }
        public void Recycle(string source) => Calls.Add("recycle:" + source);
        public void Perform() { Calls.Add("perform"); if (Cancel) throw new OperationCanceledException(); }
        public void Dispose() => Calls.Add("dispose");
    }
}
