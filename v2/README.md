# Foto-Sortierer

Fotos und Videos schnell durchsehen, drehen, umbenennen und in Ordner einsortieren. Windows 10 oder 11, nichts zu installieren.

**Starten:** Doppelklick auf die Verknüpfung `Foto-Sortierer`. Du kannst sie auf den Desktop kopieren. Fehlt sie noch oder hast du den Programmordner verschoben, einmal `build.cmd` starten. Beim ersten Mal wird das Programm gebaut, das dauert einige Sekunden.

**F1** öffnet im Programm eine kompakte Hilfe. Links stehen alle Kapitel zum Anklicken. Du kannst sie neben dem Programm offen lassen, F1 oder Esc schließt sie.

## So sortierst du

1. Ordner öffnen oder ins Fenster ziehen.
2. Bild ansehen, mit Enter groß.
3. Mit **N** oder per Rechtsklick auf einen Ordner („Neuer Unterordner“) eigene Unterordner erstellen. Klicke einen Ordner an und drücke eine Zahl von 1 bis 9, dann ist das seine Taste (geht auch per Rechtsklick, „Zifferntaste“). Hatte sie schon ein anderer Ordner, wechselt sie. Sie steht neben dem Namen und bleibt immer gleich, auch nach einem Neustart.
4. Bild anklicken, Zifferntaste drücken oder Dateien auf den Ordner ziehen. Das nächste Bild erscheint.

Links sind Ordner und Funktionen, rechts stehen Vorschau und Informationen zum Bild.

## Ordner

- **Klick** zeigt nur die Dateien in diesem Ordner, immer als Raster.
- **Klick** auf einen zugeklappten Ordner klappt ihn immer auf. Zu geht er mit einem **Doppelklick** oder dem kleinen Pfeil davor. Per Rechtsklick öffnest oder schließt du alle untergeordneten Ordner auf einmal.
- **Ziehen** verschiebt einen Ordner in einen anderen.
- **Mehrere Ordner auf einmal:** Mit Strg+Klick nimmst du Ordner dazu oder wieder heraus, mit Umschalt+Klick (oder Umschalt+Pfeil hoch / runter) alle dazwischen. Der gerade geöffnete Ordner ist gleich mit dabei, außer die anderen liegen in ihm. Ausgewählte Ordner sind orange hinterlegt. Dann gelten für alle zusammen: **X** auflösen, **Entf** löschen, **E** erledigt, **1 bis 9** in den Ordner mit dieser Taste verschieben, **N** in einen neuen Ordner verschieben (**Leertaste** sofort, ohne nach dem Namen zu fragen), dazu Ziehen und Rechtsklick. Strg+Z macht alles auf einmal rückgängig (außer der Erledigt-Markierung, dafür nochmal E). Esc oder ein einfacher Klick hebt die Auswahl auf.
- Die Zahl in Klammern ist die Anzahl der Dateien direkt im Ordner.
- **Löschen:** Leere Ordner werden gelöscht, Ordner mit Dateien kommen nach `__ToDelete`. Klickst du links auf einen Ordner und drückst Entf, wird der **Ordner** gelöscht, auch wenn Bilder darin sind. Sobald du ein Bild anklickst oder mit den Tasten arbeitest, gilt Entf wieder für die Bilder.
- **`__ToDelete` leeren:** Ordner links anklicken und Entf drücken (oder Rechtsklick, „Ordner löschen“). Nach der Rückfrage mit „Ja“ ist er mit allem darin **endgültig** gelöscht, ohne Papierkorb und ohne Strg+Z.
- **Hauptordner:** Rechtsklick auf einen Ordner, „Als Hauptordner markieren“. Seine Zeile ist grün hinterlegt und trägt das Zeichen „Haupt“. Alle Ordner darüber und daneben werden grau, die daneben klappen zu. Im Hauptordner selbst klappt nur die erste Ebene auf. Du kannst sie jederzeit wieder aufklappen. Die Zifferntasten 1 bis 9 kannst du dann allen Ordnern darin geben, auch tiefer liegenden (nicht den blauen und grauen), und sie gelten überall, und `_BestOf`, `_Videos`, `_RAW`, `_Internet` (im Baum blau) und `__ToDelete` (grau, mit allen Ordnern darin, auch `Doublets` und `Sonstiges`) entstehen in ihm, egal welchen Ordner du gerade ansiehst. Ohne Markierung ist der oberste geöffnete Ordner der Hauptordner. **Ordner mit Datum:** Hat der Hauptordner ein Datum im Namen (`2024-07-15`, auch mit Zusatz wie `2024-07-15 Geburtstag`) und du gehst links zu einem anderen Ordner mit Datum auf derselben Ebene, wird dieser von selbst der neue Hauptordner. Er darf auch in einem anderen Ordner liegen, nur nicht höher oder tiefer. Gehst du gleich in einen Unterordner eines anderen Datumsordners, wird der Datumsordner darüber der Hauptordner. Bei allen anderen Ordnern bleibt der Hauptordner, wie er ist. Mit H kannst du ihn immer selbst festlegen.
- **Neuer Unterordner** (N oder Rechtsklick) legt den neuen Ordner immer im gerade gewählten Ordner an.
- **Ordner auflösen** (X oder Rechtsklick) verschiebt alles aus dem gewählten Ordner in den Ordner darüber und löscht den leeren Ordner. Danach siehst du den Ordner darüber als Raster und bist in der Ordnerauswahl, als hättest du ihn angeklickt. Unterordner ziehen als Ganzes mit um. Gleiche Namen bekommen eine Nummer. Der Ordner darüber bleibt nur dann erledigt, wenn beide Ordner erledigt waren. Strg+Z macht es rückgängig.
- **Tasten:** Ohne Hauptordner: Sie gelten für die Unterordner des gewählten Ordners. Haben diese keine Tasten, bleiben die Tasten der Ordner daneben aktiv.
- **Rechtsklick:** neuer Unterordner, umbenennen, auflösen, löschen, Zifferntaste zuweisen oder entfernen.

