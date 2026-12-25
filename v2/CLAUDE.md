# Foto-Sortierer (v2)

Windows-Programm, das das Sortieren von Fotos und Videos einfach macht. Es wächst in Runden nach den Wünschen des Nutzers.

## 1. Arbeitsweise

- **Nur in `v2` arbeiten.** Den Ordner `v1` ignorieren: nicht lesen, nicht ändern, nichts übernehmen.
- **Diese Datei pflegen.** Sie beschreibt den gültigen Stand, nicht den Verlauf. Neue Anweisungen in den passenden Bereich einarbeiten, Überholtes löschen. `README.md` ist die Anleitung für den Nutzer.
- **`TODO.md`** im Hauptordner des Repos: umgesetzte Punkte dort entfernen.
- **Sprache:** Antworten und Oberfläche deutsch, Code und Kommentare englisch.
- **Entscheidungsspielraum:** Framework und Gestaltung entscheidet Claude, sinnvolle Ergänzungen sind willkommen.
- **Nie mit echten Fotos des Nutzers testen.** Das offene Programm des Nutzers nie beenden.

## 2. Anforderungen

### 2.1 Aufteilung

- **Links:** Ordnerbaum, „Ordner hinzufügen“, Funktionen. Es gibt nur diese eine Ordnerliste.
- **Mitte:** Raster oder Einzelbild.
- **Rechts:** nur Bildinformationen: Vorschau, Drehen, Umbenennen, Öffnen, Details.
- **Obere Leiste**, unterteilt wie der Bereich darunter:
  - links: Ordner öffnen, Verlauf, Rückgängig
  - Mitte: Suchfeld linksbündig. Filter, Kamera, Sortierung, Ansicht, Vorschauleiste und Vollbild rechtsbündig
  - rechts: leer
- Schöne, dunkle, neutral graue Oberfläche, eine Akzentfarbe, keine unterschiedlichen Ordnerfarben.

### 2.2 Ordner

- Das Programm arbeitet nur mit den Dateien direkt im gewählten Ordner, nie mit Unterordnern.
- Hinter jedem Ordnernamen steht die Anzahl der Dateien in Klammern.
- Standardmäßig wird kein Ordner angelegt. Eigene Ordner erstellt der Nutzer per Button (N).
- Ordner per Drag and Drop verschieben. Kontextmenü auf der ganzen Zeile: neuer Unterordner, umbenennen, löschen, Zifferntaste, im Explorer öffnen.

### 2.3 Zifferntasten 1 bis 9

- Alle Unterordner des gewählten Ordners bekommen automatisch eine Taste, sie steht im Baum. Ausgenommen sind die Ordner aus 2.4.
- Vergabe in der Reihenfolge des Erstellens. Eine Nummer ändert sich nie, auch nicht nach Neustart, Löschen oder Rückgängig.
- Lücken werden erst nach der 9 gefüllt. Weitere Ordner haben keine Taste.
- Hat der gewählte Ordner keine Unterordner, gelten die Tasten des übergeordneten Ordners weiter.

### 2.4 Ordner mit Funktion

| Ordner | Ort | Auslöser |
|---|---|---|
| `_Videos`, `_RAW`, `_Sonstiges` | im gewählten Ordner | nur Button links, ohne Anzahl und ohne Taste |
| `_BestOf` | im gewählten Ordner | Stern oder + |
| `_ToDelete` | **nur einmal, im obersten geöffneten Ordner** | Entf oder Button |

- Sie entstehen erst, wenn etwas hinein verschoben wird.
- Die Buttons verschieben alle passenden Dateien des gewählten Ordners. „Sonstige“ ist alles außer Foto, RAW und Video. Suche und Filter wirken dabei nicht.

### 2.5 Löschen

- Dateien und Ordner mit Inhalt kommen nach `_ToDelete`. Das Programm leert es nie.
- Leere Ordner, auch mit leeren Unterordnern, werden wirklich gelöscht. Versteckte Dateien zählen als Inhalt.
- Entf löscht den geöffneten Ordner nur, wenn er schon beim Öffnen leer war.

### 2.6 Favoriten

- Stern oben rechts auf jedem Bild, im Raster und im Einzelbild. Er **kopiert** nach `_BestOf`.
- Gefüllt, solange die Kopie im `_BestOf` des gewählten Ordners liegt. Erneuter Klick verschiebt die Kopie nach `_ToDelete`.

### 2.7 Ansicht

- **Filter:** Alle, Fotos, Videos, Sonstige. Dazu Kamera als Dropdown mit den vorhandenen Kameras, gilt bis zum Ordnerwechsel.
- **Einzelbild:** Bild immer so groß wie möglich, auch kleine werden vergrößert. Mehrere Dateien in der Vorschauleiste markieren und zusammen ziehen. Die Leiste ist ausblendbar.
- **Vollbild:** F11.

### 2.8 Bearbeiten

- **Drehen** immer verlustfrei: JPG, TIFF, PNG, BMP, MP4, MOV, M4V, 3GP.
- **Umbenennen**, bei mehreren Dateien mit Muster.
- **Rückgängig** statt Bestätigungsdialogen, für die laufende Sitzung.
- **Falsche Endung:** Hat ein Foto keine Vorschau, am Inhalt das echte Format erkennen und rechts einen Button zum Ändern der Endung anbieten. Nichts wird umgewandelt.

### 2.9 Videos

- Abspielbar, mit Abspielknopf in der Vorschau. Alle Videos haben ein Vorschaubild.
- Kann Windows ein Format nicht abspielen, Button zum Standardprogramm anbieten.

### 2.10 Start

- Das Fenster muss beim ersten Start sichtbar vorn liegen.
- Es läuft nur ein Fenster. Ein zweiter Start holt das offene nach vorn.

