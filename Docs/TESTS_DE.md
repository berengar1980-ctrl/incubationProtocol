# v0.4 – Testprotokoll
## Durchgeführt außerhalb von Unity
- Alle 301 Clips (51 Knochen) dekodiert und geprüft; eindeutige Offsets, Frames, Quaternion-Normen, 140 Rollen.
- Acht Bewegungsrichtungen für unbewaffnet, Messer, Pistole, Rifle; acht Crouch-Richtungen für unbewaffnet, Pistole, Rifle.
- Pistolen-Walk v9 / additive Schussclips / Sprünge / Messerangriffe im Rollenmapping überprüft.
- Geometrie, Indizes, Gewichte und alle 51 Knochennamen geprüft. Die reflektierte und auf Meter normalisierte Bind-Pose wurde numerisch geprüft (maximaler Matrixfehler unter 0,00001).
- Aktive City-Assets und alte Mixamo-FBX-Importe entfernt, vier Waffenslots, Spawn weg von Chunkgrenzen.
- C# Klammer-/Delimiter-Prüfung; **keine C#-Kompilierung**, da kein Unity-Editor oder C# Compiler installiert ist.
- Unity-Kompilierung, Shader, Rendering, Animator-/Skelett-Darstellung, CharacterController, Netzwerk und Absturzfreiheit nicht live nachgewiesen.

## Im Unity-Editor abzuarbeiten
1. Projekt öffnen, Pakete installieren, generierte Szene öffnen, Console auf rote Fehler prüfen.
2. Survival > Projekt prüfen ausführen. Prüft native Prefab-Referenzen, Datenlängen, URP, Weltgröße und Terrain-Naht.
3. Charaktererstellung: Rot, Blau, Sand, Schwarz, Original; Kapuze hoch/runter, Basecap ein/aus; Vorschau drehen; prüfen, dass keine Meshes fehlen.
4. Host starten. Startgebiet betreten, mehrere Häuser durch die Tür betreten; Dach verschwindet; Wände bleiben physisch solide. Shop/Innenraum und Vorräte testen.
5. Je Waffenslot in acht Richtungen gehen und rennen. Pistole und Rifle unabhängig von Bewegung auf Maus ausrichten; rückwärts/diagonal; Strg zweimal; Messer geduckt inaktiv.
6. Alle fünf zusätzlichen Sprungrollen testen (Pistole Stand/Bewegung, Rifle Stand/Gehen/Rennen); ohne Waffe springen. Auf Boden und unter Dach testen.
7. Messer links/rechts, Pistolen- und Rifle-Schuss beim Stehen/Gehen/Ducken, Nachladen; keine Rifle-Schuss-Animation bei Pistole. Munitionszahlen testen.
8. Mausrad sehr nah und sehr weit; keine Waffenwechsel. Q/E; innerhalb und außerhalb von Häusern.
9. Mehr als 10 m rennen, dann 10 Minuten kontinuierlich laufen. Chunkgrenze mehrmals überqueren (erste Grenzen bei 0 und 500 m). Console/Profiler: TerrainData-Spikes, GC und Main Thread beobachten. Test mit zwei Spielern getrennt in unterschiedlichen Chunks wiederholen.
10. Hunger/Durst, Vorräte, Speichern, Verbindungsabbruch und erneutes Laden testen.
11. Falls Crash: Editor.log + Crashdump direkt sichern. D3D11 gegen ursprüngliches D3D12 vergleichen (keine Garantie).

Die Prüfschritte 1–11 sind auf dem Nutzer-PC noch offen.