| Taste | Wirkung |
|---|---|
| H | gewählten Ordner als Hauptordner festlegen, nochmal H hebt es auf. Umschalt+H öffnet den Hauptordner |
| R | gewählten Ordner als Referenzordner festlegen, nochmal R hebt es auf |
| E | gewählten Ordner als erledigt markieren, nochmal E hebt es auf. Beim Markieren öffnet sich das Raster, und du bist bei den Ordnern: Pfeil runter öffnet gleich den nächsten. Das Ordnersymbol bekommt einen kleinen grünen Haken. Kommen neue Dateien in den Ordner, verschwindet er von selbst |
| N | neuen Ordner im gewählten Ordner erstellen. Sind mehrere Dateien markiert, werden sie gleich dorthin verschoben. Als Name ist `Gruppe-01`, `Gruppe-02` usw. eingetragen: Nochmal N oder Enter übernimmt ihn, Tippen ersetzt ihn. Beginnt dein Name mit N, tippe ein großes N |
| X | gewählten Ordner auflösen: Inhalt in den Ordner darüber verschieben, Ordner löschen |
| I | Initialisierung starten (Auswahl der Funktionen öffnet sich) |
| F | Finalisierung starten (Auswahl der Funktionen öffnet sich) |
| S | ähnliche Bilder zum ausgewählten Bild suchen |
| 1 bis 9 | Bilder in deine Ordner verschieben. Direkt nach einem Klick auf einen Ordner (oder Esc im Raster): dem Ordner diese Taste geben, nochmal dieselbe Zahl nimmt sie weg |
| Entf | Bilder oder den angeklickten Ordner löschen: verschiebt nach `__ToDelete`. Auf `__ToDelete` selbst: nach Rückfrage endgültig löschen |
| B oder Einfg | Favorit: Kopie in `_BestOf`, wie der Stern auf dem Bild |
| Strg+R / Strg+L | Bild in der Anzeige nach rechts / links drehen |
| Strg+G | gerade Kopie eines schiefen Bilds erstellen |
| F1 | Hilfe |
| F2 | umbenennen: den Ordner, wenn du ihn gerade links angeklickt hast, sonst die ausgewählten Dateien (mehrere mit Muster). Dateinamen dürfen mit Punkten enden, die Endung kommt dahinter: `Und dann...` wird zu `Und dann....jpg`. Leerzeichen am Ende fallen weg |
| Strg+X / Strg+C | ausgewählte Dateien ausschneiden / kopieren, direkt nach einem Klick auf einen Ordner den Ordner. Mit Strg+V kommen sie in einen anderen Ordner |
| Strg+V | Bilder, andere Dateien und Ordner aus der Zwischenablage in den geöffneten Ordner einfügen, siehe „Ausschneiden, Kopieren, Einfügen“ |
| Strg+Z | rückgängig (bis zum Schließen des Programms) |
| Strg+Y | wiederholen, was du gerade rückgängig gemacht hast, auch mehrmals. Geht, bis du etwas anderes änderst |
| Leertaste | ausgewählte Bilder sofort in einen neuen Ordner verschieben, wie zweimal N, aber auch bei nur einem Bild: Der Ordner heißt `Gruppe-01`, `Gruppe-02` usw. Strg+Z holt die Bilder zurück. Läuft im Einzelbild ein Video, hält die Leertaste es an und spielt es weiter |
| Enter | Einzelbild ein und aus |
| + / - | Video im Einzelbild schneller / langsamer, auch auf dem Ziffernblock |
| F11 | Vollbild ein und aus: ohne Titelleiste, Taskleiste, obere Leiste, Statusleiste und Bilddetails. Gehst du mit der Maus an den oberen Rand, erscheint die obere Leiste über dem Bild, gehst du weg, verschwindet sie. Die Bilddetails kannst du dort einblenden, im Vollbild sind sie anfangs immer aus. Esc im Raster beendet es auch |
| Esc | vom Einzelbild zurück zum Raster. Im Raster: von den Bildern zum geöffneten Ordner wechseln, danach gelten hoch / runter, Entf und F2 für Ordner |
| Strg+Klick, Umschalt+Klick | mehrere auswählen, auch im Filmstreifen |
| Rechteck mit der Maus | im Raster mehrere Dateien markieren. Neben einem Bild beginnen, mit Strg kommen sie zur Auswahl dazu, Esc bricht ab |
| Pfeil hoch / runter nach einem Klick auf einen Ordner oder Esc im Raster | nächsten sichtbaren Ordner öffnen. Pfeil links / rechts oder ein Klick auf ein Bild wechselt zurück zu den Bildern |
| Pfeile, mit Umschalt | bewegen, Bereich auswählen |
| Strg+A, Strg+F, F5 | alles auswählen, suchen, neu einlesen. Ordner, die du außerhalb des Programms anlegst oder löschst, erscheinen und verschwinden links von selbst |

