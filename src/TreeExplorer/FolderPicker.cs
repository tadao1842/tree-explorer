using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace TreeExplorer
{
    /// <summary>The Windows common folder picker, including its address bar, on .NET Framework.</summary>
    internal static class FolderPicker
    {
        public static string? Show(Window owner, string initialDirectory)
        {
            var dialog = CreateDialog(initialDirectory);
            try
            {
                var status = dialog.Show(new WindowInteropHelper(owner).Handle);
                if (status == unchecked((int)0x800704C7)) return null; // User cancelled.
                Marshal.ThrowExceptionForHR(status);
                dialog.GetResult(out var selected);
                try
                {
                    selected.GetDisplayName(0x80058000, out var name); // SIGDN_FILESYSPATH
                    try { return Marshal.PtrToStringUni(name); }
                    finally { Marshal.FreeCoTaskMem(name); }
                }
                finally { Marshal.FinalReleaseComObject(selected); }
            }
            finally { Marshal.FinalReleaseComObject(dialog); }
        }

        internal static IFileDialog CreateDialog(string initialDirectory)
        {
            var dialog = (IFileDialog)new FileOpenDialog();
            try
            {
                dialog.GetOptions(out var options);
                // FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST | FOS_NOCHANGEDIR
                dialog.SetOptions(options | 0x20 | 0x40 | 0x800 | 0x8);
                dialog.SetTitle("表示するルートフォルダーを選択");
                if (Directory.Exists(initialDirectory))
                {
                    var iid = typeof(IShellItem).GUID;
                    var result = SHCreateItemFromParsingName(initialDirectory, IntPtr.Zero, ref iid, out var initial);
                    if (result >= 0)
                    {
                        try { dialog.SetFolder(initial); }
                        finally { Marshal.FinalReleaseComObject(initial); }
                    }
                }
                return dialog;
            }
            catch { Marshal.FinalReleaseComObject(dialog); throw; }
        }

        [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
        private class FileOpenDialog { }

        // IModalWindow and IFileDialog methods must retain the native vtable order.
        [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint count, IntPtr filters);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem folder);
            void SetFolder(IShellItem folder);
            void GetFolder(out IShellItem folder);
            void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName(out IntPtr name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem item);
            void AddPlace(IShellItem item, uint location);
            void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
            void Close(int result);
            void SetClientGuid(ref Guid guid);
            void ClearClientData();
            void SetFilter(IntPtr filter);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IShellItem
        {
            void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
            void GetParent(out IShellItem parent);
            void GetDisplayName(uint type, out IntPtr name);
            void GetAttributes(uint mask, out uint attributes);
            void Compare(IShellItem item, uint hint, out int order);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid iid, out IShellItem item);
    }
}
