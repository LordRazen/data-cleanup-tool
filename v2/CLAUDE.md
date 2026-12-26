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

- **Links:** Ordnerbaum, „Ordner hinzufügen“, dann drei Bereiche, die sich über ihre Überschrift auf- und zuklappen lassen (anfangs offen, gespeichert in `Settings.ClosedSections`): „Hauptordner-Funktionsgruppen“ (Initialisieren), „Hauptordner-Funktionen“ (Video-Sammlung, RAW-Sammlung, Sonstige Dateien sammeln, Ähnliche Bilder, Doubletten im selben Ordner, iPhone-Originale, RAW-Cleanup, Alles in den Hauptordner mit rotem Symbol, weil es alles zurücksetzt), „Referenz-Ordner-Funktionen“ (Doubletten im Referenzordner). Es gibt nur diese eine Ordnerliste. Der Baum ist von Anfang an ganz aufgeklappt (höchstens 500 Ordner, `OpenTree`). Was der Nutzer zuklappt, bleibt zu.
- **Mitte:** Raster oder Einzelbild.
- **Rechts:** nur Bildinformationen: Vorschau, Drehen, Umbenennen, Öffnen, Details.
- **Obere Leiste**, unterteilt wie der Bereich darunter:
  - links: Ordner öffnen, Verlauf, Rückgängig
  - Mitte: Suchfeld linksbündig. Filter, Kamera, Sortierung, Ansicht, Vorschauleiste und Vollbild rechtsbündig
  - rechts: leer
- Schöne, dunkle, neutral graue Oberfläche, eine Akzentfarbe, keine unterschiedlichen Ordnerfarben, mit drei Ausnahmen im Baum: die Ordner aus 2.5 sind blau (`FolderNode.IsSystem`), davon `__ToDelete` samt allen Ordnern darin grau (`IsSortedOut`), der Hauptordner samt Schild „Haupt“ ist grün (`IsBase`), alles außerhalb des Hauptordners ist grau (`IsOutside`).
- **Meldungen** (auch „Rückgängig“) stehen einzeilig in der Statusleiste unten, zwischen Dateianzahl und Zoom, nie über den Bildern (`ShowToast`). Was nicht hineinpasst, zeigt der Tooltip.
- Tastenkürzel links sehen aus wie echte Tasten: abgerundetes Quadrat mit Schattenkante unten (`KeyCap`).

### 2.2 Ordner

- Das Programm arbeitet nur mit den Dateien direkt im gewählten Ordner, nie mit Unterordnern. Ausnahmen: beide Doubletten-Funktionen, „RAW-Cleanup“, „Alles in den Hauptordner“ und „Initialisieren“.
- Ein Klick auf einen Ordner führt immer in die Rasteransicht, auch beim schon geöffneten.
- **E** markiert den angezeigten Ordner als erledigt, nochmal E hebt es auf (auch im Kontextmenü). Das Ordnersymbol bekommt einen kleinen grünen Kreis mit Haken (`FolderNode.IsDone`), sonst ändert sich nichts. Bleibt gespeichert (`Settings.DoneFolders`), auch beim Verschieben und Umbenennen. Kommen neue Dateien direkt in den Ordner, verliert er die Markierung von selbst (`ReopenFolders`), Rückgängig stellt sie wieder her.
- Hinter jedem Ordnernamen steht die Anzahl der Dateien in Klammern.
- Standardmäßig wird kein Ordner angelegt. Eigene Ordner erstellt der Nutzer per Button (N).
- Ordner per Drag and Drop verschieben. Kontextmenü auf der ganzen Zeile: neuer Unterordner, umbenennen, löschen, Zifferntaste, im Explorer öffnen.

### 2.3 Hauptordner

