# Viti SkyBridge

Ein Windows-Assistent mit Live-Vorschau, lokaler Texterkennung, deutschen Sprachbefehlen und optionaler GPT-Unterstützung über die Codex-CLI. Eine Aktion gilt jeweils für das ausgewählte Fenster. Eine ganze Anzeige lässt sich nur beobachten.

Independent Windows desktop assistant. German interface, local Windows OCR and speech commands, optional ChatGPT sign-in through Codex. No local server, browser extension or separate API key required.

## Installation

Vorausgesetzt wird ein Windows 11 x64 mit .NET Framework 4.8 oder neuer, PowerShell 7 (64 Bit) und einer interaktiven Desktopsitzung. Der Build verwendet den mit Windows gelieferten C#-Compiler und die Windows-Metadaten. Es werden keine Pakete heruntergeladen.

1. Repository klonen und PowerShell 7 im Projektordner öffnen. Die vorinstallierte Windows PowerShell 5.1 kann lokale Skripte aufgrund der Ausführungsrichtlinie blockieren. In diesem Fall eine zugelassene PowerShell-7-Umgebung verwenden.
2. Quellcode und Skripte prüfen. Den folgenden Befehl als normaler Benutzer ausführen.

```powershell
.\install.ps1 -Launch
```

Der Installer kompiliert lokal, prüft die Kopie und legt **Viti SkyBridge** auf dem Desktop an. Die Anwendung liegt in `%LOCALAPPDATA%\Programs\Viti SkyBridge\SkyBridge.exe`. Keine Administratorrechte, keine Änderung der Ausführungsrichtlinie, kein Autostart. Bei einer Updatesperre die laufende App schließen und den Installer erneut starten. Für eine Deinstallation die App schließen, die Verknüpfung und die installierte EXE entfernen.

### Optionale Komponenten

