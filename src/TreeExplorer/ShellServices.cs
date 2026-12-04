using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TreeExplorer.Core;

namespace TreeExplorer
{
    internal static class ShellIcons
    {
        private static readonly Dictionary<string, ImageSource?> Cache = new Dictionary<string, ImageSource?>(StringComparer.OrdinalIgnoreCase);

        public static ImageSource? Get(string path, bool directory)
        {
            var extension = Path.GetExtension(path);
            var key = directory ? "<folder>" : extension;
            // Avoid loading arbitrary executables or network files just to obtain an icon.
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var info = new SHFILEINFO();
            _ = SHGetFileInfo(directory ? "folder" : "file" + extension, directory ? 0x10u : 0x80u, ref info,
                (uint)Marshal.SizeOf<SHFILEINFO>(), 0x100 | 0x1 | 0x10);
            ImageSource? icon = null;
            if (info.hIcon != IntPtr.Zero)
            {
                try
                {
                    icon = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(20, 20));
                    icon.Freeze();
                }
                finally { _ = DestroyIcon(info.hIcon); }
            }
            if (Cache.Count < 512) Cache[key] = icon;
            return icon;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEINFO
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref SHFILEINFO info, uint size, uint flags);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DestroyIcon(IntPtr icon);
    }

    internal static class ShellServices
    {
        public static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        public static void Reveal(string path)
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        }

        public static void Properties(string path, Window owner)
        {
            var info = new SHELLEXECUTEINFO
            {
                cbSize = Marshal.SizeOf<SHELLEXECUTEINFO>(), fMask = 0x0000000C | 0x00000400,
                hwnd = new WindowInteropHelper(owner).Handle, lpVerb = "properties", lpFile = path, nShow = 1
            };
            if (!ShellExecuteEx(ref info)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }

        // One shell operation per selection, on its own STA to keep the tree responsive.
        public static Task Transfer(string[] paths, string target, bool move, IntPtr owner) =>
            Sta(() => BatchFileOperations.Transfer(paths, target, move, () => new ShellFileOperation(owner)));

        public static Task Recycle(string[] paths, IntPtr owner) =>
            Sta(() => BatchFileOperations.Recycle(paths, () => new ShellFileOperation(owner)));

        private static Task Sta(Action action)
        {
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                try { action(); completion.SetResult(true); }
                catch (Exception ex) { completion.SetException(ex); }
            }) { IsBackground = false, Name = "TreeExplorer shell operation" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            return completion.Task;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHELLEXECUTEINFO
        {
            public int cbSize;
            public uint fMask;
            public IntPtr hwnd;
            [MarshalAs(UnmanagedType.LPWStr)] public string? lpVerb;
            [MarshalAs(UnmanagedType.LPWStr)] public string? lpFile;
            [MarshalAs(UnmanagedType.LPWStr)] public string? lpParameters;
            [MarshalAs(UnmanagedType.LPWStr)] public string? lpDirectory;
            public int nShow;
            public IntPtr hInstApp, lpIDList;
            [MarshalAs(UnmanagedType.LPWStr)] public string? lpClass;
            public IntPtr hkeyClass;
            public uint dwHotKey;
            public IntPtr hIconOrMonitor, hProcess;
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)] private static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO info);
    }
}
