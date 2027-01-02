# Foto-Sortierer (v2)

Windows-Programm, das das Sortieren von Fotos und Videos einfach macht. Es wächst in Runden nach den Wünschen des Nutzers.

## 1. Arbeitsweise

- **Nur in `v2` arbeiten.** Den Ordner `v1` ignorieren: nicht lesen, nicht ändern, nichts übernehmen.
- **Diese Datei pflegen.** Sie beschreibt den gültigen Stand, nicht den Verlauf. Neue Anweisungen in den passenden Bereich einarbeiten, Überholtes löschen. `README.md` ist die Anleitung für den Nutzer.
- **`TODO.md`** im Hauptordner des Repos: umgesetzte Punkte dort entfernen.
- **Sprache:** Antworten und Oberfläche deutsch, Code und Kommentare englisch.
- **Entscheidungsspielraum:** Framework und Gestaltung entscheidet Claude, sinnvolle Ergänzungen sind willkommen.
- **Nie mit echten Fotos des Nutzers testen.** Das offene Programm des Nutzers nie beenden.

### Ablauf je Änderung

1. Stelle über 3.9 oder `grep` finden, nur diesen Ausschnitt lesen. `MainWindow.xaml.cs` und `SelfTest.ps1` nie ganz lesen.
2. Alle Wünsche einer Nachricht zusammen umsetzen, samt Tests, dann erst bauen.
3. Während der Arbeit nur die betroffenen Teile testen: `Check.ps1 Keys,Tidy`.
4. Zum Schluss einmal `Check.ps1` ohne Angabe und nur die Screenshots der geänderten Stellen ansehen.
5. `README.md` und diese Datei nur dort anpassen, wo sich etwas geändert hat.

## 2. Anforderungen

### 2.1 Aufteilung

- **Links:** drei Bereiche: „Ordner“ (nur der Baum, bewusst ohne Buttons: neuer Unterordner und Auflösen gehen über N, X und Kontextmenü; nur der Baum scrollt, nie die Überschrift) und zwei Bereiche mit Funktionen, die sich alle über ihre Überschrift (rechteckiger Balken mit Verlauf über die ganze Breite) auf- und zuklappen lassen (anfangs offen, gespeichert in `Settings.ClosedSections`; **jeder offene Bereich ist so hoch wie sein Inhalt, keine feste Obergrenze**; erst wenn alle zusammen höher als die linke Seite sind, scrollen die Inhalte mit Scrollbalken unter ihren Überschriften, die stehen bleiben: Baum und Hauptordner-Funktionen (`MainScroll`) teilen sich dann den Platz, jeder bekommt mindestens die Hälfte, und wer weniger braucht, gibt den Rest ab (`MainLimit`); bei zugeklapptem Baum haben die Funktionen allen Platz; nur in sehr niedrigen Fenstern sind die Funktionen zusätzlich als Ganzes per Mausrad verschiebbar, damit der Baum sichtbar bleibt: `ArrangeSections`; das Auf- und Zuklappen ist animiert, 200 ms: `Fold`, `FoldTree`; zugeklappte Überschriften folgen alle im gleichen Abstand aufeinander): „Hauptordner-Funktionen“ und „Referenz-Ordner-Funktionen“ (Doubletten im Referenzordner). Im ersten gliedern kleine graue Zwischentitel ohne Klappfunktion (`ClusterHead`): Funktionsgruppen (Nach Datum gruppieren, Initialisierung mit Taste I, Finalisierung mit Taste F), Cleanup (JPG-Videos, RAW-Cleanup, Doubletten-Cleanup, iPhone-Original-Cleanup, Aufnahmezeit verschieben), Sammlungen (Videos, RAW, Sonstige Dateien, Internetbilder trennen), Gruppierungen (Ähnliche Bilder gruppieren, Nach Aufnahmegerät gruppieren), Reset (Alles in den Hauptordner, rotes Symbol). Es gibt nur diese eine Ordnerliste. Ohne Hauptordner ist der Baum von Anfang an ganz aufgeklappt (höchstens 500 Ordner, `OpenTree`), mit Hauptordner nur der Weg dorthin und dessen erste Ebene. Was der Nutzer zuklappt, bleibt zu, bis er den Ordner anklickt: Ein Klick auf einen zugeklappten Ordner klappt ihn immer auf, nie zu. Ein Doppelklick klappt einen offenen Ordner zu, einen geschlossenen auf (`OnTreeMouseUp`, `openedByClick`, erst beim Loslassen, damit Ziehen nichts umklappt).
- **Tooltips** aller Funktionen und Bereiche links sind gleich aufgebaut: Titel und Absätze, höchstens 320 breit (`Controls/Tip.cs`), auch bei ausgegrauten Buttons.
- **Mitte:** Raster oder Einzelbild.
- **Dialoge** zeigen keinen Ordnerpfad an.
- **Rechts:** nur Bildinformationen: Vorschau, Drehen, Umbenennen, Öffnen, Details. Ausblendbar (`DetailsToggle`, `ShowRightPanel`, gespeichert in `Settings.HideDetails`, anfangs sichtbar): Die Mitte reicht dann bis an den rechten Rand, die Knöpfe darüber bleiben an ihrem Platz, und in der unsichtbaren Vorschau läuft kein Video.
- **Obere Leiste**, unterteilt wie der Bereich darunter:
  - links: Ordner öffnen, Verlauf, Rückgängig
  - Mitte: Suchfeld und Favoriten-Filter linksbündig. Filter, Kamera, Sortierung, Ansicht und Vorschauleiste rechtsbündig. Sortiert wird anfangs nach Aufnahmedatum aufsteigend (ohne Aufnahmedatum zählt das Änderungsdatum), die letzte Wahl bleibt gespeichert (`Settings.SortBy`)
  - rechts, rechtsbündig: Bilddetails ein/aus, Vollbild, Hilfe, Einstellungen (Zahnrad)
- Schöne, dunkle, neutral graue Oberfläche, eine Akzentfarbe, keine unterschiedlichen Ordnerfarben, mit drei Ausnahmen im Baum: die Ordner aus 2.5 samt allen Ordnern darin sind blau (`FolderNode.IsSystem`), davon `__ToDelete` samt allen Ordnern darin grau (`IsSortedOut`), Hauptordner und Referenzordner haben normale Schrift, aber eine farbig hinterlegte Zeile und ein Schild („Haupt“ grün, `IsBase`; „Referenz“ violett, `IsReference`), alles außerhalb des Hauptordners ist grau (`IsOutside`).
- **Meldungen** (mit dem Rückgängig-Symbol in der Akzentfarbe, ohne Text) stehen einzeilig in der Statusleiste unten, zwischen Dateianzahl und Zoom, nie über den Bildern (`ShowToast`). Was nicht hineinpasst, zeigt der Tooltip.
- Tastenkürzel links sehen aus wie echte Tasten: abgerundetes Quadrat mit Schattenkante unten (`KeyCap`).

### 2.2 Ordner