- **OCR** verwendet die Windows-Texterkennung einer installierten Profilsprache. Fehlende Sprachfunktionen lassen sich in den Windows-Spracheinstellungen nachinstallieren.
- **Sprache** benötigt einen deutschen Desktop-Spracherkenner und das freigegebene Windows-Standardmikrofon. Der automatisierte Sprachtest benötigt zusätzlich eine deutsche Desktop-Stimme.
- **GPT** benötigt eine kompatible Codex-CLI und die Anmeldung über ChatGPT. Die App sucht die Windows-Store-Installation von Codex und danach `codex.exe` im PATH. Mit `codex login status` die Anmeldung prüfen. Getestet mit `codex-cli 0.178.0-alpha.5`. Andere Versionen können abweichende Optionen oder Ausgabeformate haben. Falls die Prüfung fehlschlägt, bleiben die lokalen Funktionen verwendbar. [Codex-Anmeldung](https://developers.openai.com/codex/auth/) und [nicht interaktiver Betrieb](https://developers.openai.com/codex/noninteractive/).
- SkyBridge startet für jede Frage eine einzelne Codex-Anfrage. Sie nutzt das ChatGPT-Kontingent. Verfügbarkeit und Grenzen richten sich nach dem Konto. SkyBridge kauft keine Credits, liest keine Anmeldedateien aus und bietet keinen API-Key-Fallback.

## Erster Test in einer Minute

1. **Übungsraum** öffnet ein leeres Testfenster und lädt drei harmlose Befehle.
2. **Text lesen** erkennt lokal die Überschrift mit der Zahl 482. **Auto-OCR** aktualisiert den Text in Intervallen.
3. **Freigeben** und **Ausführen** anklicken. Die Maus während der kurzen Ausführung ruhen lassen. Der Klickzähler steigt und im Textfeld steht „Hallo SkyBridge“. Die manuelle Freigabe endet anschließend.
4. Eine Frage eingeben, etwa „Welche Zahl steht in der Überschrift?“. **Dieses Bild mitsenden** friert die Vorschau zur Kontrolle ein. **Frage senden** überträgt genau dieses Einzelbild zusammen mit der Frage. Ohne Häkchen wird nur die Frage mit den Anweisungen des Assistenten übermittelt.
5. Bei einer Bitte um eine Bedienaktion kann GPT eine einzelne Aktion vorschlagen. **Vorschlag übernehmen** trägt diese in das Befehlsfeld ein. Ziel und aktuellen Fensterinhalt prüfen, danach getrennt freigeben und ausführen. Modellantworten und Bildinhalte können falsch oder irreführend sein.

## Steuerung

| Funktion | Bedienung |
| --- | --- |
| Manuelle Übernahme | **Strg + Alt + F9** stoppt Aktionen, Aufnahmen, Mikrofon und die laufende Codex-Anfrage. |
| Not-Aus | **Strg + Alt + F10** oder die rote Taste sperrt zusätzlich den Neustart und leert die Textfelder. Entsperren startet keine Aktion. |
| Fenster wählen | **Aktualisieren** lädt die Auswahl neu. Ein Wechsel verwirft Freigabe, Aufnahme und vorgeschlagene Aktion. |
| Mausziel bestimmen | Links- oder Rechtsklick in die Vorschau trägt einen Befehl ein. Der Kreis markiert das Ziel. |
| Sprache | **Mikrofon aus** anklicken. Für Eingaben danach freigeben und ins Zielfenster wechseln. Die Freigabe für Sprachbefehle endet nach 60 Sekunden Inaktivität. |

Sind die globalen Kürzel bereits belegt, bleibt die Eingabefunktion gesperrt. Bereits übermittelte Eingaben oder Daten lassen sich nicht zurückholen. Bei einer laufenden Aktion führen erkannte Benutzereingaben, andere Vordergrundfenster und Größenänderungen zum Abbruch. Windows verarbeitet einzelne bereits gesendete Ereignisse gegebenenfalls noch. Kein sicherheitskritischer Echtzeit-Not-Aus.

### Befehlsfeld

Ein Befehl pro Zeile, maximal 30 Schritte und 4096 Zeichen. Koordinaten beziehen sich auf die linke obere Ecke des Fensterinhalts in physischen Pixeln. Ohne Koordinaten gilt die aktuelle Mausposition innerhalb des Ziels. Wartezeiten sind in Millisekunden angegeben.

```text
klick 90 170
warte 250
klick 85 105
text Hallo SkyBridge
taste Tab
```

- Mausbefehle sind `maus`, `klick`, `doppelklick`, `rechtsklick`, `hoch` und `runter`.
- `taste` unterstützt Tab, Enter, Escape, Links, Rechts, Hoch, Runter, Pos1, Ende, Leertaste, Zurück, Bildauf und Bildab.
- `text` übermittelt bis zu 1000 Zeichen pro Zeile per Unicode-Eingabe. `warte` akzeptiert 1 bis 10000 ms. Es gibt keinen Shell-Befehl. In einem Terminal könnten Texteingaben trotzdem Befehle auslösen. Keine sensiblen oder privilegierten Ziele verwenden.

### Sprachbefehle

„Brücke“ vor Live, Lesen, Pause, Klick, Doppelklick, Rechtsklick, Hoch, Runter, Tabulator, Eingabe, Escape, Links oder Rechts sagen. „Stopp“, „Notaus“ und „Brücke Stopp“ lösen den Not-Aus aus. „Brücke Pause“ gibt die Kontrolle zurück. Die lokale Grammatik unterstützt kein freies Diktat. Das Mikrofon läuft in einem eigenen, an SkyBridge gebundenen Prozess. An das Hauptfenster gehen nur feste Befehle und Statusmeldungen. Beim Stopp schließt die App den zugehörigen Windows-Job. Hintergrundgeräusche und andere Stimmen können zu Fehlentscheidungen führen. Für verlässlichen Abbruch die Tastenkürzel nutzen.

## Datenschutz und Grenzen

- Kein eigener Netzwerkdienst, kein Hintergrunddienst und keine permanente Bild- oder Audioaufzeichnung. Die App startet mit ausgeschaltetem Mikrofon, ohne Livebild und ohne Freigabe. Die Vorschau läuft mit bis zu etwa drei Bildern pro Sekunde, bei ruhigem Bild langsamer. Nur eine Aufnahme und eine OCR-Aufgabe gleichzeitig.
- Für ein ausgewähltes Fenster wird der Clientbereich über Windows `PrintWindow` erfasst. Verdeckte Fenster können funktionieren. Minimierte, geschützte oder hardwarebeschleunigte Fenster können fehlen oder ein leeres Bild liefern. Bei einer blockierten Windows-Aufnahme wird ihr verspätetes Ergebnis nach Abbruch verworfen. Die Option **Anzeige** zeigt den sichtbaren Monitor einschließlich anderer Anwendungen. Vertrauliche Inhalte vor einer Freigabe ausblenden.
- GPT ist optional. Ein ausgewähltes Einzelbild liegt für die Übergabe an Codex kurz als automatisch zu löschende PNG im Benutzer-Temp-Verzeichnis. Die CLI läuft mit `--ephemeral`, `--ignore-user-config`, schreibgeschützter Sandbox und eingeschränkten Werkzeugen. Codex und der Dienst haben eigene Protokollierungs- und Aufbewahrungsregeln. Bereits gesendete Inhalte können serverseitig verarbeitet werden.
- Die eigenständige App benutzt öffentliche Windows-Schnittstellen und die offizielle Codex-CLI. Die internen Computer-Use-Komponenten des Codex-Hosts werden nicht kopiert, es gibt keinen Zugang zu privaten Helferprotokollen. Node.js und ein MCP-Server sind zum Start nicht nötig.
- Die App kann Windows-Fokus- und Berechtigungsgrenzen nicht aufheben. Keine erhöhten Fenster, Anmeldedialoge, Zahlungen, fremde Desktops oder unbeaufsichtigten Abläufe verwenden. Bei dynamischen Oberflächen kann sich das Ziel eines Klicks ändern. Jede Aktion vorher kontrollieren.

## Entwicklung und Tests

```powershell
.\build.ps1
.\build.ps1 -Tests
.\build\Checks.exe
```

Eine laufende SkyBridge-Instanz vorher schließen, damit beide Tastenkürzel frei sind. Die Tests öffnen einen eigenen Übungsraum. Maus und Tastatur kurz ruhen lassen. Geprüft werden unter anderem der echte Windows-Eingabepfad, Abbruch während der Unicode-Eingabe, Fokusverlust, Bildänderungen, OCR, Einfrieren des Bildanhangs, Not-Aus, Wiederanlaufsperre, GPT-Vorschlagsfilter und synthetische Sprachbefehle. Mit `--skip-voice` den Sprachtest auslassen. `--no-input` überspringt die aktiven Eingabe- und Dashboardtests, falls das Übungsfenster keinen Fokus bekommen kann. Nur `--microphone` öffnet das Standardmikrofon für eine Sekunde und verwirft die Ergebnisse. Nur `--online` sendet ein Bild des Testfensters und eine Abbruchprobe an Codex. Ein Fehler führt zum Exitcode 1.

## Lizenz

[MIT](LICENSE). Unabhängiges Projekt. Codex, ChatGPT und Windows gehören ihren jeweiligen Anbietern und sind nicht Bestandteil dieser Lizenz.