Im Raster ändert Strg+Mausrad die Größe der Vorschaubilder. Im Einzelbild zoomt das Mausrad, Ziehen verschiebt den Ausschnitt, Doppelklick wechselt den Zoom. Ist nicht gezoomt, kannst du das große Bild auf einen Ordner ziehen.

Der Knopf neben „Einzelbild“ blendet unten eine Leiste mit den anderen Bildern ein und aus. Am Anfang ist sie aus, deine Wahl bleibt gespeichert.

Der erste Knopf oben rechts blendet die Bilddetails aus und wieder ein, im Raster und im Einzelbild. Ohne sie reicht das Bild bis an den rechten Rand. Auch das bleibt gespeichert.

## Videos

Wählst du im Raster ein Video aus, läuft es rechts in der Vorschau von selbst einmal ab, ohne Ton. Ein Klick darauf oder ein Doppelklick auf die Kachel öffnet es groß, dort startet es sofort mit Ton. Im Einzelbild hält ein Klick auf das Video es an, ein weiterer spielt es weiter. Mit **+** und **-** oder dem Knopf „1×“ unter dem Video änderst du die Geschwindigkeit: 0,25×, 0,5×, 1×, 1,5×, 2×, 3× oder 4×. Sie gilt auch für die nächsten Videos, bis du das Programm schließt. Kennt Windows das Format nicht, vor allem HEVC aus dem Kinomodus des iPhones, nimmt das Programm die Decoder von VLC, wenn VLC 3 (64 Bit) installiert ist. Du merkst davon nichts. Ohne VLC fehlt solchen Videos das Vorschaubild, und ein Button öffnet sie im Standardprogramm. Ein zweiter zeigt die „HEVC-Videoerweiterung“ im Microsoft Store.

## Text und PDF ansehen

Textdateien (TXT, LOG, MD, CSV) und PDFs haben eine Vorschau: im Raster und rechts den Anfang, im Einzelbild die ganze Seite. Mit **Bild hoch** und **Bild runter** oder den Pfeilen unten blätterst du durch die Seiten, mit dem Mausrad vergrößerst du. Die Pfeiltasten wechseln wie immer zur nächsten Datei. PDFs mit Passwort, beschädigte und sehr große (über 250 MB) zeigen nur ihr Symbol, von sehr langen Texten siehst du das erste Megabyte. Die Dateien werden nur gelesen.

## Nach Favoriten filtern

Der Stern neben dem Suchfeld zeigt im gewählten Ordner nur noch die Favoriten. Gleichzeitig zeigen die Zahlen im Ordnerbaum, wie viele Favoriten es in jedem Ordner gibt, Ordner mit Favoriten sind orange, genau wie bei der Suche. Er bleibt an, wenn du den Ordner wechselst, und lässt sich mit den anderen Filtern und der Suche kombinieren. Nimmst du einem Bild den Stern, verschwindet es aus der Ansicht. Ein zweiter Klick zeigt wieder alle Dateien.

Der durchgestrichene Stern daneben macht das Gegenteil: Er zeigt nur Dateien, die keine Favoriten sind, und zählt sie im Ordnerbaum. Gibst du einem Bild dort einen Stern, verschwindet es, und das nächste ist ausgewählt. Es ist immer nur einer der beiden Filter an.

## Ausschneiden, Kopieren, Einfügen

**Von Ordner zu Ordner:** Bilder auswählen, **Strg+X** drücken, links den Zielordner anklicken, **Strg+V** drücken. Die Bilder werden erst beim Einfügen verschoben. Bis dahin sind ausgeschnittene Bilder und Ordner halb durchsichtig. Kopierst du etwas anderes, auch in einem anderen Programm, sehen sie wieder normal aus, denn dann lassen sie sich nicht mehr einfügen. Mit **Strg+C** statt Strg+X bleiben die Originale, und es entstehen Kopien. Direkt nach einem Klick auf einen Ordner (oder mit mehreren ausgewählten Ordnern) gelten beide Tasten für die Ordner. Das geht auch vom Programm in den Windows-Explorer.

