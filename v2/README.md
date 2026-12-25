# Foto-Sortierer

Fotos und Videos schnell durchsehen, drehen, umbenennen und in Ordner einsortieren. Windows 10 oder 11, nichts zu installieren.

**Starten:** Doppelklick auf `Start.cmd`. Beim ersten Mal wird das Programm gebaut, das dauert einige Sekunden.

## So sortierst du

1. Ordner öffnen oder ins Fenster ziehen.
2. Bild ansehen, mit Leertaste groß.
3. Links mit „Ordner hinzufügen“ eigene Unterordner erstellen. Alle Unterordner bekommen der Reihe nach die Tasten 1 bis 9. Die Taste steht neben dem Namen und bleibt immer gleich, auch nach einem Neustart.
4. Zifferntaste drücken oder Dateien auf den Ordner ziehen. Das nächste Bild erscheint.

Links sind Ordner und Funktionen, rechts stehen Vorschau und Informationen zum Bild.

## Ordner

- **Klick** zeigt nur die Dateien in diesem Ordner.
- **Ziehen** verschiebt einen Ordner in einen anderen.
- Die Zahl in Klammern ist die Anzahl der Dateien direkt im Ordner.
- **Löschen:** Leere Ordner werden gelöscht, Ordner mit Dateien kommen nach `_ToDelete`. Entf löscht auch den geöffneten Ordner, wenn er leer ist.
- **Tasten:** Sie gelten für die Unterordner des gewählten Ordners. Hat er keine, bleiben die Tasten der Ordner daneben aktiv.
- **Rechtsklick:** neuer Unterordner, umbenennen, löschen, Zifferntaste zuweisen oder entfernen.

| Taste | Wirkung |
|---|---|
| N | neuen Ordner erstellen |
| 1 bis 9 | in deine Ordner verschieben |
| Entf | löschen: verschiebt nach `_ToDelete` |
| + | Favorit: Kopie in `_BestOf`, wie der Stern auf dem Bild |
| Strg+R / Strg+L | nach rechts / links drehen |
| F2 | umbenennen, bei mehreren Dateien mit Muster |
| Strg+Z | rückgängig (bis zum Schließen des Programms) |
| Leertaste, Eingabe | Einzelbild ein und aus. Bei Videos hält die Leertaste an und spielt weiter |
| F11 | Vollbild ein und aus, auch mit Esc beenden |
| Esc | zurück zum Raster |
| Strg+Klick, Umschalt+Klick | mehrere auswählen, auch im Filmstreifen |
| Pfeile, mit Umschalt | bewegen, Bereich auswählen |
| Strg+A, Strg+F, F5 | alles auswählen, suchen, neu einlesen |

Im Einzelbild zoomt das Mausrad, Ziehen verschiebt den Ausschnitt, Doppelklick wechselt den Zoom. Ist nicht gezoomt, kannst du das große Bild auf einen Ordner ziehen.

Der Knopf neben „Einzelbild“ blendet die Vorschauleiste unten aus und ein.

## Videos

Ein Klick auf den Abspielknopf rechts in der Vorschau oder ein Doppelklick auf die Kachel spielt das Video ab. Drehen geht auch bei Videos (MP4, MOV, M4V, 3GP), ohne Qualitätsverlust. Kennt Windows das Format nicht, öffnet ein Button es im Standardprogramm. Das betrifft vor allem iPhone-Videos in HEVC, dafür fehlt dann die „HEVC-Videoerweiterung“ aus dem Microsoft Store.

## Nach Kamera filtern

Die Liste „Alle Kameras“ oben zeigt alle Kameras im gewählten Ordner mit der Anzahl der Dateien.

## Favoriten

Der Stern oben rechts auf jedem Bild legt eine Kopie in den Unterordner `_BestOf` des links gewählten Ordners. Das Original bleibt, wo es ist, und sein Stern ist gefüllt. Ein zweiter Klick verschiebt die Kopie nach `_ToDelete`.

## Ordner aufräumen

Die drei Buttons links unten verschieben alle passenden Dateien des links gewählten Ordners auf einmal in einen Unterordner darin: Videos nach `_Videos`, RAW-Dateien nach `_RAW`, alles andere außer Fotos nach `_Sonstiges`. Dateien in Unterordnern bleiben, wo sie sind. Strg+Z macht es rückgängig.

## Gut zu wissen

- Es wird nie etwas endgültig gelöscht oder überschrieben. Gelöschte Dateien und Ordner liegen in `_ToDelete` im obersten geöffneten Ordner. Leeren musst du es selbst.
- Es läuft immer nur ein Fenster. Ein zweiter Start holt das offene nach vorn.
- Gleiche Namen bekommen `_2`, `_3` und so weiter.
- Drehen geht bei JPG, TIFF, PNG, BMP und den genannten Videoformaten, immer ohne Qualitätsverlust.
- Hat ein Bild keine Vorschau und ist in Wirklichkeit ein Video, erscheint rechts ein Button, der die Endung korrigiert.
- HEIC-Bilder brauchen die „HEIF-Bilderweiterungen“ aus dem Microsoft Store.
- Alle Änderungen stehen in `data\Logs`.
