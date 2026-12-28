# Zielrichtung, Kamera und Bewegung – Prüfplan

Code-Änderung für dasselbe Projekt und dieselben lokalen Modelle. Keine neuen
Modelle, gerenderten Meshes, Animationsdaten, Prefabs oder Paketabhängigkeiten.

- Cursor: Schnittpunkt mit einer horizontalen Ebene auf nominaler Waffenhöhe
  (1,35 m stehend / 0,85 m geduckt). Zielentfernung 1,5–500 m; nahe am Körper
  und bei extremen Winkeln wird begrenzt. Kein Bodenpunkt- bzw. Gelände-Höhenzielen.
- Oberkörper: ±60° zum Körper, Zielhöhe ±25°, maximal 75° zusätzliche
  Waffen-/Handkorrektur zur animierten Ausgangspose. Zwei-Knochen-IK ohne
  Knochenstreckung, Ellenbogen 5–155° Flexion, animierte Ellenbogenrichtung.
  Keine zusätzliche Ausrichtung während Sprung, Tod, Nachladen oder nicht-additiver Aktion.
  Die vorhandenen Montage-Offsets und Handkalibrierungen bleiben unverändert.
  Die Winkel sind Startwerte, keine visuell verifizierte anatomische Kalibrierung.
- Host/Server: yaw + range mit Sequenz, serverseitig begrenzt und repliziert.
  Owner-Client nutzt lokal seine aktuelle Probe; fremde Clients nutzen die replizierte
  Probe. Schüsse erst nach der serverseitigen IK, ausschließlich von der Laufachse;
  bei unerreichbarer Pose oder Wand zwischen Körper und Mündung kein Schuss.
  Munition und Treffer bleiben serverautoritativ. Kein Lag-Compensation/Rewind.
- Zoom: 3–210 m in 18 Rasten; normalisierte Wheel-Deltas sowie Windows-Legacy
  werden unterschieden. UI blockiert Kameraeingaben wie bisher.
- Geschwindigkeiten: 2,2 / 5 / 1,4 / 1,6 m/s (Gehen/Rennen/Ducken/Zielen).
  Ducken hat Vorrang, Zielen verhindert Sprint. Animationsrate folgt der gemessenen
  horizontalen Server-Bewegung; Referenzgeschwindigkeit aus Clip-Metadaten,
  sonst bisheriger nominaler Gangwert. Fußrutschen und Kadenz müssen im Editor
  visuell nachkalibriert werden.

## Automatisch geprüft

`python Tools/check_controls.py` (Python 3, keine externen Pakete) prüft
Zoom, mathematische Grenzen, Geschwindigkeit, IK-Längen und Quellcode-Verdrahtung.
Dies kompiliert oder startet Unity nicht.

## Lokal mit vorhandenen Assets auszuführen

1. Unity 6.7 öffnen, vorhandene lokale Source-/Prefab-Dateien behalten; Console
   auf Compilerfehler prüfen. Host starten. Waffe 3 und 4 auswählen.
2. In Nah-, Mittel- und Fernzoom Cursor um die Figur führen; geradeaus,
   seitlich, hinten, im Stand und während WASD. Körper muss mitdrehen, Waffenlauf
   soll auf die Cursor-Ebene zeigen. Beide Griffe aus mehreren Perspektiven prüfen.
3. STRG ducken, zielen, laufen; R nachladen, springen, Waffen wechseln.
   Keine verdrehten Hände, abgelösten Griffe oder dauerhafte IK im Nachladen.
4. An Zielscheiben mit beiden Waffen schießen; Tracer und Treffer müssen
   übereinstimmen, Waffe darf nicht durch Wand schießen, Munition zählt korrekt.
5. Mausrad vom Anschlag zum anderen zählen (18 Rasten), auch bei schnellem Scrollen.
   Über 10 m auf ebenem Boden messen: Gehen ~4,55 s, Rennen ~2 s,
   Ducken ~7,14 s, Zielen ~6,25 s. Diagonal nicht schneller.
6. Windows-Build erzeugen, Host und Client mit derselben Revision und denselben
   lokalen Assets verbinden. Beide Spieler in verschiedenen Richtungen bewegen,
   wechseln, ducken, gleichzeitig schießen, laden; Sicht auf den jeweils anderen
   Spieler sowie Treffer, Munition und Tracer prüfen. Paketverlust/hohe Latenz
   separat testen; kein Schuss bei veralteter, deutlich abweichender Zielprobe.
7. Spieler über Chunkgrenzen bewegen und Editor/Player-Logs kontrollieren.

Unity-Kompilierung, visueller Test, Physics und Mehrspieler-Sitzung wurden in
der Linux-Arbeitsumgebung ohne Unity nicht ausgeführt.
