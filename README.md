<div align="center">

# Music Claude

**Clawd tanzt auf deinem Desktop zu allem, was dein PC gerade abspielt.**

![Clawd beim Drop](docs/demo.gif)

Windows 10 & 11 · eine einzige `.exe` · keine Installation · ~0 % CPU wenn's still ist

</div>

---

Spotify, YouTube, Discord, ein Game: egal was aus deinen Lautsprechern kommt, Clawd hört mit,
erkennt Takt und Tempo und tanzt **genau auf den Beat**. Je wilder die Musik, desto mehr geht er ab.
Er bleibt dabei immer über allen Fenstern, klaut aber nie den Fokus.

## Was er drauf hat

**Tanzstufen** (wechseln mit der Energie der Musik, immer zum Anfang einer Phrase):

| Stufe | Moves |
|---|---|
| chillt | Kopfnicken, Schunkeln, Fuß-Wippen |
| groovt | Side-Steps, Arme abwechselnd hoch, Shuffle |
| geht ab | Hüpfen, Headbangen, Raise the Roof, Twist |
| ESKALIERT | Pirouetten, Backflips, Helikopter-Arme, Hampelmann |
| **HARD MODE** (ab v2) | bei Hardtek, Hardstyle, Hard Techno: Jumpstyle-Sprünge, Kick-Shuffle, Fist-Pumps, er **hüpft die Taskleiste entlang** |

**Live-Events:**

- **HARD MODE!** Schnelles Tempo (ab ca. 140 BPM), auf jedem Schlag eine harte Kick, laut: Clawd tanzt in vollem Tempo,
  springt über den Bildschirm, wackelt bei jeder Kick, kriegt wütende `> <` Augen und rote Rave-Lichter
- **DROP!** Wenn der Bass nach einer ruhigen Stelle reinknallt: Backflip, Konfetti, Schockwellen, Disco-Kugel mit Lichtern
- **Build-up:** steigende Spannung vor dem Drop, Clawd zittert, reißt die Arme hoch, große Augen
- **ON FIRE:** bleibt die Musik lange heftig, gibt's Sonnenbrille und Flammen
- **Spotlight:** ab und zu ein Scheinwerfer, während er groovt
- **BPM-Anzeige:** sobald er das Tempo sicher hat
- **Bass-Wellen** bei harten Kicks, **Musiknoten** im Takt
- **Laptop-Arbeit (ab v2):** Ohne Musik holt Clawd seinen Laptop raus und codet (`</>` `{}` steigen auf).
  Geht die Musik an: **"FEIERABEND!"**, Laptop über den Kopf und weg damit, Crash mit Funken und Rauch, dann wird getanzt.
  Kommt zu lange keine Musik, hämmert er wütend auf die Tasten, **"ARGH!"**, und der Laptop fliegt trotzdem.
  Ein Klick auf Clawd beim Tippen: Laptop fliegt sofort.
- Musik aus: **"?"**, nach ein paar Sekunden zurück an den Laptop, irgendwann schläft er ein (Zzz)
- **Anklicken:** spontaner Trick (Salto oder Pirouette)

## Bedienung

- **Ziehen** mit der linken Maustaste: Clawd woanders hinstellen (Position wird gemerkt)
- **Klicken:** Trick
- **Rechtsklick** auf Clawd oder das Tray-Symbol: Menü
  - Größe (Klein, Mittel, Groß, XXL)
  - Wie wild? (Entspannt, Normal, Party, Komplett eskalieren)
  - Effekte an/aus
  - Bei harter Musik über den Bildschirm hüpfen (an/aus)
  - Klicks durchlassen (Clawd ignoriert die Maus, Menü dann übers Tray-Symbol)
  - Demo-Modus (tanzt zu einem eingebauten Track, lautlos, zum Testen)
  - Mit Windows starten
- **Linksklick aufs Tray-Symbol:** Clawd verstecken/zeigen

## Download & Start

**[MusicClaude.exe herunterladen](https://github.com/jackund99/music-claude/releases/latest)** und starten.
Die ausführliche Schritt-für-Schritt-Anleitung (inkl. SmartScreen, Autostart, Deinstallieren) steht in **[INSTALL.md](INSTALL.md)**.

## Wie das funktioniert

- **Ton abgreifen:** WASAPI-Loopback auf dem Standard-Ausgabegerät. Es wird nichts aufgenommen
  oder gespeichert, nichts geht ins Internet. Wechselst du das Ausgabegerät (Kopfhörer), zieht er mit.
- **Beat-Erkennung** (`src/BeatAnalyzer.cs`): FFT → Spectral Flux für Onsets, Autokorrelation für das
  Tempo, ein Kammfilter mit Bass-Gewichtung für die Beat-Phase (damit er auf der Kick tanzt und nicht
  auf der Hi-Hat), plus Erkennung von Drops und Build-ups.
- **Choreografie** (`src/Dancer.cs`): alle Bewegungen hängen an der Beat-Phase, der Aufprall/Tiefpunkt
  liegt immer exakt auf dem Schlag. Über 150 BPM tanzt er Half-Time (Drum & Bass), außer die Musik ist
  "hart" (Kick auf jedem Schlag, laut, schnell): dann Hard Mode in vollem Tempo.
- **Clawd** (`src/Clawd.cs`): aus Rechtecken gezeichnet (Körper 12 × 7, Augen, Arme, vier Beine),
  Farbe `#DE886D`, damit sich jedes Körperteil einzeln bewegen kann.
- **Fenster** (`src/PetWindow.cs`): Layered Window mit Per-Pixel-Alpha, Topmost, NoActivate.

## Selbst bauen

Braucht nur Windows (der C#-Compiler von .NET Framework 4 ist dabei):

```powershell
.\build.ps1        # -> dist\MusicClaude.exe
```

Jeder Push baut auf GitHub Actions, startet die App im Demo-Modus und macht Screenshots
(Artefakt **screenshots**). Ein Tag wie `v1.0.0` erstellt ein Release.

**Preview ohne Windows** (rendert den Tanz zum Demo-Track als Bilder, z. B. mit Mono):

```bash
mcs -r:System.Drawing.dll -out:Preview.exe tools/Preview.cs src/BeatAnalyzer.cs src/SynthTrack.cs src/Dancer.cs src/Clawd.cs src/PixelFont.cs
mono Preview.exe preview 30 6
ffmpeg -framerate 30 -i preview/f%05d.png -i preview/track.wav -shortest preview.mp4
```

---

Clawd ist das Maskottchen von Claude Code (Anthropic). Das hier ist ein Fan-Projekt und nicht offiziell.