- Jeder Ordner lässt sich per Rechtsklick als „Hauptordner“ markieren, höchstens einer je geöffnetem Baum. Er ist im Baum gekennzeichnet, die Markierung bleibt gespeichert.
- Ist einer markiert, gelten Zifferntasten für **seine** Unterordner, und alle Ordner mit Funktion (auch `__ToDelete`) entstehen **in ihm**, egal welcher Ordner angezeigt wird.
- Ordner neben dem Hauptordner klappen beim Markieren und beim Öffnen des Baums automatisch zu. Ordner darüber bleiben offen, sonst wäre er nicht zu sehen. Was der Nutzer danach aufklappt, bleibt offen. Ohne Markierung klappen sie wieder auf.
- **Ohne markierten Hauptordner sind alle Funktionen links deaktiviert**, auch S. Ein Hinweis erklärt es (`BaseHint`). Der Ersatz `FunctionRoot` gilt dann nur noch für Entf und Favoriten.
- Die Funktionen nehmen weiterhin die Dateien des angezeigten Ordners. Ausnahmen: „Alles in den Hauptordner“, „Initialisieren“, „Doubletten im Referenzordner“ und „RAW-Cleanup“.
- **N** und „Ordner hinzufügen“ erstellen immer **im gewählten Ordner**, unabhängig vom Hauptordner. Sind mehrere Dateien markiert, verschiebt Enter sie gleich hinein („Nur erstellen“ bleibt als zweiter Button). Bei einer Datei wird nur auf Wunsch verschoben, weil fast immer eine markiert ist.
- **H** legt den angezeigten Ordner als neuen Hauptordner fest, auf dem Hauptordner selbst hebt H die Markierung auf. Umschalt+H öffnet den Hauptordner (Raster).
- Ohne Markierung ist der oberste geöffnete Ordner der Hauptordner für alle Ordner mit Funktion (`FunctionRoot`). Zifferntasten: siehe 2.4.

### 2.4 Zifferntasten 1 bis 9

- Alle Unterordner des gewählten Ordners bekommen automatisch eine Taste, sie steht im Baum. Ausgenommen sind die Ordner aus 2.5.
- Vergabe in der Reihenfolge des Erstellens. Eine Nummer ändert sich nie, auch nicht nach Neustart, Löschen oder Rückgängig.
- Lücken werden erst nach der 9 gefüllt. Weitere Ordner haben keine Taste.
- Hat der gewählte Ordner keine Unterordner, gelten die Tasten des übergeordneten Ordners weiter.

### 2.5 Ordner mit Funktion

Alle liegen im Hauptordner, nie im angezeigten Unterordner. `Sonstiges`, `Doublets`, `iPhone-Originale` und `RAW` liegen darin in `__ToDelete`.

| Ordner | Auslöser |
|---|---|
| `_Videos`, `_RAW`, `__ToDelete\Sonstiges` | nur Button links, ohne Anzahl und ohne Taste |
| `_BestOf` | Stern oder + |
| `__ToDelete` | Entf, Rechtsklick oder Ziehen. Links gibt es dafür bewusst **keinen** Button |
| `__ToDelete\Doublets` | „Doubletten im selben Ordner“, „Doubletten im Referenzordner“ |
| `__ToDelete\iPhone-Originale` | „iPhone-Originale aussortieren“ |
| `__ToDelete\RAW` | „RAW-Cleanup“ |

- Sie entstehen erst, wenn etwas hinein verschoben wird.
- Alte Namen: `_ToDelete`, `_Doublets`, `__Doublets`, `_Sonstiges`. Vorhandene Ordner werden nicht umbenannt oder verschoben. Die ersten drei sind grau, ohne Taste und ohne Doublettensuche, `_Sonstiges` bleibt blau und ohne Taste.
- „Video-Sammlung“, „RAW-Sammlung“ und „Sonstige Dateien sammeln“ verschieben alle passenden Dateien des gewählten Ordners. „Sonstige“ ist alles außer Foto, RAW und Video. Suche und Filter wirken dabei nicht.