**Aus dem Explorer:** Kopiere Dateien im Windows-Explorer mit Strg+C und drücke im Programm **Strg+V**: Sie kommen als Kopie in den geöffneten Ordner. Mit Strg+X ausgeschnittene Dateien werden verschoben. Auch ein Bild ohne Datei geht, zum Beispiel ein Screenshot oder „Bild kopieren“ im Browser. Es wird als PNG gespeichert und heißt `Eingefügt 2027-01-15 18-30-00.png`. Danach sind die neuen Dateien ausgewählt. Gibt es einen Namen schon, kommt `_2` dahinter, überschrieben wird nichts. Auch ganze Ordner gehen, mit allem darin. Gibt es einen Ordner mit dem Namen schon, kommt der neue als `Name_2` daneben, die Inhalte werden nicht vermischt. Bei großen Ordnern siehst du unten den Fortschritt und kannst abbrechen. Verknüpfungen in den Ordnern werden ausgelassen. Strg+Z macht es rückgängig.

## Reihenfolge der Bilder

Die Bilder sind nach Aufnahmedatum sortiert, die ältesten zuerst. Bei Dateien ohne Aufnahmedatum zählt das Änderungsdatum. Beim ersten Öffnen eines großen Ordners siehst du die Dateien sofort, zunächst nach Änderungsdatum. Sobald alle Aufnahmedaten gelesen sind, ordnet das Programm sie einmal um. Deine Auswahl bleibt dabei. In der Liste oben kannst du stattdessen Name, Änderungsdatum oder Größe wählen, der Pfeil daneben kehrt die Reihenfolge um. Deine Wahl bleibt gespeichert.

## Nach Kamera filtern

Die Liste „Alle Kameras“ oben zeigt alle Kameras im gewählten Ordner mit der Anzahl der Dateien. Die gewählte Kamera bleibt eingestellt, wenn du den Ordner wechselst, bis du wieder „Alle Kameras“ wählst oder das Programm schließt. Gibt es in einem Ordner keine Bilder von ihr, bleibt die Ansicht leer und nennt den Grund.

## Suchen

Das Suchfeld (Strg+F) filtert die Bilder im gewählten Ordner nach dem Dateinamen. Das **X** im Feld oder Esc leert es wieder, Enter behält die Suche und wechselt zu den Bildern. Gleichzeitig zeigen die Zahlen im Ordnerbaum, wie viele Treffer es in jedem Ordner gibt, Ordner mit Treffern sind orange. Bei einem zugeklappten Ordner steht zum Beispiel „(1, darunter 2)“: eine Datei im Ordner selbst, zwei weiter unten.

## Drehen

Bilder und Videos erscheinen von selbst richtig herum, wenn die Kamera die Drehung vermerkt hat. Liegt ein Bild trotzdem falsch, drehst du es mit den Knöpfen rechts oder mit Strg+R und Strg+L. Das ändert nur die Anzeige in diesem Programm, die Originaldatei bleibt unberührt. Andere Programme zeigen das Bild also wie bisher. Deine Drehung bleibt gespeichert, auch wenn du das Bild hier verschiebst oder umbenennst. Videos lassen sich nicht von Hand drehen.

## Gerade ausrichten

Der Knopf rechts neben den Drehknöpfen (Strg+G) erstellt von einem leicht schiefen Bild eine gerade Kopie. Das Bild wird wirklich gedreht, und die dabei entstehenden leeren Ränder werden abgeschnitten. Die Kopie liegt im selben Ordner, heißt „Titel (rotated)“ und ist danach ausgewählt. Aufnahmedatum, Kamera und Ort bleiben bei JPG und HEIC erhalten. Das geht auch mit mehreren ausgewählten Bildern. Den Winkel findet das Programm an Linien im Bild, zum Beispiel Horizont oder Hauswänden. Bei iPhone-Fotos hilft zusätzlich der Neigungssensor, dessen Werte im Bild stehen. Ist nichts eindeutig, entsteht keine Kopie, und unten steht ein Hinweis. Mehr als 12 Grad gelten als Absicht.

**Das Original bleibt immer unverändert.** Gefällt dir das Ergebnis nicht, entfernt Strg+Z die Kopie wieder. Aus HEIC- und RAW-Bildern wird eine JPG-Kopie, aus PNG, BMP, GIF und TIFF eine PNG-Kopie.

## Favoriten

Der Stern oben rechts auf jedem Bild legt eine Kopie in den Unterordner `_BestOf` des Hauptordners. Das Original bleibt, wo es ist, und sein Stern ist gefüllt. Ein zweiter Klick verschiebt die Kopie nach `__ToDelete`.