- Das Programm arbeitet nur mit den Dateien direkt im gewählten Ordner, nie mit Unterordnern. Ausnahmen: beide Doubletten-Funktionen, „RAW-Cleanup“, „Alles in den Hauptordner“ und „Initialisierung“.
- Ein Klick auf einen Ordner führt immer in die Rasteransicht, auch beim schon geöffneten.
- **Esc** im Raster hebt die Auswahl der Dateien auf und wechselt zum geöffneten Ordner (`clickedFolder`). Im Einzelbild führt Esc zuerst ins Raster, im Vollbild beendet es zuerst das Vollbild.
- **Pfeil hoch/runter** nach einem Klick auf einen Ordner oder Esc im Raster öffnet den nächsten sichtbaren Ordner im Baum, wie ein Klick (`StepFolder`, gilt solange `clickedFolder` gesetzt ist). Links/rechts oder ein Klick auf ein Bild: die Pfeile gelten wieder für Dateien.
- **E** markiert den angezeigten Ordner als erledigt, nochmal E hebt es auf (auch im Kontextmenü). Beim Markieren mit E geht die Ansicht ins Raster und der Fokus auf die Ordner, wie nach Esc (`LeaveFiles`), beim Aufheben nicht. Das Ordnersymbol bekommt einen kleinen grünen Kreis mit Haken (`FolderNode.IsDone`), sonst ändert sich nichts. Bleibt gespeichert (`Settings.DoneFolders`), auch beim Verschieben und Umbenennen. Kommen neue Dateien direkt in den Ordner, verliert er die Markierung von selbst (`ReopenFolders`), Rückgängig stellt sie wieder her.
- **Überwachung:** Der ganze geöffnete Baum wird beobachtet (`FolderWatch`, `FoldersChanged`). Außerhalb angelegte, gelöschte oder umbenannte Ordner erscheinen von selbst, auch die Anzahlen. Verschwindet der angezeigte Ordner, öffnet sich der nächste vorhandene darüber. Während eigener Änderungen und offener Dialoge wartet es. Die Dateiliste in der Mitte liest nur F5 neu.
- **Mehrere Ordner:** Strg+Klick und Umschalt+Klick (auch Umschalt+Pfeil hoch/runter) wählen Ordner aus, ohne sie zu öffnen (`picked`, `FolderNode.IsPicked`). Der geöffnete zählt ab dem ersten Strg+Klick mit, außer der andere liegt in ihm. Der oberste ist nie dabei. X, Entf, E, N, Ziffern, Ziehen und Kontextmenü gelten dann für alle (`PickedKey`), mit **einem** Rückgängig (`ChangePicked`). Ziffern verschieben die Ordner, statt eine Taste zu vergeben. N legt den neuen Ordner neben dem ersten an. H, R und F2 brauchen einen einzelnen Ordner. Darf einer nicht aufgelöst werden, passiert nichts. Esc, ein normaler Klick und jede Taste für Dateien heben die Auswahl auf (`ClearPicks`).
- Hinter jedem Ordnernamen steht die Anzahl der Dateien in Klammern.
- Standardmäßig wird kein Ordner angelegt. Eigene Ordner erstellt der Nutzer per Button (N).
- Ordner per Drag and Drop verschieben. Kontextmenü auf der ganzen Zeile: neuer Unterordner, umbenennen, auflösen, löschen, Zifferntaste, im Explorer öffnen. Direkt unter „Als erledigt markieren“ stehen „Alle untergeordneten Ordner öffnen“ und „… schließen“ (`OpenBelow`, `CloseBelow`, nur bei Ordnern mit Unterordnern, höchstens 500; beim Schließen bleibt der Ordner selbst, wie er ist), danach die Zifferntaste. Eine Linie steht nach diesem Block (Haupt, Referenz, Erledigt, Öffnen/Schließen, Zifferntaste) und vor der Explorer-Zeile. Die Taste steht nur beim gewählten Ordner dabei.

### 2.3 Hauptordner

- Jeder Ordner lässt sich per Rechtsklick als „Hauptordner“ markieren, höchstens einer je geöffnetem Baum. Er ist im Baum gekennzeichnet, die Markierung bleibt gespeichert.
- Ist einer markiert, gelten Zifferntasten für alle Ordner **in ihm** (jede Tiefe), und alle Ordner mit Funktion (auch `__ToDelete`) entstehen **in ihm**, egal welcher Ordner angezeigt wird.
- Ordner neben dem Hauptordner klappen beim Markieren und beim Öffnen des Baums automatisch zu. Ordner darüber bleiben offen, sonst wäre er nicht zu sehen. Was der Nutzer danach aufklappt, bleibt offen. Ohne Markierung klappen sie wieder auf. **Im Hauptordner klappt von selbst nur die erste Ebene auf**, nie alles darunter, auch nicht nach F5, Dateiänderungen oder dem Aufheben der Markierung (`openAll`). Was schon offen ist, bleibt offen. Bekommt der angezeigte Ordner seinen ersten Unterordner, klappt er auf.
- **Referenzordner:** **R** oder Rechtsklick markiert ihn, nochmal R hebt es auf. Es gibt nur einen für alle Bäume (`Settings.ReferenceFolder`). Er darf auch außerhalb liegen: dort öffnen und R drücken. Im Bereich links steht bewusst keine Auswahl und keine Anzeige, nur der Tooltip des Buttons nennt den Pfad. Er darf nicht der Hauptordner sein oder ihn enthalten; wird er zum Hauptordner, verliert er die Markierung. Die Referenz-Ordner-Funktionen sind nur aktiv, wenn Hauptordner **und** Referenzordner bestimmt sind. Die Tooltips der Überschriften erklären das.
- **Ohne markierten Hauptordner läuft keine Funktion links**, auch S nicht. Die Buttons sind trotzdem aktiv: Beim Start fragt `BaseDialog` (`EnsureBase`) nach dem Hauptordner und bietet den obersten Ordner (vorausgewählt) und den gewählten Ordner an, nur einen, wenn beide gleich sind oder einer nicht geht (Ordner aus 2.5, Konflikt mit dem Referenzordner). Danach läuft die Funktion gleich weiter, das ausgewählte Bild bleibt ausgewählt. Hat sie dort nichts zu tun, sagt das eine Meldung. Grau sind Buttons ohne Hauptordner nur, wenn im gewählten Ordner nichts Passendes liegt oder der Referenzordner fehlt. Ein Hinweis im Bereich „Hauptordner-Funktionen“ erklärt es (`BaseHint`). **Liegt der gewählte Ordner nicht im Hauptordner** (daneben oder darüber), warnt derselbe Dialog bei jedem Start einer Funktion (`BaseDialog.AskToChange`): wechseln auf den obersten, den übergeordneten oder den gewählten Ordner (vorausgewählt), nicht wechseln oder abbrechen. Im Hauptordner selbst und in allen Ordnern darin, egal wie tief, kommt keine Frage. Neue Funktionen rufen zuerst `EnsureBase` auf. Der Ersatz `FunctionRoot` gilt dann nur noch für Entf und Favoriten.
- Die Funktionen nehmen weiterhin die Dateien des angezeigten Ordners. Ausnahmen: „Alles in den Hauptordner“, „Initialisierung“, „Doubletten im Referenzordner“ und „RAW-Cleanup“.
- **X** und „Ordner auflösen“ (`FileOps.DissolveFolder`): alle Dateien des gewählten Ordners kommen in den übergeordneten, Unterordner ziehen ungeöffnet mit, der leere Ordner wird entfernt. Der übergeordnete Ordner öffnet sich immer im Raster, nie im Einzelbild, und ist danach wie angeklickt (`clickedFolder`): Pfeile, Entf und Zahlen gelten für Ordner. Der übergeordnete Ordner bleibt nur erledigt, wenn vorher **beide** erledigt waren, sonst verliert er die Markierung (auch bei leerem Ordner). Ohne Rückfrage, ein Rückgängig stellt alles her. Nicht für den obersten Ordner, Haupt- und Referenzordner und Ordner mit Funktion.
- **N** und „Neuer Unterordner“ im Kontextmenü erstellen immer **im gewählten Ordner**, unabhängig vom Hauptordner. Sind mehrere Dateien markiert, verschiebt Enter sie gleich hinein („Nur erstellen“ bleibt als zweiter Button). Als Name ist wie bei S die nächste freie `Gruppe-01` markiert vorgeschlagen (`NewFolderDialog.Suggestion`), auch ohne markierte Dateien. Ein zweites N bestätigt wie Enter, solange der Vorschlag unberührt ist (`OnInputKey`), ein großes N beginnt einen Namen. Bei einer Datei wird nur auf Wunsch verschoben, weil fast immer eine markiert ist.
- **Leertaste** macht dasselbe wie zweimal N sofort und ohne Dialog (`GroupSelected`), verschiebt aber auch eine einzelne Datei. Ohne markierte Datei passiert nichts, Gedrückthalten zählt einmal. Mit mehreren gewählten Ordnern kommen diese in den neuen Ordner (`GroupPicked(true)`). Nur bei einem Video im Einzelbild hält sie an und spielt weiter. Das Einzelbild öffnet und schließt allein Enter.
- **H** legt den angezeigten Ordner als neuen Hauptordner fest, auf dem Hauptordner selbst hebt H die Markierung auf. Umschalt+H öffnet den Hauptordner (Raster).
- **Datumsordner:** Enthält der Name des Hauptordners ein gültiges Datum `yyyy-mm-dd` (auch mit Zusatz, `HasDate`) und der Nutzer geht im Baum per Klick oder Pfeil zu einem anderen Ordner mit Datum im Namen **auf derselben Ebene** (gleich tief im Baum, auch in einem anderen übergeordneten Ordner) oder in einen Unterordner davon, egal wie tief, wird dieser Datumsordner der neue Hauptordner, mit Meldung (`GoToFolder`, `AtLevel`). Ohne Hauptordner und bei Ordnern, die in keinem solchen Datumsordner liegen, passiert nichts von selbst. Andere Ordner klappen dabei nicht zu, sonst träfe ein Doppelklick den falschen Ordner. Nicht während Initialisierung, RAW-Cleanup und Referenzsuche, nicht in `__ToDelete` und nicht, wenn der Referenzordner dadurch seine Markierung verlöre.
- Ohne Markierung ist der oberste geöffnete Ordner der Hauptordner für alle Ordner mit Funktion (`FunctionRoot`). Zifferntasten: siehe 2.4.

