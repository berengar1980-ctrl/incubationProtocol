# Zombies – lokaler NPC-Test

## Installation, ohne den Spieler zu verändern

1. Den Branch bzw. nach dem Merge die neue Main-Version **im existierenden Unity-Projekt** aktualisieren. Nicht die bestehenden Spieler-Assets oder generierten Player-Prefabs löschen.
2. Das separat privat bereitgestellte **Zombie_Lokalpaket.zip** im Projekt-Hauptordner entpacken (dort, wo bereits `Assets`, `Packages` und `ProjectSettings` liegen). Das ZIP enthält bereits den vollständigen relativen Pfad.
3. Es müssen diese Dateien existieren:

       Assets/Survival/ZombiesLocal/ZombieMesh.json
       Assets/Survival/ZombiesLocal/ZombieMotion.json
       Assets/Survival/ZombiesLocal/ZombieMotion.bytes
       Assets/Survival/ZombiesLocal/diffuse0.png
       Assets/Survival/ZombiesLocal/diffuse1.png
       Assets/Survival/ZombiesLocal/normal0.png
       Assets/Survival/ZombiesLocal/normal1.png

   Kein erneuter FBX-Import nötig: Das Paket enthält die bereits auf Ch10 übertragenen 24 Clips, die native Mesh-Quelldaten und die Texturen aus dem geprüften HTML-Tester. Laufclips entfernen nur den linearen Laufweg, nicht die natürliche Hüftbewegung. Die originalen FBX-Dateien bleiben außerhalb des Projekts aufbewahrt.
4. Unity-Import abwarten. **Survival > Zombies einrichten (lokale Daten)** ausführen. Das Menü öffnet die existierende Survival-Szene und erzeugt nur das Zombie-Prefab, seine Materialien und den Zombie Director. Es ruft das allgemeine Spieler-/Projekt-Setup **nicht** auf.
5. Play starten, Charakter erstellen und Welt hosten. Zombies erscheinen in Abständen von einigen Sekunden im Umfeld des Spielers. Kein NavMesh-Bake und kein manueller Prefab-Aufbau nötig.

Die Dateien in `Assets/Survival/ZombiesLocal/` und `Assets/Survival/Generated/` sowie die originalen FBX-Dateien gehören **nicht** nach GitHub. Die Ignore-Regeln schließen diese Verzeichnisse aus. Für Koop Host und Client aus demselben lokal eingerichteten Unity-Projekt builden (identische generierte Netzwerk-Prefab-ID). Nicht mit einem alten Client verbinden.

## Erste Balance (Inspector)

- Zombie Director: bis zu 8 Zombies pro lebendem Spieler, insgesamt höchstens 16. Spawn in 14–28 m Entfernung, außerhalb von Gebäuden auf Gelände; despawn außerhalb 85 m. Keine persistente Zombie-Population in diesem ersten Stand.
- Zombie Agent: 18 m Sicht, 110° Sichtkegel, Sichtlinie durch Collider geprüft. Eine Wand verhindert Sicht.
- Hören ohne Richtungszwang: 2 m stehend, 6 m beim Gehen, 10 m beim Rennen. Geduckt 0 m Hörreichweite, direkte Sicht kann trotzdem zur Entdeckung führen.
- Nach Kontakt wird die letzte bekannte Position bis zu 5 s untersucht. Kein fortlaufendes Aktualisieren bei verlorenem Sicht- und Hörkontakt.
- Ca. 35 % Renner; die Art bleibt für die Lebensdauer des Zombies konstant. Zufällige Idle-/Walk-Varianten und individuelle Tempi. Geht/Rennt der Zombie nicht tatsächlich, wird ein Idle gespielt.
- Nahkampf: 1,35 m Startreichweite, zufällig Punch, Headbutt oder Kick; beim ungefähren Kontaktframe erneute Distanz-, Blickrichtungs- und Sichtlinienprüfung. 12 Schaden. Kein Schaden durch Wände. 65 HP; Pistole 24, Maschinenpistole 20, Messer 30 Schaden. Schaden serverseitig.
- Hindernisse: CharacterController, lokale SphereCast-Ausweichsteuerung, keine vollständige Wegsuche um komplexe Gebäude. Zombies können an Sackgassen hängen bleiben. Kein spezieller Death-Clip im Pack; tödliche Treffer deaktivieren Kollision, spielen Agonizing und despawnen nach 3 s. Nach dem Tod wird verzögert nachgespawnt.
- Netzwerk: nur der Server entscheidet über Spawns, FOV, Hören, Bewegung und Treffer; NetworkTransform und synchronisierte Clipwahl/-zeit für Clients. Die lokale Szene registriert das Zombie-Prefab vor Netzwerkstart.

## Lokaler Test

1. Idle anschauen – Füße bleiben ungefähr am Boden, Hüfte bewegt sich. Originale Player-Animationen und Zielrichtung unverändert.
2. Von hinten aufrecht annähern – erst kurze Hörreichweite. Von vorne auf 18 m mit freier Sicht annähern – Erkennung. Geduckt hinter dem Zombie stehen – keine neue Erkennung; bei direkter Sicht trotzdem Erkennung.
3. Eine Wand dazwischen: kein Sichtkontakt; nur ein Geräusch in kurzer Reichweite kann alarmieren. Geduckt und verdeckt bleiben: keine neue Erkennung.
4. Mehrere Zombies vergleichen: manche gehen, manche rennen. Hinter einer Wand Deckung suchen, letzte bekannte Position kontrollieren. In Nahkampfreichweite abwarten, dann vor dem Treffer weggehen: kein Treffer außerhalb Reichweite.
5. Mit Messer und Schusswaffen treffen, bis Zombie despawnt. Übungsziel und Waffenpositionierung unverändert prüfen.
6. Host + Client aus demselben Setup. Prüfen, ob beide dieselben Zombies und Bewegungen sehen, und Health nur durch den Host verändert wird. Client neu verbinden.
7. Spawn/Despawn beim Wechsel des Chunks, keine Zombies auf Dächern oder im See. Bei komplexen Gebäuden Grenzen der lokalen Ausweichsteuerung prüfen.

Die Datenvalidierung läuft ohne Unity; Editor-Import, Kompilierung, Play-Mode, Build und Koop müssen im lokalen Unity 6000.7.1f1 getestet werden.
