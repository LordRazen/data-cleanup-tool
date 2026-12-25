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
        [DataMember] public double ThumbSize { get; set; }
        [DataMember] public int SortIndex { get; set; }
        [DataMember] public bool SortDescending { get; set; }
        [DataMember] public double WindowWidth { get; set; }
        [DataMember] public double WindowHeight { get; set; }
        [DataMember] public bool Maximized { get; set; }

        static string FilePath { get { return Path.Combine(DataFolder, "settings.json"); } }

        void FillDefaults()
        {
            if (RecentFolders == null) RecentFolders = new List<string>();
            if (TargetsByFolder == null) TargetsByFolder = new List<FolderTargets>();
            if (ThumbSize < 100 || ThumbSize > 260) ThumbSize = 160;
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
                    TargetsOf(Path.GetDirectoryName(to)).Add(new Target { Name = Path.GetFileName(to) });
                }
            }
            foreach (FolderTargets f in TargetsByFolder)
                if (FileOps.IsInside(f.Folder, from)) f.Folder = to + f.Folder.Substring(from.Length);
        }

        /// <summary>The folder itself and all folders below it that have a number.</summary>
        public List<string> NumberedInside(string path)
        {
            return TargetsByFolder.SelectMany(f => f.Targets.Select(t => Path.Combine(f.Folder, t.Name))).Where(p => FileOps.IsInside(p, path)).ToList();
        }

        public void AddNumber(string path)
        {
            List<Target> list = TargetsOf(Path.GetDirectoryName(path));
            string name = Path.GetFileName(path);
            if (!list.Any(t => FileOps.Same(t.Name, name))) list.Add(new Target { Name = name });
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