**Doubletten im selben Ordner:** nur absolut eindeutige, also Byte für Byte gleiche Dateien (keine Ähnlichkeit) im angezeigten Ordner **und allen Unterordnern**, auch ordnerübergreifend, alle Dateitypen. Ausgenommen sind `_BestOf` (gewollte Kopien) und `__ToDelete` (darf nie als Original gelten) sowie Verknüpfungen auf Ordner. Die Datei mit dem ältesten Erstelldatum bleibt, die anderen kommen nach `__ToDelete\Doublets`. Für ein Bild dort steht rechts der anklickbare Pfad zum Original (`Originals`, Liste `data/doublets.txt`, ersatzweise Suche nach gleichem Inhalt). Fortschrittsbalken mit Abbrechen. Technik: `DuplicateSearch`, erst Größe, dann SHA-256 der ganzen Datei, vor dem Verschieben erneuter Blick auf die Platte.

**Doubletten im Referenzordner:** Dialog (`ReferenceDialog`) mit zwei Möglichkeiten: ein Ordner aus dem geöffneten Baum oder einer außerhalb. Der zuletzt gewählte ist vorgeschlagen (`Settings.ReferenceFolder`). Verschoben werden Dateien aus dem Hauptordner (mit Unterordnern), die Byte für Byte gleich im Referenzordner (mit Unterordnern) liegen, egal welche älter ist. **Der Referenzordner wird nur gelesen.** Doubletten nur innerhalb des Hauptordners oder nur innerhalb der Referenz bleiben. `_BestOf` und `__ToDelete` im Hauptordner bleiben außen vor, `__ToDelete` zählt auch in der Referenz nicht. Liegt die Referenz im Hauptordner, wird sie dort ausgelassen. Verboten: der Hauptordner selbst, ein Ordner darum, aussortierte Ordner (`ReferenceProblem`). Führt ein zweiter Pfad (Verknüpfung, Netzwerk) zur selben Datei, bleibt sie (`ShellInterop.FileIdentity`). Ein Ordnerwechsel bricht diese Suche nicht ab. Der Pfad zum Original öffnet außerhalb des Baums den Explorer. Nicht Teil von „Initialisieren“.

**iPhone-Originale aussortieren:** `IMG_1234` wird verschoben, wenn die bearbeitete Version `IMG_E1234` im selben (angezeigten) Ordner liegt. Nur Bilder, Endung egal. Bei verschiedener Aufnahmezeit (EXIF, über 1 min) oder leerer E-Datei bleibt das Original, weil sich die Nummern wiederholen. Rechts steht der anklickbare Pfad zur E-Version (Liste `data/doublets.txt`, ersatzweise Suche nach dem Namen). Technik: `EditedPairs`.

**RAW-Cleanup:** verschiebt RAW-Dateien aus `_RAW` (mit Unterordnern) nach `__ToDelete\RAW`, wenn das zugehörige Bild nirgends mehr im Hauptordner (mit Unterordnern) liegt. Bilder neben dem Hauptordner zählen nicht. Egal welcher Ordner angezeigt wird. Bilder in `__ToDelete` gelten als gelöscht, Kopien in `_BestOf` als vorhanden, Videos und andere RAW-Dateien zählen nicht. Zuordnung über den Namen ohne Endung und ohne `_2`, `IMG_E1234` hält auch `IMG_1234`. Umbenannte Bilder werden an Aufnahmezeit und Kamera erkannt. Im Zweifel bleibt die RAW-Datei. Ist ein Ordner nicht lesbar, wird nichts verschoben. Nicht Teil von „Initialisieren“. Technik: `RawCleanup`.

**Initialisieren:** Dialog (`InitializeDialog`) mit Haken für „Alle Bilder in den Hauptordner“, „Video-Sammlung“, „RAW-Sammlung“, „Sonstige Dateien sammeln“, „Doubletten im selben Ordner“ und „iPhone-Originale aussortieren“, alle standardmäßig an. Die gewählten Funktionen laufen in dieser Reihenfolge, immer im Hauptordner. Ein einziges Rückgängig für alles (`FileOps.Append`), Fortschritt mit Abbrechen.

