# Foto-Sortierer

Fotos und Videos schnell durchsehen, drehen, umbenennen und in Ordner einsortieren. Windows 10 oder 11, nichts zu installieren.

**Starten:** Doppelklick auf die Verknüpfung `Foto-Sortierer`. Du kannst sie auf den Desktop kopieren. Fehlt sie noch oder hast du den Programmordner verschoben, einmal `build.cmd` starten. Beim ersten Mal wird das Programm gebaut, das dauert einige Sekunden.

## So sortierst du

1. Ordner öffnen oder ins Fenster ziehen.
2. Bild ansehen, mit Leertaste groß.
3. Links mit „Ordner hinzufügen“ eigene Unterordner erstellen. Alle Unterordner bekommen der Reihe nach die Tasten 1 bis 9. Die Taste steht neben dem Namen und bleibt immer gleich, auch nach einem Neustart.
4. Zifferntaste drücken oder Dateien auf den Ordner ziehen. Das nächste Bild erscheint.

Links sind Ordner und Funktionen, rechts stehen Vorschau und Informationen zum Bild.

## Ordner

- **Klick** zeigt nur die Dateien in diesem Ordner, immer als Raster.
- **Ziehen** verschiebt einen Ordner in einen anderen.
- Die Zahl in Klammern ist die Anzahl der Dateien direkt im Ordner.
- **Löschen:** Leere Ordner werden gelöscht, Ordner mit Dateien kommen nach `__ToDelete`. Klickst du links auf einen Ordner und drückst Entf, wird der **Ordner** gelöscht, auch wenn Bilder darin sind. Sobald du ein Bild anklickst oder mit den Tasten arbeitest, gilt Entf wieder für die Bilder. Unten in der Statuszeile steht „Entf löscht den Ordner“, solange der Ordner gemeint ist.
- **Hauptordner:** Rechtsklick auf einen Ordner, „Als Hauptordner markieren“. Er wird grün und bekommt das Zeichen „Haupt“. Alle Ordner darüber und daneben werden grau, die daneben klappen zu. Du kannst sie jederzeit wieder aufklappen. Die Zifferntasten gehören dann zu seinen Unterordnern, und `_BestOf`, `_Videos`, `_RAW` (im Baum blau) und `__ToDelete` (grau, mit allen Ordnern darin, auch `Doublets` und `Sonstiges`) entstehen in ihm, egal welchen Ordner du gerade ansiehst. Ohne Markierung ist der oberste geöffnete Ordner der Hauptordner.
- **Ordner hinzufügen** legt den neuen Ordner immer im gerade gewählten Ordner an.
- **Tasten:** Ohne Hauptordner: Sie gelten für die Unterordner des gewählten Ordners. Hat er keine, bleiben die Tasten der Ordner daneben aktiv.
- **Rechtsklick:** neuer Unterordner, umbenennen, löschen, Zifferntaste zuweisen oder entfernen.

| Taste | Wirkung |
|---|---|
| H | gewählten Ordner als Hauptordner festlegen, nochmal H hebt es auf. Umschalt+H öffnet den Hauptordner |
| N | neuen Ordner im gewählten Ordner erstellen. Sind mehrere Dateien markiert, werden sie gleich dorthin verschoben |
| S | ähnliche Bilder zum ausgewählten Bild suchen |
| 1 bis 9 | in deine Ordner verschieben |
| Entf | Bilder oder den angeklickten Ordner löschen: verschiebt nach `__ToDelete` |
| + | Favorit: Kopie in `_BestOf`, wie der Stern auf dem Bild |
| Strg+R / Strg+L | Bild in der Anzeige nach rechts / links drehen |
| F2 | umbenennen, bei mehreren Dateien mit Muster |
| Strg+Z | rückgängig (bis zum Schließen des Programms) |
| Leertaste, Eingabe | Einzelbild ein und aus. Bei Videos hält die Leertaste an und spielt weiter |
| F11 | Vollbild ein und aus: das ganze Programm ohne Titelleiste und Taskleiste. Esc im Raster beendet es auch |
| Esc | zurück zum Raster |
| Strg+Klick, Umschalt+Klick | mehrere auswählen, auch im Filmstreifen |
| Pfeile, mit Umschalt | bewegen, Bereich auswählen |
| Strg+A, Strg+F, F5 | alles auswählen, suchen, neu einlesen |

Im Einzelbild zoomt das Mausrad, Ziehen verschiebt den Ausschnitt, Doppelklick wechselt den Zoom. Ist nicht gezoomt, kannst du das große Bild auf einen Ordner ziehen.

Der Knopf neben „Einzelbild“ blendet unten eine Leiste mit den anderen Bildern ein und aus. Am Anfang ist sie aus, deine Wahl bleibt gespeichert.

## Videos

Ein Klick auf den Abspielknopf rechts in der Vorschau oder ein Doppelklick auf die Kachel spielt das Video ab. Kennt Windows das Format nicht, öffnet ein Button es im Standardprogramm. Das betrifft vor allem iPhone-Videos in HEVC, dafür fehlt dann die „HEVC-Videoerweiterung“ aus dem Microsoft Store.

