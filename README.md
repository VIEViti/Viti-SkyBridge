# Viti SkyBridge

> [!IMPORTANT]
> **Früher Prototyp** · SkyBridge zeigt die Idee einer frei zugänglichen Alternative zu Skydive für Windows. **Die Anbindung an Automic Chat fehlt noch.** Bis zur zuverlässigen Nutzung im Alltag ist noch viel Entwicklungs- und Testarbeit nötig.
>
> **Early prototype** · SkyBridge explores the idea of a freely accessible alternative to Skydive for Windows. **Automic Chat integration is still missing.** Substantial development and testing are needed before SkyBridge is ready for everyday use.

Eine verschiebbare, animierte blaue Kugel für Windows. Du kannst ganz normal auf Deutsch sprechen, etwas tippen, dir ein Bedienelement zeigen lassen und eine Aktion im gewünschten Fenster bestätigen. Spracherkennung und Sprachausgabe laufen lokal. Für Antworten und Aktionsvorschläge nutzt SkyBridge die Codex-CLI mit ChatGPT-Anmeldung.

Independent Windows assistant with offline German speech recognition, spoken replies, visual guidance and confirmed desktop actions through Codex. No local network server or separate API key.

## Die ersten zwei Minuten

1. **Viti SkyBridge** auf dem Desktop starten. Anfangs ist nur die blaue Kugel zu sehen. Mikrofon und Bildfreigabe sind aus. Zum Verschieben ziehen. Nur die Position wird unter `%LOCALAPPDATA%\VitiSkyBridge\position.txt` gespeichert.
2. Klicke einmal auf die Kugel. SkyBridge wählt ein geeignetes aktives Fenster lokal aus. Wenn die Kugel türkis leuchtet, kannst du losreden. Kein Aktivierungswort. Erkannte Sätze und der kurze Gesprächskontext gehen nach Sprechpausen über dein ChatGPT-Konto an Codex.
3. Probiere etwa „Öffne den Übungsraum und schreibe dort Hallo Sommer.“ SkyBridge fragt vor jeder vorgeschlagenen Aktion nach. Du kannst zustimmen, ablehnen oder deine Bitte ändern.
4. Frage beispielsweise „Zeig mir, wo ich den Zähler anklicken kann.“ Wenn ein Bild nötig ist, kann SkyBridge um Erlaubnis für **ein einziges Fensterbild** bitten. Nach deiner Zustimmung kann es die Stelle mit Rahmen, Pfeil oder Hinweis markieren. Die Markierung verschwindet nach kurzer Zeit. Du kannst sie auch per Sprache oder Rechtsklick entfernen.
5. Ein weiterer Klick beendet die Sitzung. **Strg + Alt + F9** stoppt ebenfalls. **Strg + Alt + F10** sperrt zusätzlich den Neustart. Der erste Klick auf die gesperrte rote Kugel entsperrt nur.

Die Kugel reagiert beim Zuhören auf den Mikrofonpegel. Beim Nachdenken kreist ein Licht, beim Vorlesen wird sie violett. Grün zeigt den Textmodus an, Gold eine ausstehende Bestätigung. Bei Bildfreigabe leuchtet der Rand heller. Ein Rechtsklick zeigt den aktuellen Status und die Optionen. **SkyBridge beenden** schließt das Programm.

### Sprache, Text und Unterbrechung