**Alles in den Hauptordner:** verschiebt alle Dateien aus allen Unterordnern (jede Tiefe) direkt in den Hauptordner und löst die leeren Ordner auf, egal welcher Ordner angezeigt wird. Gilt für **alle** Ordner, auch `__ToDelete` und `_BestOf`. Versteckte Dateien ziehen mit um. Versteckte Ordner und Verknüpfungen bleiben, ebenso die Ordner darum. Gesperrt für das Windows-Laufwerk. Rückgängig stellt Ordner und Zifferntasten wieder her. Technik: `FileOps.Flatten`.

**Ähnliche Bilder gruppieren:** ein Bild auswählen, dann S oder Button. Dialog (`SimilarDialog`): oben die ähnlichen Bilder aus dem angezeigten Ordner, darunter ein Regler für das Maß an Ähnlichkeit, der die Bilder live ändert (kurz nacheinander aufgenommene Bilder gelten als ähnlicher, zeitlich weit entfernte als unähnlicher), unten dieselben Möglichkeiten wie bei N mit mehreren Bildern (Name, Abbrechen, Nur erstellen, Erstellen und verschieben). Als Name ist `Gruppe-01` vorgeschlagen (nächste freie Nummer), markiert zum Überschreiben. Klick nimmt ein Bild aus. Es gibt keine automatische Gruppierung mehr.

### 2.6 Löschen

- Dateien und Ordner mit Inhalt kommen nach `__ToDelete`. Das Programm leert es nie.
- Leere Ordner, auch mit leeren Unterordnern, werden wirklich gelöscht. Versteckte Dateien zählen als Inhalt.
- Entf direkt nach einem Klick auf einen Ordner löscht den Ordner, auch mit Inhalt (`clickedFolder`). Nach einer anderen Taste oder einem Klick außerhalb der linken Seite gilt Entf wieder für Dateien.
- Sonst löscht Entf den geöffneten Ordner nur, wenn er schon beim Öffnen leer war. Der oberste Ordner wird nie gelöscht.

### 2.7 Favoriten

- Stern oben rechts auf jedem Bild, im Raster und im Einzelbild. Er **kopiert** nach `_BestOf`.
- Gefüllt, solange die Kopie im zuständigen `_BestOf` liegt. Erneuter Klick verschiebt die Kopie nach `__ToDelete`.

### 2.8 Ansicht

- **Filter:** Alle, Fotos, Videos, Sonstige. Dazu Kamera als Dropdown mit den vorhandenen Kameras, gilt bis zum Ordnerwechsel.
- **Suche** nach Dateinamen: Das Raster zeigt Treffer im gewählten Ordner. Gleichzeitig zeigen die Zahlen in Klammern im Baum die Treffer je Ordner, orange hervorgehoben. Zugeklappte Ordner nennen auch die Treffer darunter. Der Typfilter gilt mit.
- **Rechteck aufziehen:** Im Raster markiert ein mit der Maus gezogenes Rechteck alle berührten Dateien. Es beginnt neben den Bildern (leere Fläche oder Rand einer nicht markierten Kachel, `StartsBand`). Auf einem Bild, einem Namen oder einer markierten Kachel wird stattdessen verschoben. Strg oder Umschalt ergänzt die Auswahl, Esc bricht ab, am Rand scrollt es weiter.
- **Einzelbild:** Bild immer so groß wie möglich, auch kleine werden vergrößert. Beim Öffnen steht sofort das Vorschaubild da, nie das zuletzt gezeigte Bild (`OnView`). Mehrere Dateien in der Vorschauleiste markieren und zusammen ziehen. Die Leiste ist standardmäßig aus, der Nutzer blendet sie ein (gespeichert als `ShowStrip`).
- **Vollbild:** F11. Zeigt das ganze Programm mit allen Funktionen, nur Titelleiste und Taskleiste verschwinden.

### 2.9 Bearbeiten

