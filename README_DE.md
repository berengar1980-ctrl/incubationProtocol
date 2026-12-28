# incubationProtocol · Unity 6.7 · v0.4 (Animation Lab v9)

Privates vollständiges Unity-Projekt für den nächsten Teststand. Die ursprüngliche Weltgröße ist unverändert: **16 × 16 km = 256 km²**, 32 × 32 Chunks à 500 m. Es werden nur die Chunks in Spielernähe geladen.

## Installation (bitte einen neuen Ordner verwenden)

1. Unity vollständig schließen. ZIP in einen **neuen** Ordner entpacken, z. B. `D:\Projects\incubationProtocol_v04`. Nicht über die alte Version kopieren (alte generierte Prefabs und City-Dateien würden sonst bleiben).
2. Im Unity Hub auf **Hinzufügen** > **Projekt von Datenträger** klicken. Den inneren Ordner `incubationProtocol` auswählen, der direkt Assets, Packages und ProjectSettings enthält. Editor: **6000.7.1f1** wie beim bisherigen Projekt.
3. Ersten Import und Paketinstallation abwarten. Unity baut die Projektsettings, native Meshes, Materialien, Gebäude-Prefabs und die Survival-Szene automatisch auf. Falls die Szene nicht automatisch öffnet: **Survival > Projekt einrichten oder öffnen**. Nicht gleich in Play wechseln, solange Unity importiert.
4. **Survival > Projekt prüfen** ausführen. Anschließend Play drücken. Im Game-Tab erscheint die Charaktererstellung. Farbe, Kapuze und Mütze auswählen, bestätigen, Profilname eingeben und **Welt hosten**.
5. Die frühere Version bleibt unverändert. Dieses Release verwendet einen eigenen Speicherstand (`incubation-protocol-v4.json`) damit alte Positionen und Waffen-IDs nicht versehentlich in der neuen Stadt geladen werden.