- **Strg + Alt + F8** startet oder beendet das Gespräch, sofern die Kombination frei ist. Ein anderes Kürzel lässt sich per Rechtsklick unter **Anpassen** wählen. Änderungen an Tempo, Farben und persönlichen Hinweisen gelten bis zum Schließen der App. Persönliche Hinweise werden im Arbeitsspeicher gehalten und mit den Gesprächsanfragen an Codex gesendet. Keine Geheimnisse eintragen.
- **Strg + Alt + D** oder **Tippen** öffnet die Textzeile ohne Mikrofon. Enter sendet, Esc blendet das Feld aus. Dasselbe Kürzel wechselt zurück zum Mikrofon. Der Kontext bleibt erhalten. Bei belegtem Kürzel das Menü verwenden.
- **Zweimal Esc** innerhalb einer Sekunde beendet eine aktive Sitzung. SkyBridge prüft Esc in kurzen Abständen. Sehr kurze Tastendrücke können entgehen und die Taste erreicht auch die aktive App. Für einen zuverlässigen Stopp die globalen F-Tasten verwenden.
- Über **Nur Auftrag stoppen** brichst du den aktuellen Schritt ab und lässt die Sitzung offen. Während Codex nachdenkt oder Eingaben laufen, kann neuer Sprechbeginn unterbrechen. Ein neuer Satz kann den bisherigen Auftrag ersetzen. Eingaben, die Windows schon entgegengenommen hat, bleiben bestehen.
- Bei laufender Sprachausgabe kannst du beispielsweise „Warte kurz“ oder „Stopp“ sagen. Im **Headset**-Modus genügt zum Unterbrechen bereits erkannte Sprache. Überlappende Äußerungen werden zur Sicherheit verworfen. Den neuen Wunsch nach einer kurzen Pause sagen. Raumakustik, andere Stimmen und die Lautstärke der Wiedergabe können die Erkennung beeinträchtigen. Es gibt keine Sprecheridentifikation.

### Arbeit am Bildschirm

- Beim Start werden Fenster lokal erkannt. Eine Aufnahme im Gespräch bezieht sich nur auf das gewählte Fenster. **Aktives Fenster übernehmen** wechselt das Ziel ohne Bildfreigabe. Die erweiterte Ansicht enthält eine Fensterliste, eine Live-Vorschau, lokale OCR, den Übungsraum und die manuelle Steuerung.
- Die Option **Fensterbild pro Schritt mit Codex teilen** sendet mit jeder folgenden Anfrage einschließlich Folgeschritten ein frisches Bild dieses Fensters. Bei Ziel- oder erkanntem Titelwechsel endet diese Freigabe. Die Einzelbildfreigabe läuft dagegen nach der jeweiligen Anfrage ab. Ein ganzer Monitor bleibt im Gespräch ausgeschlossen.
- SkyBridge kann Editor, Rechner, Paint, Datei-Explorer und den Übungsraum starten oder zu einem eindeutig erkannten offenen Fenster wechseln. Bei einem wiederverwendeten oder minimierten Fenster kann eine manuelle Auswahl nötig sein. Bei einem mehrteiligen Auftrag kann Codex nach einem bestätigten Schritt einen neuen Vorschlag für dasselbe Ziel machen. Die App prüft zuvor erneut das aktuelle Fenster und lädt bei einem Fensterwechsel kein Bild des neuen Ziels automatisch hoch.
- Ein Auftrag kann bis zu fünf Vorschlagsrunden auslösen. Jede Runde enthält maximal fünf einfache Eingaben. Zeigen, Klicken, Rechts- und Doppelklick sowie Ziehen benötigen ein aktuelles Bild. Zusätzlich sind einzeiliger Text, Scrollen und Navigationstasten möglich. Die App prüft vor einem Klick einen Bildausschnitt um die Stelle. Beim Ziehen werden Start und Ziel geprüft. Ein übermittelter Tastendruck beweist noch keine Wirkung in der Ziel-App.
- Freigaben gelten 45 Sekunden. Einfache, vorgelesene Vorschläge lassen sich per Stimme bestätigen. Bei anderen Apps, längeren Texten, Ziehen und bestimmten Klicks ist die sichtbare Prüfung nötig. Per Rechtsklick **Aktion prüfen** auswählen, Inhalt und Ziel prüfen und mit **Jetzt ausführen** bestätigen oder verwerfen. Ein Modellvorschlag ist keine Autorisierung.
- Das Menü **Anpassen** enthält drei Geschwindigkeiten für Maus und Tastatur und drei Farbschemata für Hinweise. Die Geschwindigkeit des Modells bleibt unverändert.

### Technische Grenzen

