# Datenquellen für Emerald Forge

`items.json` und `enchantments.json` enthalten technische ID-Referenzen aus dem öffentlichen Minecraft-Dungeons-Apworld-Projekt:

- https://github.com/BarbeucTheCat/Minecraft-Dungeons-Apworld/blob/main/mcdungeons/client/all_items.csv
- https://github.com/BarbeucTheCat/Minecraft-Dungeons-Apworld/blob/main/mcdungeons/client/enchant_table.csv

Die produktive native App übernimmt technische Namen aus der laufenden Namensliste des Spiels und prüft sie gegen die lokalisierten Einträge. Dadurch werden falsche Namen oder Varianten der älteren CSV nicht ungeprüft übernommen.

`localized-items.json` enthält 89 zugeordnete Itemtypen mit deutschem Anzeigenamen, eigener kurzer Wirkungserklärung, bestätigtem internem Namen und lokalem Original-Icon. Pro Eintrag sind deutsche Namensquelle, Mechanikquelle und Bildquelle dokumentiert. Die deutschen Namen stammen aus der deutschen Minecraft-Wiki-Gegenstandsliste; Varianten und Originalbilder wurden anhand der einzelnen Dungeoncollector-Seiten abgeglichen.

`localized-enchantments.json` enthält 161 technische Typen. 115 haben öffentlich belegte deutsche Namen; Unbelegte interne Typen haben ausdrücklich keinen erfundenen deutschen Namen und werden im Planungsmenü nicht angeboten.

Die PNGs unter `assets/items/` sind Original-Inventargrafiken aus den angegebenen öffentlichen Bildquellen. Zwei als PNG angebotene WebP-Dateien wurden mit dem vorhandenen Chrome-Bilddecoder ohne inhaltliche Bearbeitung verlustfrei nach PNG konvertiert. Alle Katalog-PNGs wurden mit dem .NET-Bilddecoder geprüft. Keine Grafik wurde generativ ersetzt. Die Grafiken gehören ihren jeweiligen Rechteinhabern.

Die Stärke wird aus dem gelesenen internen Wert in die Ganzzahl-Anzeige umgerechnet. Referenz für Rundung und Toleranz:
https://github.com/CutFlame/MCDSaveEdit/blob/master/MCDSaveEdit/Logic/GameCalculator.cs

Es wurde kein fremder ausführbarer Code übernommen oder ausgeführt und kein Schutz von Spielpaketen umgangen. Der native Reader und die Oberfläche sind eigenständige Implementierungen.

Ergänzung Version 0.4: Die Datenbank wurde um sechs neu gelesene Typen auf 89 erweitert: Langbogen, Schwert, Schuppenrüstung, Sicheln, Falkenklaue und Ozelotrüstung. Bilder und Mechanikzuordnung stammen aus den jeweiligen bereits dokumentierten Dungeoncollector-Detailseiten; die deutschen Namen wurden gegen die deutsche Wiki-Gegenstandsliste geprüft. Jede Ergänzung enthält ihre konkrete Quelle.

Version 0.5: Alle 89 Katalogitems enthalten zusätzlich englische Namen und Übersetzungen der kurzen deutschen Beschreibungen. Neue Live-Items außerhalb des Katalogs bleiben ausdrücklich gekennzeichnet.