Löschst du einen Favoriten oder einen Ordner mit Favoriten, fragt das Programm vorher nach. „Löschen“ ist ausgewählt, Enter bestätigt also, Esc bricht ab. Danach kommt das Original nach `__ToDelete`, und die Kopie in `_BestOf` wird entfernt. Hast du die Kopie bearbeitet, kommt sie auch nach `__ToDelete`. Strg+Z holt beides zurück. Löschst du dagegen nur die Kopie in `_BestOf`, bleibt das Original, wo es ist.

## Funktionen

Die Funktionen links unten stehen in zwei Bereichen, darüber liegt der Bereich „Ordner“. Ein Klick auf die Überschrift klappt einen Bereich mit einer kurzen Animation auf oder zu, das bleibt gespeichert. So bekommen die anderen mehr Platz. Jeder offene Bereich ist so hoch wie sein Inhalt. Reicht die Fensterhöhe nicht für alle, bekommen „Ordner“ und „Hauptordner-Funktionen“ einen Scrollbalken, die Überschriften bleiben dabei stehen. Ist „Ordner“ zugeklappt, haben die Funktionen den ganzen Platz.

Alle Funktionen links unten brauchen einen Hauptordner. Klicke einen Ordner an und drücke **H**, das geht auch mit dem obersten. Ist noch keiner markiert, fragt die Funktion beim Start danach: Du nimmst den obersten geöffneten Ordner oder den gerade gewählten, danach geht es gleich weiter. Liegt der gewählte Ordner nicht im Hauptordner, warnt die Funktion und fragt, ob du wechseln willst: auf den obersten, den übergeordneten oder den gewählten Ordner. Du kannst auch beim jetzigen Hauptordner bleiben oder abbrechen. Ausgegraut ist eine Funktion, wenn es für sie nichts zu tun gibt.

## Sammlungen

Die Buttons „Videos“, „RAW“ und „Sonstige Dateien“ links unter „Sammlungen“ verschieben alle passenden Dateien des links gewählten Ordners auf einmal in einen Unterordner des Hauptordners: Videos nach `_Videos`, RAW-Dateien nach `_RAW`, alles andere außer Fotos nach `__ToDelete\Sonstiges`. Dateien in Unterordnern bleiben, wo sie sind. Strg+Z macht es rückgängig.

## Internetbilder trennen (experimentell)

Trennt deine eigenen Fotos von Bildern aus dem Internet. Der Button links unter „Sammlungen“ zeigt alle Aufnahmegeräte, die in den Bildern des gewählten Ordners stehen. Hake an, welche dir gehören. Alle anderen Bilder kommen nach `_Internet` im Hauptordner. Deine Auswahl bleibt gespeichert, neue Geräte sind mit „neu“ gekennzeichnet und zuerst angehakt.

Bilder ohne Gerät haben zwei eigene Zeilen: Die mit Aufnahmedatum bleiben zuerst, die ganz ohne Angaben kommen nach `_Internet`. Beides kannst du ändern.

**Achtung:** Messenger wie WhatsApp entfernen die Angaben, auch bei deinen eigenen Fotos. Umgekehrt enthalten manche Bilder aus dem Internet noch die Kamera des Fotografen, sie erkennst du am fremden Gerät. Sieh `_Internet` also kurz durch. Videos und Unterordner bleiben, wie sie sind. Strg+Z macht es rückgängig.

## Doubletten-Cleanup

Der Button links unten sucht im gewählten Ordner und in allen seinen Unterordnern nach Dateien mit exakt gleichem Inhalt, egal wie sie heißen und in welchem dieser Ordner sie liegen. `_BestOf` und `__ToDelete` darunter bleiben außen vor. Endet ein Name mit einer Nummer wie `_2`, wird diese Datei bevorzugt aussortiert: Von `Strand.jpg` und `Strand_2.jpg` bleibt `Strand.jpg`, egal welche älter ist. Als solche Nummer zählt nur eine einzelne Ziffer von 1 bis 9, `Urlaub_12` oder `IMG_1234` also nicht. Sonst bleibt die Datei mit dem ältesten Erstelldatum. Alle anderen kommen nach `__ToDelete\Doublets`. Wählst du dort ein Bild aus, steht rechts der Pfad zum Original. Ein Klick darauf zeigt es an. Bilder, die nur ähnlich aussehen oder neu gespeichert wurden, zählen nicht. Vor dem Start fragt das Programm nach: „Ja“ oder Enter startet, „Nein“ oder Esc bricht ab. In der Initialisierung (**I**) läuft die Funktion ohne diese Frage. Abbrechen geht jederzeit, Strg+Z macht alles rückgängig.

## Doubletten im Referenzordner

