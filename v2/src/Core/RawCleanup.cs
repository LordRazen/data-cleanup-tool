using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace PhotoSorter.Core
{
    /// <summary>
    /// Finds RAW files whose picture was deleted. The picture belongs to the RAW file by its name (DSC1.ARW and DSC1.JPG).
    /// A picture that was renamed is recognized by its capture time. In doubt the RAW file stays.
    /// </summary>
    public class RawCleanup
    {
        // Added when files with the same name meet in one folder. "_0001" is part of the name.
        static readonly Regex Numbered = new Regex(@"^(.+)_([2-9]|[1-9]\d)$");
        static readonly Regex Edited = new Regex(@"^IMG_E(\d{4,})$", RegexOptions.IgnoreCase);

        readonly Func<bool> stop;
        int done, count;
        public int Done { get { return done; } }
        /// <summary>Pictures whose capture time has to be read. 0 as long as names are enough.</summary>
        public int Count { get { return count; } }
        /// <summary>RAW files that were checked.</summary>
        public int Checked { get; private set; }

        public RawCleanup(Func<bool> stop) { this.stop = stop; }

        static string Stem(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            Match m = Numbered.Match(name);
            return m.Success ? m.Groups[1].Value : name;
        }

        /// <summary>
        /// RAW files below rawFolder without a picture anywhere below top. Files that were sorted out do not count as pictures.
        /// Throws if a folder cannot be read: its pictures would look deleted.
        /// </summary>
        public List<string> Orphans(string rawFolder, string top)
        {
            List<string> raws = DuplicateSearch.FilesBelow(rawFolder, stop).Where(ImageTools.IsRaw).ToList();
            Checked = raws.Count;
            string unreadable = null;
            List<string> pictures = DuplicateSearch.FilesBelow(top, stop, true, d => unreadable = d).Where(p => ImageTools.KindOf(p) == MediaKind.Photo && !ImageTools.IsRaw(p)).ToList();
            if (unreadable != null) throw new IOException("Der Ordner „" + unreadable + "“ kann nicht gelesen werden. Ohne ihn ist nicht sicher, welche Bilder fehlen.");

            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string p in pictures)
            {
                names.Add(Stem(p));
                // The edited version of an iPhone picture also keeps the RAW file of the original.
                Match m = Edited.Match(Stem(p));
                if (m.Success) names.Add("IMG_" + m.Groups[1].Value);
            }
            List<string> orphans = raws.Where(r => !names.Contains(Stem(r))).ToList();
            if (orphans.Count == 0 || stop()) return orphans;

            // Only pictures that belong to no RAW file by name can be renamed ones.
            HashSet<string> rawNames = new HashSet<string>(raws.Select(Stem), StringComparer.OrdinalIgnoreCase);
            List<string> others = pictures.Where(p => !rawNames.Contains(Stem(p))).ToList();
            count = others.Count;
            List<KeyValuePair<DateTime, string>> shots = new List<KeyValuePair<DateTime, string>>();
            Parallel.ForEach(others, new ParallelOptions { MaxDegreeOfParallelism = 4 }, delegate(string p)
            {
                if (stop()) return;
                KeyValuePair<DateTime, string>? shot = ShotOf(p);
                if (shot != null) lock (shots) shots.Add(shot.Value);
                Interlocked.Increment(ref done);
            });
            ILookup<DateTime, string> cameras = shots.ToLookup(s => s.Key, s => s.Value);
            return orphans.Where(delegate(string r)
            {
                KeyValuePair<DateTime, string>? shot = ShotOf(r);
                // Two cameras can take a picture in the same second.
                return shot == null || !cameras[shot.Value.Key].Any(c => c == null || shot.Value.Value == null || FileOps.Same(c, shot.Value.Value));
            }).ToList();
        }

        /// <summary>
        /// The RAW files of these pictures, anywhere below root or beside the picture. Name and capture time have to agree: cameras
        /// start again at 0001, and a RAW file that already has another time was corrected before. A renamed picture is found by capture
        /// time and camera, as above. A RAW file with the same name whose time cannot be read is included, so that the user hears of it.
        /// </summary>
        public static Dictionary<string, List<string>> Partners(IList<string> pictures, string root)
        {
            HashSet<string> all = new HashSet<string>(root == null ? new List<string>() : DuplicateSearch.FilesBelow(root, () => false, true), StringComparer.OrdinalIgnoreCase);
            foreach (string d in pictures.Select(Path.GetDirectoryName).Distinct(StringComparer.OrdinalIgnoreCase))
                try { all.UnionWith(Directory.GetFiles(d)); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            List<string> raws = all.Where(ImageTools.IsRaw).ToList();
            Dictionary<string, List<string>> result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            if (raws.Count == 0) return result;
            HashSet<string> rawNames = new HashSet<string>(raws.Select(Stem), StringComparer.OrdinalIgnoreCase);
            HashSet<string> named = new HashSet<string>(all.Where(p => ImageTools.KindOf(p) == MediaKind.Photo && !ImageTools.IsRaw(p)).Select(PartnerName), StringComparer.OrdinalIgnoreCase);
            ILookup<string, string> byName = raws.ToLookup(Stem, StringComparer.OrdinalIgnoreCase);
            List<string> asked = pictures.Where(p => !ImageTools.IsRaw(p)).ToList();
            Dictionary<string, KeyValuePair<DateTime, string>?> shots = new Dictionary<string, KeyValuePair<DateTime, string>?>(StringComparer.OrdinalIgnoreCase);
            // Only a renamed picture needs the RAW files without a picture of their name.
            bool renamed = asked.Any(p => !rawNames.Contains(PartnerName(p)));
            HashSet<string> wanted = new HashSet<string>(asked.Select(PartnerName), StringComparer.OrdinalIgnoreCase);
            List<string> lonely = renamed ? raws.Where(r => !named.Contains(Stem(r))).ToList() : new List<string>();
            Parallel.ForEach(asked.Concat(raws.Where(r => wanted.Contains(Stem(r)))).Concat(lonely).Distinct(StringComparer.OrdinalIgnoreCase), new ParallelOptions { MaxDegreeOfParallelism = 4 }, delegate(string p)
            {
                KeyValuePair<DateTime, string>? shot = ShotOf(p);
                lock (shots) shots[p] = shot;
            });
            ILookup<DateTime, string> byTime = lonely.Where(r => shots[r] != null).ToLookup(r => shots[r].Value.Key);
            foreach (string p in asked)
            {
                KeyValuePair<DateTime, string>? shot = shots[p];
                if (shot == null) continue;
                string name = PartnerName(p), camera = shot.Value.Value;
                List<string> own = rawNames.Contains(name)
                    ? byName[name].Where(r => shots[r] == null ? FileOps.Same(Path.GetFileNameWithoutExtension(r), name) : shots[r].Value.Key == shot.Value.Key).ToList()
                    : byTime[shot.Value.Key].Where(r => camera == null || shots[r].Value.Value == null || FileOps.Same(camera, shots[r].Value.Value)).ToList();
                if (own.Count > 0) result[p] = own;
            }
            return result;
        }

        /// <summary>Name of the RAW file. The edited version of an iPhone picture belongs to that of the original.</summary>
        static string PartnerName(string picture)
        {
            string stem = Stem(picture);
            Match m = Edited.Match(stem);
            return m.Success ? "IMG_" + m.Groups[1].Value : stem;
        }

        static KeyValuePair<DateTime, string>? ShotOf(string path)
        {
            int orientation;
            DateTime? taken;
            string camera;
            ExifTools.Read(path, out orientation, out taken, out camera);
            if (taken == null) return null;
            return new KeyValuePair<DateTime, string>(taken.Value, string.IsNullOrWhiteSpace(camera) ? null : camera.Trim());
        }
    }
}
