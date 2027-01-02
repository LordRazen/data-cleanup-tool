using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace PhotoSorter.Core
{
    /// <summary>One change on disk. IsView: only the display of From was turned. Otherwise From was moved to To.</summary>
    public class Step
    {
        public string From;
        public string To;
        public int Turns;
        public bool IsView { get { return Turns != 0; } }
        /// <summary>The capture time inside From (= To) was moved by this many minutes.</summary>
        public int Minutes;
        public bool IsTime { get { return Minutes != 0; } }
        /// <summary>The file is still at the same place.</summary>
        public bool StaysThere { get { return IsView || IsTime; } }
        public bool IsFolder;
        /// <summary>The empty folder From (= To) was removed, undo creates it again.</summary>
        public bool IsRemoved;
        /// <summary>To is a new copy, From stays where it is.</summary>
        public bool IsCopy;
        /// <summary>The copy To was removed because its original was deleted, From is where the original is now. Undo copies it again.</summary>
        public bool IsCopyRemoved;
        /// <summary>To is a new picture made from From, with this size and date.</summary>
        public string Made;
        /// <summary>For Made: the angle it was turned by.</summary>
        public double Angle;
        /// <summary>Set by undo: where the file or folder is since then. Null if this step was not reverted.</summary>
        public string Back;
    }

    public class Operation
    {
        public string Label;
        /// <summary>Set if the move had to create its destination folder.</summary>
        public List<string> CreatedFolders = new List<string>();
        /// <summary>Numbered folders that were removed, so that undo can restore the numbers.</summary>
        public List<KeyValuePair<string, int>> Numbered = new List<KeyValuePair<string, int>>();
        /// <summary>Folders that lost their "finished" mark because files came in. Undo gives it back.</summary>
        public List<string> Reopened = new List<string>();
        /// <summary>The folders whose content went one level up.</summary>
        public List<string> Dissolved = new List<string>();
        /// <summary>The main folder this change chose, the one before it, and the folder that was open. Null if it chose none.</summary>
        public string Marked, MarkedBefore, OpenBefore;
        public List<Step> Steps = new List<Step>();
        public List<string> Errors = new List<string>();
    }

    /// <summary>
    /// All changes to user files go through this class. Nothing is ever overwritten,
    /// every step is logged and can be undone. Files are only deleted by DeleteForever and by undoing a copy.
    /// </summary>
    public static class FileOps
    {
        static readonly string[] Reserved = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };

        public static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        public static bool IsInside(string path, string folder)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(folder)) return false;
            return (path.TrimEnd('\\') + "\\").StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Image.jpg, Image_2.jpg, Image_3.jpg ...</summary>
        public static string UniquePath(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return path;
            string stem = Path.Combine(Path.GetDirectoryName(path), Path.GetFileNameWithoutExtension(path));
            string ext = Path.GetExtension(path);
            for (int i = 2; ; i++)
            {
                string p = stem + "_" + i + ext;
                if (!File.Exists(p) && !Directory.Exists(p)) return p;
            }
        }

        /// <summary>Returns a German message, or null if the name (without extension) is valid. Only with an extension behind it may a name end with a dot.</summary>
        public static string CheckName(string name, bool hasExtension = false)
        {
            if (string.IsNullOrWhiteSpace(name)) return "Bitte einen Namen eingeben.";
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return "Diese Zeichen sind nicht erlaubt:  \\ / : * ? \" < > |";
            if ((name.EndsWith(".") && !hasExtension) || name.EndsWith(" ") || name.StartsWith(" ")) return "Der Name darf nicht mit einem Punkt oder Leerzeichen enden oder mit einem Leerzeichen beginnen.";
            if (Array.IndexOf(Reserved, name.Split('.')[0].ToUpperInvariant()) >= 0) return "Dieser Name ist unter Windows reserviert.";
            return null;
        }

        /// <summary>Waits briefly if the file is still in use, e.g. by the thumbnail loader or video player.</summary>
        public static void MoveWithRetry(string from, string to)
        {
            for (int attempt = 0; ; attempt++)
            {
                try { File.Move(from, to); return; }
                catch (IOException ex)
                {
                    int code = ex.HResult & 0xFFFF;
                    bool sharing = code == 32 || code == 33;
                    if (!sharing || attempt >= 10) throw;
                    Thread.Sleep(100);
                }
            }
        }

        static string UniqueFolder(string path)
        {
            string p = path;
            for (int i = 2; File.Exists(p) || Directory.Exists(p); i++) p = path + "_" + i;
            return p;
        }

        static void MoveFolderStep(Operation op, string from, string to)
        {
            for (int attempt = 0; ; attempt++)
            {
                // Access denied (5) and sharing violations are reported while a file inside is still being read.
                try { Directory.Move(from, to); break; }
                catch (IOException ex)
                {
                    int code = ex.HResult & 0xFFFF;
                    if ((code != 5 && code != 32) || attempt >= 10) throw;
                    Thread.Sleep(100);
                }
            }
            op.Steps.Add(new Step { From = from, To = to, IsFolder = true });
            Log("FOLDER_MOVED", from, to);
        }

        public static Operation MoveFolder(string path, string newParent)
        {
            string name = Path.GetFileName(path);
            Operation op = new Operation { Label = "Ordner „" + name + "“ nach „" + Path.GetFileName(newParent.TrimEnd('\\')) + "“ verschoben" };
            Try(op, path, delegate
            {
                if (IsInside(newParent, path)) throw new IOException("Ein Ordner kann nicht in sich selbst verschoben werden.");
                if (Same(Path.GetDirectoryName(path), newParent.TrimEnd('\\'))) return;
                if (!Directory.Exists(newParent))
                {
                    Directory.CreateDirectory(newParent);
                    op.CreatedFolders.Add(newParent);
                }
                MoveFolderStep(op, path, UniqueFolder(Path.Combine(newParent, name)));
            });
            if (op.Steps.Count == 0) RemoveCreatedFolder(op);
            return op;
        }

        /// <summary>Folders without any file, at any depth. Links count as content.</summary>
        static bool HasNoFiles(DirectoryInfo dir)
        {
            foreach (FileSystemInfo e in dir.EnumerateFileSystemInfos())
            {
                DirectoryInfo sub = e as DirectoryInfo;
                if (sub == null || (sub.Attributes & FileAttributes.ReparsePoint) != 0 || !HasNoFiles(sub)) return false;
            }
            return true;
        }

        /// <summary>Removes one level at a time and never recursively: a file that appears meanwhile stops it.</summary>
        static void RemoveEmpty(Operation op, DirectoryInfo dir)
        {
            foreach (DirectoryInfo sub in dir.GetDirectories()) RemoveEmpty(op, sub);
            RemoveOne(op, dir);
        }

        /// <summary>Fails if anything is left in the folder.</summary>
        static void RemoveOne(Operation op, DirectoryInfo dir)
        {
            if ((dir.Attributes & FileAttributes.ReadOnly) != 0) dir.Attributes &= ~FileAttributes.ReadOnly;
            dir.Delete(false);
            op.Steps.Add(new Step { From = dir.FullName, To = dir.FullName, IsFolder = true, IsRemoved = true });
            Log("EMPTY_FOLDER_REMOVED", dir.FullName, "");
        }

        /// <summary>Only for the progress: what cannot be read counts as empty. whole: without folders that Flatten leaves as they are.</summary>
        static int CountFiles(DirectoryInfo dir, bool whole)
        {
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0 || (whole && StaysWhole(dir))) return 0;
            try { return dir.EnumerateFiles().Count() + dir.GetDirectories().Sum(d => CountFiles(d, whole)); }
            catch (IOException) { return 0; }
            catch (UnauthorizedAccessException) { return 0; }
        }

        /// <summary>
        /// Moves the files of all subfolders, at any depth, directly into root and removes the folders that are empty then.
        /// Links and hidden folders stay as they are, and so do the folders around them.
        /// </summary>
        public static Operation Flatten(string root)
        {
            Operation op = new Operation();
            List<string> left = new List<string>();
            Try(op, root, delegate
            {
                WorkProgress.Files(new DirectoryInfo(root).GetDirectories().Sum(d => CountFiles(d, true)));
                foreach (DirectoryInfo sub in new DirectoryInfo(root).GetDirectories())
                    if (!StaysWhole(sub)) Dissolve(op, sub, root, left);
            });
            int files = op.Steps.Count(s => !s.IsFolder), folders = op.Steps.Count(s => s.IsRemoved);
            op.Label = (files == 1 ? "1 Datei" : files + " Dateien") + " in den Hauptordner „" + new DirectoryInfo(root).Name + "“ verschoben, "
                + (folders == 1 ? "1 Ordner" : folders + " Ordner") + " aufgelöst"
                + (left.Count == 0 ? "" : "\n" + left.Count + (left.Count == 1 ? " Ordner bleibt" : " Ordner bleiben") + ", weil noch etwas darin liegt: " + string.Join(", ", left.Take(3)) + (left.Count > 3 ? " …" : ""));
            return op;
        }

        /// <summary>Adds a later operation, so that undo reverts both at once.</summary>
        public static void Append(Operation op, Operation later)
        {
            // A folder that was there before and was only made again must survive undo, even if it was empty.
            HashSet<string> before = new HashSet<string>(op.Steps.Where(s => s.IsRemoved).Select(s => s.From), StringComparer.OrdinalIgnoreCase);
            // The innermost folders come first, and later ones may be inside earlier ones.
            op.CreatedFolders.InsertRange(0, later.CreatedFolders.Where(f => !before.Contains(f)));
            op.Numbered.AddRange(later.Numbered);
            op.Dissolved.AddRange(later.Dissolved);
            op.Steps.AddRange(later.Steps);
            op.Errors.AddRange(later.Errors);
        }

        static bool StaysWhole(DirectoryInfo dir) { return (dir.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System)) != 0; }

        static void Dissolve(Operation op, DirectoryInfo dir, string root, List<string> left)
        {
            Try(op, dir.FullName, delegate
            {
                foreach (FileInfo f in dir.GetFiles())
                {
                    string file = f.FullName;
                    Try(op, file, delegate { Move(op, file, UniquePath(Path.Combine(root, Path.GetFileName(file)))); });
                    WorkProgress.FileDone();
                }
                foreach (DirectoryInfo sub in dir.GetDirectories())
                    if (!StaysWhole(sub)) Dissolve(op, sub, root, left);
                if (dir.EnumerateFileSystemInfos().Any()) left.Add(dir.Name);
                else RemoveOne(op, dir);
            });
        }

        /// <summary>Moves the content of a folder one level up and removes the folder. Subfolders stay whole.</summary>
        public static Operation DissolveFolder(string path)
        {
            string parent = Path.GetDirectoryName(path), name = Path.GetFileName(path);
            Operation op = new Operation();
            op.Dissolved.Add(path);
            Try(op, path, delegate
            {
                DirectoryInfo dir = new DirectoryInfo(path);
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Das ist nur eine Verknüpfung zu einem anderen Ordner.");
                foreach (FileInfo f in WorkProgress.Each(dir.GetFiles()))
                {
                    string file = f.FullName;
                    Try(op, file, delegate { Move(op, file, UniquePath(Path.Combine(parent, Path.GetFileName(file)))); });
                }
                foreach (DirectoryInfo d in dir.GetDirectories())
                {
                    string sub = d.FullName;
                    Try(op, sub, delegate { MoveFolderStep(op, sub, UniqueFolder(Path.Combine(parent, Path.GetFileName(sub)))); });
                }
                // Something that could not be moved keeps the folder, the errors say what it was.
                if (!dir.EnumerateFileSystemInfos().Any()) RemoveOne(op, dir);
            });
            int files = op.Steps.Count(s => !s.IsFolder), folders = op.Steps.Count(s => s.IsFolder && !s.IsRemoved);
            op.Label = "Ordner „" + name + "“ " + (op.Steps.Any(s => s.IsRemoved) ? "aufgelöst" : "nicht ganz aufgelöst") + ": " + (files == 1 ? "1 Datei" : files + " Dateien")
                + (folders == 0 ? "" : folders == 1 ? " und 1 Unterordner" : " und " + folders + " Unterordner") + " nach „" + new DirectoryInfo(parent).Name + "“ verschoben";
            return op;
        }

        /// <summary>Empty folders are removed, everything else moves to the reject folder.</summary>
        public static Operation DeleteFolder(string path, string rejectFolder)
        {
            string name = Path.GetFileName(path);
            Operation op = new Operation { Label = "Leerer Ordner „" + name + "“ gelöscht" };
            bool empty = false;
            Try(op, path, delegate
            {
                DirectoryInfo dir = new DirectoryInfo(path);
                empty = (dir.Attributes & FileAttributes.ReparsePoint) == 0 && HasNoFiles(dir);
                if (empty) RemoveEmpty(op, dir);
                else if (IsInside(path, rejectFolder)) throw new IOException("Der Ordner enthält Dateien und liegt schon in „" + Path.GetFileName(rejectFolder) + "“. Endgültig löschen kannst du hier nur „" + Path.GetFileName(rejectFolder) + "“ als Ganzes.");
            });
            return empty || op.Errors.Count > 0 ? op : MoveFolder(path, rejectFolder);
        }

        /// <summary>Deletes a folder with everything in it. This cannot be undone, so the result has no steps. The caller has to ask first.</summary>
        public static Operation DeleteForever(string path)
        {
            Operation op = new Operation();
            Try(op, path, delegate { WorkProgress.Files(CountFiles(new DirectoryInfo(path), false)); DeleteTree(op, new DirectoryInfo(path)); });
            op.Label = "Ordner „" + Path.GetFileName(path) + "“ endgültig gelöscht";
            return op;
        }

        static void DeleteTree(Operation op, DirectoryInfo dir)
        {
            // Of a link only the link itself goes, never the files behind it.
            if ((dir.Attributes & FileAttributes.ReparsePoint) == 0)
            {
                foreach (FileInfo f in dir.GetFiles())
                {
                    FileInfo file = f;
                    Try(op, file.FullName, delegate
                    {
                        if (file.IsReadOnly) file.IsReadOnly = false;
                        for (int attempt = 0; ; attempt++)
                        {
                            try { file.Delete(); break; }
                            catch (IOException) { if (attempt >= 10) throw; Thread.Sleep(100); }
                        }
                        Log("DELETED_FOREVER", file.FullName, "");
                    });
                    WorkProgress.FileDone();
                }
                foreach (DirectoryInfo d in dir.GetDirectories())
                {
                    DirectoryInfo sub = d;
                    Try(op, sub.FullName, delegate { DeleteTree(op, sub); });
                }
                // Something could not be deleted, the errors say what.
                if (dir.EnumerateFileSystemInfos().Any()) return;
            }
            if ((dir.Attributes & FileAttributes.ReadOnly) != 0) dir.Attributes &= ~FileAttributes.ReadOnly;
            dir.Delete(false);
            Log("DELETED_FOREVER", dir.FullName, "");
        }

        /// <summary>
        /// Drops the steps whose files were deleted with the folder. Otherwise undo could later take a new file of the same name.
        /// Follows each file back in time, so the operations must come newest first.
        /// </summary>
        public static void Forget(IEnumerable<Operation> newestFirst, string folder)
        {
            // Where files were at that time: gone for good, or moved out of the folder later and still there.
            List<string> gone = new List<string>(), alive = new List<string>();
            foreach (Operation op in newestFirst)
                for (int i = op.Steps.Count - 1; i >= 0; i--)
                {
                    Step s = op.Steps[i];
                    if (s.IsCopyRemoved)
                    {
                        // Nothing is left to copy from.
                        if (!alive.Any(p => IsInside(s.From, p)) && (IsInside(s.From, folder) || gone.Any(p => IsInside(s.From, p)))) op.Steps.RemoveAt(i);
                        continue;
                    }
                    bool lost = !alive.Any(p => IsInside(s.To, p)) && (IsInside(s.To, folder) || gone.Any(p => IsInside(s.To, p)));
                    if (lost) op.Steps.RemoveAt(i);
                    if (s.StaysThere || s.IsRemoved) continue;
                    // Before this step nothing was at its destination.
                    gone.RemoveAll(p => Same(p, s.To));
                    alive.RemoveAll(p => Same(p, s.To));
                    if (!s.IsCopy) (lost ? gone : alive).Add(s.From);
                }
        }

        public static Operation RenameFolder(string path, string newName)
        {
            Operation op = new Operation { Label = "Ordner in „" + newName + "“ umbenannt" };
            Try(op, path, delegate
            {
                string to = Path.Combine(Path.GetDirectoryName(path), newName);
                if (string.Equals(path, to, StringComparison.Ordinal)) return;
                if (Same(path, to))
                {
                    // Directory.Move refuses a change of case only.
                    string parked = UniqueFolder(path + "_tmp");
                    MoveFolderStep(op, path, parked);
                    MoveFolderStep(op, parked, to);
                }
                else if (Directory.Exists(to) || File.Exists(to)) throw new IOException("Diesen Namen gibt es hier schon.");
                else MoveFolderStep(op, path, to);
            });
            return op;
        }

        static void Try(Operation op, string path, Action action)
        {
            try { action(); }
            catch (Exception ex)
            {
                op.Errors.Add(Path.GetFileName(path) + ": " + ex.Message);
                Log("ERROR", path, ex.Message);
            }
        }

        static void Move(Operation op, string from, string to)
        {
            MoveWithRetry(from, to);
            op.Steps.Add(new Step { From = from, To = to });
            Log("MOVED", from, to);
        }


        public static Operation MoveTo(IList<string> files, string folder, string label)
        {
            Operation op = new Operation { Label = label };
            foreach (string f in WorkProgress.Each(files))
            {
                string file = f;
                Try(op, file, delegate
                {
                    if (Same(Path.GetDirectoryName(file), folder.TrimEnd('\\'))) return;
                    if (!Directory.Exists(folder))
                    {
                        CreateFolder(op, folder);
                    }
                    Move(op, file, UniquePath(Path.Combine(folder, Path.GetFileName(file))));
                });
            }
            if (op.Steps.Count == 0) RemoveCreatedFolder(op);
            return op;
        }

        /// <summary>Brings files from __ToDelete back to the folders they came from. A folder that is gone is made again.</summary>
        public static Operation Restore(IList<string> files)
        {
            Operation op = new Operation();
            DeletedFiles deleted = new DeletedFiles();
            foreach (string f in WorkProgress.Each(files))
            {
                string file = f;
                Try(op, file, delegate
                {
                    string origin = deleted.OriginOf(file);
                    if (origin == null) throw new IOException("Der frühere Ordner steht nicht im Log.");
                    string folder = Path.GetDirectoryName(origin);
                    if (!Directory.Exists(folder)) CreateFolder(op, folder);
                    Move(op, file, UniquePath(origin));
                });
            }
            List<string> targets = op.Steps.Select(s => Path.GetDirectoryName(s.To)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            op.Label = (op.Steps.Count == 1 ? "„" + Path.GetFileName(op.Steps[0].To) + "“" : op.Steps.Count + " Dateien") + " wiederhergestellt"
                + (targets.Count == 1 ? " in „" + Path.GetFileName(targets[0].TrimEnd('\\')) + "“" : targets.Count > 1 ? " in " + targets.Count + " Ordnern" : "");
            if (op.Steps.Count == 0) RemoveCreatedFolder(op);
            return op;
        }

        public static Operation CopyTo(IList<string> files, string folder, string label)
        {
            Operation op = new Operation { Label = label };
            foreach (string f in WorkProgress.Each(files))
            {
                string file = f;
                Try(op, file, delegate
                {
                    if (!Directory.Exists(folder))
                    {
                        CreateFolder(op, folder);
                    }
                    string to = UniquePath(Path.Combine(folder, Path.GetFileName(file)));
                    File.Copy(file, to, false);
                    op.Steps.Add(new Step { From = file, To = to, IsCopy = true });
                    Log("COPIED", file, to);
                });
            }
            if (op.Steps.Count == 0) RemoveCreatedFolder(op);
            return op;
        }

        /// <summary>
        /// Puts files and whole folders into a folder, as copies or moved. A name that is taken gets a number, folders are never merged.
        /// stop: cancelled. say: gets the number of finished files. eachFile: moves folders file by file, as it is needed between two drives.
        /// </summary>
        public static Operation Paste(IList<string> paths, string into, bool cut, string label, Func<bool> stop, Action<int> say, bool eachFile = false)
        {
            Operation op = new Operation { Label = label };
            foreach (string p in WorkProgress.Each(paths))
            {
                string path = p.TrimEnd('\\');
                if (stop()) break;
                Try(op, path, delegate
                {
                    string name = Path.GetFileName(path);
                    if (name.Length == 0) throw new IOException(path + "\\ ist ein ganzes Laufwerk und lässt sich nicht einfügen.");
                    bool isHere = Same(Path.GetDirectoryName(path), into.TrimEnd('\\'));
                    if (cut && isHere) return;
                    if (!Directory.Exists(path)) { PasteFile(op, path, UniquePath(Path.Combine(into, name)), cut); say(op.Steps.Count); return; }
                    if (IsInside(into, path)) throw new IOException("Ein Ordner kann nicht in sich selbst eingefügt werden.");
                    string to = UniqueFolder(Path.Combine(into, name));
                    if (cut && !eachFile && Same(Path.GetPathRoot(path), Path.GetPathRoot(to))) { MoveFolderStep(op, path, to); return; }
                    DirectoryInfo dir = new DirectoryInfo(path);
                    WorkProgress.Files(CountFiles(dir, false));
                    PasteTree(op, dir, to, cut, stop, say);
                    if (cut && !stop() && HasNoFiles(dir)) RemoveEmpty(op, dir);
                });
            }
            return op;
        }

        static void PasteFile(Operation op, string from, string to, bool cut)
        {
            if (cut) { Move(op, from, to); return; }
            File.Copy(from, to, false);
            op.Steps.Add(new Step { From = from, To = to, IsCopy = true });
            Log("COPIED", from, to);
        }

        static void PasteTree(Operation op, DirectoryInfo dir, string to, bool cut, Func<bool> stop, Action<int> say)
        {
            // Links could lead in circles or to half of the disk.
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Verknüpfung ausgelassen.");
            CreateFolder(op, to);
            foreach (FileInfo f in dir.GetFiles())
            {
                if (stop()) return;
                FileInfo file = f;
                Try(op, file.FullName, delegate { PasteFile(op, file.FullName, Path.Combine(to, file.Name), cut); });
                WorkProgress.FileDone();
                say(op.Steps.Count);
            }
            foreach (DirectoryInfo s in dir.GetDirectories())
            {
                if (stop()) return;
                DirectoryInfo sub = s;
                Try(op, sub.FullName, delegate { PasteTree(op, sub, Path.Combine(to, sub.Name), cut, stop, say); });
            }
        }

        /// <summary>Undo of a copy. Only removes it while the identical original still exists.</summary>
        static void RemoveCopy(string original, string copy)
        {
            if (!File.Exists(copy)) return;
            if (!File.Exists(original) || !SameContent(original, copy))
                throw new IOException("Original und Kopie sind nicht mehr gleich. Die Kopie bleibt erhalten.");
            FileAttributes a = File.GetAttributes(copy);
            if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(copy, a & ~FileAttributes.ReadOnly);
            File.Delete(copy);
            Log("COPY_REMOVED", copy, original);
        }

        /// <summary>
        /// Adds to a finished deletion: the copies of the deleted files in _BestOf go as well. An identical copy is removed, the content is
        /// still there in the original. One that was edited goes to the reject folder. keep: copies that also belong to other files.
        /// </summary>
        public static void RemoveFavorites(Operation op, string rejectFolder, ICollection<string> keep)
        {
            int removed = 0;
            foreach (Step s in WorkProgress.Each(op.Steps.ToList()))
            {
                List<FileInfo> files = new List<FileInfo>();
                Try(op, s.To, delegate
                {
                    if (s.IsRemoved) return;
                    if (!s.IsFolder) files.Add(new FileInfo(s.To));
                    else if ((File.GetAttributes(s.To) & FileAttributes.ReparsePoint) == 0) AddFilesBelow(files, new DirectoryInfo(s.To));
                });
                foreach (FileInfo f in WorkProgress.Each(files))
                    Try(op, f.FullName, delegate
                    {
                        if (!f.Exists) return;
                        foreach (string copy in Favorites.CopiesOf(f.Name, f.Length, f.LastWriteTime).Where(c => !Same(c, s.From) && !keep.Contains(c) && File.Exists(c)))
                        {
                            if (SameContent(f.FullName, copy))
                            {
                                RemoveCopy(f.FullName, copy);
                                op.Steps.Add(new Step { From = f.FullName, To = copy, IsCopyRemoved = true });
                            }
                            else Move(op, copy, UniquePath(Path.Combine(rejectFolder, Path.GetFileName(copy))));
                            removed++;
                        }
                    });
            }
            if (removed > 0) op.Label += removed == 1 ? ", Favorit entfernt" : ", " + removed + " Favoriten entfernt";
        }

        static void AddFilesBelow(List<FileInfo> files, DirectoryInfo dir)
        {
            files.AddRange(dir.GetFiles());
            foreach (DirectoryInfo d in dir.GetDirectories()) if ((d.Attributes & FileAttributes.ReparsePoint) == 0) AddFilesBelow(files, d);
        }

        static bool SameContent(string a, string b)
        {
            using (FileStream x = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
            using (FileStream y = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
            {
                if (x.Length != y.Length) return false;
                int v;
                while ((v = x.ReadByte()) >= 0) if (v != y.ReadByte()) return false;
                return true;
            }
        }

        /// <summary>Only removes a folder that the operation itself created and that is empty again.</summary>
        /// <summary>Remembers the parents that had to be made as well, the innermost first, so that undo can remove all of them.</summary>
        static void CreateFolder(Operation op, string folder)
        {
            List<string> missing = new List<string>();
            for (string d = folder; d != null && !Directory.Exists(d); d = Path.GetDirectoryName(d.TrimEnd('\\'))) missing.Add(d);
            Directory.CreateDirectory(folder);
            op.CreatedFolders.InsertRange(0, missing); // later ones may be inside earlier ones
        }

        static void RemoveCreatedFolder(Operation op)
        {
            foreach (string folder in op.CreatedFolders)
                try
                {
                    if (!Directory.Exists(folder) || Directory.EnumerateFileSystemEntries(folder).Any()) continue;
                    Directory.Delete(folder, false);
                    Log("EMPTY_FOLDER_REMOVED", folder, "");
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
        }

        /// <summary>newNames contains full file names including the extension.</summary>
        public static Operation Rename(IList<string> files, IList<string> newNames)
        {
            Operation op = new Operation { Label = files.Count == 1 ? "Umbenannt in „" + newNames[0] + "“" : files.Count + " Dateien umbenannt" };
            string[] current = new string[files.Count], wanted = new string[files.Count];
            HashSet<string> own = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Count; i++)
            {
                current[i] = files[i];
                wanted[i] = Path.Combine(Path.GetDirectoryName(files[i]), newNames[i]);
            }
            // A new name may still belong to another file of the same batch: park those files first.
            for (int i = 0; i < files.Count; i++)
            {
                int n = i;
                bool blocks = false;
                for (int k = 0; k < files.Count && !blocks; k++) blocks = k != n && own.Contains(wanted[k]) && Same(wanted[k], files[n]);
                if (!blocks || Same(files[n], wanted[n])) continue;
                Try(op, files[n], delegate
                {
                    string parked = files[n] + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                    Move(op, files[n], parked);
                    current[n] = parked;
                });
            }
            for (int i = 0; i < files.Count; i++)
            {
                int n = i;
                WorkProgress.At(i, files.Count);
                if (string.Equals(current[n], wanted[n], StringComparison.Ordinal)) continue;
                Try(op, files[n], delegate
                {
                    Move(op, current[n], Same(current[n], wanted[n]) ? wanted[n] : UniquePath(wanted[n]));
                });
            }
            return op;
        }

        /// <summary>Turns only the display. The files stay as they are.</summary>
        public static Operation Rotate(IList<string> files, int turns)
        {
            Operation op = new Operation();
            foreach (string f in WorkProgress.Each(files))
            {
                string file = f;
                Try(op, file, delegate
                {
                    ViewTurns.Add(file, turns);
                    op.Steps.Add(new Step { From = file, To = file, Turns = turns });
                    Log("VIEW_TURNED", file, (turns * 90).ToString());
                });
            }
            op.Label = (op.Steps.Count == 1 ? "Bild" : op.Steps.Count + " Bilder") + " in der Anzeige gedreht";
            return op;
        }

        /// <summary>
        /// Moves the capture time in the pictures, e.g. because the clock of the camera was wrong. A copy in _BestOf changes with its
        /// original: both have to stay the same. The RAW files of the pictures below root change as well.
        /// </summary>
        public static Operation ShiftTime(IList<string> files, int minutes, string root = null)
        {
            Operation op = new Operation();
            HashSet<string> done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int count = 0, rawCount = 0;
            // Before the first change: they are recognized by the same capture time.
            Dictionary<string, List<string>> partners = RawCleanup.Partners(files, root);
            HashSet<string> asked = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);
            List<string> raws = new List<string>();
            Favorites.Refresh();
            // The list grows by the RAW files of the pictures that could be changed.
            for (int i = 0; i < files.Count + raws.Count; i++)
            {
                WorkProgress.At(i, files.Count + raws.Count);
                bool isPartner = i >= files.Count;
                string file = isPartner ? raws[i - files.Count] : files[i];
                if (isPartner && done.Contains(file)) continue;
                Try(op, file, delegate
                {
                    FileInfo info = new FileInfo(file);
                    List<string> copies = Favorites.CopiesOf(info.Name, info.Length, info.LastWriteTime).Where(c => !Same(c, file) && !done.Contains(c) && SameContent(file, c)).ToList();
                    ShiftOne(op, file, minutes);
                    done.Add(file);
                    if (isPartner) rawCount++; else count++;
                    List<string> own;
                    if (partners.TryGetValue(file, out own)) raws.AddRange(own.Where(r => !asked.Contains(r) && !raws.Contains(r, StringComparer.OrdinalIgnoreCase)));
                    foreach (string c in copies)
                    {
                        string copy = c;
                        done.Add(copy);
                        Try(op, copy, delegate { ShiftOne(op, copy, minutes); });
                    }
                });
            }
            int m = Math.Abs(minutes);
            op.Label = "Aufnahmezeit " + (count == 1 ? "von 1 Bild" : "von " + count + " Bildern") + (rawCount == 0 ? "" : rawCount == 1 ? " und 1 RAW-Datei" : " und " + rawCount + " RAW-Dateien") + " um " + (m >= 60 ? m / 60 + " h" : "") + (m >= 60 && m % 60 > 0 ? " " : "") + (m % 60 > 0 ? m % 60 + " min" : "")
                + (minutes > 0 ? " vorgestellt" : " zurückgestellt");
            return op;
        }

        static void ShiftOne(Operation op, string file, int minutes)
        {
            try { ExifTools.ShiftTaken(file, minutes); }
            finally { KnownDates.Forget(); }
            op.Steps.Add(new Step { From = file, To = file, Minutes = minutes });
            Log("TIME_SHIFTED", file, minutes + " min");
        }

        const string RotatedMark = " (rotated)";

        /// <summary>
        /// For each tilted picture a new file "Name (rotated)" beside it: turned, and the empty corners cut off. The originals stay as they are.
        /// </summary>
        public static Operation Straighten(IList<string> files)
        {
            Operation op = new Operation();
            int level = 0, unknown = 0;
            double tilt = 0;
            foreach (string f in WorkProgress.Each(files))
            {
                string file = f;
                Try(op, file, delegate
                {
                    double? found = Horizon.Find(file).Angle;
                    if (found == null) { unknown++; return; }
                    if (Math.Abs(found.Value) < Horizon.MinAngle) { level++; return; }
                    tilt = Math.Round(found.Value, 2);
                    string name = Path.GetFileNameWithoutExtension(file), ext = Path.GetExtension(file);
                    if (name.EndsWith(RotatedMark, StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - RotatedMark.Length);
                    if (Same(ext, ".png") || Same(ext, ".bmp") || Same(ext, ".gif") || Same(ext, ".tif") || Same(ext, ".tiff")) ext = ".png";
                    else if (!Same(ext, ".jpg") && !Same(ext, ".jpeg")) ext = ".jpg";
                    string to = UniquePath(Path.Combine(Path.GetDirectoryName(file), name + RotatedMark + ext));
                    try { ImageTools.SaveStraightened(file, to, tilt); }
                    catch (NotSupportedException) { throw new IOException("Windows kann dieses Bildformat nicht öffnen."); }
                    catch (System.Runtime.InteropServices.COMException) { throw new IOException("Das Bild lässt sich nicht lesen."); }
                    catch (OutOfMemoryException) { throw new IOException("Das Bild ist zu groß."); }
                    op.Steps.Add(new Step { From = file, To = to, IsCopy = true, Made = StampOf(to), Angle = tilt });
                    Log("STRAIGHTENED", file, to);
                });
            }
            int n = op.Steps.Count;
            if (files.Count == 1) op.Label = n == 1 ? "Kopie „" + Path.GetFileName(op.Steps[0].To) + "“ erstellt, " + Math.Abs(tilt).ToString("0.0") + "° nach " + (tilt < 0 ? "links" : "rechts") + " gedreht"
                : unknown == 1 ? "Keine eindeutigen Linien gefunden, keine Kopie erstellt." : "Das Bild ist schon gerade, keine Kopie erstellt.";
            else op.Label = (n == 1 ? "1 gerade Kopie" : n + " gerade Kopien") + " erstellt" + (level > 0 ? ", " + level + " schon gerade" : "") + (unknown > 0 ? ", " + unknown + " ohne eindeutige Linien" : "");
            return op;
        }

        static string StampOf(string path) { FileInfo i = new FileInfo(path); return i.Length + "|" + i.LastWriteTimeUtc.Ticks; }

        /// <summary>Undo of a new file. It stays if it was changed since then or if the original is gone.</summary>
        static void RemoveMade(string original, string made, string stamp)
        {
            if (!File.Exists(made)) return;
            if (!File.Exists(original)) throw new IOException("Das Original fehlt. Die Kopie bleibt erhalten.");
            if (StampOf(made) != stamp) throw new IOException("Die Kopie wurde inzwischen geändert und bleibt erhalten.");
            File.Delete(made);
            Log("COPY_REMOVED", made, original);
        }

        /// <summary>Reverts the steps in reverse order. The result contains the steps that were actually done.</summary>
        public static Operation Undo(Operation source)
        {
            Operation op = new Operation { Label = "Rückgängig: " + source.Label };
            for (int i = source.Steps.Count - 1; i >= 0; i--)
            {
                WorkProgress.At(source.Steps.Count - 1 - i, source.Steps.Count);
                Step s = source.Steps[i];
                Try(op, s.To, delegate
                {
                    if (s.Turns != 0)
                    {
                        ViewTurns.Add(s.To, -s.Turns);
                        s.Back = s.From;
                        op.Steps.Add(new Step { From = s.To, To = s.To, Turns = -s.Turns });
                        Log("VIEW_TURNED_BACK", s.To, "");
                        return;
                    }
                    if (s.IsTime)
                    {
                        ShiftOne(op, s.To, -s.Minutes);
                        s.Back = s.From;
                        return;
                    }
                    if (s.IsRemoved)
                    {
                        Directory.CreateDirectory(s.From);
                        s.Back = s.From;
                        op.Steps.Add(new Step { From = s.From, To = s.From, IsFolder = true });
                        Log("FOLDER_CREATED", s.From, "");
                        return;
                    }
                    if (s.IsCopyRemoved)
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(s.To));
                        string to = UniquePath(s.To);
                        File.Copy(s.From, to, false);
                        s.Back = to;
                        op.Steps.Add(new Step { From = s.From, To = to });
                        Log("COPIED", s.From, to);
                        return;
                    }
                    if (s.IsCopy)
                    {
                        if (s.Made != null) RemoveMade(s.From, s.To, s.Made); else RemoveCopy(s.From, s.To);
                        s.Back = s.From;
                        op.Steps.Add(new Step { From = s.To, To = s.To, IsCopy = true });
                        return;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(s.From));
                    string back = s.IsFolder ? UniqueFolder(s.From) : Same(s.From, s.To) ? s.From : UniquePath(s.From);
                    if (s.IsFolder) MoveFolderStep(op, s.To, back); else Move(op, s.To, back);
                    s.Back = back;
                });
            }
            RemoveCreatedFolder(source);
            return op;
        }

        /// <summary>
        /// Does an undone operation again, step by step. The result is a normal operation that can be undone.
        /// Nothing is overwritten: if a name is taken by now, the file gets another one, and the later steps follow it.
        /// </summary>
        public static Operation Redo(Operation source)
        {
            Operation op = new Operation { Label = source.Label };
            op.Numbered.AddRange(source.Numbered);
            op.Dissolved.AddRange(source.Dissolved);
            // Places that turned out differently this time: from, to.
            List<KeyValuePair<string, string>> other = new List<KeyValuePair<string, string>>();
            Func<string, string> now = delegate(string path)
            {
                foreach (KeyValuePair<string, string> o in other) if (IsInside(path, o.Key)) path = o.Value + path.Substring(o.Key.Length);
                return path;
            };
            foreach (Step step in WorkProgress.Each(source.Steps.Where(s => s.Back != null).ToList()))
            {
                Step s = step;
                Try(op, s.Back, delegate
                {
                    if (s.IsView)
                    {
                        ViewTurns.Add(s.From, s.Turns);
                        op.Steps.Add(new Step { From = s.From, To = s.From, Turns = s.Turns });
                        Log("VIEW_TURNED", s.From, (s.Turns * 90).ToString());
                        return;
                    }
                    if (s.IsTime) { ShiftOne(op, now(s.Back), s.Minutes); return; }
                    if (s.IsRemoved)
                    {
                        DirectoryInfo dir = new DirectoryInfo(now(s.Back));
                        if (dir.Exists) RemoveOne(op, dir);
                        return;
                    }
                    if (s.IsCopyRemoved)
                    {
                        string original = now(s.From), copy = now(s.Back);
                        if (!File.Exists(copy)) return;
                        RemoveCopy(original, copy);
                        op.Steps.Add(new Step { From = original, To = copy, IsCopyRemoved = true });
                        return;
                    }
                    string from = now(s.Back), wanted = now(s.To), folder = Path.GetDirectoryName(wanted);
                    if (!Directory.Exists(folder)) CreateFolder(op, folder);
                    // Only upper and lower case may differ: then the name is not taken.
                    string to = Same(from, wanted) ? wanted : s.IsFolder ? UniqueFolder(wanted) : UniquePath(wanted);
                    if (s.IsCopy)
                    {
                        if (s.Made != null) ImageTools.SaveStraightened(from, to, s.Angle); else File.Copy(from, to, false);
                        op.Steps.Add(new Step { From = from, To = to, IsCopy = true, Made = s.Made == null ? null : StampOf(to), Angle = s.Angle });
                        Log(s.Made != null ? "STRAIGHTENED" : "COPIED", from, to);
                    }
                    else if (s.IsFolder) MoveFolderStep(op, from, to);
                    else Move(op, from, to);
                    if (!Same(to, s.To)) other.Add(new KeyValuePair<string, string>(s.To, to));
                });
            }
            // A folder that was there before and was only made again must survive undo, even if it was empty.
            op.CreatedFolders.RemoveAll(f => op.Steps.Any(s => s.IsRemoved && Same(s.From, f)));
            if (op.Steps.Count == 0) RemoveCreatedFolder(op);
            return op;
        }

        static readonly object LogLock = new object();

        static void Log(string kind, string a, string b)
        {
            try
            {
                lock (LogLock)
                {
                    string dir = Path.Combine(Settings.DataFolder, "Logs");
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, DateTime.Now.ToString("yyyy-MM") + ".log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" + kind + "\t" + a + "\t" + b + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