Damit findest du Dateien, die du anderswo schon hast, zum Beispiel in deinem fertigen Fotoarchiv. Bestimme zuerst den Referenzordner: Ordner links anklicken und **R** drücken, oder per Rechtsklick. Liegt er woanders, auch auf einem anderen Laufwerk, öffne ihn zuerst mit „Ordner öffnen“, drücke dort **R** und öffne danach wieder deinen Hauptordner. Die Markierung bleibt gemerkt. Welcher Ordner es ist, zeigt der Tooltip des Buttons. Erst wenn der Referenzordner bestimmt ist, ist die Funktion aktiv. Fehlt noch der Hauptordner, fragt sie danach. Alle Dateien im Hauptordner und seinen Unterordnern, die mit exakt gleichem Inhalt auch im Referenzordner oder dessen Unterordnern liegen, kommen nach `__ToDelete\Doublets` im Hauptordner. Es ist egal, wie sie heißen, welche älter ist und welchen Ordner du gerade ansiehst.

Der Referenzordner bleibt unverändert. `_BestOf` und `__ToDelete` im Hauptordner bleiben außen vor, und aussortierte Dateien in `__ToDelete` zählen auch im Referenzordner nicht. Der Hauptordner selbst oder ein Ordner, der ihn enthält, kann nicht Referenz sein. Wählst du ein verschobenes Bild aus, steht rechts der Pfad zur Datei im Referenzordner. Liegt sie außerhalb, öffnet ein Klick den Windows-Explorer. Abbrechen geht jederzeit, Strg+Z macht alles rückgängig.

## JPG-Videos

Manche Videos tragen fälschlich eine Bild-Endung wie `.jpg` und haben dann keine Vorschau. Der Button links unter „Cleanup“ sucht sie im gewählten Ordner und gibt ihnen die passende Endung, zum Beispiel `.mp4` oder `.mov`. Der Inhalt bleibt unverändert, echte Bilder bleiben, wie sie sind. Strg+Z macht es rückgängig.

## Initialisierung

Der Button links unten oder die Taste **I** führt mehrere Funktionen nacheinander aus, gedacht für den Start mit einem neuen Ordner. Im Fenster hakst du an, was passieren soll. Am Anfang ist alles angehakt: Alles in den Hauptordner, JPG-Videos, Doubletten-Cleanup, iPhone-Original-Cleanup, Videos, RAW, Sonstige Dateien. Alles läuft in dieser Reihenfolge und immer im Hauptordner, egal welchen Ordner du gerade ansiehst. Strg+Z macht alle Schritte zusammen rückgängig.

## Finalisierung

Gedacht für den Schluss, wenn alle Bilder sortiert sind. Funktioniert wie die Initialisierung: Der Button links unter „Funktionsgruppen“ oder die Taste **F** öffnet die Auswahl. Sie ist aktiv, sobald es im Hauptordner `_RAW` oder `__ToDelete` gibt.

1. **RAW-Cleanup** (siehe unten)
2. **`__ToDelete` endgültig löschen:** der ganze Ordner mit allem darin, auch mit den RAW-Dateien aus Schritt 1. Es kommt keine weitere Rückfrage. Gelöschtes liegt nicht im Papierkorb, und Strg+Z holt es nicht zurück.

Willst du die RAW-Dateien vorher noch ansehen, nimm beim zweiten Punkt den Haken weg.

## Fortschritt

Solange das Programm Dateien ändert, steht unten links vor der Anzahl der Dateien „Wird ausgeführt …“ und in Klammern, wie viel Prozent geschafft sind. Bei einer einzelnen Datei bleibt die Zahl bei 0 %, bis sie fertig ist.

## Alles in den Hauptordner

Der Button links unten macht das Einsortieren rückgängig: Alle Dateien aus allen Unterordnern, auch aus tieferen, kommen direkt in den Hauptordner, und die leeren Ordner verschwinden. Es ist egal, welchen Ordner du gerade ansiehst. Das Symbol ist rot, weil die Funktion alles zurücksetzt. Darum fragt das Programm vorher nach.

**Achtung:** Das gilt auch für `__ToDelete` und `_BestOf`. Aussortierte Bilder liegen danach wieder bei den anderen, und Favoriten sind doppelt da. Die doppelten entfernt „Doubletten-Cleanup“. Gleiche Namen bekommen eine Nummer, zum Beispiel `Bild_2.jpg`. Versteckte Ordner und Verknüpfungen bleiben, wo sie sind. Strg+Z stellt alle Ordner wieder her, bis du das Programm schließt.

## iPhone-Original-Cleanup

Bearbeitest du ein Bild auf dem iPhone, gibt es danach zwei: das Original `IMG_1234` und die bearbeitete Version `IMG_E1234`. Der Button links unten verschiebt im gewählten Ordner alle Originale nach `__ToDelete\iPhone-Originale`, zu denen es dort eine bearbeitete Version gibt. Die Endung darf verschieden sein, zum Beispiel HEIC und JPG. Bearbeitete Videos behandelt er genauso. Unterordner bleiben, wie sie sind. Haben beide Dateien verschiedene Aufnahmezeiten, gehören sie nicht zusammen, und das Original bleibt. Wählst du ein aussortiertes Original aus, steht rechts unter „Bearbeitet“ der Pfad zur bearbeiteten Version. Ein Klick darauf zeigt sie an. Strg+Z macht alles rückgängig.