SkyBridge ist ein unabhängiges Windows-Projekt. Die CLI bearbeitet einzelne Anfragen mit Text und bei Freigabe einem Standbild. Es gibt keinen durchgehenden Audio- oder Desktop-Videostream zum Modell, keine Ausführung vor dem Ende eines gesprochenen Satzes und keine garantierte Echtzeitreaktion. Das System arbeitet mit dem Windows-Mauszeiger. Es verwendet weder bestehende Chatverläufe noch die interne Laufzeit der ChatGPT-Desktop-App. Fenster und sichtbare Inhalte können falsch erkannt werden. Die App führt keine frei diktierten Shell-Befehle aus und unterstützt in Gesprächsvorschlägen kein Enter.

Im Arbeitsspeicher bleiben bis zu vier kurze Beiträge bzw. Statusmeldungen und das aktuelle Auftragsziel. Beim Wechsel des Fensters wird der Verlauf verworfen. Für die Fortsetzung eines bestätigten Auftrags werden der ursprüngliche Wunsch und der letzte übermittelte Schritt erneut eingesetzt. Beim Sitzungsende verwirft die App diesen Kontext.

## Installation

Vorausgesetzt wird ein Windows 11 x64 mit .NET Framework 4.8 oder neuer, PowerShell 7 (64 Bit) und einer interaktiven Desktopsitzung. Der Build verwendet den mit Windows gelieferten C#-Compiler und die Windows-Metadaten. Der reine Desktop-Build lädt keine Pakete herunter. Für freie Sprache kommen Python 3.11 x64 mit dem Windows-Launcher `py.exe`, ein Standardmikrofon, eine deutsche Windows-Desktop-Stimme und eine ChatGPT-Anmeldung in Codex hinzu.

1. Repository klonen und PowerShell 7 im Projektordner öffnen. Die vorinstallierte Windows PowerShell 5.1 kann lokale Skripte aufgrund der Ausführungsrichtlinie blockieren. In diesem Fall eine zugelassene PowerShell-7-Umgebung verwenden.
2. Quellcode und Skripte prüfen. Für ein vollständiges Setup mit freier Sprache als normaler Benutzer ausführen.

```powershell
.\install.ps1 -Conversation -Launch
```

