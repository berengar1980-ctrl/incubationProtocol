# Zombies – lokaler NPC-Test

## Installation, ohne den Spieler zu verändern

1. Den Branch bzw. nach dem Merge die neue Main-Version **im existierenden Unity-Projekt** aktualisieren. Nicht die bestehenden Spieler-Assets oder generierten Player-Prefabs löschen.
2. **Einfachster Weg:** Play-Modus stoppen, `Survival > Zombies einrichten (lokale Daten)` klicken und im Dialog das separat privat bereitgestellte **Zombie_Lokalpaket.zip** auswählen. Alternativ das ZIP im Projekt-Hauptordner entpacken (dort, wo bereits `Assets`, `Packages` und `ProjectSettings` liegen). Das ZIP enthält bereits den vollständigen relativen Pfad. Unity Hub muss nicht neu gestartet werden.
3. Es müssen diese Dateien existieren:

       Assets/Survival/ZombiesLocal/ZombieMesh.json
       Assets/Survival/ZombiesLocal/ZombieMotion.json
       Assets/Survival/ZombiesLocal/ZombieMotion.bytes
       Assets/Survival/ZombiesLocal/diffuse0.png
       Assets/Survival/ZombiesLocal/diffuse1.png
       Assets/Survival/ZombiesLocal/normal0.png
       Assets/Survival/ZombiesLocal/normal1.png

   Kein erneuter FBX-Import nötig: Das Paket enthält die bereits auf Ch10 übertragenen 24 Clips, die native Mesh-Quelldaten und die Texturen aus dem geprüften HTML-Tester. Laufclips entfernen nur den linearen Laufweg, nicht die natürliche Hüftbewegung. Die originalen FBX-Dateien bleiben außerhalb des Projekts aufbewahrt.
4. Unity-Import abwarten. Das Editor-Script stellt das lokale Zombie-Prefab nach dem Script-Import automatisch bereit; eine vorhandene Szene ohne Director wird beim Spielstart automatisch ergänzt. Falls das HUD fehlende lokale Daten meldet, **Survival > Zombies einrichten (lokale Daten)** ausführen. Das Menü öffnet die existierende Survival-Szene und erzeugt nur das Zombie-Prefab, seine Materialien und den Zombie Director. Es ruft das allgemeine Spieler-/Projekt-Setup **nicht** auf.
5. Play starten, Charakter erstellen und Welt hosten. Im HUD steht nun die Anzahl der Zombies im eigenen 80-m-Umkreis. Der Host sieht zusätzlich aktive Zombies, Kandidaten und blockierte Spawnpunkte. Bei 0 aktiven Zombies ist zu unterscheiden, ob lokale Daten fehlen, die Welt lädt, kein lebender Spieler vorhanden ist oder Spawnpositionen blockiert sind. Kein NavMesh-Bake und kein manueller Prefab-Aufbau nötig.

Die Dateien in `Assets/Survival/ZombiesLocal/` und `Assets/Survival/Generated/` sowie die originalen FBX-Dateien gehören **nicht** nach GitHub. Die Ignore-Regeln schließen diese Verzeichnisse aus. Für Koop Host und Client aus demselben lokal eingerichteten Unity-Projekt builden (identische generierte Netzwerk-Prefab-ID). Nicht mit einem alten Client verbinden.

## Erste Balance (Inspector)

