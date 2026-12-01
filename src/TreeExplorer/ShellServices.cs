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
using Microsoft.VisualBasic.FileIO;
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

        // Shell dialogs run on their own STA so large operations do not freeze the tree.
        public static Task Transfer(string[] paths, string target, bool move) => Sta(() =>
        {
            foreach (var path in PathSafety.TopLevelPaths(paths))
            {
                var destination = Path.Combine(target, Path.GetFileName(path));
                if (PathSafety.IsSameOrDescendant(target, path))
                    throw new IOException("フォルダを自分自身やその子フォルダに貼り付けることはできません。");
                if (path.Equals(destination, StringComparison.OrdinalIgnoreCase))
                {
                    if (move) continue;
                    destination = CopyName(target, path);
                }
                if (Directory.Exists(path))
                {
                    if (move) FileSystem.MoveDirectory(path, destination, UIOption.AllDialogs, UICancelOption.ThrowException);
                    else FileSystem.CopyDirectory(path, destination, UIOption.AllDialogs, UICancelOption.ThrowException);
                }
                else if (move) FileSystem.MoveFile(path, destination, UIOption.AllDialogs, UICancelOption.ThrowException);
                else FileSystem.CopyFile(path, destination, UIOption.AllDialogs, UICancelOption.ThrowException);
            }
        });

        private static string CopyName(string target, string source)
        {
            var extension = Directory.Exists(source) ? "" : Path.GetExtension(source);
            var stem = Directory.Exists(source) ? Path.GetFileName(source) : Path.GetFileNameWithoutExtension(source);
            for (var index = 1; ; index++)
            {
                var name = $"{stem} - コピー{(index == 1 ? "" : $" ({index})")}{extension}";
                var candidate = Path.Combine(target, name);
                if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
            }
        }

        public static Task Recycle(string[] paths) => Sta(() =>
        {
            foreach (var path in PathSafety.TopLevelPaths(paths))
            {
                if (Directory.Exists(path)) FileSystem.DeleteDirectory(path, UIOption.AllDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
                else FileSystem.DeleteFile(path, UIOption.AllDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
            }
        });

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