### 2.4 Zifferntasten 1 bis 9

- **Kein Ordner bekommt automatisch eine Taste.** Der Nutzer vergibt sie mit der Zahl selbst, solange ein Ordner gemeint ist (`clickedFolder`, `CanAssignByKey`; dieselbe Zahl nochmal nimmt sie weg), oder per Rechtsklick (Untermenü „Zifferntaste“, 1 bis 9, `AssignKey`). Sonst, auch bei angeklicktem Haupt- oder Systemordner, verschiebt die Zahl Dateien. Eine belegte Taste wechselt zum neuen Ordner. Ausgenommen sind die Ordner aus 2.5. Die Taste steht im Baum.
- Eine Nummer ändert sich nie von selbst, auch nicht nach Neustart, Löschen oder Rückgängig. Zieht ein Ordner um und ist seine Nummer dort belegt, verliert er sie.
- Mit Hauptordner teilen sich **alle** Ordner darin, egal wie tief, die Tasten 1 bis 9 (`Targets`), außer den Ordnern aus 2.5 samt Inhalt. Jede Nummer gibt es dort nur einmal. Ohne Hauptordner gelten sie je Ordner für die direkten Unterordner. Gespeichert wird immer beim übergeordneten Ordner (`TargetsByFolder`).
- Haben die Unterordner des gewählten Ordners keine Tasten, gelten die des übergeordneten Ordners weiter (nur ohne Hauptordner).

### 2.5 Ordner mit Funktion

Alle liegen im Hauptordner, nie im angezeigten Unterordner. `Sonstiges`, `Doublets`, `iPhone-Originale` und `RAW` liegen darin in `__ToDelete`.

| Ordner | Auslöser |
|---|---|
| `_Videos`, `_RAW`, `__ToDelete\Sonstiges` | nur Button links, ohne Anzahl und ohne Taste |
| `_Internet` | „Internetbilder trennen“ |
| `_BestOf` | Stern, B oder Einfg (im Baum steht nur B) |
| `__ToDelete` | Entf, Rechtsklick oder Ziehen. Links gibt es dafür bewusst **keinen** Button |
| `__ToDelete\Doublets` | „Doubletten-Cleanup“, „Doubletten im Referenzordner“ |
| `__ToDelete\iPhone-Originale` | „iPhone-Original-Cleanup“ |
| `__ToDelete\RAW` | „RAW-Cleanup“ |

- Sie entstehen erst, wenn etwas hinein verschoben wird.
- Alte Namen: `_ToDelete`, `_Doublets`, `__Doublets`, `_Sonstiges`. Vorhandene Ordner werden nicht umbenannt oder verschoben. Die ersten drei sind grau, ohne Taste und ohne Doublettensuche, `_Sonstiges` bleibt blau und ohne Taste.
- Die Buttons unter „Sammlungen“ verschieben alle passenden Dateien des gewählten Ordners. „Sonstige“ ist alles außer Foto, RAW und Video. Suche und Filter wirken dabei nicht.

**Internetbilder trennen** (experimentell): Dialog (`OwnPhotosDialog`) mit allen Aufnahmegeräten (EXIF-Modell) der Bilder im angezeigten Ordner. Angehakte gehören dem Nutzer und bleiben, der Rest kommt nach `_Internet`. Zwei weitere Zeilen: ohne Gerät mit Aufnahmedatum (Standard: bleibt), ohne Angaben (Standard: weg). Neue Geräte sind angehakt. Die Wahl wird für alle Ordner gemerkt (`Settings.OwnCameras`, `OtherCameras`). Videos bleiben. Kein Raten am Dateinamen: Gespeicherte Internetbilder heißen auf dem iPhone auch `IMG_1234`. Nicht Teil von „Initialisierung“.

**Doubletten-Cleanup:** nur absolut eindeutige, also Byte für Byte gleiche Dateien (keine Ähnlichkeit) im angezeigten Ordner **und allen Unterordnern**, auch ordnerübergreifend, alle Dateitypen. Ausgenommen sind `_BestOf` (gewollte Kopien) und `__ToDelete` (darf nie als Original gelten) sowie Verknüpfungen auf Ordner. Dateien mit Kopienummer am Namensende (`_2`: genau eine Ziffer von 1 bis 9, also nicht `Urlaub_12` oder `IMG_1234`) werden bevorzugt aussortiert, egal wie alt (`BestFirst`), sonst bleibt die mit dem ältesten Erstelldatum. Die anderen kommen nach `__ToDelete\Doublets`. Für ein Bild dort steht rechts der anklickbare Pfad zum Original (`Originals`, Liste `data/doublets.txt`, ersatzweise Suche nach gleichem Inhalt). Der Button fragt vorher „Doubletten-Cleanup starten?“ mit Ja und Nein (`ConfirmDialog`, Enter heißt Ja), als Teil von „Initialisierung“ (Taste I) und „Nach Datum gruppieren“ kommt keine Frage. Fortschrittsbalken mit Abbrechen. Technik: `DuplicateSearch`, erst Größe, dann SHA-256 der ganzen Datei, vor dem Verschieben erneuter Blick auf die Platte.

**Doubletten im Referenzordner:** vergleicht mit dem markierten Referenzordner (siehe 2.3). Verschoben werden Dateien aus dem Hauptordner (mit Unterordnern), die Byte für Byte gleich im Referenzordner (mit Unterordnern) liegen, egal welche älter ist. **Der Referenzordner wird nur gelesen.** Doubletten nur innerhalb des Hauptordners oder nur innerhalb der Referenz bleiben. `_BestOf` und `__ToDelete` im Hauptordner bleiben außen vor, `__ToDelete` zählt auch in der Referenz nicht. Liegt die Referenz im Hauptordner, wird sie dort ausgelassen. Verboten: der Hauptordner selbst, ein Ordner darum, aussortierte Ordner (`ReferenceProblem`). Führt ein zweiter Pfad (Verknüpfung, Netzwerk) zur selben Datei, bleibt sie (`ShellInterop.FileIdentity`). Ein Ordnerwechsel bricht diese Suche nicht ab. Der Pfad zum Original öffnet außerhalb des Baums den Explorer. Nicht Teil von „Initialisierung“.

**iPhone-Original-Cleanup:** `IMG_1234` wird verschoben, wenn die bearbeitete Version `IMG_E1234` im selben (angezeigten) Ordner liegt. Bild mit Bild und Video mit Video, Endung egal. Bei verschiedener Aufnahmezeit (EXIF, bei Videos `VideoFile.Taken` aus den Apple-Angaben, weil die normale Zeit den Zeitpunkt der Bearbeitung nennt; über 1 min) oder leerer E-Datei bleibt das Original, weil sich die Nummern wiederholen. Rechts steht der anklickbare Pfad zur E-Version (Liste `data/doublets.txt`, ersatzweise Suche nach dem Namen). Technik: `EditedPairs`.