- Zombie Director: 80 m sicht- und netzwerkrelevanter Radius um die Spielfigur, unabhängig vom Kamerazoom; Aktivierung bis 86 m, Deaktivierung über 95 m. Die KI läuft nur in der Vereinigung der nahen Bereiche der lebenden Spieler. Serverinteresse pro Client, Host blendet seine weiter entfernten Renderers aus. Normal bis zu 16 aktive Zombies pro Spieler (maximal 28 im Koop). Schüsse aktivieren zusätzlich die Population bis 100 m (maximal 22 lebende Agents im Solospiel, 32 im Koop). Spawn-Budget nur drei pro 0,6 s; außerhalb des Nahbereichs reduzierte KI-, Animations- und Schattenlast. Leichen zählen nicht zum lebenden Budget. Alte Szenenwerte werden zur Laufzeit begrenzt.
- Deterministische Population aus Weltseed: fast alle modularen Gebäude haben 1–3 Zombies (große Gebäude bis 4); zusätzliche Outdoor-Slots mit geringerer Dichte in der Wildnis. Innenräume werden unterhalb des Dachs auf echten bodennahen Collidern geprüft; Hindernisse und mindestens 7 m Abstand zu jedem lebenden Spieler werden berücksichtigt. Bis zu 8 Aktivierungen pro 0,4 s, bei blockierten Slots verzögerter erneuter Versuch.
- Kills bleiben für die Host-Sitzung bestehen, auch wenn Chunks verlassen werden. Entfernte Überlebende werden bei Rückkehr an ihrem ursprünglichen Populationsanker mit Typ und Restgesundheit reaktiviert. Bei Host-Neustart wird die Population neu aufgebaut; noch keine dauerhafte Weltspieldatei für Zombies.
- Zombie Agent: 18 m Sicht, 110° Sichtkegel, Sichtlinie durch Collider geprüft. Eine Wand verhindert Sicht.
- Hören ohne Richtungszwang: 2 m stehend, 6 m beim Gehen, 10 m beim Rennen. Geduckt 0 m Hörreichweite, direkte Sicht kann trotzdem zur Entdeckung führen.
- Nach Kontakt wird die letzte bekannte Position bis zu 5 s untersucht. Kein fortlaufendes Aktualisieren bei verlorenem Sicht- und Hörkontakt.
- Ca. 35 % Renner; die Art bleibt für die Lebensdauer des Zombies konstant. Zufällige Idle-/Walk-Varianten und individuelle Tempi. Geht/Rennt der Zombie nicht tatsächlich, wird ein Idle gespielt.
- Nahkampf: 1,35 m Startreichweite, zufällig Punch, Headbutt oder Kick; beim ungefähren Kontaktframe erneute Distanz-, Blickrichtungs- und Sichtlinienprüfung. 12 Schaden. Kein Schaden durch Wände. 65 HP; Pistole 24, Maschinenpistole 20, Messer 30 Schaden. Schaden serverseitig.
- Hindernisse: CharacterController, lokale SphereCast-Ausweichsteuerung, keine vollständige Wegsuche um komplexe Gebäude. Zombies können an Sackgassen hängen bleiben. Kein spezieller Death-Clip im Pack; zwei vorhandene Aufsteh-Clips werden rückwärts als Fallanimation gespielt und im liegenden Anfangsframe eingefroren. Leichen haben keine stehende Kollision und bleiben bis zum Ende der Host-Sitzung erhalten, inklusive Rückkehr nach Distanz-Streaming.
- Netzwerk: nur der Server entscheidet über Spawns, FOV, Hören, Bewegung und Treffer; NetworkTransform und synchronisierte Clipwahl/-zeit für Clients. Die lokale Szene registriert das Zombie-Prefab vor Netzwerkstart.

## Lokaler Test

1. Idle anschauen – Füße bleiben ungefähr am Boden, Hüfte bewegt sich. Originale Player-Animationen und Zielrichtung unverändert.
2. Von hinten aufrecht annähern – erst kurze Hörreichweite. Von vorne auf 18 m mit freier Sicht annähern – Erkennung. Geduckt hinter dem Zombie stehen – keine neue Erkennung; bei direkter Sicht trotzdem Erkennung.
3. Eine Wand dazwischen: kein Sichtkontakt; nur ein Geräusch in kurzer Reichweite kann alarmieren. Geduckt und verdeckt bleiben: keine neue Erkennung.
4. Mehrere Zombies vergleichen: manche gehen, manche rennen. Hinter einer Wand Deckung suchen, letzte bekannte Position kontrollieren. In Nahkampfreichweite abwarten, dann vor dem Treffer weggehen: kein Treffer außerhalb Reichweite.
5. Mit Messer und Schusswaffen treffen, bis Zombie despawnt. Übungsziel und Waffenpositionierung unverändert prüfen.
6. Host + Client aus demselben Setup. Prüfen, ob beide dieselben Zombies und Bewegungen sehen, und Health nur durch den Host verändert wird. Client neu verbinden.
7. Beim Start mit lokalen Daten auf die HUD-Zahlen achten, Häuser im Wohnviertel betreten. Nach 80 m müssen Zombies aus der eigenen Anzeige/Netzwerkinteresse verschwinden; bei entfernten Koop-Spielern bleiben deren Zombies serverseitig aktiv. Keine Zombies auf Dächern oder im See. Töten, Bereich verlassen, zurückkehren: getötete Slots bleiben leer. Bei komplexen Gebäuden Grenzen der lokalen Ausweichsteuerung prüfen.

## Schüsse, Lärm und Tod