- **Originaldateien nie drehen.** Es gibt kein „passend drehen“ und keine Funktion, die gedrehte Dateien schreibt.
- **Anzeige richtig herum:** Bilder (auch RAW) und Videos werden von selbst so gezeigt, wie es die Drehangabe der Kamera sagt.
- **Drehen** (Buttons rechts, Strg+L, Strg+R, Kontextmenü) dreht nur die Anzeige von Bildern und bleibt gespeichert. Bei Videos und sonstigen Dateien sind die Buttons deaktiviert. Bei gemischter Auswahl drehen sich nur die Bilder.
- **Umbenennen** (F2), bei mehreren Dateien mit Muster. Direkt nach einem Klick auf einen Ordner oder ohne ausgewählte Datei gilt F2 für den Ordner (`RenameByKey`, wie Entf über `clickedFolder`), nie für den obersten.
- **Rückgängig** statt Bestätigungsdialogen, für die laufende Sitzung.
- **Falsche Endung:** Hat ein Foto keine Vorschau, am Inhalt das echte Format erkennen und rechts einen Button zum Ändern der Endung anbieten. Nichts wird umgewandelt.

### 2.10 Videos

- Abspielbar, mit Abspielknopf in der Vorschau. Alle Videos haben ein Vorschaubild.
- Kann Windows ein Format nicht abspielen, Button zum Standardprogramm anbieten.

### 2.11 Start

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

- `mainFolder`: oberster Ordner im Baum. `BaseFolder`: vom Nutzer markierter Hauptordner oder `null`. `folder`: angezeigter Ordner. `home`: Besitzer der Zifferntasten (`HomeOf`).
- Nummern stehen in `Target.Number` und werden in `Settings.Place` vergeben. `-1` heißt: Taste vom Nutzer entfernt.
- `OriginalSource` von Mausereignissen kann ein `Run` sein. Immer `NodeAt()` benutzen.

### 3.4 Videos

- `MediaElement` und `MediaPlayer` ignorieren die Drehangabe der Datei. Die Anzeige dreht selbst (`ImageTools.ShownTurns`).
- Die Drehangabe steht als Matrix im Kopf der Videospur (`tkhd`), `VideoFile` liest sie nur.
- Der Explorer liefert für iPhone-Videos kein Vorschaubild (Fehler 8004B200). Darum nimmt `VideoFrames` ein Bild aus der Wiedergabe, etwa 1 s je Video, in eigener Warteschlange.
- Auf dem Rechner des Nutzers fehlt der HEVC-Decoder, seine Videos sind H.264 aus dem iPhone.

### 3.5 Drehen

- `StoredOrientation`: Drehangabe in der Datei (EXIF, RAW, Video). `ShownOrientation`: dazu die Drehung des Nutzers. Alle Anzeigen und die Abmessungen richten sich danach.
- `ViewTurns`: Drehungen des Nutzers in `data/views.txt`, Schlüssel Größe und Änderungsdatum. So bleiben sie nach Verschieben, Umbenennen und Kopieren gültig.
- HEIC dreht der Decoder von Windows selbst.

### 3.6 Ähnlichkeits-Hash

- `PictureHash`: 128 Bit (Helligkeitsverlauf nach rechts und unten auf 9 × 9 Feldern) plus Durchschnittsfarbe.
- Der Regler ist groß und folgt der Maus von jeder Stelle der Leiste aus (`OnLevelDown`), auch mit Mausrad und Pfeiltasten. Er startet immer bei 50 %. Das entspricht dem Unterschied 29, gemessen an echten Fotos: selber Moment im Mittel etwa 20, über eine Stunde Abstand mindestens 45. Bei 32 kamen schon fremde Bilder dazu.
- Die Aufnahmezeit (EXIF, nie das Dateidatum) verschiebt den Unterschied: bis 5 s −12, 1 min −6, 10 min 0, 1 h +8, ab 1 Tag +16, dazwischen logarithmisch (`TimeEffect`). Ohne Aufnahmezeit kein Einfluss.
- Verglichen wird immer mit dem ausgewählten Bild. `Cached` liest jede Datei nur einmal je Programmlauf.

### 3.6.1 RAW

- `RawPreview` zeigt das JPG, das die Kamera in die RAW-Datei gelegt hat (TIFF-Aufbau und RAF). Windows fehlt meist der Decoder. CR3 und X3F gehen so nicht, dort steht der Dateityp auf der Kachel.
- Die Drehangabe steht im ersten TIFF-Ordner der RAW-Datei, bei RAF nur im JPG darin (`ReadOrientation`).

