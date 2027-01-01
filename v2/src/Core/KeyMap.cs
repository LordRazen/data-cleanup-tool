using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Input;

namespace PhotoSorter.Core
{
    /// <summary>A key with Ctrl and Shift, or none (Key.None).</summary>
    public struct KeyCombo
    {
        public Key Key;
        public ModifierKeys Mod;
        public KeyCombo(Key key, ModifierKeys mod = ModifierKeys.None) { Key = key; Mod = mod; }

        public bool IsEmpty { get { return Key == Key.None; } }
        public bool Is(Key key, ModifierKeys mod) { return Key != Key.None && Key == key && Mod == mod; }
        public bool Is(KeyCombo o) { return Is(o.Key, o.Mod); }

        /// <summary>For the file, the same in every language.</summary>
        public string ToText() { return ((Mod & ModifierKeys.Control) != 0 ? "Ctrl+" : "") + ((Mod & ModifierKeys.Shift) != 0 ? "Shift+" : "") + Key; }

        /// <summary>None if the text is no key.</summary>
        public static KeyCombo Parse(string text)
        {
            KeyCombo c = new KeyCombo();
            foreach (string part in (text ?? "").Split('+').Select(p => p.Trim()))
            {
                Key key;
                if (part == "Ctrl") c.Mod |= ModifierKeys.Control;
                else if (part == "Shift") c.Mod |= ModifierKeys.Shift;
                else if (c.Key == Key.None && part.Length > 0 && !char.IsDigit(part[0]) && Enum.TryParse(part, true, out key)) c.Key = key;
                else return new KeyCombo();
            }
            return KeyMap.IsAllowed(c.Key) ? c : new KeyCombo();
        }

        /// <summary>As it is printed on the keyboard.</summary>
        public string Label
        {
            get { return IsEmpty ? "" : ((Mod & ModifierKeys.Control) != 0 ? "Strg+" : "") + ((Mod & ModifierKeys.Shift) != 0 ? "Umschalt+" : "") + NameOf(Key); }
        }

        static readonly Dictionary<Key, string> names = new Dictionary<Key, string>
        {
            { Key.Space, "Leertaste" }, { Key.Enter, "Enter" }, { Key.Escape, "Esc" }, { Key.Back, "Rücktaste" }, { Key.Insert, "Einfg" }, { Key.Delete, "Entf" },
            { Key.Home, "Pos1" }, { Key.End, "Ende" }, { Key.PageUp, "Bild auf" }, { Key.PageDown, "Bild ab" }, { Key.Pause, "Pause" }, { Key.PrintScreen, "Druck" },
            { Key.Left, "Pfeil links" }, { Key.Right, "Pfeil rechts" }, { Key.Up, "Pfeil hoch" }, { Key.Down, "Pfeil runter" },
            { Key.Add, "Num +" }, { Key.Subtract, "Num -" }, { Key.Multiply, "Num *" }, { Key.Divide, "Num /" }, { Key.Decimal, "Num ," }
        };

        static string NameOf(Key key)
        {
            string name;
            if (names.TryGetValue(key, out name)) return name;
            if (key >= Key.D0 && key <= Key.D9) return (key - Key.D0).ToString();
            if (key >= Key.NumPad0 && key <= Key.NumPad9) return "Num " + (key - Key.NumPad0);
            // Umlauts and signs depend on the keyboard.
            char c = key.ToString().StartsWith("Oem", StringComparison.Ordinal) ? ShellInterop.CharOf(key) : '\0';
            return c > ' ' ? char.ToUpper(c).ToString() : key.ToString();
        }
    }

    /// <summary>Something a key can do. The first default key also stands for the command in MainWindow.Do.</summary>
    public class KeyCommand
    {
        public string Id, Group, Name;
        public KeyCombo[] Defaults;
        /// <summary>Works with Shift as well, mostly to extend the selection.</summary>
        public bool WithShift;
        /// <summary>The first key always stays: without it there would be no way back.</summary>
        public bool IsFixed;
        public Key Key { get { return Defaults[0].Key; } }
        public ModifierKeys Mod { get { return Defaults[0].Mod; } }
    }

