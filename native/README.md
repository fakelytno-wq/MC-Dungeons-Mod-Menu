# Native Item-Erweiterung

Eigenständiger C-Adapter für die geprüfte Store-Version 1.17.0.0. Die öffentliche Strukturreferenz ist [Minecraft-Dungeons-Apworld/give_item.py](https://github.com/BarbeucTheCat/Minecraft-Dungeons-Apworld/blob/main/mcdungeons/client/give_item.py). Fremder DLL-Code wurde nicht übernommen oder ausgeführt. Funktionsnamen, Parametergrößen und ProcessEvent-Prolog wurden am laufenden Prozess lesend geprüft.

## Bauen

Portablen [Zig 0.14.1 für Windows x64](https://ziglang.org/download/0.14.1/zig-x86_64-windows-0.14.1.zip) unter `tools/zig-x86_64-windows-0.14.1/` entpacken. Offizieller SHA-256: `554f5378228923ffd558eac35e21af020c73789d87afeabf4bfd16f2e6feed2c` (Downloadindex). Anschließend `./native/build.ps1` ausführen. Alternativer Compilerpfad: `-Compiler C:\Pfad\zig.exe`. Compiler und Cache werden nicht ins Repository aufgenommen.

Ausgabe: `dist/EmeraldForge.ItemBridge.dll`. Die WinForms-App wird anschließend mit `./desktop/build.ps1` gebaut. Für einen Build neben einer laufenden alten App: `-OutputName EmeraldForge-next.exe`.

## Ablauf

Ein temporärer WH_GETMESSAGE-Hook bearbeitet genau eine über einen zufälligen Mappingnamen adressierte Anfrage auf dem Thread des Spielfensters. Prozess und Sitzung sind gebunden; Nachrichten laufen nach acht Sekunden ab. Ein atomarer Zustandswechsel verhindert doppelte Anwendung. Das Mapping enthält nur ein festes Protokoll von 280 Bytes, keine beliebigen Codeadressen aus Benutzereingaben. Adressen werden durch eigene begrenzte Objektlistenabfragen ermittelt und im Adapter erneut anhand Klasse, Outer, Funktionsname und Parametergröße geprüft.

Die Funktionen `GetMaxInventoryCount`, `GetNumItemsInStorageChest` und `ClientAddItem` haben in der geprüften Version Parametergrößen von 4, 4 und 120 Bytes. Itemstärke wird aus der gewünschten sichtbaren Zahl umgerechnet. Verzauberungsoptionen bleiben Level 0. Die Engine übernimmt das Erzeugen und Kopieren der Itemdaten; Inventarzeiger werden nicht selbst umgebogen.

Vor einem echten Erstellungsaufruf muss die verwaltete App die Spielstände kopiert und ein Änderungsprotokoll vorbereitet haben. Das ist keine Garantie gegen alle Enginefehler. Ein Timeout mit bereits laufendem Aufruf gilt als unbekannter Ausgang; es gibt keinen Retry. Der Adapter schützt die Aufrufgrenze zusätzlich mit SEH. Bei einer tatsächlich fehlerhaften Engineausführung ist keine vollständige Wiederherstellung im Arbeitsspeicher zugesichert.

## Validierung und Grenzen

IPC-Größe und Feldpositionen werden beim C-Build statisch geprüft und gegen C#-Tests abgeglichen. Ein expliziter Live-Abfragetest bestätigte Getter-Aufrufe auf dem Zielthread ohne Erstellungsversuch. Das beweist kein erfolgreiches Anlegen neuer Items. Die konservative gemeinsame Platzprüfung von Inventar, Ausrüstung und Truhe kann auch bei freien Rucksackplätzen blockieren. Vollständige Rüstungseigenschaften, zufällige Loot-Rolls, alle unbekannten Itemtypen und Persistenz nach Neustart sind nicht bestätigt.
