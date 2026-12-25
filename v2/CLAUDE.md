# Foto-Sortierer (v2): Arbeitsdoku für Claude

Diese Datei zuerst lesen. Sie enthält alle Anweisungen des Nutzers und die getroffenen Entscheidungen. Bei jeder neuen Anweisung hier ergänzen.

## Anweisungen des Nutzers

Stand 2026-12-25:

1. Nur im Ordner `v2` arbeiten. Hier entsteht eine neue Variante des Data-Cleanup-Tools.
2. **Den Ordner `v1` ignorieren**: nicht lesen, nicht ändern, nichts daraus übernehmen.
3. Das Tool soll das Sortieren von Fotos einfacher machen und eine schöne Oberfläche haben.
4. Gewünschte Funktionen:
   - Vorschau wie im Windows-Explorer
   - Dateien drehen
   - umbenennen
   - in einige Standardordner verschieben
   - „etc.“: Ergänzungen in diesem Sinn sind willkommen
5. Framework und UI entscheidet Claude.
6. Danach geht es gemeinsam weiter („dann machen wir weiter“): v2 ist eine erste Version, die in Runden wächst.
7. Diese Doku mit allen Anweisungen führen.

8. Drei Buttons für den geöffneten Ordner: alle Videos nach `Videos`, alle RAW-Dateien nach `RAW`, alle sonstigen Dateien nach `Sonstiges`. Die Unterordner werden neu erstellt.

9. Kein Ordner `Sortiert`. Alle Unterordner entstehen **direkt im geöffneten Ordner**.
10. Standardmäßig gibt es keine Unterordner. `Videos`, `RAW` und `Sonstiges` entstehen automatisch, sobald dorthin verschoben wird.
11. Alle anderen Ordner erstellt der Nutzer per Button und verschiebt dann dorthin. „Verschieben nach“ ist anfangs leer. (Ersetzt die Standardordner aus Punkt 4.)

12. Favoriten-Stern oben rechts auf jedem Bild im Raster und in der Einzelbildansicht. Ein Klick verschiebt das Bild in den Ordner `_BestOf` auf der Hauptebene.

13. Keine unterschiedlichen Farben für Ordner.
14. `Videos`, `RAW` und `Sonstiges` erscheinen in der Ordnerliste, sobald es sie gibt.
15. Filter: Alle, Fotos, Videos, Sonstige. „Alle“ zeigt auch sonstige Dateien.
16. In der Einzelansicht mehrere Dateien markieren und zusammen per Drag and Drop in Ordner verschieben.
17. Klick auf einen Ordner zeigt nur dessen Dateien.
18. **Links: Ordnermanagement und Funktionen. Rechts: Bildinformationen.** Nur eine Ordnerliste, und zwar links. Dort ist auch „Ordner hinzufügen“.
19. Ordner im Baum per Drag and Drop verschieben, Kontextmenü mit Umbenennen und Löschen.
20. **Löschen verschiebt nur nach `_ToDelete`**, Ordner wie Dateien. (Ersetzt `Aussortiert`.)

21. **Der Favoriten-Stern kopiert, er verschiebt nicht.** (Korrigiert Punkt 12.)
22. Der Favoriten-Ordner heißt `_BestOf`.
23. Der Rückgängig-Button sitzt oben neben dem Button für zuletzt geöffnete Ordner.
24. Ordner mit Funktion haben einen Unterstrich und feste Tasten: `_Videos` = V, `_RAW` = R, `_Sonstiges` = S, `_ToDelete` = Entf, `_BestOf` = +. (Ersetzt die Namen in den Punkten 8, 10 und 14.)
25. Selbst erstellte Ordner sind alphabetisch durchnummeriert. Kommt `b` zu `a` und `c` hinzu, gilt a=1, b=2, c=3.
26. „Unterordner einbeziehen“ gibt es nicht mehr. Das Programm arbeitet immer nur mit den Dateien des aktuellen Ordners.
27. Hinter jedem Ordnernamen steht die Anzahl der Dateien in Klammern.
28. Ordner löschen: Leere Ordner (auch mit leeren Unterordnern) werden wirklich gelöscht. Ordner mit Inhalt kommen nach `_ToDelete`. (Ergänzt Punkt 20.)
29. In der Liste „Funktionen“ stehen weder Anzahl noch Taste. Die Funktionen werden nur per Button ausgelöst. (Hebt V, R und S aus Punkt 24 auf.)

Der Nutzer schreibt Deutsch. Antworten und sichtbare Texte der Oberfläche sind deutsch.

## Entscheidungen von Claude (änderbar)