    /// <summary>Which key does what: the defaults and the changes of the user.</summary>
    public class KeyMap
    {
        public const int Slots = 2;
        public static readonly List<KeyCommand> Commands = new List<KeyCommand>();
        static readonly KeyMap standard;
        public static KeyMap Current;

        static KeyMap()
        {
            const ModifierKeys ctrl = ModifierKeys.Control;
            string g = "Ansicht";
            Add(g, "View", "Einzelbild ein und aus", Key.Enter).WithShift = true;
            KeyCommand back = Add(g, "Back", "Zurück zum Raster, dann zu den Ordnern", Key.Escape);
            back.WithShift = back.IsFixed = true;
            Add(g, "Faster", "Video schneller", Key.OemPlus).Defaults[1] = new KeyCombo(Key.Add);
            Add(g, "Slower", "Video langsamer", Key.OemMinus).Defaults[1] = new KeyCombo(Key.Subtract);
            Add(g, "Fullscreen", "Vollbild", Key.F11);
            Add(g, "Search", "Suchen", Key.F, ctrl);
            Add(g, "Refresh", "Ordner neu einlesen", Key.F5);
            Add(g, "Help", "Hilfe", Key.F1);
            g = "Bewegen";
            Add(g, "Left", "Vorheriges Bild", Key.Left).WithShift = true;
            Add(g, "Right", "Nächstes Bild", Key.Right).WithShift = true;
            Add(g, "Up", "Zeile hoch, vorheriger Ordner", Key.Up).WithShift = true;
            Add(g, "Down", "Zeile runter, nächster Ordner", Key.Down).WithShift = true;
            Add(g, "PageUp", "Seite hoch", Key.PageUp).WithShift = true;
            Add(g, "PageDown", "Seite runter", Key.PageDown).WithShift = true;
            Add(g, "First", "Erstes Bild", Key.Home).WithShift = true;
            Add(g, "Last", "Letztes Bild", Key.End).WithShift = true;
            g = "Dateien";
            Add(g, "Favorite", "Favorit", Key.B).Defaults[1] = new KeyCombo(Key.Insert);
            Add(g, "Delete", "Löschen (Dateien oder Ordner)", Key.Delete);
            Add(g, "Rename", "Umbenennen (Dateien oder Ordner)", Key.F2);
            Add(g, "Group", "Sofort in neuen Ordner, Video anhalten", Key.Space);
            Add(g, "Similar", "Ähnliche Bilder", Key.S);
            Add(g, "RotateLeft", "Nach links drehen", Key.L, ctrl);
            Add(g, "RotateRight", "Nach rechts drehen", Key.R, ctrl);
            Add(g, "Straighten", "Gerade ausrichten", Key.G, ctrl);
            Add(g, "SelectAll", "Alles auswählen", Key.A, ctrl);
            Add(g, "Cut", "Ausschneiden (Dateien oder Ordner)", Key.X, ctrl);
            Add(g, "Copy", "Kopieren (Dateien oder Ordner)", Key.C, ctrl);
            Add(g, "Paste", "Einfügen aus der Zwischenablage", Key.V, ctrl);
            Add(g, "Undo", "Rückgängig", Key.Z, ctrl);
            Add(g, "Redo", "Wiederholen", Key.Y, ctrl);
            g = "Ordner";
            Add(g, "OpenFolder", "Ordner öffnen", Key.O, ctrl);
            Add(g, "MarkBase", "Als Hauptordner markieren", Key.H);
            Add(g, "OpenBase", "Hauptordner öffnen", Key.H, ModifierKeys.Shift);
            Add(g, "Reference", "Als Referenzordner markieren", Key.R);
            Add(g, "Done", "Als erledigt markieren", Key.E);
            Add(g, "NewFolder", "Neuer Unterordner", Key.N);
            Add(g, "Dissolve", "Ordner auflösen", Key.X);
            g = "Funktionen";
            Add(g, "Initialize", "Initialisierung", Key.I);
            Add(g, "Finalize", "Finalisierung", Key.F);
            g = "Zifferntasten";
            for (int i = 1; i <= 9; i++) Add(g, "Digit" + i, "In Ordner " + i + " verschieben", Key.D0 + i).Defaults[1] = new KeyCombo(Key.NumPad0 + i);
            standard = new KeyMap(null);
            Current = standard;
        }

