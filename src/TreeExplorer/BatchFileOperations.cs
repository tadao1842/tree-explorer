using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using TreeExplorer.Core;

namespace TreeExplorer
{
    // Queue the entire selection before changing the filesystem. Run on an STA thread.
    internal static class BatchFileOperations
    {
        public static void Transfer(string[] paths, string target, bool move, Func<IFileOperationBatch> create)
        {
            target = Path.GetFullPath(target);
            var sources = PathSafety.TopLevelPaths(paths);
            var planned = new List<(string Source, string? Name)>();
            var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var source in sources)
            {
                if (PathSafety.IsSameOrDescendant(target, source))
                    throw new IOException("フォルダを自分自身やその子フォルダに貼り付けることはできません。");
                var destination = Path.Combine(target, Path.GetFileName(source));
                string? name = null;
                if (source.Equals(destination, StringComparison.OrdinalIgnoreCase))
                {
                    if (move) continue;
                    name = CopyName(target, source, reserved);
                }
                planned.Add((source, name));
            }
            if (planned.Count == 0) return;
            using var batch = create();
            foreach (var item in planned) batch.Transfer(item.Source, target, item.Name, move);
            batch.Perform();
        }

        private static string CopyName(string target, string source, HashSet<string> reserved)
        {
            var directory = Directory.Exists(source);
            var extension = directory ? "" : Path.GetExtension(source);
            var stem = directory ? Path.GetFileName(source) : Path.GetFileNameWithoutExtension(source);
            for (var index = 1; ; index++)
            {
                var name = $"{stem} - コピー{(index == 1 ? "" : $" ({index})")}{extension}";
                var candidate = Path.Combine(target, name);
                if (!File.Exists(candidate) && !Directory.Exists(candidate) && reserved.Add(candidate)) return name;
            }
        }

        public static void Recycle(string[] paths, Func<IFileOperationBatch> create)
        {
            var sources = PathSafety.TopLevelPaths(paths);
            if (sources.Length == 0) return;
            using var batch = create();
            foreach (var source in sources) batch.Recycle(source);
            batch.Perform();
        }
    }

    internal interface IFileOperationBatch : IDisposable
    {
        void Transfer(string source, string target, string? name, bool move);
        void Recycle(string source);
        void Perform();
    }

    internal sealed class ShellFileOperation : IFileOperationBatch
    {
        // Keep normal conflict/error UI and the warning when recycling is unavailable.
        // https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifileoperation-setoperationflags
        internal const uint OperationFlags = 0x0040 | 0x0200 | 0x4000 | 0x00080000 | 0x20000000;
        private readonly IFileOperation operation;
        private readonly Dictionary<string, IShellItem> items = new Dictionary<string, IShellItem>(StringComparer.OrdinalIgnoreCase);

        public ShellFileOperation(IntPtr owner)
        {
            operation = (IFileOperation)new FileOperation();
            try
            {
                Check(operation.SetOperationFlags(OperationFlags));
                Check(operation.SetOwnerWindow(owner));
            }
            catch { Marshal.ReleaseComObject(operation); throw; }
        }

        public void Transfer(string source, string target, string? name, bool move)
        {
            var item = Item(source);
            var folder = Item(target);
            Check(move ? operation.MoveItem(item, folder, name, IntPtr.Zero) : operation.CopyItem(item, folder, name, IntPtr.Zero));
        }

        public void Recycle(string source) => Check(operation.DeleteItem(Item(source), IntPtr.Zero));

        public void Perform()
        {
            var result = operation.PerformOperations();
            // S_OK can also mean cancellation. Always query, even after a failure.
            var abortedResult = operation.GetAnyOperationsAborted(out var aborted);
            CheckCompletion(result, aborted);
            Check(abortedResult);
        }

        internal static void CheckCompletion(int result, bool aborted)
        {
            if (aborted || result == unchecked((int)0x800704C7) || result == unchecked((int)0x80004004) || result == unchecked((int)0x80270000))
                throw new OperationCanceledException();
            Check(result);
        }

        private IShellItem Item(string path)
        {
            if (!items.TryGetValue(path, out var item))
            {
                var iid = typeof(IShellItem).GUID;
                Check(SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item));
                items.Add(path, item);
            }
            return item;
        }

        public void Dispose()
        {
            // This object and every RCW it creates are private to this operation's STA.
            Marshal.ReleaseComObject(operation);
            foreach (var item in items.Values) Marshal.ReleaseComObject(item);
            items.Clear();
        }

        private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, out IShellItem item);

        [ComImport, Guid("3AD05575-8857-4850-9277-11B85BDB8E09")]
        private class FileOperation { }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem { }

        // Native vtable order, including unused methods, must be preserved.
        [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOperation
        {
            [PreserveSig] int Advise(IntPtr sink, out uint cookie);
            [PreserveSig] int Unadvise(uint cookie);
            [PreserveSig] int SetOperationFlags(uint flags);
            [PreserveSig] int SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
            [PreserveSig] int SetProgressDialog(IntPtr dialog);
            [PreserveSig] int SetProperties(IntPtr properties);
            [PreserveSig] int SetOwnerWindow(IntPtr owner);
            [PreserveSig] int ApplyPropertiesToItem(IShellItem item);
            [PreserveSig] int ApplyPropertiesToItems(IntPtr items);
            [PreserveSig] int RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr sink);
            [PreserveSig] int RenameItems(IntPtr items, [MarshalAs(UnmanagedType.LPWStr)] string name);
            [PreserveSig] int MoveItem(IShellItem item, IShellItem target, [MarshalAs(UnmanagedType.LPWStr)] string? name, IntPtr sink);
            [PreserveSig] int MoveItems(IntPtr items, IShellItem target);
            [PreserveSig] int CopyItem(IShellItem item, IShellItem target, [MarshalAs(UnmanagedType.LPWStr)] string? name, IntPtr sink);
            [PreserveSig] int CopyItems(IntPtr items, IShellItem target);
            [PreserveSig] int DeleteItem(IShellItem item, IntPtr sink);
            [PreserveSig] int DeleteItems(IntPtr items);
            [PreserveSig] int NewItem(IShellItem target, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string template, IntPtr sink);
            [PreserveSig] int PerformOperations();
            [PreserveSig] int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
        }
    }
}