## Nach Kamera filtern

Die Liste „Alle Kameras“ oben zeigt alle Kameras im gewählten Ordner mit der Anzahl der Dateien.

## Suchen

Das Suchfeld (Strg+F) filtert die Bilder im gewählten Ordner nach dem Dateinamen. Gleichzeitig zeigen die Zahlen im Ordnerbaum, wie viele Treffer es in jedem Ordner gibt, Ordner mit Treffern sind orange. Bei einem zugeklappten Ordner steht zum Beispiel „(1, darunter 2)“: eine Datei im Ordner selbst, zwei weiter unten.

## Drehen

Bilder und Videos erscheinen von selbst richtig herum, wenn die Kamera die Drehung vermerkt hat. Liegt ein Bild trotzdem falsch, drehst du es mit den Knöpfen rechts oder mit Strg+R und Strg+L. Das ändert nur die Anzeige in diesem Programm, die Originaldatei bleibt unberührt. Andere Programme zeigen das Bild also wie bisher. Deine Drehung bleibt gespeichert, auch wenn du das Bild hier verschiebst oder umbenennst. Videos lassen sich nicht von Hand drehen.

## Favoriten

Der Stern oben rechts auf jedem Bild legt eine Kopie in den Unterordner `_BestOf` des Hauptordners. Das Original bleibt, wo es ist, und sein Stern ist gefüllt. Ein zweiter Klick verschiebt die Kopie nach `__ToDelete`.

## Sammlungen

Die Buttons „Videos“, „RAW“ und „Sonstiges“ links unten verschieben alle passenden Dateien des links gewählten Ordners auf einmal in einen Unterordner des Hauptordners: Videos nach `_Videos`, RAW-Dateien nach `_RAW`, alles andere außer Fotos nach `__ToDelete\Sonstiges`. Dateien in Unterordnern bleiben, wo sie sind. Strg+Z macht es rückgängig.

## Doubletten finden

Der Button links unten sucht im gewählten Ordner und in allen seinen Unterordnern nach Dateien mit exakt gleichem Inhalt, egal wie sie heißen und in welchem dieser Ordner sie liegen. `_BestOf` und `__ToDelete` darunter bleiben außen vor. Die Datei mit dem ältesten Erstelldatum bleibt, alle anderen kommen nach `__ToDelete\Doublets`. Wählst du dort ein Bild aus, steht rechts der Pfad zum Original. Ein Klick darauf zeigt es an. Bilder, die nur ähnlich aussehen oder neu gespeichert wurden, zählen nicht. Abbrechen geht jederzeit, Strg+Z macht alles rückgängig.

## iPhone-Originale aussortieren

Bearbeitest du ein Bild auf dem iPhone, gibt es danach zwei: das Original `IMG_1234` und die bearbeitete Version `IMG_E1234`. Der Button links unten verschiebt im gewählten Ordner alle Originale nach `__ToDelete\iPhone-Originale`, zu denen es dort eine bearbeitete Version gibt. Die Endung darf verschieden sein, zum Beispiel HEIC und JPG. Unterordner und Videos bleiben, wie sie sind. Haben beide Bilder verschiedene Aufnahmezeiten, gehören sie nicht zusammen, und das Original bleibt. Wählst du ein aussortiertes Original aus, steht rechts unter „Bearbeitet“ der Pfad zur bearbeiteten Version. Ein Klick darauf zeigt sie an. Strg+Z macht alles rückgängig.

## Ähnliche Bilder gruppieren

Bild auswählen und **S** drücken, oder den Button links unten. Ein Fenster zeigt alle ähnlichen Bilder aus demselben Ordner, die ähnlichsten zuerst. Mit dem Regler bestimmst du, wie ähnlich sie sein müssen: Er startet immer bei 50 %, weiter rechts kommen sofort mehr dazu. Auch die Aufnahmezeit zählt: Kurz nacheinander aufgenommene Bilder gelten als ähnlicher, Bilder von einem anderen Tag als weniger ähnlich. Ein Klick auf ein Bild nimmt es aus. Unten steht ein Name für den neuen Ordner, zum Beispiel `Gruppe-01`. Tippe einfach los, um ihn zu ersetzen. Enter erstellt den Ordner und verschiebt die Bilder. Strg+Z macht es rückgängig.

## Gut zu wissen

- Es wird nie etwas endgültig gelöscht oder überschrieben. Gelöschte Dateien und Ordner liegen in `__ToDelete` im Hauptordner, ohne Markierung im obersten geöffneten Ordner. Leeren musst du es selbst.
- Es läuft immer nur ein Fenster. Ein zweiter Start holt das offene nach vorn.
- Gleiche Namen bekommen `_2`, `_3` und so weiter.
- Hat ein Bild keine Vorschau und ist in Wirklichkeit ein Video, erscheint rechts ein Button, der die Endung korrigiert.
- HEIC-Bilder brauchen die „HEIF-Bilderweiterungen“ aus dem Microsoft Store.
- Alle Änderungen stehen in `data\Logs`.