        static KeyCommand Add(string group, string id, string name, Key key, ModifierKeys mod = ModifierKeys.None)
        {
            KeyCommand c = new KeyCommand { Id = id, Group = group, Name = name, Defaults = new KeyCombo[Slots] };
            c.Defaults[0] = new KeyCombo(key, mod);
            Commands.Add(c);
            return c;
        }

        readonly Dictionary<string, KeyCombo[]> keys = new Dictionary<string, KeyCombo[]>();
        /// <summary>Of a newer version of the program. They stay in the file.</summary>
        readonly Dictionary<string, List<string>> unknown = new Dictionary<string, List<string>>();

        /// <summary>changes: see Preferences.Keys. Null for the defaults.</summary>
        public KeyMap(Dictionary<string, List<string>> changes)
        {
            changes = changes ?? new Dictionary<string, List<string>>();
            foreach (KeyValuePair<string, List<string>> c in changes) if (Commands.All(k => k.Id != c.Key)) unknown[c.Key] = c.Value;
            // The keys of the user come first. A default key that is in use by now is dropped.
            foreach (KeyCommand c in Commands) keys[c.Id] = new KeyCombo[Slots];
            foreach (KeyCommand c in Commands.Where(c => c.IsFixed)) keys[c.Id][0] = c.Defaults[0];
            foreach (KeyCommand c in Commands.Where(c => changes.ContainsKey(c.Id))) Fill(c, (changes[c.Id] ?? new List<string>()).Select(KeyCombo.Parse));
            foreach (KeyCommand c in Commands.Where(c => !changes.ContainsKey(c.Id))) Fill(c, c.Defaults);
        }

        void Fill(KeyCommand c, IEnumerable<KeyCombo> wanted)
        {
            foreach (KeyCombo k in wanted)
            {
                int free = Array.FindIndex(keys[c.Id], x => x.IsEmpty);
                if (!k.IsEmpty && free >= 0 && Owner(k) == null) keys[c.Id][free] = k;
            }
        }

        /// <summary>Only what differs from the defaults.</summary>
        public Dictionary<string, List<string>> Changes()
        {
            Dictionary<string, List<string>> d = new Dictionary<string, List<string>>(unknown);
            foreach (KeyCommand c in Commands.Where(IsChanged)) d[c.Id] = keys[c.Id].Where(k => !k.IsEmpty).Select(k => k.ToText()).ToList();
            return d;
        }

        public KeyMap Copy() { return new KeyMap(Changes()); }
        public bool IsChanged(KeyCommand c) { return !keys[c.Id].SequenceEqual(c.Defaults); }
        public bool HasChanges { get { return Commands.Any(IsChanged); } }
        public KeyCombo KeyAt(string id, int slot) { return keys[id][slot]; }

        KeyCommand Owner(KeyCombo k) { return Commands.Find(c => keys[c.Id].Any(x => x.Is(k))); }

        /// <summary>The command of a pressed key, or null. mod becomes what the command expects.</summary>
        public KeyCommand Find(Key key, ref ModifierKeys mod)
        {
            KeyCommand c = Owner(new KeyCombo(key, mod));
            if (c != null) { mod = c.Mod; return c; }
            if (mod != ModifierKeys.Shift) return null;
            c = Owner(new KeyCombo(key));
            return c != null && c.WithShift ? c : null;
        }

        /// <summary>A default key the user took away. It must do nothing, not even what Windows does with it.</summary>
        public static bool IsStandard(Key key, ModifierKeys mod) { return standard.Find(key, ref mod) != null; }

