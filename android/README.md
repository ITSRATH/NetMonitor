# NetMonitor für Android

Handy- und Tablet-Version (Android 8.0 / API 26 und neuer). Messlogik, Datenformat, Speedtest und Diagramme kommen aus `../cross`; die Oberfläche in `Mobile/` ist für Touch gebaut (eine Seite mit Navigationsleiste unten statt mehrerer Fenster).

## Was unter Android anders ist

| Funktion | Desktop | Android | Grund |
|---|---|---|---|
| Spielserver-Erkennung | automatisch (ETW / `ss` / `nettop`) | **entfällt** – Adresse von Hand eintragen | Android lässt Apps die Verbindungen anderer Apps nicht sehen |
| Speedtest.net (Ookla CLI) | eingebaut | **entfällt** – Knopf öffnet die Speedtest-App von Ookla | Android verbietet das Ausführen heruntergeladener Programme |
| Messen im Hintergrund | läuft weiter | **nur bei geöffneter App**, Bildschirm bleibt an | Dauerhafte Hintergrundmessung bräuchte einen Vordergrunddienst mit Daueranzeige (Play-Richtlinie) |
| Router-Adresse / Verbindungsart | Systembefehle | `ConnectivityManager` / `WifiManager` | `/proc/net/route` ist gesperrt |
| WLAN-Name | angezeigt | **nicht angezeigt** | bräuchte die Standort-Berechtigung |
| Export | Datei-Dialog mit Pfad | Android-Speicherdialog (CSV, danach optional PNG) | Speicherzugriff nur über das System |
| Fenster | mehrere | eine Seite, Dialoge als Overlay, Zurück-Taste schließt sie | |

Zusätzlich: Vor einem Speedtest im **Mobilfunknetz** fragt die App nach (100 MB bis über 1 GB Datenverbrauch).

## Bauen

Voraussetzungen (einmalig): .NET 10 SDK, `dotnet workload install android`, JDK 17 und das Android SDK (API 36).

```powershell
cd android
dotnet build -c Debug                       # schneller Test-Build
dotnet publish -c Release -f net10.0-android -o ..\dist\android   # .aab für den Play Store
dotnet publish -c Release -f net10.0-android -p:AndroidPackageFormat=apk -o ..\dist\android-apk   # .apk zum direkten Installieren
```

Im Ausgabeordner ist `de.itsrath.netmonitor-Signed.aab` bzw. `-Signed.apk` die Datei, die du brauchst.

## Auf dem eigenen Handy testen

1. Am Handy: *Einstellungen → Über das Telefon* → 7× auf **Build-Nummer** tippen → *Entwickleroptionen* → **USB-Debugging** einschalten.
2. Handy per USB anschließen und am Handy „USB-Debugging zulassen“ bestätigen.
3. Installieren:

```powershell
& "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe" install -r "<Pfad>\de.itsrath.netmonitor-Signed.apk"
```

Alternativ direkt aus Visual Studio / `dotnet build -t:Run` starten.

## Signieren für den Play Store

Der Play Store braucht ein mit **deinem Upload-Schlüssel** signiertes `.aab`. Den Schlüssel erstellst du einmal und bewahrst ihn sicher auf (Backup!). Mit *Play App Signing* (Standard) kann Google einen verlorenen Upload-Schlüssel zurücksetzen.

```powershell
& "C:\Program Files\Microsoft\jdk-17.0.21.103-hotspot\bin\keytool.exe" -genkeypair -v -keystore netmonitor-upload.keystore -alias upload -keyalg RSA -keysize 4096 -validity 10000
```

`keytool` fragt nach Passwort und Namen. **Keystore und Passwörter niemals ins Repository legen** (`*.keystore` und `*.jks` stehen in `.gitignore`).

Lokal signiert bauen:

```powershell
$env:NETMONITOR_KEYSTORE = "C:\sicherer\ort\netmonitor-upload.keystore"
$env:NETMONITOR_KEY_ALIAS = "upload"
$env:NETMONITOR_KEYSTORE_PASS = "<Passwort>"
$env:NETMONITOR_KEY_PASS = "<Passwort>"
dotnet publish -c Release -f net10.0-android -p:ApplicationVersion=10300 -o ..\dist\android
```

**GitHub Actions:** Unter *Settings → Secrets and variables → Actions* vier Secrets anlegen, dann baut der Release-Workflow ein signiertes `.aab` und `.apk`:

| Secret | Inhalt |
|---|---|
| `ANDROID_KEYSTORE_BASE64` | Keystore als Base64: `[Convert]::ToBase64String([IO.File]::ReadAllBytes("netmonitor-upload.keystore")) \| Set-Clipboard` |
| `ANDROID_KEY_ALIAS` | `upload` |
| `ANDROID_KEYSTORE_PASS` | Keystore-Passwort |
| `ANDROID_KEY_PASS` | Schlüssel-Passwort |

## Versionen

- `ApplicationDisplayVersion` – die angezeigte Version (z. B. `1.3.0`).
- `ApplicationVersion` (versionCode) – Ganzzahl, die **bei jedem Upload steigen muss**. Der Workflow berechnet sie aus dem Tag: `v1.3.0` → `10300`. Lokal mit `-p:ApplicationVersion=…` setzen.
- Der Paketname `de.itsrath.netmonitor` lässt sich nach dem ersten Upload nicht mehr ändern.

## Veröffentlichen – Checkliste

1. Entwicklerkonto in der [Play Console](https://play.google.com/console) (einmalig 25 $, Identitätsprüfung).
2. App anlegen, Texte und Grafiken aus [`store/`](store/LISTING.md) eintragen.
3. Datenschutzerklärung: Link auf [`PRIVACY.md`](../PRIVACY.md).
4. Fragebögen ausfüllen: Datensicherheit, Inhaltseinstufung, Zielgruppe (Antworten in `store/LISTING.md`).
5. Signiertes `.aab` hochladen.
6. **Neue private Entwicklerkonten** müssen zuerst einen *geschlossenen Test* mit mindestens 12 Testern über 14 Tage durchführen, bevor die App öffentlich (Produktion) gehen kann.

## Dateien

```
NetMonitor.Android.csproj   Projekt (Paketname, Version, Signierung)
AndroidManifest.xml         Berechtigungen: Internet, Netzwerk- und WLAN-Status
Platform/                   Android-spezifisch: Activity, Router/Verbindung, Bildschirm anlassen
Mobile/                     Touch-Oberfläche: Shell + Navigationsleiste, Monitor, Verlauf, Speedtest
Resources/                  App-Symbol (adaptiv), Farben, Startbildschirm
store/                      Play-Store-Texte, Symbol, Vorstellungsgrafik, Screenshots
```