**JPG-Videos:** Videos mit Bild-Endung (`.jpg` usw.) im angezeigten Ordner bekommen die passende Endung, erkannt am Inhalt (`FileType.VideoExtension`). Nur der Name ändert sich. Falsch benannte Bilder und Videos mit anderer Video-Endung bleiben.

**RAW-Cleanup:** verschiebt RAW-Dateien aus `_RAW` (mit Unterordnern) nach `__ToDelete\RAW`, wenn das zugehörige Bild nirgends mehr im Hauptordner (mit Unterordnern) liegt. Bilder neben dem Hauptordner zählen nicht. Egal welcher Ordner angezeigt wird. Bilder in `__ToDelete` gelten als gelöscht, Kopien in `_BestOf` als vorhanden, Videos und andere RAW-Dateien zählen nicht. Zuordnung über den Namen ohne Endung und ohne `_2`, `IMG_E1234` hält auch `IMG_1234`. Umbenannte Bilder werden an Aufnahmezeit und Kamera erkannt. Im Zweifel bleibt die RAW-Datei. Ist ein Ordner nicht lesbar, wird nichts verschoben. Nicht Teil von „Initialisierung“. Technik: `RawCleanup`.

**Initialisierung:** Dialog (`InitializeDialog`) mit Haken für „Alles in den Hauptordner“, „JPG-Videos“, „Doubletten-Cleanup“, „iPhone-Original-Cleanup“, „Videos“, „RAW“ und „Sonstige Dateien“, alle standardmäßig an. Namen und Symbole genau wie in der Funktionsübersicht links, ohne Beschreibungen, mit denselben Gruppennamen darüber (Reset, Cleanup, Sammlungen). Die gewählten Funktionen laufen in dieser Reihenfolge (Cleanup vor Sammlungen, wie in der Anzeige), immer im Hauptordner. Ein einziges Rückgängig für alles (`FileOps.Append`), Fortschritt mit Abbrechen.

**Finalisierung:** Dialog (`FinalizeDialog`) im Aufbau wie bei der Initialisierung, unter „Cleanup“ mit „RAW-Cleanup“ und „__ToDelete endgültig löschen“, in dieser Reihenfolge, beide standardmäßig an. Aktiv, wenn es `_RAW` oder `__ToDelete` gibt. Nach „Ausführen“ kommt bewusst keine weitere Rückfrage, der Hinweis steht im Dialog. Nach abgebrochenem oder fehlerhaftem RAW-Cleanup wird nicht gelöscht. Der einzelne Button unter „Cleanup“ bleibt.

**Alles in den Hauptordner:** fragt vorher nach (`ConfirmDialog`, Enter bricht ab), weil sie die ganze Sortierung zurücksetzt. Sie verschiebt alle Dateien aus allen Unterordnern (jede Tiefe) direkt in den Hauptordner und löst die leeren Ordner auf, egal welcher Ordner angezeigt wird. Gilt für **alle** Ordner, auch `__ToDelete` und `_BestOf`. Versteckte Dateien ziehen mit um. Versteckte Ordner und Verknüpfungen bleiben, ebenso die Ordner darum. Gesperrt für das Windows-Laufwerk. Rückgängig stellt Ordner und Zifferntasten wieder her. Technik: `FileOps.Flatten`.

**Ähnliche Bilder gruppieren:** ein Bild auswählen, dann S oder Button. Dialog (`SimilarDialog`): oben die ähnlichen Bilder aus dem angezeigten Ordner, darunter ein Regler für das Maß an Ähnlichkeit, der die Bilder live ändert (kurz nacheinander aufgenommene Bilder gelten als ähnlicher, zeitlich weit entfernte als unähnlicher), unten dieselben Möglichkeiten wie bei N mit mehreren Bildern (Name, Abbrechen, Nur erstellen, Erstellen und verschieben). Als Name ist `Gruppe-01` vorgeschlagen (nächste freie Nummer), markiert zum Überschreiben. Klick nimmt ein Bild aus. Es gibt keine automatische Gruppierung nach Ähnlichkeit mehr.

**Nach Datum gruppieren:** Bilder und Videos des angezeigten Ordners kommen in Unterordner nach dem Aufnahmedatum. Dialog (`GroupDateDialog`): Tag (Standard, `2024-07-15`), Monat oder Jahr, mit Vorschau der Ordner. **Nie das Dateidatum**: Dateien ohne Aufnahmedatum bleiben. Bilder: nur EXIF. Videos (`VideoFile.Recorded`): iPhone-Angabe, sonst Zeit im Dateinamen, sonst `mvhd` (UTC, in Ortszeit umgerechnet). **Nachsortieren:** vorhandene Ordner werden mitbenutzt, beim Tag auch der einzige mit Zusatz („2024-07-15 Geburtstag“); falsch liegende Dateien in Ordnern, die genau wie ein Datum der gewählten Einheit heißen, kommen in den richtigen (Haken im Dialog, standardmäßig an). Ordner mit Zusatz gehören dem Nutzer, aus ihnen wird nichts geholt. Ist ein Tagesordner selbst geöffnet, gehen seine falschen Dateien in die Ordner daneben. **Initialisieren** (Haken im Dialog, standardmäßig an): `InitDateFolders` führt in jedem Ordner, der Dateien bekommen hat, dieselben Schritte wie die Initialisierung aus (`RunSteps`), als wäre er der Hauptordner; ohne „Alles in den Hauptordner“, das würde vorhandene Unterordner auflösen. Die Doublettensuche läuft **nur einmal** für alle Datumsordner zusammen, nicht je Ordner; als Doublette zählt trotzdem nur, was im selben Datumsordner gleich ist. Nicht angeboten in `_Videos`, `_RAW` usw. Beim Nachsortieren zählen auch `_Videos` und `_RAW` in den Datumsordnern mit und bleiben im selben Unterordner. Leere Ordner bleiben. Der Button ist auch an, wenn es nur Datumsordner gibt. Nicht in `_BestOf` und `__ToDelete`. Ein Rückgängig für alles. **Danach** wird der früheste Datumsordner, der Dateien bekommen hat, geöffnet und Hauptordner (`FirstDay`, `ChangeBase`), mit Zeile in der Meldung. Rückgängig stellt den alten Hauptordner und den offenen Ordner wieder her, außer der Nutzer hat inzwischen selbst einen anderen gewählt (`Operation.Marked`, `MarkedBefore`, `OpenBefore`); Wiederholen markiert neu. Hat der Nutzer inzwischen den Ordner gewechselt, bleibt die Ansicht dort. Nicht beim Korrigieren eines einzelnen offenen Tagesordners, nicht in `_Videos` usw., nicht bei „Nach Aufnahmegerät gruppieren“ und nicht, wenn der Referenzordner seine Markierung verlöre.

**Nach Aufnahmegerät gruppieren:** wie „Nach Datum gruppieren“, aber ein Unterordner pro Kameramodell (EXIF, `PhotoItem.Camera`), gleicher Dialog, aber mit einer Liste der Geräte zum Anhaken (`GroupDateDialog.ForCamera`, `DeviceChoice`; alle an, nicht gespeichert). Letzte Zeile „Ohne Gerät“ für Bilder ohne Modell, anfangs aus, Ordner gleichen Namens, gemeinsamer Ablauf `GroupPhotos`. In Ordnernamen unerlaubte Zeichen werden zu `-` (`CameraFolder`). Nicht angehakte Geräte, Videos und sonstige Dateien bleiben.

