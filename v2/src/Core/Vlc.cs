using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace PhotoSorter.Core
{
    /// <summary>
    /// The decoders of an installed VLC (version 3), for videos the player of Windows does not know, e.g. HEVC.
    /// Without VLC everything here just says no.
    /// </summary>
    static class Vlc
    {
        static readonly Lazy<IntPtr> instance = new Lazy<IntPtr>(Create);

        static string Library
        {
            get
            {
                string dir = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\VideoLAN\VLC", "InstallDir", null) as string;
                return Path.Combine(dir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"VideoLAN\VLC"), "libvlc.dll");
            }
        }

        public static bool IsInstalled { get { return File.Exists(Library); } }

        /// <summary>Zero if VLC cannot be used. The first call loads it and takes a moment.</summary>
        public static IntPtr Instance { get { return instance.Value; } }

        static IntPtr Create()
        {
            try
            {
                // Loaded with its full path, so that it finds the other files beside it. The imports below use it by name then.
                if (!IsInstalled || LoadLibraryEx(Library, IntPtr.Zero, 8) == IntPtr.Zero) return IntPtr.Zero;
                if (!Marshal.PtrToStringAnsi(libvlc_get_version()).StartsWith("3.", StringComparison.Ordinal)) return IntPtr.Zero;
                string[] options = { "--quiet", "--no-osd", "--no-video-title-show", "--no-spu", "--no-lua", "--avcodec-hw=none" };
                return libvlc_new(options.Length, options);
            }
            catch (DllNotFoundException) { return IntPtr.Zero; }
            catch (EntryPointNotFoundException) { return IntPtr.Zero; }
            catch (BadImageFormatException) { return IntPtr.Zero; }
        }

        /// <summary>A picture near the beginning, upright, or null. stop ends the waiting.</summary>
        public static BitmapSource Frame(string path, int edge, Func<BitmapSource, bool> isDark, Func<bool> stop)
        {
            if (Instance == IntPtr.Zero) return null;
            BitmapSource last = null;
            // A very short video has nothing at one second.
            foreach (int second in new[] { 1, 0 })
                using (VlcClip clip = new VlcClip(path, true, edge, second))
                {
                    clip.Play();
                    DateTime start = DateTime.UtcNow;
                    while (!stop() && (DateTime.UtcNow - start).TotalSeconds < 5)
                    {
                        Thread.Sleep(20);
                        BitmapSource b = clip.Take();
                        if (b != null) { last = b; if (!isDark(b)) return b; }
                        if (clip.State >= VlcClip.Ended) break;
                    }
                    if (last != null || stop()) return stop() ? null : last;
                }
            return null;
        }

        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, uint flags);
        [DllImport("libvlc", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr libvlc_get_version();
        [DllImport("libvlc", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] static extern IntPtr libvlc_new(int count, string[] options);
    }

    /// <summary>One video played by VLC. It draws into memory, so the picture is a normal part of the window.</summary>
    sealed class VlcClip : IDisposable
    {
        // States of libvlc_media_player_get_state.
        public const int Playing = 3, Paused = 4, Ended = 6, Error = 7;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate uint SetupCallback(ref IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, ref uint pitch, ref uint lines);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void CleanupCallback(IntPtr opaque);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr LockCallback(IntPtr opaque, IntPtr planes);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void UnlockCallback(IntPtr opaque, IntPtr picture, IntPtr planes);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void DisplayCallback(IntPtr opaque, IntPtr picture);

        // VLC calls these from its own threads. The fields keep them alive.
        readonly SetupCallback setup;
        readonly CleanupCallback cleanup;
        readonly LockCallback lockPicture;
        readonly UnlockCallback unlockPicture;
        readonly DisplayCallback display;

        readonly object gate = new object();
        readonly int maxEdge;
        IntPtr player, back, front; // VLC writes to back, front is complete
        int width, height, track = -1;
        readonly int realWidth, realHeight; // upright, 0 if unknown
        bool fresh;

        /// <summary>Call only if Vlc.Instance is not zero.</summary>
        public VlcClip(string path, bool silent, int maxEdge, int startSecond)
        {
            this.maxEdge = maxEdge;
            int turns;
            if (VideoFile.Read(path, out turns, out realWidth, out realHeight) && turns % 2 == 1) { int x = realWidth; realWidth = realHeight; realHeight = x; }
            setup = Setup;
            cleanup = delegate { };
            lockPicture = delegate(IntPtr o, IntPtr planes) { Marshal.WriteIntPtr(planes, back); return IntPtr.Zero; };
            unlockPicture = delegate { };
            display = delegate { lock (gate) { IntPtr b = back; back = front; front = b; fresh = true; } };

            byte[] name = new byte[Encoding.UTF8.GetByteCount(path) + 1];
            Encoding.UTF8.GetBytes(path, 0, path.Length, name, 0);
            IntPtr media = libvlc_media_new_path(Vlc.Instance, name);
            if (silent) libvlc_media_add_option(media, ":no-audio");
            if (startSecond > 0) libvlc_media_add_option(media, ":start-time=" + startSecond);
            player = libvlc_media_player_new_from_media(media);
            libvlc_media_release(media);
            libvlc_video_set_callbacks(player, lockPicture, unlockPicture, display, IntPtr.Zero);
            libvlc_video_set_format_callbacks(player, setup, cleanup);
        }

        uint Setup(ref IntPtr opaque, IntPtr chroma, ref uint w, ref uint h, ref uint pitch, ref uint lines)
        {
            // VLC gives the size in whole blocks, 1088 lines for a video with 1080.
            if (realWidth > 0 && realHeight > 0 && Math.Abs(realWidth - (int)w) < 64 && Math.Abs(realHeight - (int)h) < 64) { w = (uint)realWidth; h = (uint)realHeight; }
            double f = Math.Min(1, maxEdge / (double)Math.Max(w, h));
            lock (gate)
            {
                FreeBuffers();
                width = Math.Max(2, (int)Math.Round(w * f)); height = Math.Max(2, (int)Math.Round(h * f));
                back = Marshal.AllocHGlobal(width * height * 4 + 64);
                front = Marshal.AllocHGlobal(width * height * 4 + 64);
                fresh = false;
            }
            Marshal.Copy(Encoding.ASCII.GetBytes("RV32"), 0, chroma, 4);
            w = (uint)width; h = (uint)height; pitch = w * 4; lines = h;
            return 1;
        }

        public int State { get { return libvlc_media_player_get_state(player); } }
        /// <summary>Milliseconds.</summary>
        public long Length { get { return Math.Max(0, libvlc_media_player_get_length(player)); } }
        public long Time
        {
            get { return Math.Max(0, libvlc_media_player_get_time(player)); }
            set { libvlc_media_player_set_time(player, value); }
        }

        /// <summary>After the end it starts again.</summary>
        public void Play()
        {
            if (State == Ended) libvlc_media_player_stop(player);
            libvlc_media_player_play(player);
        }
        /// <summary>1 is normal.</summary>
        public double Speed { set { libvlc_media_player_set_rate(player, (float)value); } }
        public void Pause() { libvlc_media_player_set_pause(player, 1); }

        /// <summary>Switches the sound track. The volume would also change the one of the Windows player.</summary>
        public void Mute(bool on)
        {
            int now = libvlc_audio_get_track(player);
            if (now >= 0) track = now;
            if (on && now >= 0) libvlc_audio_set_track(player, -1);
            else if (!on && now < 0 && track >= 0) libvlc_audio_set_track(player, track);
        }

        /// <summary>The newest picture as a copy, or null if there is no new one.</summary>
        public BitmapSource Take()
        {
            lock (gate)
            {
                if (!fresh) return null;
                fresh = false;
                BitmapSource b = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, front, width * height * 4, width * 4);
                b.Freeze();
                return b;
            }
        }

        /// <summary>Draws the newest picture. Makes a new bitmap if the size does not fit. False if there is no new one.</summary>
        public bool Draw(ref WriteableBitmap target)
        {
            lock (gate)
            {
                if (!fresh) return false;
                fresh = false;
                if (target == null || target.PixelWidth != width || target.PixelHeight != height) target = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgr32, null);
                target.WritePixels(new Int32Rect(0, 0, width, height), front, width * height * 4, width * 4);
                return true;
            }
        }

        void FreeBuffers()
        {
            Marshal.FreeHGlobal(back); Marshal.FreeHGlobal(front);
            back = front = IntPtr.Zero;
        }

        /// <summary>Waits until VLC has closed the file.</summary>
        public void Dispose()
        {
            if (player == IntPtr.Zero) return;
            libvlc_media_player_stop(player);
            libvlc_media_player_release(player);
            player = IntPtr.Zero;
            lock (gate) { fresh = false; FreeBuffers(); }
        }

        const CallingConvention C = CallingConvention.Cdecl;
        [DllImport("libvlc", CallingConvention = C)] static extern IntPtr libvlc_media_new_path(IntPtr instance, byte[] path);
        [DllImport("libvlc", CallingConvention = C, CharSet = CharSet.Ansi)] static extern void libvlc_media_add_option(IntPtr media, string option);
        [DllImport("libvlc", CallingConvention = C)] static extern void libvlc_media_release(IntPtr media);
        [DllImport("libvlc", CallingConvention = C)] static extern IntPtr libvlc_media_player_new_from_media(IntPtr media);
        [DllImport("libvlc", CallingConvention = C)] static extern void libvlc_media_player_release(IntPtr player);
        [DllImport("libvlc", CallingConvention = C)] static extern int libvlc_media_player_play(IntPtr player);
        [DllImport("libvlc", CallingConvention = C)] static extern void libvlc_media_player_set_pause(IntPtr player, int pause);
        [DllImport("libvlc", CallingConvention = C)] static extern void libvlc_media_player_stop(IntPtr player);
        [DllImport("libvlc", CallingConvention = C)] static extern int libvlc_media_player_set_rate(IntPtr player, float rate);
        [DllImport("libvlc", CallingConvention = C)] static extern int libvlc_media_player_get_state(IntPtr player);
        [DllImport("libvlc", CallingConvention = C)] static extern long libvlc_media_player_get_length(IntPtr player);
        [DllImport("libvlc", CallingConvention = C)] static extern long libvlc_media_player_get_time(IntPtr player);
        [DllImport("libvlc", CallingConvention = C)] static extern void libvlc_media_player_set_time(IntPtr player, long time);
        [DllImport("libvlc", CallingConvention = C)] static extern int libvlc_audio_get_track(IntPtr player);
        [DllImport("libvlc", CallingConvention = C)] static extern int libvlc_audio_set_track(IntPtr player, int track);
        [DllImport("libvlc", CallingConvention = C)] static extern void libvlc_video_set_callbacks(IntPtr player, LockCallback l, UnlockCallback u, DisplayCallback d, IntPtr opaque);
        [DllImport("libvlc", CallingConvention = C)] static extern void libvlc_video_set_format_callbacks(IntPtr player, SetupCallback s, CleanupCallback c);
    }
}