        static readonly Key[] forbidden = { Key.None, Key.Tab, Key.LWin, Key.RWin, Key.Apps, Key.CapsLock, Key.NumLock, Key.Scroll, Key.System, Key.ImeProcessed, Key.DeadCharProcessed, Key.F10 };
        public static bool IsModifier(Key key) { return key >= Key.LeftShift && key <= Key.RightAlt; }
        public static bool IsAllowed(Key key) { return !forbidden.Contains(key) && !IsModifier(key); }

        /// <summary>Gives a command a key. Returns why this is not possible, or null. loser: the command that had the key until now.</summary>
        public string Assign(KeyCommand c, int slot, KeyCombo k, out KeyCommand loser)
        {
            loser = null;
            if (!IsAllowed(k.Key)) return "Diese Taste lässt sich nicht belegen.";
            if ((k.Mod & ~(ModifierKeys.Control | ModifierKeys.Shift)) != 0) return "Kombinationen mit Alt oder der Windows-Taste gehen nicht.";
            if (c.IsFixed && slot == 0) return "„" + c.Defaults[0].Label + "“ ist fest belegt.";
            KeyCommand owner = Owner(k);
            if (owner != null && owner.IsFixed && keys[owner.Id][0].Is(k)) return "„" + k.Label + "“ ist fest belegt.";
            KeyCommand plain = k.Mod == ModifierKeys.Shift ? Owner(new KeyCombo(k.Key)) : null;
            if (plain != null && plain.WithShift) return "„" + k.Label + "“ gehört schon zu „" + plain.Name + "“.";
            if (owner != null)
            {
                // The slot keeps its place, so that both keys of a command can be swapped.
                int old = Array.FindIndex(keys[owner.Id], x => x.Is(k));
                keys[owner.Id][old] = new KeyCombo();
                if (owner != c) { loser = owner; Close(owner); }
            }
            keys[c.Id][slot] = k;
            Close(c);
            return null;
        }

        public void Clear(KeyCommand c, int slot)
        {
            if (c.IsFixed && slot == 0) return;
            keys[c.Id][slot] = new KeyCombo();
            Close(c);
        }

        /// <summary>No gap before the second key.</summary>
        void Close(KeyCommand c) { keys[c.Id] = keys[c.Id].Where(k => !k.IsEmpty).Concat(new KeyCombo[Slots]).Take(Slots).ToArray(); }

        // ---------------------------------------------------------------- texts

        /// <summary>The first key, or an empty text.</summary>
        public string Label(string id) { return keys[id][0].Label; }

        public string Labels(string id, string between) { return string.Join(between, keys[id].Where(k => !k.IsEmpty).Select(k => k.Label)); }

        /// <summary>The key a text means by the name of a default key, e.g. "F2" for renaming.</summary>
        public string Now(string label)
        {
            foreach (KeyCommand c in Commands)
                for (int i = 0; i < Slots; i++)
                    if (c.Defaults[i].Label == label)
                    {
                        string now = keys[c.Id][i].Label;
                        return now.Length > 0 ? now : Label(c.Id).Length > 0 ? Label(c.Id) : "nicht belegt";
                    }
            return label;
        }

        // Names in quotes and file names stay as they are.
        static readonly Regex inText = new Regex(@"„[^“]*“|(?<![\w+\\:.-])(Strg\+[A-Z]|Umschalt\+H|F(?:11|1|2|5)|Leertaste|Enter|Einfg|Entf|Pfeil (?:links|rechts)|[BEFHINRSX])(?![\w\\+-]|\.\w)");

        public static bool NamesKey(string text) { return text != null && inText.Matches(text).Cast<Match>().Any(m => m.Groups[1].Success); }

        /// <summary>All texts of the program name the default keys. This puts in the current ones.</summary>
        public string InText(string text)
        {
            return text == null || !HasChanges ? text : inText.Replace(text, m => m.Groups[1].Success ? Now(m.Value) : m.Value);
        }
    }
}
