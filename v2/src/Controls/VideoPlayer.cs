using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PhotoSorter.Core;

namespace PhotoSorter.Controls
{
    /// <summary>
    /// Plays a video with the player of Windows, or with VLC if it is installed and Windows does not know the format.
    /// Shows it upright. From outside it makes no difference which of them plays.
    /// </summary>
    public class VideoPlayer : Grid
    {
        readonly MediaElement media = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual, ScrubbingEnabled = true };
        readonly Image picture = new Image { Visibility = Visibility.Collapsed };
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
        WriteableBitmap bitmap;
        VlcClip clip;
        string source;
        int version;
        bool vlc, wantsPlay, opened, ended, muted, silent;
        DateTime started;
        double speed = 1;

        public event EventHandler MediaOpened, MediaEnded, MediaFailed;

        public VideoPlayer()
        {
            Children.Add(media);
            Children.Add(picture);
            media.MediaOpened += delegate { if (source == null || vlc) return; if (media.HasVideo) { ApplySpeed(); Raise(MediaOpened); } else OtherPlayer(); };
            media.MediaFailed += delegate { if (source != null && !vlc) OtherPlayer(); };
            media.MediaEnded += delegate { if (source != null && !vlc) Raise(MediaEnded); };
            timer.Tick += delegate { Watch(); };
        }

        void Raise(EventHandler h) { if (h != null) h(this, EventArgs.Empty); }

        public StretchDirection StretchDirection
        {
            get { return media.StretchDirection; }
            set { media.StretchDirection = picture.StretchDirection = value; }
        }

        /// <summary>Never has sound.</summary>
        public bool Silent { get { return silent; } set { silent = value; media.IsMuted = IsMuted; } }
        public bool IsMuted { get { return muted || silent; } set { muted = value; media.IsMuted = IsMuted; } }

        /// <summary>1 is normal. Stays for the next videos.</summary>
        public double Speed { get { return speed; } set { speed = value; ApplySpeed(); } }

        void ApplySpeed()
        {
            if (vlc) { if (clip != null) clip.Speed = speed; }
            else if (source != null) media.SpeedRatio = speed;
        }

        public bool HasVideo { get { return source != null && (vlc ? opened : media.HasVideo); } }
        public bool UsesVlc { get { return vlc; } }

        /// <summary>Path of the video, null if none is open.</summary>
        public string Source { get { return source; } }

        public void Open(string path)
        {
            Close();
            source = path;
            wantsPlay = true;
            // Known to fail without the extension from the Store, and VLC is always as good.
            if (Vlc.IsInstalled && VideoFile.IsHevc(path)) { OtherPlayer(); return; }
            media.LayoutTransform = new RotateTransform(ImageTools.ShownTurns(path) * 90);
            media.Visibility = Visibility.Visible;
            media.Source = new Uri(path);
            media.Play();
        }

        async void OtherPlayer()
        {
            int run = ++version;
            vlc = true;
            CloseMedia();
            bool usable = await Task.Run(() => Vlc.Instance != IntPtr.Zero);
            if (run != version) return;
            if (!usable) { Raise(MediaFailed); return; }
            clip = new VlcClip(source, silent, 1920, 0);
            started = DateTime.UtcNow;
            // Paused before it was loaded: Watch pauses.
            clip.Play();
            ApplySpeed();
            timer.Start();
        }

        /// <summary>Takes the pictures of VLC and notices beginning and end.</summary>
        void Watch()
        {
            if (clip == null) { timer.Stop(); return; }
            int state = clip.State;
            if (clip.Draw(ref bitmap)) picture.Source = bitmap;
            if (!silent) clip.Mute(muted);
            if (!opened)
            {
                if (picture.Source != null)
                {
                    opened = true;
                    picture.Visibility = Visibility.Visible; // VLC has already turned it
                    if (!wantsPlay) clip.Pause();
                    Raise(MediaOpened);
                }
                else if (state >= VlcClip.Ended || (DateTime.UtcNow - started).TotalSeconds > 8) { timer.Stop(); Raise(MediaFailed); }
                return;
            }
            if (state >= VlcClip.Ended && !ended) { ended = true; Raise(MediaEnded); }
        }

        public void Play()
        {
            wantsPlay = true;
            if (!vlc) { if (source != null) { media.Play(); ApplySpeed(); } return; }
            if (clip == null) return;
            ended = false;
            clip.Play();
            ApplySpeed();
        }

        public void Pause()
        {
            wantsPlay = false;
            if (!vlc) { if (source != null) media.Pause(); }
            else if (clip != null && opened && !ended) clip.Pause();
        }

        public TimeSpan Position
        {
            get { return !vlc ? media.Position : clip == null || ended ? TimeSpan.Zero : TimeSpan.FromMilliseconds(clip.Time); }
            set
            {
                if (!vlc) media.Position = value;
                else if (clip != null && !ended) clip.Time = (long)value.TotalMilliseconds;
            }
        }

        /// <summary>Zero if unknown.</summary>
        public TimeSpan Length
        {
            get { return vlc ? TimeSpan.FromMilliseconds(clip == null ? 0 : clip.Length) : media.NaturalDuration.HasTimeSpan ? media.NaturalDuration.TimeSpan : TimeSpan.Zero; }
        }

        void CloseMedia()
        {
            if (media.Source == null) return;
            media.Stop();
            media.Close();
            media.Source = null;
            media.Visibility = Visibility.Collapsed;
        }

        /// <summary>Frees the file.</summary>
        public void Close()
        {
            version++;
            source = null;
            timer.Stop();
            CloseMedia();
            if (clip != null) clip.Dispose();
            clip = null;
            bitmap = null;
            picture.Source = null;
            picture.Visibility = Visibility.Collapsed;
            vlc = opened = ended = false;
        }
    }
}