**Aufnahmezeit verschieben** (unter „Cleanup“): die Uhr der Kamera ging falsch. Dialog (`ShiftTimeDialog`): Auswahl, alle Bilder des Ordners oder ein Gerät; vor oder zurück um ganze Stunden, auch mit kleinen Pfeilen oder ↑/↓ (keine Minuten, so gewünscht); Stunden und Richtung des letzten Verschiebens sind vorausgewählt (`Settings.ShiftHours`, gespeichert beim Ausführen, nicht beim Abbrechen); alte und neue Zeit als Vorschau. **Einzige Funktion, die den Inhalt von Bildern ändert**, vom Nutzer so gewünscht: `ExifTools.ShiftTaken` überschreibt nur die 19 Zeichen von DateTimeOriginal, DateTimeDigitized und DateTime an Ort und Stelle (JPEG, HEIC, TIFF und darauf beruhende RAW). Größe und Dateidatum bleiben, daran hängen Favoriten und Drehungen. Gleiche Kopien in `_BestOf` werden mit geändert. **Zugehörige RAW-Dateien gehen mit** (`RawCleanup.Partners`): neben dem Bild oder irgendwo im Hauptordner, auch `_RAW`, nicht `__ToDelete`; Name und Aufnahmezeit müssen passen, umbenannte Bilder über Aufnahmezeit und Kamera. RAW-Dateien mit anderer Zeit bleiben (gleiche Nummer, anderes Bild, oder schon korrigiert), nicht lesbare werden gemeldet. Umgekehrt zieht eine RAW-Datei kein Bild mit. Auch RAF (EXIF im JPG darin), CR3 (Blöcke CMT1 und CMT2), ORF und RW2. XMP und Videos bleiben. Rückgängig verschiebt zurück (`Step.Minutes`). Nicht in `_BestOf` und `__ToDelete`.

### 2.6 Löschen

- Dateien und Ordner mit Inhalt kommen nach `__ToDelete`.
- `__ToDelete` endgültig löschen geht auch über „Finalisierung“.
- Entf auf `__ToDelete` selbst (auch „Ordner löschen“ im Kontextmenü) fragt „Ordner endgültig löschen?“ (Ja / Nein, Enter ist Nein) und löscht den Ordner dann wirklich, ohne Papierkorb und Rückgängig (`FileOps.DeleteForever`). Ordner darin lassen sich nicht einzeln endgültig löschen. Schritte zu gelöschten Dateien fallen aus dem Rückgängig-Verlauf (`FileOps.Forget`).
- Leere Ordner, auch mit leeren Unterordnern, werden wirklich gelöscht. Versteckte Dateien zählen als Inhalt.
- Entf direkt nach einem Klick auf einen Ordner (auch Rechtsklick auf den geöffneten, Esc im Raster oder Pfeil hoch/runter im Baum) löscht den Ordner, auch mit Inhalt (`clickedFolder`). Nach einer anderen Taste oder einem Klick außerhalb der linken Seite gilt Entf wieder für Dateien.
- Sonst löscht Entf den geöffneten Ordner nur, wenn er schon beim Öffnen leer war. Der oberste Ordner wird nie gelöscht.

- **Wiederherstellen** (Kontextmenü auf Dateien in `__ToDelete`, auch in dessen Unterordnern): zurück in den Ordner und zum Namen vor dem Löschen, laut Log (`DeletedFiles`, `FileOps.Restore`). Umbenannte und verschobene Ordner werden verfolgt, fehlende neu angelegt. Steht die Herkunft nicht im Log, bleibt die Datei liegen, mit Meldung. Der Stern kommt nicht zurück. Darum die Zeilen `MOVED`, `FOLDER_MOVED` und die Pfade im Log nie im Format ändern.

### 2.7 Favoriten

- Stern oben rechts auf jedem Bild, im Raster und im Einzelbild. Er **kopiert** nach `_BestOf`.
- Gefüllt, solange die Kopie im zuständigen `_BestOf` liegt. Erneuter Klick verschiebt die Kopie nach `__ToDelete`.
- **Favorit löschen** (Datei oder ganzer Ordner, jeder Weg nach `__ToDelete`) fragt vorher nach, einmal für die ganze Auswahl. „Löschen“ ist ausgewählt, Enter bestätigt, Esc bricht ab (`ConfirmFavorites`, `ConfirmFavoritesIn`). Auch in `_BestOf`. Der Stern und die Cleanup-Funktionen fragen nicht. Das Original kommt nach `__ToDelete`, die Kopie in `_BestOf` wird gelöscht (`FileOps.RemoveFavorites`), aber nur, wenn sie Byte für Byte gleich ist. Eine bearbeitete Kopie kommt auch nach `__ToDelete`. Liegt dasselbe Bild noch einmal im angezeigten Ordner, bleibt die Kopie. Ein Rückgängig stellt alles her. Löschen der Kopie in `_BestOf` selbst lässt das Original, wo es ist.

### 2.8 Ansicht

- **Dateien sofort zeigen:** Ein Ordner erscheint ohne Warten auf Aufnahmedaten (höchstens 150 ms, für kleine Ordner). Bis alle gelesen sind, zählt das Änderungsdatum, danach wird einmal umsortiert (`datesReady`, `ReadCameras`, `ShowRead`), nur wenn sich etwas ändert und nicht, während der Nutzer zieht oder eine Funktion läuft. Auswahl und laufendes Video bleiben; nur eine unberührte Liste beginnt wieder beim ersten Bild. Mit Kamerafilter erscheinen Treffer, sobald sie gefunden sind. Gelesenes bleibt bis zum Programmende gemerkt (`KnownDates`), F5 und „Aufnahmezeit verschieben“ vergessen es. Nichts vor dem Anzeigen einbauen, das Dateien öffnet.
- **Filter:** Alle, Fotos, Videos, Sonstige. Dazu Kamera als Dropdown mit den vorhandenen Kameras (`cameraFilter`), bleibt beim Ordnerwechsel an wie der Favoriten-Filter, nicht gespeichert. Ohne Treffer nennt die leere Ansicht die Kamera.
- **Favoriten-Filter:** Der Stern neben dem Suchfeld (`FavoritesToggle`) zeigt nur Favoriten des gewählten Ordners, kombinierbar mit Suche und Filtern, bleibt beim Ordnerwechsel an, nicht gespeichert. Die Zahlen im Baum zeigen dann die Favoriten je Ordner, orange wie bei der Suche (`CountsHits`). Der durchgestrichene Stern daneben (`OthersToggle`) zeigt und zählt genauso nur Dateien, die keine Favoriten sind; höchstens einer der beiden ist an (`StarFilter`). Passt ein Bild nach einem Klick auf seinen Stern nicht mehr, verschwindet es sofort aus der Ansicht (`UpdateFavoritesView`). „Gerade ausrichten“ schaltet den Favoriten-Filter aus, damit die Kopie zu sehen ist.
- **Suche** nach Dateinamen: Das Raster zeigt Treffer im gewählten Ordner. Gleichzeitig zeigen die Zahlen in Klammern im Baum die Treffer je Ordner, orange hervorgehoben. Zugeklappte Ordner nennen auch die Treffer darunter. Der Typfilter gilt mit. Das X im Feld (nur mit Text sichtbar) und Esc im Feld leeren die Suche, Enter behält sie. Danach ist immer das Raster aktiv (`OnClearSearch`).
- **Rechteck aufziehen:** Im Raster markiert ein mit der Maus gezogenes Rechteck alle berührten Dateien. Es beginnt neben den Bildern (leere Fläche oder Rand einer nicht markierten Kachel, `StartsBand`). Auf einem Bild, einem Namen oder einer markierten Kachel wird stattdessen verschoben. Strg oder Umschalt ergänzt die Auswahl, Esc bricht ab, am Rand scrollt es weiter.
- **Zoom im Raster:** Strg+Mausrad ändert die Größe der Vorschaubilder wie der Regler unten (`ZoomGrid`), das Mausrad allein scrollt.
- **Einzelbild:** Bild immer so groß wie möglich, auch kleine werden vergrößert. Beim Öffnen steht sofort das Vorschaubild da, nie das zuletzt gezeigte Bild (`OnView`). Beim ersten Bild ist der Pfeil nach links ausgegraut, beim letzten der nach rechts. Mehrere Dateien in der Vorschauleiste markieren und zusammen ziehen. Die Leiste ist standardmäßig aus, der Nutzer blendet sie ein (gespeichert als `ShowStrip`). Zoom mit dem Mausrad (ohne Strg) oder Doppelklick.
- **Text und PDF** (`Documents`): TXT, LOG, MD, CSV und PDF werden als Bilder gezeigt, gelten aber weiter als „Sonstige“. Kachel und Vorschau rechts: erste PDF-Seite oder die ersten Textzeilen in lesbarer Größe (`Small`). Einzelbild: ganze Seiten (`Page`), Blättern mit Bild hoch/runter und Leiste unten (`PageBar`, `TurnPage`), Zoom wie bei Bildern. Geht es nicht, erscheint das Symbol.
- **Vollbild:** F11. Titelleiste, Taskleiste, obere Leiste, Statusleiste und die rechte Seite verschwinden, die linke Seite bleibt (`ArrangeFullscreen`). Berührt die Maus den oberen Rand, gleitet die obere Leiste von oben herein und blendet ein, geht die Maus weg, verschwindet sie (`MouseAt`, `ShowBars`). Sie liegt **über** dem Inhalt, die Bildgröße ändert sich nie. Sie bleibt, solange das Suchfeld den Fokus hat (Strg+F blendet sie ein) oder eine Liste offen ist. Die rechte Seite ist bei jedem Start des Vollbilds aus; wird sie dort eingeblendet, ändert das `Settings.HideDetails` nicht. Meldungen erscheinen im Vollbild kurz oben über dem Bild (`ShowStatusBar`).

