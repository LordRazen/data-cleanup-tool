# Data Cleanup Tool

Werkzeug zum Aufräumen und Sortieren von Fotos und Videos unter Windows.

## Aufbau

- **`v2/`**: Foto-Sortierer, Windows-Programm in C#/WPF. **Hier wird gearbeitet.**
- **`v1/`**: alte PowerShell-Fassung. Ignorieren: nicht lesen, nicht ändern, nichts übernehmen.

## Vor der Arbeit

**Zuerst `v2/CLAUDE.md` lesen.** Dort stehen Arbeitsweise, Anforderungen, Technik und Tests. Regeln und Wünsche zum Programm gehören dorthin, nicht in diese Datei.

## Bauen und testen

Nur unter Windows möglich, nicht in Cloud-Sitzungen (Linux). Dort nicht getestete Änderungen ausdrücklich als ungetestet melden.

Im Ordner `v2`:

- Bauen und alles testen: `powershell -NoProfile -ExecutionPolicy Bypass -File tests\Check.ps1`
- Nur bauen: `build.cmd`

## Git

- `main` ist der gemeinsame Stand. Neue Arbeit beginnt von `main`.
- Die Branches `claude/project-thread-…` stammen aus einzelnen Claude-Threads.