Falls der Editor erneut abstürzt: Unity einmal mit Direct3D 11 starten (Windows):

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.7.1f1\Editor\Unity.exe" -projectPath "D:\Projects\incubationProtocol_v04\incubationProtocol" -force-d3d11
```

Pfad ggf. anpassen. Windows-Builds werden vom Setup bereits auf D3D11 eingestellt. Der Editor selbst benötigt ggf. die Startoption. Bei Absturz bitte die Datei `%LOCALAPPDATA%\Unity\Editor\Editor.log` **direkt nach dem Crash** sichern, bevor Unity erneut gestartet wird. Zusätzlich ggf. Crash.dmp aus dem Unity-Crashdialog. Falls Safe Mode erscheint, den ersten roten CS-Fehler kopieren; gelbe Warnungen sind normalerweise nicht der Blocker.

## Steuerung

| Taste | Aktion |
|---|---|
| WASD | Kamerarelativ bewegen – Richtungsclips für acht Richtungen |
| Maus | Zielen, Oberkörper unabhängig von Fußrichtung, bis ±60° |
| Shift | Rennen |
| Strg | Ducken / Aufstehen (umschalten) |
| 1 | Unbewaffnet |
| 2 | Messer; linke und rechte Maustaste für zwei Angriffe; beim Ducken unsichtbar und inaktiv |
| 3 | ZC57 Pistole |
| 4 | MGP7 Maschinenpistole (Rifle-Animationsfamilie) |
| Linke Maustaste | Schuss / Messerangriff |
| Rechte Maustaste | Zielen (langsamer gehen) / zweiter Messerangriff |
| R | Nachladen |
| Leertaste | Sprung (fünf zusätzliche Pistolen-/Rifle-Sprungclips; unbewaffneter Basissprung) |
| Mausrad | Stufenloser Zoom 3–210 m Kameradistanz |
| Q / E | Kamera drehen |
| F | Vorräte aufnehmen |
| G | Gesten |
| H / K | Treffer-/Todesvorschau nur für Host im Entwicklungsmodus; K erneut zum Aufstehen |

## Animationen

Die privaten, bereits auf Urban Man kalibrierten Daten aus der Animation Lab v9 sind im ZIP enthalten. Unity generiert daraus native, skinnbare Meshes und verwendet den `BakedMotion`-Treiber, der dieselben 51 Gelenke, 301 Animationsclips, 140 Rollen, Quaternion-Interpolation, Höhenkorrekturen, Schulterkorrektur, Pistolen-Griffanpassung und relative Schussbewegungen wie der HTML-Test nutzt. Für die Spiellogik verwendet er die tatsächlich zugewiesenen Rollen statt zufälliger gleichnamiger Clips. Der korrigierte Pistolen-Walk aus v9 ist die Vorwärts-Gehrolle. Ein vollständiger Clipkatalog befindet sich in Docs/Animationen_v9.csv.

Die fünf neuen Sprungvarianten sind zugeordnet. Die physische Kapselhöhe folgt der kalibrierten Sprungkurve in Unity; Kollisions-/Landeverhalten muss im Editor getestet werden. Die Pistolennachladung hat wie im HTML-Test keinen eigenen passenden Clip, sondern eine Nachladezeit ohne fremde Gewehranimation. Schießen hält die gegenwärtige Ziel-/Gehpose und verwendet den relativen Rückstoß. Granaten wurden aus den aktiven Waffenslots entfernt.

Charakterfarben setzen auf neutrale Textur + Farbton statt Multiplikation mit dem vorherigen Grün/Braun. Original stellt die Textur wieder her. Tageslicht verändert die wahrgenommene Helligkeit weiterhin.

## Startgebiet und Welt bearbeiten

- Startgebiet liegt in Chunk X=16, Z=16 nahe (133, 196), weg von Chunk-Grenzen. Es ist eine prototypische Low-Poly-Siedlung: Wohnhäuser mit Möbeln und Raumtrennwänden, Laden, Klinik, Café, Werkstatt, Lagerhalle, Straßen, Parkplätze, Fahrzeuge und Übungsziele.
- SimplePoly City wurde komplett aus Assets entfernt. Die neuen modularen Häuser besitzen offene Türen, separate Wand- und Bodenkollisionen, Räume und Dächer, die bei Eintritt ausgeblendet werden. Autos sind zunächst statische Props; sie sind nicht fahrbar.
- Nach dem Setup: `Assets/Survival/Generated/Prefabs` enthält die austauschbaren Prefabs. Ein besseres Modell kannst du dort ergänzen oder die einzelnen Bauteile ersetzen. Türöffnungen und Kollisionen erhalten, Dach-Renderer im RoofVisibility-Component zuweisen.
- **Survival > Chunk bearbeiten**, X=16 / Z=16: Terrain und Inhalt des Startgebiets werden als Bearbeitungsszene erzeugt. Terrain sculpten, Gebäude platzieren, dann **Objekte aus Bearbeitungsszene übernehmen**. Änderungen werden als ChunkOverride gespeichert und müssen auf beiden PCs gleich sein.
- Hauptszene öffnen über **Survival > Projekt einrichten oder öffnen**. Die Game-Ansicht wird erst im Play-Modus mit Terrain/Charakter gefüllt. Die übrigen 255+ km² sind größtenteils prozedurale Landschaft, keine fertig ausgebauten Städte.

## 2 Spieler

Ein Spieler startet Host; zweiter startet einen Standalone-Build derselben Version (File > Build Profiles > Windows > Build). Auf demselben Rechner IP 127.0.0.1 und unterschiedliche Profilnamen; im LAN die lokale IPv4 des Hosts. UDP-Port 7777 im lokalen Netzwerk ggf. in der Firewall freigeben. Maximal zwei Spieler. Bewegungen, Inventar/Waffen, Hunger/Durst, Gesundheit und Zeit laufen serverseitig. Kein Online-Relay / Matchmaking. Host speichert automatisch. Keine Veröffentlichung der gekauften Assets.

## Absturzprävention

Das alte Streaming lud beim Spawn bis zu neun native Terrains synchron, löschte TerrainData vor Terrain-GameObject und konnte noch verlinkte Nachbar-Terrains freigeben. Jetzt: nur Start-Chunk synchron; danach höchstens ein Chunk pro 0,3 s; 8 s Ausladeverzögerung; Nachbarn trennen, Collider und Terrain deaktivieren und lösen, GameObject zerstören, native Daten erst zwei Frames später freigeben. Weniger Vegetation und keine massenhaften FBX-Importe aus Mixamo in Assets. Spawn liegt deutlich im Chunk. Das sind konkrete Risikoreduktionen, nicht die Bestätigung der Crashursache. Ohne Editor.log und echten Unity-Test lässt sich der alte Absturz nicht sicher reproduzieren.

## Dateien / Asset-Workflow

- `Assets/Survival/Source`: native Mesh-Quelldaten, Texturen, binäre Animationsdaten und Mapping.
- `SourceAssets/Original`: originale Urban-/Shooter-Assets außerhalb von Assets; nicht erneut importieren, solange der v9-Treiber genutzt wird. Die originalen Fahrzeuge sind aktiv in Assets.
- `SourceAssets/Mixamo`: kleinere Original-ZIPs und FBXs (für private spätere Bearbeitung). Die sieben sehr großen zusätzlichen FBX-Dateien sind nicht erneut enthalten, weil ihre Bewegungen vollständig in den v9-Samples liegen; bewahre die originalen Downloads separat auf.
- `Tools/check_v04.py`: Offline-Datenprüfung. `Docs/TESTS_DE.md`: Testplan und Einschränkungen.

Die installierbaren Unity-Pakete werden vom Package Manager heruntergeladen. Keine Library-/Temp-/Build-Caches enthalten. Kein GitHub-Upload. Lizenzierte Assets nicht öffentlich teilen.
