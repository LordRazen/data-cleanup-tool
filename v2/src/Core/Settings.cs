using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace PhotoSorter.Core
{
    [DataContract]
    public class Target
    {
        [DataMember(Order = 0)] public string Name { get; set; }
        /// <summary>1 to 9, given by the user. Other values are left from earlier versions and mean no key.</summary>
        [DataMember(Order = 1)] public int Number { get; set; }

        public string Key { get; set; }
        public string FullPath { get; set; }
    }

    /// <summary>The folders the user created below one picture folder.</summary>
    [DataContract]
    public class FolderTargets
    {
        [DataMember(Order = 0)] public string Folder { get; set; }
        [DataMember(Order = 1)] public List<Target> Targets { get; set; }
    }

    [DataContract]
    public class Settings
    {
        public static string DataFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'), "..", "data");

        [DataMember] public string LastFolder { get; set; }
        [DataMember] public List<string> RecentFolders { get; set; }
        [DataMember] public List<FolderTargets> TargetsByFolder { get; set; }
        /// <summary>Folders marked as "Hauptordner", the latest first.</summary>
        [DataMember] public List<string> BaseFolders { get; set; }
        /// <summary>Folders the user marked as finished. They keep the mark when they are moved or renamed.</summary>
        [DataMember] public List<string> DoneFolders { get; set; }
        [DataMember] public double ThumbSize { get; set; }
        /// <summary>0 name, 1 date taken (default), 2 date modified, 3 size. Null in older settings files, whose "SortIndex" was the old default and is not read any more.</summary>
        [DataMember] public int? SortBy { get; set; }
        [DataMember] public bool SortDescending { get; set; }
        /// <summary>Hours of the last shift of the capture time, negative to go back. Suggested again the next time.</summary>
        [DataMember] public int ShiftHours { get; set; }
        [DataMember] public double WindowWidth { get; set; }
        [DataMember] public double WindowHeight { get; set; }
        [DataMember] public bool Maximized { get; set; }
        [DataMember] public bool ShowStrip { get; set; }
        /// <summary>The user closed the panel on the right, for a larger picture.</summary>
        [DataMember] public bool HideDetails { get; set; }
        /// <summary>Sections of functions on the left that the user closed.</summary>
        [DataMember] public List<string> ClosedSections { get; set; }
        /// <summary>The folder the main folder is compared with, or null. One for all trees, it may be anywhere.</summary>
        [DataMember] public string ReferenceFolder { get; set; }

        /// <summary>Devices whose pictures the user took, and those of others. See CameraChoice.Key.</summary>
        [DataMember] public List<string> OwnCameras { get; set; }
        [DataMember] public List<string> OtherCameras { get; set; }

        static string FilePath { get { return Path.Combine(DataFolder, "settings.json"); } }

        void FillDefaults()
        {
            if (RecentFolders == null) RecentFolders = new List<string>();
            if (TargetsByFolder == null) TargetsByFolder = new List<FolderTargets>();
            if (BaseFolders == null) BaseFolders = new List<string>();
            if (DoneFolders == null) DoneFolders = new List<string>();
            if (OwnCameras == null) OwnCameras = new List<string>();
            if (OtherCameras == null) OtherCameras = new List<string>();
            if (ClosedSections == null) ClosedSections = new List<string>();
            if (SortBy == null) { SortBy = 1; SortDescending = false; }
            if (ThumbSize < 100 || ThumbSize > 260) ThumbSize = 160;
            if (ShiftHours == 0 || Math.Abs((long)ShiftHours) > 999999) ShiftHours = 1;
            if (WindowWidth < 900) WindowWidth = 1400;
            if (WindowHeight < 560) WindowHeight = 860;
        }

        /// <summary>Empty until the user creates a folder.</summary>
        public List<Target> TargetsOf(string folder)
        {
            FolderTargets f = TargetsByFolder.Find(t => FileOps.Same(t.Folder, folder));
            if (f == null)
            {
                f = new FolderTargets { Folder = folder, Targets = new List<Target>() };
                TargetsByFolder.Add(f);
            }
            return f.Targets;
        }

        /// <summary>Keeps keys and lists when a folder was moved or renamed.</summary>
        public void FolderMoved(string from, string to)
        {
            Target t = TargetsOf(Path.GetDirectoryName(from)).Find(x => FileOps.Same(x.Name, Path.GetFileName(from)));
            if (t != null)
            {
                if (FileOps.Same(Path.GetDirectoryName(from), Path.GetDirectoryName(to))) t.Name = Path.GetFileName(to);
                else
                {
                    TargetsOf(Path.GetDirectoryName(from)).Remove(t);
                    Place(TargetsOf(Path.GetDirectoryName(to)), Path.GetFileName(to), t.Number);
                }
            }
            for (int i = 0; i < BaseFolders.Count; i++)
                if (FileOps.IsInside(BaseFolders[i], from)) BaseFolders[i] = to + BaseFolders[i].Substring(from.Length);
            if (FileOps.IsInside(ReferenceFolder, from)) ReferenceFolder = to + ReferenceFolder.Substring(from.Length);
            for (int i = 0; i < DoneFolders.Count; i++)
                if (FileOps.IsInside(DoneFolders[i], from)) DoneFolders[i] = to + DoneFolders[i].Substring(from.Length);
            foreach (FolderTargets f in TargetsByFolder)
                if (FileOps.IsInside(f.Folder, from)) f.Folder = to + f.Folder.Substring(from.Length);
        }

        /// <summary>The folder itself and all folders below it that have a number.</summary>
        public List<KeyValuePair<string, int>> NumberedInside(string path)
        {
            return TargetsByFolder.SelectMany(f => f.Targets.Select(t => new KeyValuePair<string, int>(Path.Combine(f.Folder, t.Name), t.Number))).Where(p => FileOps.IsInside(p.Key, path)).ToList();
        }

        /// <summary>Gives a restored folder its old number back.</summary>
        public void AddNumber(string path, int number)
        {
            List<Target> list = TargetsOf(Path.GetDirectoryName(path));
            string name = Path.GetFileName(path);
            if (number <= 0 || !list.Any(t => t.Number == number && !FileOps.Same(t.Name, name))) list.RemoveAll(t => FileOps.Same(t.Name, name));
            Place(list, name, number);
        }

        /// <summary>Gives a folder the key 1 to 9. A key that another folder has is not taken away, the folder then has none.</summary>
        public static void Place(List<Target> list, string name, int number)
        {
            if (number < 1 || number > 9 || list.Any(t => t.Number == number || FileOps.Same(t.Name, name))) return;
            list.Add(new Target { Name = name, Number = number });
        }

        public static Settings Load()
        {
            Settings s = null;
            try
            {
                if (File.Exists(FilePath))
                    using (FileStream fs = File.OpenRead(FilePath))
                        s = (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(fs);
            }
            catch (SerializationException)
            {
                // Keep the unreadable file for repair instead of overwriting it.
                File.Copy(FilePath, FilePath + ".broken", true);
            }
            if (s == null) s = new Settings();
            s.FillDefaults();
            return s;
        }

        public void Save()
        {
            TargetsByFolder.RemoveAll(t => t.Targets.Count == 0);
            Directory.CreateDirectory(DataFolder);
            using (MemoryStream ms = new MemoryStream())
            {
                using (XmlDictionaryWriter w = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, false, true))
                    new DataContractJsonSerializer(typeof(Settings)).WriteObject(w, this);
                File.WriteAllBytes(FilePath, ms.ToArray());
            }
        }
    }
}