- Jeder serverseitig bestätigte Schuss erzeugt ein Geräusch am tatsächlichen Mündungsort. Alle vorhandenen sowie aktivierbaren Zombies bis 100 m werden zum Ursprung alarmiert (auch durch Wände; keine Fernortung des Spielers). Neue Schüsse überschreiben die alte Lärmposition, wenn sie gehört werden. Leise Bewegung/Sicht und Nahkampf bleiben getrennt. Sehr langsame Zombies benötigen mehrere Minuten.
- Gebäudeausgänge werden über die bekannten Eingänge angesteuert; komplexe Hindernisse bleiben ohne NavMesh ein Grenzfall.
- Leichen bleiben liegen; außerhalb des 80-m-Sichtradius werden sie nicht gerendert, außerhalb der Streaming-Pufferzone werden sie aus dem Netz genommen und bei Rückkehr am gespeicherten Todesort wiederhergestellt. Host-Neustart setzt die Zombie-Population einschließlich Leichen zurück. Nach dem Fall verwenden sichtbare Leichen zwei gemeinsam genutzte, statische Meshes statt dauerhaftem Skinning; der volle Agent bleibt nicht als laufende KI aktiv.
- Keine durchgehenden gelben Tracer mehr. Kurzes Mündungslicht, kleine Partikel und Einschlagstaub; Trefferberechnung/IK bleibt unverändert. Zwei separate originale Schuss-Soundeffekte (OGG), kleine zufällige Tonhöhenvariation und Entfernungspanning vom lokalen Spieler aus. Kein zusätzliches lokales Asset-Paket nötig.
- Der NetworkManager registriert das lokale Zombie-Prefab nur, wenn weder die Laufzeitliste noch eine konfigurierte Prefab-Liste es bereits enthält. Das vermeidet den gemeldeten doppelten GlobalObjectIdHash. Die Zombies laden keine Terrain-Chunks eigenständig mehr.
- Test: einzeln schießen, ungesehen weggehen, sowohl Renner als auch Geher am Schussort beobachten; dann töten, Leiche ansehen, 100 m weggehen und zurückkehren. Bei Koop prüfen, dass der zweite Client die gleichen Schüsse und Leichen sieht/hört.

## Weitere Testfunktionen

- Host: Tag-/Nacht-Knopf schaltet die gemeinsame Weltzeit unmittelbar zwischen 12:00 und 00:00 um; der normale Zeitverlauf läuft weiter.
- Sprint: unverändert 5 m/s, Clip-Takt wie vor der Geschwindigkeitserhöhung (bei Pistolen ursprüngliche Referenzkorrektur). Dadurch kann etwas Fußgleiten auftreten.
- Vorräte: orange Kisten in Häusern, Geschäften, am Startpunkt und an Versorgungsstellen in der Wildnis. HUD zeigt die nächste Kiste in 100 m mit Entfernung und Richtung, bis 35 m auch einen Marker. Innerhalb 3 m mit F oder HUD-Knopf sammeln; pro Spieler alle 10 s erneut möglich. Essen und Trinken über HUD verbrauchen.

Die Datenvalidierung läuft ohne Unity; Editor-Import, Kompilierung, Play-Mode, Build und Koop müssen im lokalen Unity 6000.7.1f1 getestet werden.

## Massenzombie-Wellen / Crowd-LOD

- Ein bestätigter Schuss kann alle 55 Sekunden eine zusätzliche Welle aus bis zu drei Gruppen à 32 Zombies auslösen. Gruppen kommen aus offenen Bereichen ca. 53–91 m vom Schussort; Gelände, andere Gruppen und gültige Spawnpositionen können die Zahl reduzieren.
- Solospiel: bis 120 lebende Wellenmitglieder (einschließlich bereits beförderter Mitglieder), Koop höchstens 180. Die bisherigen regulären Zombies existieren weiterhin. Die Grenze für vollwertige lebende Netzwerk-Agents bleibt 22 solo bzw. 32 im Koop; Wellenmitglieder werden bei Annäherung (23 m) bevorzugt befördert und bei Entfernung (34 m) zurückgestuft.
- Entfernte Mitglieder sind nur serverseitige Datensätze mit gemeinsamem Gruppenziel, 4-Hz-Bewegung und günstiger lokaler Separation; keine CharacterController, individuellen Physikabfragen, Netzwerk-Prefabs oder 65-Bone-Skelette. Gruppen reagieren auf den Schussort, nicht auf den unsichtbar weggehenden Spieler.
- Die lokale Darstellung benutzt 13 gemeinsam genutzte, aus den vorhandenen Animationen gebackene Stand-/Geh-/Renn-Posen mit GPU-Instancing und ohne Schatten. Keine neuen Modell- oder Animationsdateien erforderlich. Sichtgrenze weiterhin 80 m; kompakte serverseitige Snapshots werden nur an den betreffenden Client geschickt.
- Die normalen Nahkampf- und Sichtregeln gelten nach Beförderung. Wenn alle Voll-Agent-Slots belegt sind, warten leichte Mitglieder vor dem Nahbereich. Leichte Mitglieder haben keine individuelle physische Kollision; Schüsse und Messer werden serverseitig gegen vereinfachte Körperformen und echte Wand-Treffer geprüft. Bei einem Fernkill erscheint eine Leiche am Todesort; die vollständige Fallanimation gilt für die beförderten Agents.
- Crowd-LOD ist noch kein NavMesh: sehr komplexe Hindernisse oder kleine Props werden durch leichte Mitglieder nur grob berücksichtigt. Der erste lokale Test sollte Einzelspieler-Welle, Beschuss, Beförderung, Rückzug, Rückkehr, FPS und anschließend Koop prüfen. Keine FPS-Garantie ohne Unity-Playtest.
- Unity 6.7-Kompatibilität: Leichen-Mesh-Cache verwendet die Mesh-Referenz statt des dort entfernten GetInstanceID()-Aufrufs.