### 3.7 Start

- Der Nutzer startet über die Verknüpfung `Foto-Sortierer.lnk` (nicht in Git). `build.cmd` erzeugt sie mit `App.ico`, sie startet `Start.cmd` minimiert.
- Aus einer `.cmd` gestartet liegt das Fenster sonst oft hinten: `ShellInterop.BringToFront` nicht entfernen.
- Windows hält jede neue Exe beim ersten Start rund 10 s zurück. `build.cmd` startet sie darum einmal mit `--check`.
- Zwei Fenster würden sich gegenseitig die Einstellungen überschreiben (`App.IsFirst`).

### 3.8 Aufbau

| Pfad | Inhalt |
|---|---|
| `src/App.xaml(.cs)`, `src/Theme.xaml`, `src/App.ico` | Start, Farben und Stile, Programmsymbol |
| `src/MainWindow.xaml(.cs)` | Hauptfenster, Tasten, Auswahl, Ablauf |
| `src/Core/FileOps.cs` | Verschieben, Umbenennen, Rückgängig, Log |
| `src/Core/ImageTools.cs`, `ExifTools.cs` | Laden, Details, Drehen, EXIF |
| `src/Core/VideoFile.cs`, `VideoFrames.cs` | Drehangabe und Vorschaubilder aus Videos |
| `src/Core/RawPreview.cs` | Vorschaubild aus RAW-Dateien |
| `src/Core/PictureHash.cs` | ähnliche Bilder finden |
| `src/Core/DuplicateSearch.cs`, `Originals.cs` | gleiche Dateien finden, Verweis zum Original |
| `src/Core/EditedPairs.cs` | iPhone-Originale mit bearbeiteter Version finden |
| `src/Core/RawCleanup.cs` | RAW-Dateien ohne Bild finden |
| `src/Core/ViewTurns.cs` | Drehungen des Nutzers, nur für die Anzeige |
| `src/Core/FileType.cs` | echtes Format am Inhalt erkennen |
| `src/Core/Favorites.cs` | Kopien in `_BestOf` erkennen (Datum plus Größe oder Name) |
| `src/Core/PhotoItem.cs`, `FolderNode.cs` | Listeneintrag mit Thumbnail-Lader, Ordnerbaum |
| `src/Core/Settings.cs` | Einstellungen, Zifferntasten |
| `src/Core/ShellInterop.cs` | Windows-Shell und Fenster |
| `src/Controls/`, `src/Dialogs/` | Raster, Zoom-Bild, Dialoge |
| `data/` | `settings.json`, `views.txt`, `doublets.txt`, `Logs/` (nicht in Git) |

## 4. Bauen und testen

- **Bauen:** `build.cmd`. Warnung MSB3644 ist normal. MSB3027 heißt: Das Programm ist beim Nutzer offen. Die neue Exe liegt dann in `obj\Release`, `Start.cmd` übernimmt sie beim nächsten Start.
- **Testen:** beide Teile parallel starten, zusammen unter einer Minute. Bei offenem Programm mit `-Exe obj\Release\PhotoSorter.exe`.
  `powershell -NoProfile -ExecutionPolicy Bypass -STA -File tests\SelfTest.ps1 -Part Core` und `-Part Ui`
- `-ShotFolder <Ordner>` speichert Screenshots. Nach Änderungen an der Oberfläche ansehen.
- `-VideoFolder <Ordner>` testet die Wiedergabe mit `h264.mov` und `hevc.mov` (mit ffmpeg aus dem ImageMagick-Ordner erzeugbar).
- Beim Vollbildtest ist kurz ein Fenster zu sehen.

## 5. Offen

- Nicht automatisch getestet: HEIC, Ziehen mit echter Maus, sehr große Ordner.
- Der Test „Undo restores empty folders and number“ schlug einmal ohne erkennbare Ursache fehl.
- Ideen: nach Aufnahmedatum gruppieren, Bildvergleich.