- **Kontextmenü auf Bildern**, in dieser Reihenfolge: Einzelbildanzeige, Favorit | Umbenennen, Ähnliche Bilder, Löschen | Nach links drehen, Nach rechts drehen, Gerade ausrichten | Mit Standardprogramm öffnen, Im Windows-Explorer öffnen. In `__ToDelete` steht darüber „Wiederherstellen“.

### 2.9 Bearbeiten

- **Originaldateien nie drehen oder verändern.** Es gibt kein „passend drehen“. Einzige Funktion, die gedrehte Bilder schreibt, ist „Gerade ausrichten“, und sie legt immer eine neue Datei an.
- **Anzeige richtig herum:** Bilder (auch RAW) und Videos werden von selbst so gezeigt, wie es die Drehangabe der Kamera sagt.
- **Drehen** (Buttons rechts, Strg+L, Strg+R, Kontextmenü) dreht nur die Anzeige von Bildern und bleibt gespeichert. Bei Videos und sonstigen Dateien sind die Buttons deaktiviert. Bei gemischter Auswahl drehen sich nur die Bilder.
- **Gerade ausrichten** (Button rechts neben den Drehknöpfen, Strg+G, Kontextmenü): erstellt neben einem schiefen Bild die Kopie „Titel (rotated)“, um bis zu 12 Grad gedreht und im selben Seitenverhältnis so beschnitten, dass keine leeren Ecken bleiben. Danach ist die Kopie ausgewählt, auch im Einzelbild. Im Zweifel entsteht keine, mit Hinweis. Rückgängig löscht die Kopie (nur wenn sie unverändert ist) und wählt wieder das Original.
- **Umbenennen** (F2), bei mehreren Dateien mit Muster. Dateinamen dürfen mit Punkten enden, die Endung kommt dahinter (`Name..jpg`), Leerzeichen am Ende fallen weg. Ordner und Dateien ohne Endung dürfen nicht mit einem Punkt enden, das kann Windows nicht. Direkt nach einem Klick auf einen Ordner oder ohne ausgewählte Datei gilt F2 für den Ordner (`RenameByKey`, wie Entf über `clickedFolder`), nie für den obersten.
- **Ausschneiden und Kopieren** (Strg+X, Strg+C, `OnCopy`, `PackSelection`): ausgewählte Dateien, sonst gewählte Ordner oder der zuletzt angeklickte (`clickedFolder`, wie Entf). Gleiches Format wie der Explorer, geht darum in beide Richtungen. Verschoben wird erst beim Einfügen. Ausgeschnittenes ist bis dahin zu 50 % durchsichtig, in Raster, Vorschauleiste, Baum und Einzelbild (`ShowCut`, `Pasted.Waits`, `IsCut`), nicht in der Vorschau rechts. Ändert irgendein Programm die Zwischenablage, endet das (`WatchClipboard`). Der oberste Ordner lässt sich nicht ausschneiden.
- **Einfügen** (Strg+V, `OnPaste`, `Paste`, `Core/Pasted.cs`): Dateien aus der Zwischenablage kommen in den geöffneten Ordner, kopierte als Kopie, ausgeschnittene werden verschoben. Ein Bild ohne Datei (Screenshot, Browser) wird ein PNG `Eingefügt Datum Zeit`; es liegt für Rückgängig und Wiederholen zuerst in `data/Pasted`, das jeder Start leert. Alle Dateitypen und ganze Ordner (`FileOps.Paste`): belegte Ordnernamen werden `Name_2`, nie mischen, nie in sich selbst, Verknüpfungen auslassen. Mit Ordnern läuft es über `RunInit` (Fortschritt, Abbrechen). Ausgeschnittene Ordner ziehen auf demselben Laufwerk als Ganzes um, sonst Datei für Datei. Danach sind die Dateien ausgewählt, verdeckende Filter gehen aus. Im Suchfeld fügt Strg+V Text ein. Tests rufen `Paste` mit einem eigenen `DataObject` auf, **nie die echte Zwischenablage benutzen**.
- **Rückgängig** statt Bestätigungsdialogen (Ausnahmen: „Alles in den Hauptordner“, `__ToDelete` löschen und Favoriten löschen), für die laufende Sitzung.
- **Wiederholen** (Strg+Y, bewusst ohne Button): führt das zuletzt Rückgängiggemachte erneut aus (`FileOps.Redo`, `RedoLast`, Stapel `undone`), ohne neue Rückfrage, und lässt sich wieder rückgängig machen. Jede neue Änderung und das endgültige Löschen leeren den Stapel. `Undo` merkt sich je Schritt in `Step.Back`, wo die Datei jetzt liegt. Neue Arten von Schritten brauchen einen Fall in `Undo` **und** `Redo`.
- **Falsche Endung:** Hat ein Foto keine Vorschau, am Inhalt das echte Format erkennen und rechts einen Button zum Ändern der Endung anbieten. Nichts wird umgewandelt.

### 2.10 Videos

- Starten von selbst (Autoplay): im Einzelbild mit Ton, im Raster einmal in der Vorschau rechts ohne Ton (`StartPreviewVideo`), danach stehen dort Standbild und Abspielknopf. Vor jeder Dateiänderung hält `StopVideo` beide an. Im Einzelbild startet und pausiert ein Klick irgendwo auf das Video (`OnVideoClick`). Alle Videos haben ein Vorschaubild.
- **Geschwindigkeit** im Einzelbild: + und - (auch Ziffernblock) oder Knopf in der Abspielleiste (Menü), 0,25× bis 4× (`speeds`, `SetSpeed`, `VideoPlayer.Speed`). Gilt für alle folgenden Videos bis zum Schließen, nicht gespeichert. Die Vorschau im Raster läuft immer normal.
- Kann Windows ein Format nicht abspielen, übernimmt ein installiertes VLC, auch für Vorschaubilder. Sonst Button zum Standardprogramm anbieten. Bei HEVC (`VideoFile.IsHevc`) den Grund nennen und die Erweiterung im Store zeigen.

### 2.11 Hilfe

- F1 öffnet die Hilfe (`HelpDialog`, nicht modal, neben dem Programm benutzbar): links Kapitel zum Anklicken, nach Aufgaben gruppiert (Erste Schritte, Ansehen und finden, Ordner, Bilder sortieren, Bilder bearbeiten, Aufräumen, Probleme lösen), ohne Scrollen sichtbar, rechts der ganze Text. F1 und Esc schließen sie.
- Der Text steht in `src/Help.txt`. Bei jeder Änderung mitpflegen und **kompakt** halten, Einzelheiten gehören in `README.md`.

### 2.12 Einstellungen

- Zahnrad oben rechts (`SettingsDialog`): die komplette Tastaturbelegung mit erster und zweiter Taste, änderbar, „Auf Standard zurücksetzen“. Erst „Speichern“ übernimmt. Eine schon belegte Taste wechselt zur neuen Funktion, mit Hinweis. Fest ist nur Esc.
- Gespeichert wird nur, was vom Standard abweicht, in `data/preferences.json` (`Preferences`). Ohne Abweichung gibt es die Datei nicht. Neue Einstellungen kommen als weiteres optionales Feld dazu. `settings.json` bleibt für das, was sich das Programm selbst merkt.
- Alle Hinweise im Programm nennen die aktuellen Tasten.

