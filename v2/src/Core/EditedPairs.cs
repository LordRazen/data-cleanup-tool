using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace PhotoSorter.Core
{
    /// <summary>An iPhone saves an edited IMG_1234.HEIC as IMG_E1234.JPG beside it. Videos the same way. Finds these pairs by name.
    /// Picture and video never form a pair: a live photo has both with the same number.</summary>
    public static class EditedPairs
    {
        // _2 is added when files with the same name meet in one folder.
        static readonly Regex Plain = new Regex(@"^IMG_(\d{4,})(_\d+)?$", RegexOptions.IgnoreCase);
        static readonly Regex Edited = new Regex(@"^IMG_E(\d{4,})$", RegexOptions.IgnoreCase);

        static string NumberOf(Regex pattern, string path)
        {
            MediaKind kind = ImageTools.KindOf(path);
            if (kind == MediaKind.Other) return null;
            Match m = pattern.Match(Path.GetFileNameWithoutExtension(path));
            return m.Success ? kind + m.Groups[1].Value : null;
        }

        /// <summary>Original and its edited version, by name only. A name like IMG_1234_2 is not clear enough here.</summary>
        public static List<KeyValuePair<string, string>> In(IEnumerable<string> files)
        {
            List<string> list = files.ToList();
            ILookup<string, string> edited = list.Where(f => NumberOf(Edited, f) != null).ToLookup(f => NumberOf(Edited, f));
            return list.Where(f => NumberOf(Plain, f) != null && !Plain.Match(Path.GetFileNameWithoutExtension(f)).Groups[2].Success && edited.Contains(NumberOf(Plain, f)))
                .Select(f => new KeyValuePair<string, string>(f, edited[NumberOf(Plain, f)].OrderBy(e => FileOps.Same(Path.GetExtension(e), Path.GetExtension(f)) ? 0 : 1).First())).ToList();
        }

        /// <summary>
        /// The numbers start again after 9999 and exist on every iPhone. Different capture times mean different pictures.
        /// An unknown time does not count against the pair. An empty edited file is no replacement.
        /// </summary>
        public static bool Fits(string original, string edited)
        {
            if (!File.Exists(edited) || new FileInfo(edited).Length == 0) return false;
            int orientation;
            DateTime? a, b;
            if (ImageTools.KindOf(original) == MediaKind.Video) { a = VideoFile.Taken(original); b = VideoFile.Taken(edited); }
            else
            {
                ExifTools.Read(original, out orientation, out a);
                ExifTools.Read(edited, out orientation, out b);
            }
            return a == null || b == null || Math.Abs((a.Value - b.Value).TotalMinutes) <= 1;
        }

        /// <summary>For an original that was sorted out: its edited version, also if it was moved since. Null if there is none.</summary>
        public static string Find(string original, string root, Func<bool> stop)
        {
            string path = Originals.Known(original), number = NumberOf(Plain, original);
            if (path != null && File.Exists(path)) return path;
            if (number == null) return null;
            string copy = null;
            foreach (string f in DuplicateSearch.FilesBelow(root, stop, true).Where(f => NumberOf(Edited, f) == number))
            {
                if (stop()) return null;
                if (!Fits(original, f)) continue;
                // A favourite is only a copy.
                if (!FileOps.Same(Path.GetFileName(Path.GetDirectoryName(f)), "_BestOf")) return f;
                copy = f;
            }
            return copy;
        }
    }
}