- **C# und WPF auf .NET Framework 4.8.** Auf dem Rechner gibt es weder .NET SDK noch Node oder Python. Compiler, MSBuild und Laufzeit sind in Windows enthalten, es muss also nichts installiert werden.
- **Dateien nie endgültig löschen, nie überschreiben.** Nur Ordner ganz ohne Dateien werden entfernt (auch versteckte Dateien zählen als Inhalt). Entf löscht den geöffneten Ordner nur, wenn er schon beim Öffnen leer war. `_ToDelete` liegt im Hauptordner (oberster Ordner im Baum), entsteht bei Bedarf, das Programm leert es nie. Bei gleichem Namen entsteht `Name_2.jpg`.
- **Sofort ausführen, mit Rückgängig** statt Bestätigungsdialogen. Strg+Z gilt für die laufende Sitzung, das Log bleibt dauerhaft.
- **Verlustfrei drehen.** JPEG und TIFF: nur das EXIF-Orientierungsfeld ändert sich. PNG und BMP: Pixel werden verlustfrei neu gespeichert. HEIC, WEBP, GIF und RAW werden nicht gedreht. Dateidaten bleiben erhalten.
- **Zifferntasten 1 bis 9** gelten je Ordner (`TargetsByFolder` in `settings.json`) und stehen im Baum neben dem Ordnernamen. Neue Ordner werden alphabetisch eingereiht, vorhandene über das Kontextmenü aufgenommen. Entf und + gelten für die Auswahl. Drehen liegt auf Strg+R und Strg+L. `home` ist der Ordner, dem die Tasten gehören: Er bleibt gleich, solange einer seiner Ordner angezeigt wird.
- Rückgängig entfernt einen automatisch angelegten Ordner wieder, wenn er leer ist.
- **Ordner aufräumen** (Anweisung 8): Zielort ist `home`. „Sonstige“ sind alle Dateien, die weder Foto, RAW noch Video sind. Suche und Filter wirken nicht. Versteckte Dateien bleiben liegen.
- **Stern** (Anweisungen 12 und 21): kopiert nach `_BestOf` im obersten Ordner des Baums, auch aus Unterordnern. Der Stern ist gefüllt, solange die Kopie dort liegt. Original und Kopie werden über gleiches Änderungsdatum plus Größe oder Name erkannt (`Favorites.cs`). Erneuter Klick verschiebt die Kopie nach `_ToDelete`. Rückgängig entfernt die Kopie nur, wenn sie noch bytegleich zum Original ist.
- Dunkle, neutral graue Oberfläche, damit Bildfarben nicht verfälscht wirken. Eine Akzentfarbe.

## Technische Regeln

- Der Windows-Compiler kann nur **C# 5**: kein `$""`, `?.`, `nameof`, `=>`-Member, `out var`, kein `await` in `catch`/`finally`.
- `.cs`- und `.ps1`-Dateien als UTF-8 **mit BOM** speichern, sonst werden Umlaute zerstört.
- Code und Kommentare englisch, Oberfläche deutsch.
- Jede Änderung an Nutzerdateien läuft über `FileOps` (Log und Rückgängig) und in `MainWindow` über `Run()` (nacheinander, im Hintergrund).
- Bilder immer mit `FileShare.Delete` öffnen und sofort schließen, sonst scheitert das Verschieben.
- Neue `.cs`-Dateien unter `src/` und Dialoge unter `src/Dialogs/` nimmt das Projekt automatisch auf.

- Werte aus Dialogen und Steuerelementen **vor** `Run()` in Variablen lesen. Der Code darin läuft in einem anderen Thread.
- Ob es einen Ordner gibt, immer auf der Festplatte prüfen, nie nur in `settings.json`.
- `OriginalSource` von Mausereignissen kann ein `Run` sein (Text im Baum). Immer `NodeAt()` benutzen, nie direkt auf `FrameworkElement` prüfen.

## Aufbau

| Pfad | Inhalt |
|---|---|
| `src/MainWindow.xaml(.cs)` | Hauptfenster, Tasten, Auswahl, Ablauf |
| `src/Theme.xaml` | Farben und Stile |
| `src/Core/ExifTools.cs` | EXIF lesen, Orientierung setzen |
| `src/Core/ImageTools.cs` | Laden, Details, Drehen |
| `src/Core/FileOps.cs` | Verschieben, Umbenennen, Rückgängig, Log |
| `src/Core/PhotoItem.cs` | Listeneintrag und Thumbnail-Lader |
| `src/Core/FolderNode.cs` | Ordnerbaum |
| `src/Core/Settings.cs` | Einstellungen und Zielordner je Ordner |
| `src/Core/ShellInterop.cs` | Windows-Shell (Video-Thumbnails, Ordnerauswahl) |
| `src/Controls/` | virtualisiertes Raster, Zoom-Bild |
| `src/Dialogs/` | Umbenennen, neuer Ordner |
| `data/` | `settings.json` und `Logs/` (nicht in Git) |

## Bauen und testen

- `build.cmd` baut `bin\PhotoSorter.exe`. Das laufende Programm vorher schließen. Warnung MSB3644 ist erwartet.
- Test (beide Teile sind unabhängig, parallel starten, zusammen etwa 12 s):
  `powershell -NoProfile -ExecutionPolicy Bypass -STA -File tests\SelfTest.ps1 -Part Core` und `-Part Ui`
- Ist das Programm beim Nutzer offen, nicht beenden: Der Build kompiliert trotzdem nach `obj\Release`, dann mit `-Exe obj\Release\PhotoSorter.exe` testen. `Start.cmd` übernimmt die neuere Exe beim nächsten Start.
- `-ShotFolder <Ordner>` speichert Screenshots der Oberfläche. Nach UI-Änderungen ansehen.
- Der Test nutzt nur künstliche Bilder in einem Temp-Ordner. Nie mit echten Fotos des Nutzers testen.

## Noch nicht geprüft oder offen

- Videowiedergabe, HEIC, RAW, das Ziehen mit einer echten Maus (nur die Ablege-Ereignisse sind getestet) und sehr große Ordner sind nicht automatisch getestet.
- Rückgängig über einen Neustart hinaus gibt es nicht.
- Ideen: Doubletten finden, nach Aufnahmedatum gruppieren, Bildvergleich, Favoriten.