### 2.13 Start

- Das Fenster muss beim ersten Start sichtbar vorn liegen.
- Es läuft nur ein Fenster. Ein zweiter Start holt das offene nach vorn.

## 3. Technik

### 3.1 Grundlagen

- **C# und WPF auf .NET Framework 4.8**, gebaut mit dem MSBuild von Windows. Es gibt hier kein .NET SDK, Node oder Python.
- **Nur C# 5:** kein `$""`, `?.`, `nameof`, `=>`-Member, `out var`, kein `await` in `catch`/`finally`.
- `.cs` und `.ps1` als UTF-8 **mit BOM**, sonst gehen Umlaute kaputt.
- Neue Dateien unter `src/` nimmt das Projekt automatisch auf.

### 3.2 Dateien und Threads

- Nie überschreiben. Endgültig löschen nur `__ToDelete` nach Rückfrage und Kopien, deren gleiches Original noch da ist. Gleiche Namen werden zu `Name_2.jpg`. Dateidaten bleiben erhalten.
- Jede Änderung läuft über `FileOps` (Log, Rückgängig) und in `MainWindow` über `Run()` (nacheinander, im Hintergrund).
- **Fortschritt** („Wird ausgeführt … (42 %)“ in der Statusleiste, `ShowRunning`): `WorkProgress` gehört zu jedem `Run()`. Schleifen über Dateien laufen über `WorkProgress.Each`, mehrere Schritte teilen sich den Bereich mit `Part`, Ordnerbäume zählen mit `Files` und `FileDone`, Suchen auf mehreren Threads hängen mit `Follow` daran. Neue Funktionen müssen das auch tun, sonst bleibt die Anzeige bei 0 %. Die Zahl geht nie zurück und endet bei 99 %. Der Balken bei `RunInit` zeigt denselben Wert.
- Werte aus Dialogen und Steuerelementen **vor** `Run()` lesen, der Code darin läuft in einem anderen Thread.
- Bilder mit `FileShare.Delete` öffnen und sofort schließen. Die Videowiedergabe sperrt Dateien: vorher `StopVideo()`, `VideoFrames.Without` macht das in `Run()` für Vorschaubilder.
- Ob es einen Ordner gibt, auf der Festplatte prüfen, nie nur in `settings.json`.

### 3.3 Ordner im Code

- `mainFolder`: oberster Ordner im Baum. `BaseFolder`: vom Nutzer markierter Hauptordner oder `null`. `folder`: angezeigter Ordner. `home`: Besitzer der Zifferntasten (`HomeOf`).
- Nummern stehen in `Target.Number` und werden in `Settings.Place` vergeben.
- `OriginalSource` von Mausereignissen kann ein `Run` sein. Immer `NodeAt()` benutzen.

### 3.3.1 Tasten

- `KeyMap` kennt alle Befehle (`Commands`) mit Standardtasten. `HandleKey` sucht zur gedrückten Taste den Befehl und ruft `Do` mit dessen **Standardtaste** auf. Der Code in `Do` und `PickedKey` arbeitet also immer mit Standardtasten.
- **Neue Taste:** Zeile in `KeyMap` und Fall in `Do`.
- Texte im Programm nennen die Standardtaste („Strg+Z“, „H drücken“). `KeyMap.InText` setzt die aktuelle ein: automatisch in `Tip`, `ShowToast`, `ConfirmDialog`, Hilfe und in Tooltips aus `MainWindow.xaml`. Menüs nehmen `KeyMap.Current.Label`. Text in „…“ bleibt, wie er ist.

### 3.4 Videos

- `Controls/VideoPlayer` spielt mit `MediaElement` oder, bei HEVC sofort und sonst nach einem Fehler, mit VLC (`Core/Vlc.cs`, `libvlc` 3 aus dem Programmordner von VLC, nichts wird mitgeliefert). VLC zeichnet in den Speicher, darum gibt es keine Überlagerungsprobleme. VLC dreht selbst, `VideoFrames` dreht dessen Bild für den Zwischenspeicher zurück. Ton aus geht über die Tonspur, weil die Lautstärke für das ganze Programm gelten würde.
- `MediaElement` und `MediaPlayer` ignorieren die Drehangabe der Datei. Die Anzeige dreht selbst (`ImageTools.ShownTurns`).
- Die Drehangabe steht als Matrix im Kopf der Videospur (`tkhd`), `VideoFile` liest sie nur.
- Der Explorer liefert für iPhone-Videos kein Vorschaubild (Fehler 8004B200). Darum nimmt `VideoFrames` ein Bild aus der Wiedergabe, etwa 1 s je Video, in eigener Warteschlange.
- Auf dem Rechner des Nutzers fehlt Windows der HEVC-Decoder, VLC 3 ist installiert, seine Videos sind meist H.264 aus dem iPhone, die aus dem Kinomodus HEVC.

### 3.5 Drehen

- `StoredOrientation`: Drehangabe in der Datei (EXIF, RAW, Video). `ShownOrientation`: dazu die Drehung des Nutzers. Alle Anzeigen und die Abmessungen richten sich danach.
- `ViewTurns`: Drehungen des Nutzers in `data/views.txt`, Schlüssel Größe und Änderungsdatum. So bleiben sie nach Verschieben, Umbenennen und Kopieren gültig.
- HEIC dreht der Decoder von Windows selbst.

- **Ausrichten** (`Horizon`): sucht gerade Kanten, die fast waagerecht oder senkrecht sind, und bewertet jeden Winkel. Zuerst zählen nur die Linien. Sind sie nicht eindeutig, entscheidet die Linienrichtung nahe am Neigungssensor des iPhones (MakerNote, `ExifTools.Gravity`), ganz ohne Linien der Sensor allein bis 3 Grad. Der Sensor steht bewusst an zweiter Stelle: In Bewegung (Boot, Mitziehen) lag er bei echten Fotos um bis zu 8 Grad daneben. `ImageTools.SaveStraightened` schreibt in voller Größe (JPG Qualität 95) mit Farbprofil, Dateidaten und EXIF-Block des Originals (`ExifTools.BlockFor`: Drehangabe 1, ohne kleine Vorschau und ohne Sensorwert, sonst würde die Kopie nochmal gedreht).

### 3.6 Ähnlichkeits-Hash

- `PictureHash`: 128 Bit (Helligkeitsverlauf nach rechts und unten auf 9 × 9 Feldern) plus Durchschnittsfarbe.
- Der Regler ist groß und folgt der Maus von jeder Stelle der Leiste aus (`OnLevelDown`), auch mit Mausrad und Pfeiltasten. Er startet immer bei 50 %. Das entspricht dem Unterschied 29, gemessen an echten Fotos: selber Moment im Mittel etwa 20, über eine Stunde Abstand mindestens 45. Bei 32 kamen schon fremde Bilder dazu.
- Die Aufnahmezeit (EXIF, nie das Dateidatum) verschiebt den Unterschied: bis 5 s −12, 1 min −6, 10 min 0, 1 h +8, ab 1 Tag +16, dazwischen logarithmisch (`TimeEffect`). Ohne Aufnahmezeit kein Einfluss.
- Verglichen wird immer mit dem ausgewählten Bild. `Cached` liest jede Datei nur einmal je Programmlauf.

### 3.6.1 RAW

- `RawPreview` zeigt das JPG, das die Kamera in die RAW-Datei gelegt hat (TIFF-Aufbau und RAF). Windows fehlt meist der Decoder. CR3 und X3F gehen so nicht, dort steht der Dateityp auf der Kachel.
- Die Drehangabe steht im ersten TIFF-Ordner der RAW-Datei, bei RAF nur im JPG darin (`ReadOrientation`).

### 3.6.2 PDF