Der Schalter `-Conversation` legt eine getrennte Python-Umgebung an, installiert die in [requirements.txt](speech/requirements.txt) festgelegten Paketversionen aus PyPI und lädt das mehrsprachige [Whisper-Small-Modell](https://huggingface.co/Systran/faster-whisper-small) herunter. Der Installer prüft die vier Modelldateien per SHA-256. Für Umgebung und Modell sind etwa 800 MiB unter `%LOCALAPPDATA%\VitiSkyBridge\speech` einzuplanen. Ohne den Schalter steht die Grundversion zur Verfügung, eine vorhandene Sprachinstallation bleibt erhalten.

Der Installer kompiliert lokal, prüft die Kopie und legt **Viti SkyBridge** auf dem Desktop an. Die Anwendung liegt in `%LOCALAPPDATA%\Programs\Viti SkyBridge\SkyBridge.exe`. Keine Administratorrechte, keine Änderung der Ausführungsrichtlinie, kein Autostart. Bei einer Updatesperre die laufende App schließen und den Installer erneut starten. Für eine Deinstallation die App schließen, die Verknüpfung und den Installationsordner entfernen. Für die vollständige Deinstallation auch die separate Sprachumgebung entfernen, sofern sie nicht mehr benötigt wird.

### Optionale Komponenten

- **OCR** verwendet die Windows-Texterkennung einer installierten Profilsprache. Fehlende Sprachfunktionen lassen sich in den Windows-Spracheinstellungen nachinstallieren.
- **Lokale Kurzbefehle** benötigen einen deutschen Desktop-Spracherkenner und das freigegebene Windows-Standardmikrofon. Der automatisierte Sprachtest benötigt zusätzlich eine deutsche Desktop-Stimme.
- **GPT** benötigt eine kompatible Codex-CLI und die Anmeldung über ChatGPT. Die App sucht die Windows-Store-Installation von Codex und danach `codex.exe` im PATH. Mit `codex login status` die Anmeldung prüfen. Getestet mit `codex-cli 0.178.0-alpha.5`. Andere Versionen können abweichende Optionen oder Ausgabeformate haben. Falls die Prüfung fehlschlägt, bleiben die lokalen Funktionen verwendbar. [Codex-Anmeldung](https://developers.openai.com/codex/auth/) und [nicht interaktiver Betrieb](https://developers.openai.com/codex/noninteractive/).
- SkyBridge startet für jede Frage eine einzelne Codex-Anfrage. Sie nutzt das ChatGPT-Kontingent. Verfügbarkeit und Grenzen richten sich nach dem Konto. SkyBridge kauft keine Credits, liest keine Anmeldedateien aus und bietet keinen API-Key-Fallback.

Für die Verbrauchsanzeige liest SkyBridge bei aktivem Gespräch ungefähr jede Minute die von Codex gemeldeten Zeitfenster über [Codex App Server](https://developers.openai.com/codex/app-server/) und lokale Standard-Ein- und Ausgabe. Ab gemeldeten 50 % pro Zeitfenster pausiert die App bis zur bewussten Entscheidung **Weiter** im Kontextmenü und anschließendem Neustart des Gesprächs. Bei gemeldetem Limit oder fehlender Auskunft blockiert sie neue Modellanfragen. Die Anzeige bezieht sich auf das Konto. Durch die Abfrageintervalle kann sich die tatsächliche Nutzung bereits geändert haben. Die App garantiert keine serverseitige Kostenobergrenze und löst keine Guthabenkäufe aus.

## Manueller Test ohne Gesprächsmodus

Per Rechtsklick auf die Kugel die **Erweiterte Ansicht** öffnen.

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
| Lokale Kurzbefehle | **Gespräch → Lokale Kurzbefehle** wählen. Für Eingaben danach freigeben und ins Zielfenster wechseln. Die Freigabe endet nach 60 Sekunden Inaktivität. |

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

- Mausbefehle sind `maus`, `klick`, `doppelklick`, `rechtsklick`, `hoch` und `runter`. `ziehen 30 80 220 140` hält die linke Maustaste während einer Bewegung zwischen zwei Punkten desselben Fensters.
- `taste` unterstützt Tab, Enter, Escape, Links, Rechts, Hoch, Runter, Pos1, Ende, Leertaste, Zurück, Bildauf und Bildab.
- `text` übermittelt bis zu 1000 Zeichen pro Zeile per Unicode-Eingabe. `warte` akzeptiert 1 bis 10000 ms. Es gibt keinen Shell-Befehl. In einem Terminal könnten Texteingaben trotzdem Befehle auslösen. Keine sensiblen oder privilegierten Ziele verwenden.

### Optionale Kurzbefehle ohne Codex

„Brücke“ vor Live, Lesen, Pause, Klick, Doppelklick, Rechtsklick, Hoch, Runter, Tabulator, Eingabe, Escape, Links oder Rechts sagen. „Stopp“, „Notaus“ und „Brücke Stopp“ lösen den Not-Aus aus. „Brücke Pause“ gibt die Kontrolle zurück. Diese zweite Betriebsart verwendet eine feste lokale Grammatik. Für freie Formulierungen auf die Kugel klicken. Das Mikrofon läuft in einem eigenen, an SkyBridge gebundenen Prozess. In diesem Modus gehen an das Hauptfenster nur feste Befehle und Statusmeldungen. Beim Stopp schließt die App den zugehörigen Windows-Job. Hintergrundgeräusche und andere Stimmen können zu Fehlentscheidungen führen. Für verlässlichen Abbruch die Tastenkürzel nutzen.

## Datenschutz und Grenzen

- Kein eigener Netzwerkdienst, kein Hintergrunddienst und keine permanente Bild- oder Audioaufzeichnung. Die App startet mit ausgeschaltetem Mikrofon, ohne Livebild und ohne Freigabe. Die Vorschau läuft mit bis zu etwa drei Bildern pro Sekunde, bei ruhigem Bild langsamer. Nur eine Aufnahme und eine OCR-Aufgabe gleichzeitig.
- Für ein ausgewähltes Fenster wird der Clientbereich über Windows `PrintWindow` erfasst. Verdeckte Fenster können funktionieren. Minimierte, geschützte oder hardwarebeschleunigte Fenster können fehlen oder ein leeres Bild liefern. Bei einer blockierten Windows-Aufnahme wird ihr verspätetes Ergebnis nach Abbruch verworfen. Die Option **Anzeige** zeigt den sichtbaren Monitor einschließlich anderer Anwendungen. Vertrauliche Inhalte vor einer Freigabe ausblenden.
- GPT ist optional. Ein ausgewähltes Einzelbild liegt für die Übergabe an Codex kurz als automatisch zu löschende PNG im Benutzer-Temp-Verzeichnis. Der Modellaufruf läuft mit `--ephemeral`, `--ignore-user-config`, schreibgeschützter Sandbox und eingeschränkten Werkzeugen. Codex und der Dienst haben eigene Protokollierungs- und Aufbewahrungsregeln. Bereits gesendete Inhalte können serverseitig verarbeitet werden.
- Die eigenständige App benutzt öffentliche Windows-Schnittstellen und die offizielle Codex-CLI. Die internen Computer-Use-Komponenten des Codex-Hosts werden nicht kopiert, es gibt keinen Zugang zu privaten Helferprotokollen. Node.js und ein MCP-Server sind zum Start nicht nötig.
- Die App kann Windows-Fokus- und Berechtigungsgrenzen nicht aufheben. Keine erhöhten Fenster, Anmeldedialoge, Zahlungen, fremde Desktops oder unbeaufsichtigten Abläufe verwenden. Bei dynamischen Oberflächen kann sich das Ziel eines Klicks ändern. Jede Aktion vorher kontrollieren.

## Entwicklung und Tests

```powershell
.\build.ps1
.\build.ps1 -Tests
.\build\Checks.exe
```

Eine laufende SkyBridge-Instanz vorher schließen, damit beide Tastenkürzel frei sind. Die Tests öffnen einen eigenen Übungsraum. Maus und Tastatur kurz ruhen lassen. Geprüft werden unter anderem der echte Windows-Eingabepfad, Abbruch während der Unicode-Eingabe, Fokusverlust, Bildänderungen, OCR, Einfrieren des Bildanhangs, Not-Aus, Wiederanlaufsperre, GPT-Vorschlagsfilter und synthetische Sprachbefehle. Mit `--skip-voice` den Sprachtest auslassen. `--no-input` überspringt die aktiven Eingabe- und Dashboardtests, falls das Übungsfenster keinen Fokus bekommen kann. Mit `--microphone` wird das Standardmikrofon kurz geöffnet. Die Ergebnisse werden verworfen. `--online` sendet ein Bild des Testfensters und eine Abbruchprobe an Codex. Ein Fehler führt zum Exitcode 1.

Der vollständige Sprachtest setzt eine installierte Sprachumgebung voraus. Er erzeugt künstliche deutsche Testsätze, transkribiert sie mit Whisper und sendet ausschließlich synthetische Testinhalte an Codex. Er prüft die Freigabe am Übungsfenster und die Sprachsynthese in einem Speicherpuffer. Der Test benötigt ChatGPT-Kontingent. Die Testdateien mit synthetischer Sprache werden nach der Verarbeitung entfernt.

```powershell
.\build\Checks.exe --sphere --conversation --online --microphone
& "$env:LOCALAPPDATA\VitiSkyBridge\speech\venv\Scripts\python.exe" -I -B tests\test_playback.py -v
```

Mit `--sphere --sphere-only` laufen nur die lokalen Richtlinien- und Oberflächentests einschließlich Doppelt-Esc, Texteingabe und durchklickbarer Markierungen. Zusammen mit `--microphone` werden die Kugel im Testfenster per Maus bedient und die Sprach- und Textmodi umgeschaltet. Der echte Mikrofoneingang wird im Test nicht an Codex übermittelt. Die separaten Python-Tests prüfen die Unterbrechung der Wiedergabe mit synthetischen Signalen.

Für den lokalen Test der freien Erkennung ohne Netzwerk und ohne Tastatursteuerung genügt `.\build\Checks.exe --conversation --no-input`.

## Lizenz

[MIT](LICENSE) für den SkyBridge-Quellcode. Unabhängiges Projekt. Für Codex, ChatGPT, Windows, Python-Pakete und Modellgewichte gelten die jeweiligen Bedingungen ihrer Anbieter.
