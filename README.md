# Emerald Forge · Minecraft Dungeons Mod Menu

## Vom Ersteller:

> MADE BY AI, Minecraft Dungeons Mod-Menu

**Auf eigene Gefahr, Spielstände können verloren gehen bei Falscher anwendung**

## Projektbeschreibung

Native Windows-App mit deutscher und englischer Oberfläche für die geprüfte **Minecraft-Dungeons-Store-/Xbox-App-Version 1.17.0.0**. Die App verbindet sich mit einem laufenden Spiel und einem geladenen Charakter.

## Download und Start

1. Die ZIP-Datei aus den [Releases](https://github.com/fakelytno-wq/MC-Dungeons-Mod-Menu/releases) herunterladen und vollständig entpacken.
2. Dungeons starten und einen Charakter laden.
3. `Start-Emerald-Forge.cmd` oder `dist/EmeraldForge.exe` öffnen. Die mitgelieferte `EmeraldForge.ItemBridge.dll` bleibt neben der EXE.

Windows x64 und .NET Framework 4.x werden benötigt. Kein Browser, Node-Server oder Installer erforderlich.

## Funktionen

- Live-Inventar, sechs Ausrüstungsslots, Itemstärke und Verzauberungen lesen; automatische Aktualisierung alle zehn Sekunden.
- Suche sowie Kategorie- und Seltenheitsfilter.
- Smaragde und Gold zu vorhandenen Beständen hinzufügen.
- Reguläre Verzauberungen vorhandener unterstützter Items auf Platz 1–3 und Stufe I–III ändern.
- Sprachschalter **Deutsch / English** unten links. Die 89 zugeordneten Katalogitems haben Namen und Kurzbeschreibungen in beiden Sprachen. Unbekannte Live-Items werden ausdrücklich gekennzeichnet; noch fehlende englische Verzauberungsbeschreibungen werden angezeigt.
- Experimentelle Erstellung neuer Items: Katalogtyp, Stärke **1–263** und passende Seltenheit wählen, einzeln vormerken und manuell anwenden. Die Itemstärke ist nicht das Charakterlevel.

**Vormerken ändert keine Spielwerte. Erst „Am Spiel anwenden“ führt die vorbereitete Aktion aus.** Start, Timer und Live-Aktualisierung wenden keine Aktionen an. Es gibt keine automatische Wiederholung nach Fehlern.

## Stand der experimentellen Item-Erstellung

Die Erstellung verwendet `ClientAddItem` über eine eigene native Erweiterung auf dem Thread des Spielfensters. Vor einem Erstellungsaufruf werden lokale Spielstandprofile unverändert gesichert. Laufzeitlogs und Caches werden nicht kopiert. Kann eine benötigte Charakterdatei nicht gesichert werden, wird die Erstellung abgebrochen.

Die Platzprüfung ist konservativ: Inventar einschließlich Ausrüstung plus Truhe müssen gemeinsam unter dem vom Spiel gemeldeten Inventarlimit liegen. Deshalb kann die Funktion trotz angezeigter freier Rucksackplätze ablehnen. Sie entfernt keine vorhandenen Items, um Platz zu schaffen.

**Ein erfolgreiches Live-Anlegen neuer Items und deren Persistenz nach erneutem Laden sind noch nicht bestätigt.** Live-Getter-Aufrufe, Vorschau, Sicherung und lokale Strukturprüfungen sind getestet. Die experimentelle Funktion ist keine vollständig geprüfte Nachbildung der Loot-Erzeugung: Verzauberungsoptionen werden deterministisch vergeben, und nicht alle Rüstungseigenschaften sind abgedeckt.

## Sicherung und Fehlerfälle

- Vor der Item-Erstellung: `backups/before-item-creation/` neben der EXE, inklusive Manifest und SHA-256-Prüfsummen. Kopiert wird der zuletzt gespeicherte Zustand; noch nicht gespeicherter Fortschritt kann fehlen.
- Änderungsprotokolle: `apply-history/` neben der EXE. Diese Protokolle ersetzen keine vollständige Spielstandsicherung.
- Die App entschlüsselt oder bearbeitet keine Spielstanddateien direkt. Das Spiel kann angewendete Änderungen selbst speichern.
- Bei Teilfehlern oder unbekanntem Ausgang: aktuellen Zustand neu lesen und nicht blind erneut anwenden. Es gibt keinen automatischen Rollback. Verzauberungen können erneutes Aus- und Anlegen erfordern.

## Version 0.5.1

Behebt den Sicherungsabbruch durch gesperrte `Saved/Logs/cef3.log`: Die Sicherung sucht tatsächliche Profile mit `Characters`-Ordnern und lässt Laufzeitlogs und Caches aus. Gesperrte echte Charakterdateien führen weiterhin zum Abbruch.

## Selbst bauen und prüfen

```powershell
.\native\build.ps1
.\desktop\build.ps1
.\test\run-core-tests.ps1
```

Für die native Erweiterung wird portables Zig 0.14.1 benötigt; Pfad und Prüfsumme stehen in [native/README.md](native/README.md). Der Desktop-Build verwendet den .NET-Framework-C#-Compiler. Es sind keine zusätzlichen NuGet-Pakete nötig.

Lokale Tests: 22 Fake-Memory-Tests und 639 Prüfungen für Katalog, Stärke-Umrechnung, IPC und Spielstandsicherung, einschließlich gesperrter Log- und Charakterdateien. `--smoke-test` und `--smoke-test-en` prüfen die Oberfläche gegen ein laufendes Spiel ausschließlich lesend; Anwenden bleibt gesperrt.

## English

Download and extract the release ZIP, load a character in Minecraft Dungeons Store/Xbox App version 1.17.0.0, then launch `Start-Emerald-Forge.cmd`. Switch to **English** in the bottom-left corner. Actions run only when you click **Apply to game**. Item creation is experimental and has not yet been confirmed end to end; automatic save-profile backups and conservative capacity checks can block creation.

## Quellen und Rechte

Technische Referenzen und Quellen der Namen und Originalgrafiken sind in [data/README.md](data/README.md) und den einzelnen Metadateneinträgen dokumentiert. Grafiken und Minecraft-Marken gehören ihren jeweiligen Rechteinhabern. Dieses Projekt ist nicht mit Mojang, Microsoft oder Xbox verbunden.
