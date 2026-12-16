# Music Claude installieren

Dauert etwa 2 Minuten. Du brauchst nur **Windows 10 oder 11**. Kein Setup, kein Admin-Recht, keine Extra-Software.

## Schritt für Schritt

### 1. Herunterladen

1. Öffne die Release-Seite: **https://github.com/jackund99/music-claude/releases/latest**
   (dort ist immer die neueste Version; ältere wie v1.0.0 findest du unter https://github.com/jackund99/music-claude/releases)
2. Unten bei **Assets** auf **`MusicClaude.exe`** klicken. Die Datei landet in deinem Ordner *Downloads*.

> Falls der Browser fragt "Datei wird selten heruntergeladen" oder "könnte schädlich sein":
> auf die drei Punkte `…` neben dem Download → **Beibehalten** → **Trotzdem beibehalten**.
> Das kommt nur, weil die Datei neu und nicht signiert ist.

### 2. An einen festen Ort legen

1. Öffne den Explorer (Windows-Taste + `E`).
2. Geh zu **Dokumente** und erstelle dort einen neuen Ordner **`MusicClaude`**
   (Rechtsklick → Neu → Ordner).
3. Verschieb `MusicClaude.exe` aus *Downloads* in diesen Ordner.

Das ist wichtig, wenn du später "Mit Windows starten" einschaltest: Windows merkt sich genau diesen Ort.

### 3. Starten

1. Doppelklick auf **`MusicClaude.exe`**.
2. Beim ersten Start kommt vermutlich ein blaues Fenster **"Der Computer wurde durch Windows geschützt"**:
   - auf **Weitere Informationen** klicken
   - dann auf **Trotzdem ausführen**
3. Unten rechts über der Taskleiste steht jetzt Clawd und sagt **"SPIEL MUSIK AB!"**.

### 4. Musik an

Spiel irgendwas ab: Spotify, YouTube, Apple Music, ein Game. Clawd fängt nach 1 bis 2 Sekunden an zu tanzen.
Je mehr Bass und Energie, desto wilder. Warte auf den Drop. 😉

### 5. (Optional) Automatisch mit Windows starten

Rechtsklick auf Clawd → **Mit Windows starten** anhaken. Fertig.

---

## Bedienung in Kurz

| Was | Wie |
|---|---|
| Clawd verschieben | mit gedrückter linker Maustaste ziehen |
| Trick (Salto/Pirouette) | einmal auf Clawd klicken (tippt er gerade am Laptop: Laptop fliegt weg) |
| Menü | Rechtsklick auf Clawd **oder** aufs Clawd-Symbol unten rechts in der Taskleiste (evtl. hinter dem `^` Pfeil) |
| Verstecken / zeigen | Linksklick aufs Clawd-Symbol in der Taskleiste |
| Größe | Menü → Größe → Klein / Mittel / Groß / XXL |
| Wie wild er tanzt | Menü → Wie wild? → Entspannt / Normal / Party / Komplett eskalieren |
| Clawd soll die Maus ignorieren | Menü → Klicks durchlassen (Menü dann nur noch übers Taskleisten-Symbol) |
| Herumhüpfen bei harter Musik aus/an | Menü → Bei harter Musik über den Bildschirm hüpfen |
| Ohne Musik testen | Menü → Demo-Modus (tanzt lautlos zu einem eingebauten Track) |
| Beenden | Menü → Beenden |

---

## Klappt nicht?

**Clawd tanzt nicht, obwohl Musik läuft**
- Läuft der Ton über das **Standard-Ausgabegerät**? Clawd hört auf das Gerät, das Windows als Standard nutzt
  (Lautsprecher-Symbol in der Taskleiste → oben das Ausgabegerät prüfen). Wechselst du es, zieht Clawd nach 2 Sekunden mit.
- Ist die Musik in der App stumm geschaltet? Dann hört Clawd auch nichts.
- Bei sehr ruhiger Musik: Menü → **Wie wild?** → **Party**.
- Fährt man mit der Maus übers Taskleisten-Symbol, steht dort, was Clawd gerade macht
  (z. B. "128 BPM, geht ab" oder "Kein Ton: …").

**Clawd ist weg / außerhalb vom Bildschirm**
- Rechtsklick aufs Clawd-Symbol in der Taskleiste → **Position zurücksetzen**.

**Antivirus meckert**
- Die Datei ist neu und nicht signiert, das triggert manche Virenscanner. Der komplette Quellcode liegt in diesem Repo,
  und die `.exe` wird automatisch von GitHub aus genau diesem Code gebaut.

**Update auf eine neue Version**
- Rechtsklick auf Clawd → **Beenden**, dann die neue `MusicClaude.exe` herunterladen und die alte im Ordner
  *Dokumente\MusicClaude* damit ersetzen. Einstellungen und Autostart bleiben erhalten.

**Zweimal gestartet?**
- Geht nicht, Clawd läuft immer nur einmal. Ein zweiter Doppelklick macht nichts.

---

## Deinstallieren

1. Rechtsklick auf Clawd → **Mit Windows starten** abhaken (falls an).
2. Rechtsklick auf Clawd → **Beenden**.
3. Ordner **Dokumente\MusicClaude** löschen.
4. Optional die Einstellungen löschen: Windows-Taste + `R` → `%APPDATA%\MusicClaude` eingeben → Enter → Ordner löschen.

Mehr bleibt nicht zurück.

---

## Datenschutz

Clawd hört nur mit, was dein PC gerade abspielt, und rechnet daraus Takt und Energie aus.
Es wird **nichts aufgenommen, nichts gespeichert und nichts ins Internet geschickt**. Kein Mikrofon, kein Konto.
