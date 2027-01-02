using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace PhotoSorter.Core
{
    /// <summary>Windows shell: thumbnails for videos and RAW files, folder picker, dark title bar, natural sorting.</summary>
    public static class ShellInterop
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SIZE { public int cx; public int cy; }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem ppsi);
            void GetDisplayName(uint sigdn, [MarshalAs(UnmanagedType.LPWStr)] out string name);
            void GetAttributes(uint mask, out uint attribs);
            void Compare(IShellItem psi, uint hint, out int order);
        }

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbm);
        }

        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr parent);
            void SetFileTypes(uint count, IntPtr specs);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem item);
            void SetFolder(IShellItem item);
            void GetFolder(out IShellItem item);
            void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void GetResult(out IShellItem item);
        }

        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        class FileOpenDialog { }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object item);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint MapVirtualKey(uint code, uint kind);

        /// <summary>The sign on a key of the current keyboard, or 0.</summary>
        public static char CharOf(System.Windows.Input.Key key) { return (char)(MapVirtualKey((uint)System.Windows.Input.KeyInterop.VirtualKeyFromKey(key), 2) & 0xFFFF); }

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr h);

        [StructLayout(LayoutKind.Sequential)]
        struct FileInformation
        {
            public uint Attributes, CreatedLow, CreatedHigh, AccessedLow, AccessedHigh, WrittenLow, WrittenHigh, Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file, out FileInformation info);

        /// <summary>The same for all paths that lead to one file on the disk. Null if the file cannot be read.</summary>
        public static string FileIdentity(string path)
        {
            try
            {
                using (System.IO.FileStream s = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.ReadWrite | System.IO.FileShare.Delete))
                {
                    FileInformation i;
                    return GetFileInformationByHandle(s.SafeFileHandle, out i) ? i.Volume + "|" + i.IndexHigh + "|" + i.IndexLow : null;
                }
            }
            catch (System.IO.IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }
        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hwnd, IntPtr processId);
        [DllImport("kernel32.dll")]
        static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")]
        static extern bool AttachThreadInput(uint from, uint to, bool attach);
        /// <summary>The window gets ClipboardChanged as a message whenever any program changes the clipboard.</summary>
        [DllImport("user32.dll")]
        public static extern bool AddClipboardFormatListener(IntPtr window);
        [DllImport("user32.dll")]
        public static extern bool RemoveClipboardFormatListener(IntPtr window);
        /// <summary>Another number after each change of the clipboard.</summary>
        [DllImport("user32.dll")]
        public static extern uint GetClipboardSequenceNumber();
        public const int ClipboardChanged = 0x031D;

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        public static extern int StrCmpLogicalW(string a, string b);

        /// <summary>Returns null if Windows has no thumbnail for the file.</summary>
        public static BitmapSource GetThumbnail(string path, int edge) { return GetImage(path, edge, 8); }

        /// <summary>Thumbnail (e.g. PDF) or the icon of the file type.</summary>
        public static BitmapSource GetThumbnailOrIcon(string path, int edge)
        {
            BitmapSource b = GetImage(path, edge, 8);
            if (b != null) return b;
            b = GetImage(path, 256, 4);
            return b == null ? null : WithAlpha(b);
        }

        /// <summary>Icons carry transparency that WPF drops when it converts the bitmap.</summary>
        static BitmapSource WithAlpha(BitmapSource b)
        {
            if (b.Format.BitsPerPixel != 32) return b;
            int stride = b.PixelWidth * 4;
            byte[] px = new byte[stride * b.PixelHeight];
            b.CopyPixels(px, stride, 0);
            bool any = false;
            for (int i = 3; i < px.Length && !any; i += 4) any = px[i] != 0;
            if (!any) return b;
            BitmapSource r = BitmapSource.Create(b.PixelWidth, b.PixelHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32, null, px, stride);
            r.Freeze();
            return r;
        }

        /// <summary>flags: 8 = thumbnail only, 4 = icon only</summary>
        static BitmapSource GetImage(string path, int edge, int flags)
        {
            IntPtr hbm = IntPtr.Zero;
            object item = null;
            try
            {
                Guid iid = typeof(IShellItemImageFactory).GUID;
                SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item);
                SIZE s; s.cx = edge; s.cy = edge;
                if (((IShellItemImageFactory)item).GetImage(s, flags, out hbm) != 0) return null;
                BitmapSource b = Imaging.CreateBitmapSourceFromHBitmap(hbm, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                b.Freeze();
                return b;
            }
            catch (Exception) { return null; }
            finally
            {
                if (hbm != IntPtr.Zero) DeleteObject(hbm);
                if (item != null) Marshal.ReleaseComObject(item);
            }
        }

        public static string PickFolder(Window owner, string title, string startFolder)
        {
            IFileDialog dlg = (IFileDialog)new FileOpenDialog();
            try
            {
                const uint pickFolders = 0x20, forceFileSystem = 0x40;
                uint options;
                dlg.GetOptions(out options);
                dlg.SetOptions(options | pickFolders | forceFileSystem);
                dlg.SetTitle(title);
                if (!string.IsNullOrEmpty(startFolder) && System.IO.Directory.Exists(startFolder))
                {
                    Guid iid = typeof(IShellItem).GUID;
                    object start;
                    SHCreateItemFromParsingName(startFolder, IntPtr.Zero, ref iid, out start);
                    dlg.SetFolder((IShellItem)start);
                }
                if (dlg.Show(new WindowInteropHelper(owner).Handle) != 0) return null;
                IShellItem result;
                dlg.GetResult(out result);
                string path;
                const uint fileSystemPath = 0x80058000;
                result.GetDisplayName(fileSystemPath, out path);
                return path;
            }
            finally { Marshal.ReleaseComObject(dlg); }
        }

        /// <summary>Started from a .cmd file, Windows often leaves the new window behind the others. Then it looks as if nothing had started.</summary>
        public static void BringToFront(Window w)
        {
            IntPtr hwnd = new System.Windows.Interop.WindowInteropHelper(w).Handle;
            IntPtr front = GetForegroundWindow();
            if (front != hwnd)
            {
                // Windows only lets the thread that has the input pass on the foreground.
                uint own = GetCurrentThreadId(), other = GetWindowThreadProcessId(front, IntPtr.Zero);
                bool attached = other != 0 && other != own && AttachThreadInput(own, other, true);
                try { SetForegroundWindow(hwnd); }
                finally { if (attached) AttachThreadInput(own, other, false); }
            }
            // Puts the window on top even if Windows refuses the focus.
            w.Topmost = true;
            w.Topmost = false;
            w.Activate();
        }

        public static void UseDarkTitleBar(Window w)
        {
            w.SourceInitialized += delegate
            {
                int on = 1;
                DwmSetWindowAttribute(new WindowInteropHelper(w).Handle, 20, ref on, 4);
            };
        }
    }
}