## RAW-Cleanup

Hast du Bilder aussortiert, liegen ihre RAW-Dateien noch in `_RAW`. Der Button links unten verschiebt alle RAW-Dateien aus `_RAW` nach `__ToDelete\RAW`, zu denen es kein Bild mehr gibt. Gesucht wird im Hauptordner mit allen Unterordnern, nicht daneben. Bilder in `__ToDelete` gelten als gelöscht. Bild und RAW-Datei gehören zusammen, wenn sie gleich heißen, zum Beispiel `DSC1.ARW` und `DSC1.JPG`. Umbenannte Bilder erkennt das Programm an Aufnahmezeit und Kamera.

**Achtung:** RAW-Dateien, zu denen es nie ein Bild gab, werden auch verschoben. Strg+Z macht alles rückgängig.

## Ähnliche Bilder gruppieren

Bild auswählen und **S** drücken, oder den Button links unten. Ein Fenster zeigt alle ähnlichen Bilder aus demselben Ordner, die ähnlichsten zuerst. Mit dem Regler bestimmst du, wie ähnlich sie sein müssen: Er startet immer bei 50 %, weiter rechts kommen sofort mehr dazu. Auch die Aufnahmezeit zählt: Kurz nacheinander aufgenommene Bilder gelten als ähnlicher, Bilder von einem anderen Tag als weniger ähnlich. Ein Klick auf ein Bild nimmt es aus. Unten steht ein Name für den neuen Ordner, zum Beispiel `Gruppe-01`. Tippe einfach los, um ihn zu ersetzen. Enter erstellt den Ordner und verschiebt die Bilder. Strg+Z macht es rückgängig.

## Nach Datum gruppieren

Der Button links unten verschiebt die Bilder und Videos des gewählten Ordners in Unterordner nach ihrem Aufnahmedatum. Im Fenster wählst du einen Ordner pro Tag (`2024-07-15`), Monat (`2024-07`) oder Jahr (`2024`) und siehst vorher, welche Ordner entstehen. Es zählt nur das Datum, das die Kamera im Bild gespeichert hat (EXIF), nie das Dateidatum. Dateien ohne Aufnahmedatum bleiben im Ordner.

**Danach** ist der erste Datumsordner geöffnet und als Hauptordner markiert, du kannst also gleich mit dem ersten Tag anfangen. Beim Nachsortieren ist es der erste, der Dateien bekommen hat. Strg+Z macht auch den vorherigen Hauptordner wieder zum Hauptordner.

**Nachsortieren:** Du kannst die Funktion jederzeit wieder ausführen, auch wenn die Ordner schon da sind. Neue Dateien kommen in den vorhandenen Ordner, auch in einen, den du ergänzt hast, zum Beispiel `2024-07-15 Geburtstag`, wenn es für den Tag nur diesen gibt. Dateien, die in einem reinen Datumsordner am falschen Tag liegen, etwa nach „Aufnahmezeit verschieben“, kommen in den richtigen. Mit dem Haken im Fenster kannst du das abschalten. Ordner mit eigenem Namen räumt das Programm nie um. Hast du gerade selbst einen Tagesordner geöffnet, kommen falsche Dateien in die Ordner daneben. Leer gewordene Ordner bleiben stehen.

**Initialisieren:** Der Haken „Jeden Datumsordner initialisieren“ ist am Anfang an. Dann läuft in jedem Ordner, der Dateien bekommen hat, gleich die Initialisierung, so als wäre er der Hauptordner: JPG-Videos, Doubletten-Cleanup, iPhone-Original-Cleanup, Videos, RAW und Sonstige Dateien. `_Videos`, `_RAW` und `__ToDelete` entstehen also in jedem Datumsordner. „Alles in den Hauptordner“ läuft dabei nicht mit, damit deine Unterordner erhalten bleiben. Die Suche nach Doubletten läuft nur einmal für alle Datumsordner zusammen. Aussortiert wird eine Datei nur, wenn es sie im selben Datumsordner noch einmal gibt. „RAW-Cleanup“ und „Finalisierung“ arbeiten immer im Hauptordner: Willst du sie für einen Datumsordner, markiere ihn zuerst als Hauptordner (H). Strg+Z macht alles zusammen rückgängig.

**Videos** (MP4, MOV, M4V, 3GP): Es zählt die Aufnahmezeit des iPhones, sonst die Zeit im Dateinamen (`VID_20240715_183000.mp4`), sonst die Zeit im Video selbst. Manche Kameras schreiben die falsch umgerechnet hinein, dann kann ein Video kurz vor oder nach Mitternacht am falschen Tag landen. Bei anderen Videos (AVI, MTS, MKV) zählt nur die Zeit im Dateinamen.

 In `_BestOf` und `__ToDelete` ist die Funktion aus. Strg+Z macht es rückgängig.

