using System;
using System.IO;
using System.Text;

namespace PhotoSorter.Core
{
    /// <summary>Recognizes the real format of a file by its first bytes, independent of its extension.</summary>
    public static class FileType
    {
        /// <summary>
        /// Extension that fits the content (e.g. ".mp4"), or null if the content is unknown or the
        /// extension is already right. Only for pictures that cannot be displayed.
        /// </summary>
        public static string BetterExtension(string path)
        {
            byte[] b = new byte[4096];
            int n = 0;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    int r;
                    while (n < b.Length && (r = fs.Read(b, n, b.Length - n)) > 0) n += r;
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }

            string found = Detect(b, n), now = Path.GetExtension(path).ToLowerInvariant();
            if (found == null || found == now || (found == ".heic" && now == ".heif")) return null;
            return found;
        }

        /// <summary>The extension a video should have that is named like a picture (e.g. "IMG_1.jpg"). Null for all other files.</summary>
        public static string VideoExtension(string path)
        {
            if (ImageTools.KindOf(path) != MediaKind.Photo) return null;
            string better = BetterExtension(path);
            return better != null && ImageTools.KindOf(better) == MediaKind.Video ? better : null;
        }

        static string Detect(byte[] b, int n)
        {
            if (n < 16) return null;
            string head = Encoding.ASCII.GetString(b, 0, n);
            string box = head.Substring(4, 4);
            if (box == "ftyp") return FromBrand(head.Substring(8, 4));
            // Old QuickTime files start without a type box.
            if (box == "moov" || box == "mdat" || box == "wide" || box == "pnot") return ".mov";
            if (head.StartsWith("RIFF", StringComparison.Ordinal))
            {
                string kind = head.Substring(8, 4);
                return kind == "AVI " ? ".avi" : kind == "WEBP" ? ".webp" : null;
            }
            if (Starts(b, 0x1A, 0x45, 0xDF, 0xA3)) return head.IndexOf("webm", StringComparison.Ordinal) >= 0 ? ".webm" : ".mkv";
            if (Starts(b, 0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11)) return ".wmv";
            if (head.StartsWith("FLV\u0001", StringComparison.Ordinal)) return ".flv";
            if (Starts(b, 0, 0, 1, 0xBA) || Starts(b, 0, 0, 1, 0xB3)) return ".mpg";
            // Transport streams repeat the sync byte in every packet.
            if (Repeats(b, n, 0, 188)) return ".mts";
            if (Repeats(b, n, 4, 192)) return ".m2ts";
            return null;
        }

        static string FromBrand(string brand)
        {
            switch (brand)
            {
                case "qt  ": return ".mov";
                case "M4V ": return ".m4v";
                case "crx ": return ".cr3";
                case "avif": case "avis": return ".avif";
                case "heic": case "heix": case "heim": case "heis": case "hevc": case "hevx": case "mif1": case "msf1": case "mif2": case "miaf": case "heif": case "avci": case "avcs": case "MiHB": return ".heic";
            }
            if (brand.StartsWith("3g2", StringComparison.Ordinal)) return ".3g2";
            if (brand.StartsWith("3g", StringComparison.Ordinal)) return ".3gp";
            return ".mp4";
        }

        static bool Starts(byte[] b, params byte[] magic)
        {
            for (int i = 0; i < magic.Length; i++) if (b[i] != magic[i]) return false;
            return true;
        }

        static bool Repeats(byte[] b, int n, int start, int size)
        {
            for (int i = 0; i < 5; i++) if (start + i * size >= n || b[start + i * size] != 0x47) return false;
            return true;
        }
    }
}