## 3. Technik

### 3.1 Grundlagen

- **C# und WPF auf .NET Framework 4.8**, gebaut mit dem MSBuild von Windows. Es gibt hier kein .NET SDK, Node oder Python.
- **Nur C# 5:** kein `$""`, `?.`, `nameof`, `=>`-Member, `out var`, kein `await` in `catch`/`finally`.
- `.cs` und `.ps1` als UTF-8 **mit BOM**, sonst gehen Umlaute kaputt.
- Neue Dateien unter `src/` nimmt das Projekt automatisch auf.

### 3.2 Dateien und Threads

- Nie endgültig löschen, nie überschreiben. Gleiche Namen werden zu `Name_2.jpg`. Dateidaten bleiben erhalten.
- Jede Änderung läuft über `FileOps` (Log, Rückgängig) und in `MainWindow` über `Run()` (nacheinander, im Hintergrund).
- Werte aus Dialogen und Steuerelementen **vor** `Run()` lesen, der Code darin läuft in einem anderen Thread.
- Bilder mit `FileShare.Delete` öffnen und sofort schließen. Die Videowiedergabe sperrt Dateien: vorher `StopVideo()`, `VideoFrames.Without` macht das in `Run()` für Vorschaubilder.
- Ob es einen Ordner gibt, auf der Festplatte prüfen, nie nur in `settings.json`.

### 3.3 Ordner im Code

- `mainFolder`: oberster Ordner im Baum. `folder`: angezeigter Ordner. `home`: Besitzer der Zifferntasten (`HomeOf`).
- Nummern stehen in `Target.Number` und werden in `Settings.Place` vergeben. `-1` heißt: Taste vom Nutzer entfernt.
- `OriginalSource` von Mausereignissen kann ein `Run` sein. Immer `NodeAt()` benutzen.

### 3.4 Videos

- `MediaElement` und `MediaPlayer` ignorieren die Drehangabe der Datei. Die Anzeige dreht selbst (`VideoFile.Read`).
- Drehen ändert nur die Matrix im Kopf der Videospur (`tkhd`). Bei AVI, MTS, MKV und WMV geht das nicht.
- Der Explorer liefert für iPhone-Videos kein Vorschaubild (Fehler 8004B200) und nach dem Drehen ein veraltetes. Darum nimmt `VideoFrames` ein Bild aus der Wiedergabe, etwa 1 s je Video, in eigener Warteschlange.
- Auf dem Rechner des Nutzers fehlt der HEVC-Decoder, seine Videos sind H.264 aus dem iPhone.

### 3.5 Start

- Aus einer `.cmd` gestartet liegt das Fenster sonst oft hinten: `ShellInterop.BringToFront` nicht entfernen.
- Windows hält jede neue Exe beim ersten Start rund 10 s zurück. `build.cmd` startet sie darum einmal mit `--check`.
- Zwei Fenster würden sich gegenseitig die Einstellungen überschreiben (`App.IsFirst`).

### 3.6 Aufbau

| Pfad | Inhalt |
|---|---|
| `src/App.xaml(.cs)`, `src/Theme.xaml`, `src/App.ico` | Start, Farben und Stile, Programmsymbol |
| `src/MainWindow.xaml(.cs)` | Hauptfenster, Tasten, Auswahl, Ablauf |
| `src/Core/FileOps.cs` | Verschieben, Umbenennen, Rückgängig, Log |
| `src/Core/ImageTools.cs`, `ExifTools.cs` | Laden, Details, Drehen, EXIF |
| `src/Core/VideoFile.cs`, `VideoFrames.cs` | Videodrehung, Vorschaubilder aus Videos |
| `src/Core/FileType.cs` | echtes Format am Inhalt erkennen |
| `src/Core/Favorites.cs` | Kopien in `_BestOf` erkennen (Datum plus Größe oder Name) |
| `src/Core/PhotoItem.cs`, `FolderNode.cs` | Listeneintrag mit Thumbnail-Lader, Ordnerbaum |
| `src/Core/Settings.cs` | Einstellungen, Zifferntasten |
| `src/Core/ShellInterop.cs` | Windows-Shell und Fenster |
| `src/Controls/`, `src/Dialogs/` | Raster, Zoom-Bild, Dialoge |
| `data/` | `settings.json`, `Logs/` (nicht in Git) |

## 4. Bauen und testen

- **Bauen:** `build.cmd`. Warnung MSB3644 ist normal. MSB3027 heißt: Das Programm ist beim Nutzer offen. Die neue Exe liegt dann in `obj\Release`, `Start.cmd` übernimmt sie beim nächsten Start.
- **Testen:** beide Teile parallel starten, zusammen unter einer Minute. Bei offenem Programm mit `-Exe obj\Release\PhotoSorter.exe`.
  `powershell -NoProfile -ExecutionPolicy Bypass -STA -File tests\SelfTest.ps1 -Part Core` und `-Part Ui`
- `-ShotFolder <Ordner>` speichert Screenshots. Nach Änderungen an der Oberfläche ansehen.
- `-VideoFolder <Ordner>` testet die Wiedergabe mit `h264.mov` und `hevc.mov` (mit ffmpeg aus dem ImageMagick-Ordner erzeugbar).
- Beim Vollbildtest ist kurz ein Fenster zu sehen.

## 5. Offen

- Nicht automatisch getestet: HEIC, echte RAW-Dateien, Ziehen mit echter Maus, sehr große Ordner.
- Der Test „Undo restores empty folders and number“ schlug einmal ohne erkennbare Ursache fehl.
- Unbeantwortet: Soll „Ordner hinzufügen“ in einem Ordner ohne Unterordner darin statt daneben anlegen?
- Ideen: Doubletten finden, nach Aufnahmedatum gruppieren, Bildvergleich.