## Aufnahmezeit verschieben

Für Bilder einer Kamera, deren Uhr falsch ging, zum Beispiel nach einer Reise in eine andere Zeitzone. Der Button links unter „Cleanup“ stellt die Aufnahmezeit um ganze Stunden vor oder zurück. Du wählst, ob das für die ausgewählten Bilder gilt, für alle Bilder des gewählten Ordners oder nur für die eines Geräts, und siehst vorher die alte und die neue Zeit. Stunden und Richtung merkt sich das Programm, auch nach einem Neustart: Beim nächsten Mal stehen sie schon da, bis du sie änderst. Danach stimmen auch „Nach Datum gruppieren“ und die Sortierung nach Aufnahmedatum.

**Achtung:** Anders als beim Drehen ändert das Programm hier die Dateien selbst, aber nur die Ziffern der Aufnahmezeit (EXIF). Bild, Dateigröße und Dateidatum bleiben gleich. Kopien in `_BestOf` werden mit geändert. Strg+Z macht es rückgängig. Bilder ohne Aufnahmezeit und Videos bleiben unverändert, einzelne Formate lassen sich nicht ändern, das meldet das Programm.

**RAW-Dateien** gehen automatisch mit, egal ob sie neben dem Bild, in `_RAW` oder sonst im Hauptordner liegen (nicht in `__ToDelete`). Bild und RAW-Datei gehören zusammen, wenn Name und Aufnahmezeit gleich sind. Umbenannte Bilder erkennt das Programm an Aufnahmezeit und Kamera. Hat eine RAW-Datei schon eine andere Zeit als ihr Bild, bleibt sie, wie sie ist.

## Nach Aufnahmegerät gruppieren

Der Button links unter „Gruppierungen“ verschiebt die Bilder des gewählten Ordners in Unterordner nach dem Gerät, mit dem sie aufgenommen wurden, zum Beispiel `iPhone 15 Pro` und `NIKON D750`. Im Fenster hakst du an, welche Geräte einen Ordner bekommen, am Anfang sind es alle. Dahinter steht, wie viele Dateien es sind. Bilder von Geräten ohne Haken bleiben im Ordner. Es zählt das Kameramodell, das im Bild gespeichert ist (EXIF). Bilder ohne diese Angabe stehen in der Liste unten als „Ohne Gerät“. Mit Haken kommen sie in einen Ordner mit diesem Namen, am Anfang ist er aus. Videos und sonstige Dateien bleiben immer im Ordner. Unterordner bleiben, wie sie sind. In `_BestOf` und `__ToDelete` ist die Funktion aus. Strg+Z macht es rückgängig.

## Einstellungen

Das Zahnrad oben rechts öffnet die Einstellungen mit allen Tasten. Klicke auf eine Taste und drücke die neue, auch zusammen mit Strg oder Umschalt. Jede Funktion kann eine zweite Taste haben, das Kreuz entfernt eine. Gehört die gedrückte Taste schon zu einer anderen Funktion, wechselt sie, und unten steht ein Hinweis. Erst „Speichern“ übernimmt alles. „Auf Standard zurücksetzen“ stellt die Tasten aus dieser Anleitung wieder her. Fest ist nur Esc, Kombinationen mit Alt gehen nicht. Tooltips, Menüs und Hilfe nennen immer deine Tasten.

Gespeichert werden nur Abweichungen vom Standard, in `data\preferences.json`. Ohne Änderung gibt es die Datei nicht.

## Wiederherstellen

Rechtsklick auf Dateien in `__ToDelete`, dann „Wiederherstellen“: Sie kommen mit ihrem alten Namen in den Ordner zurück, aus dem sie gelöscht wurden, auch Tage später. Gibt es den Ordner nicht mehr, wird er neu angelegt, wurde er umbenannt oder verschoben, kommen sie dorthin. Das Programm liest die Herkunft aus dem Log in `data\Logs`. Dateien, die du selbst im Explorer nach `__ToDelete` verschoben hast, kennt es nicht, sie bleiben liegen. Einen Favoriten-Stern vergibst du danach bei Bedarf neu.

## Gut zu wissen

- Es wird nie etwas überschrieben, und endgültig gelöscht wird nur `__ToDelete` selbst, nach einer Rückfrage. Gelöschte Dateien und Ordner liegen in `__ToDelete` im Hauptordner, ohne Markierung im obersten geöffneten Ordner.
- Es läuft immer nur ein Fenster. Ein zweiter Start holt das offene nach vorn.
- Gleiche Namen bekommen `_2`, `_3` und so weiter.
- Hat ein Bild keine Vorschau und ist in Wirklichkeit ein Video, erscheint rechts ein Button, der die Endung korrigiert.
- HEIC-Bilder brauchen die „HEIF-Bilderweiterungen“ aus dem Microsoft Store.
- Alle Änderungen stehen in `data\Logs`.
