using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace PhotoSorter.Core
{
    /// <summary>
    /// What the user changed in the settings dialog, in data/preferences.json. Only what differs from the default is written, without any
    /// change there is no file. settings.json holds what the program remembers by itself. A new kind of setting is a new optional member here.
    /// </summary>
    [DataContract]
    public class Preferences
    {
        /// <summary>Changed keys: name of the command and its keys, e.g. "Favorite": ["B", "Ctrl+D"]. An empty list means no key.</summary>
        [DataMember(EmitDefaultValue = false)] public Dictionary<string, List<string>> Keys { get; set; }

        bool IsDefault { get { return Keys == null || Keys.Count == 0; } }

        public static string FilePath { get { return Path.Combine(Settings.DataFolder, "preferences.json"); } }

        static DataContractJsonSerializer Serializer { get { return new DataContractJsonSerializer(typeof(Preferences), new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }); } }

        public static Preferences Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    using (FileStream fs = File.OpenRead(FilePath)) return (Preferences)Serializer.ReadObject(fs) ?? new Preferences();
            }
            catch (SerializationException)
            {
                // Keep the unreadable file for repair instead of overwriting it.
                File.Copy(FilePath, FilePath + ".broken", true);
            }
            return new Preferences();
        }

        public void Save()
        {
            if (IsDefault) { if (File.Exists(FilePath)) File.Delete(FilePath); return; }
            Directory.CreateDirectory(Settings.DataFolder);
            using (MemoryStream ms = new MemoryStream())
            {
                using (XmlDictionaryWriter w = JsonReaderWriterFactory.CreateJsonWriter(ms, Encoding.UTF8, false, true)) Serializer.WriteObject(w, this);
                File.WriteAllBytes(FilePath, ms.ToArray());
            }
        }
    }
}