- `Documents.PdfPages` nutzt `Windows.Data.Pdf` aus Windows 10/11, eingebunden über die `.winmd`-Dateien in `System32\WinMetadata` (`PhotoSorter.csproj`). Die Erweiterungen `AsTask`, `AsStream` gehen ohne Windows-SDK nicht, darum `Wait`, `DataReader` und `DataWriter`. Das PDF wird in den Speicher gelesen, damit die Datei zum Verschieben frei bleibt.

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
| `src/Core/Vlc.cs`, `src/Controls/VideoPlayer.cs` | Videos abspielen, mit Windows oder VLC |
| `src/Core/RawPreview.cs` | Vorschaubild aus RAW-Dateien |
| `src/Core/Documents.cs` | Text und PDF als Seitenbilder |
| `src/Core/PictureHash.cs` | ähnliche Bilder finden |
| `src/Core/DuplicateSearch.cs`, `Originals.cs` | gleiche Dateien finden, Verweis zum Original |
| `src/Core/EditedPairs.cs` | iPhone-Originale mit bearbeiteter Version finden |
| `src/Core/RawCleanup.cs` | RAW-Dateien ohne Bild finden |
| `src/Core/WorkProgress.cs` | Fortschritt der laufenden Änderung |
| `src/Core/Pasted.cs` | Dateien und Bilder aus der Zwischenablage |
| `src/Core/ViewTurns.cs` | Drehungen des Nutzers, nur für die Anzeige |
| `src/Core/Horizon.cs` | Neigung eines Bilds finden, gerade ausrichten |
| `src/Help.txt` | Text der Hilfe |
| `src/Core/FileType.cs` | echtes Format am Inhalt erkennen |
| `src/Core/Favorites.cs` | Kopien in `_BestOf` erkennen (Datum plus Größe oder Name) |
| `src/Core/PhotoItem.cs`, `FolderNode.cs` | Listeneintrag mit Thumbnail-Lader, Ordnerbaum |
| `src/Core/Settings.cs` | was sich das Programm merkt, Zifferntasten |
| `src/Core/KeyMap.cs`, `Preferences.cs` | Tastaturbelegung, Einstellungen des Nutzers |
| `src/Core/DeletedFiles.cs` | Herkunft gelöschter Dateien aus dem Log |
| `src/Core/ShellInterop.cs` | Windows-Shell und Fenster |
| `src/Controls/`, `src/Dialogs/` | Raster, Zoom-Bild, Tooltip, Dialoge |
| `data/` | `settings.json`, `preferences.json`, `views.txt`, `doublets.txt`, `Logs/` (nicht in Git) |

### 3.9 Wo was steht (`MainWindow.xaml.cs`, Methoden zum Suchen)

| Thema | Einstieg |
|---|---|
| Tasten | `HandleKey`, `Do`, `ShowKeyHints`, `OnSettings`, `KeysBeside` (Kürzel im Kontextmenü) |
| Ordner öffnen, laden, wechseln | `OpenRoot`, `LoadFolder`, `OpenFolder`, `ShowFolder`, `StepFolder` |
| Baum: Aufbau, Zahlen, Maus, Menü | `OpenTree`, `SyncTree`, `UpdateCounts`, `OnTreeMouseDown`, `OnTreeDrop`, `OnTreeMenu` |
| Zifferntasten | `CanHaveKey`, `AssignKey`, `HomeOf`, `RefreshTargets`, `ShowKeys` |
| Mehrere Ordner | `PickFolder`, `PickRange`, `PickedKey`, `ChangePicked` |
| Markierungen | `MarkBase`, `MarkReference`, `ToggleDone`, `ReopenFolders` |
| Ordner ändern | `AddTarget`, `NewFolderIn`, `RenameFolder`, `DissolveFolder`, `DeleteFolder`, `DeleteForever` |
| Dateien ändern | `Run`, `Finish`, `MoveItems`, `DeleteSelection`, `RestoreSelected`, `UndoLast`, `ToggleFavorite`, `Paste` |
| Funktionen links | `UpdateTidy`, `UpdateSearchButtons` (an/aus), `TidyIn`, `FixVideosIn`, `SortUneditedIn`, `CleanUpRaw`, `SearchDuplicates`, `SearchReference`, `Initialize`, `OnFinalize`, `OnGroupSimilar`, `GroupPhotos` (Datum, Aufnahmegerät), `OnShiftTime`, `OnSplitForeign` |
| Bereiche links auf/zu | `OnSection`, `Fold`, `FoldTree`, `ArrangeSections` |
| Raster, Filter, Auswahl | `ApplyView`, `Filtered`, `AfterSelection`, `SelectIndex`, `StartBand`, `ZoomGrid` |
| Vorschau, Einzelbild, Video | `UpdatePreview`, `OnView`, `StartVideo`, `OnVideoClick`, `SetFullscreen` |
| Drehen, Ausrichten, Hilfe | `RotateSelected`, `StraightenSelected`, `ShowHelp` |
| Meldungen | `ShowToast` |

Eine neue Funktion links braucht: Button in `MainWindow.xaml` mit `Tip`, an/aus in `UpdateSearchButtons` oder `UpdateTidy`, Ablauf über `Run()`, Logik in `src/Core`, Namen in den Listen `$tips` und `$offAll` im Test, bei Bedarf Haken in `InitializeDialog`, Absatz in `Help.txt`.

## 4. Bauen und testen

- **Alles in einem:** `powershell -NoProfile -ExecutionPolicy Bypass -File tests\Check.ps1` baut (nur wenn nötig, 17 s) und testet alle Teile gleichzeitig (35 s). Die Ausgabe nennt nur Fehler und Dauer. Es klappt auch, wenn das Programm beim Nutzer offen ist.
- **Nur einzelne Teile:** Namen anhängen, mit Komma: `Check.ps1 Keys,Tidy`.

| Teil | Inhalt |
|---|---|
| `Core` | Logik ohne Fenster: Drehen, Verschieben, Rückgängig, Endungen, Videokopf |
| `Basics` | Raster, Ziffern, Stern, Vorschauleiste, Ziehen, Ordner öffnen, Erledigt |
| `Folders` | Ordner-Dialoge, F2, N, Pfeile, Esc, Entf, Ordner mit Funktion |
| `Keys` | Zifferntasten, Hauptordner, H, Suche |
| `Similar` | Farben im Baum, Zoom, Bereiche links, Tooltips, Rechteck, Ähnliche Bilder |
| `Dissolve` | RAW-Vorschau, Erledigt bei neuen Dateien, X, mehrere Ordner, Nach Datum und Aufnahmegerät gruppieren, Aufnahmezeit verschieben, Internetbilder |
| `Cleanup` | RAW-Cleanup, Dialoge I und F, Doubletten, endgültig löschen, JPG-Videos |
| `Reference` | Referenzordner |
| `View` | Drehangabe, iPhone, Kamera, Einzelbild, Vollbild, Video, Ausrichten, Hilfe |
| `Tidy` | Kontextmenü, Sammlungen, Alles in den Hauptordner, Initialisierung, Neustart |

- **Neuer Test:** in den passenden Teil. Jeder Teil beginnt mit demselben Stand (40 Bilder, sechs Ordner mit Tasten) und darf keinen anderen voraussetzen. Gemeinsame Hilfen stehen unter `shared by all sections`. Auf Ergebnisse mit `Wait-For` warten, nicht mit fester Zeit. Dateien, die gerade verschoben werden, mit `Read-Shared` lesen.
- Screenshots und volle Ausgaben: `%TEMP%\PhotoSorterCheck`. Testvideos: `tests\videos`.
- `build.cmd` allein: Warnung MSB3644 ist normal. MSB3027 heißt, dass das Programm beim Nutzer offen ist. Die neue Exe liegt in `obj\Release`, `Start.cmd` übernimmt sie beim nächsten Start.
- Im Test nie `PhotoSorter.App` erzeugen: Es öffnet ein zweites Fenster.
- Beim Vollbildtest ist kurz ein Fenster zu sehen.

## 5. Offen

- Nicht automatisch getestet: HEIC, Ziehen mit echter Maus, sehr große Ordner.
- Der Test „Undo restores empty folders and number“ schlug einmal ohne erkennbare Ursache fehl.
- Idee: Bildvergleich.
