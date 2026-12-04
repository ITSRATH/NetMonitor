# Datenschutzerklärung / Privacy Policy – NetMonitor

*Stand / Last updated: 4 December 2026*

🇩🇪 [Deutsch](#deutsch) · 🇬🇧 [English](#english)

---

## Deutsch

NetMonitor ist ein Open-Source-Werkzeug zur Messung von Ping, Paketverlust und Internetgeschwindigkeit (Windows, Linux, macOS und Android). Der Quellcode ist öffentlich einsehbar.

**Keine Datenerhebung durch den Entwickler.** NetMonitor hat keine Benutzerkonten, keine Werbung, keine Analyse- oder Tracking-Dienste und keinen eigenen Server. Es werden keine personenbezogenen Daten an den Entwickler übertragen.

**Daten auf deinem Gerät.** Messergebnisse (Ping-Werte, Sitzungen, Speedtest-Ergebnisse) und Einstellungen werden ausschließlich lokal auf deinem Gerät gespeichert. Unter Android liegen sie im privaten App-Speicher und werden beim Deinstallieren der App gelöscht. Du kannst sie jederzeit in der App löschen oder selbst als CSV-Datei exportieren.

**Netzwerkverbindungen.** Um zu messen, nimmt die App Verbindung auf zu:
- den Zielen, die angepingt werden (standardmäßig Cloudflare `1.1.1.1`, Google `8.8.8.8`, dein Router und von dir eingetragene Adressen),
- beim Speedtest mit „Cloudflare“: `speed.cloudflare.com` (Cloudflare, Inc.),
- beim Speedtest-Ergebnis-Anbieter, wenn du ihn selbst öffnest (z. B. Breitbandmessung der Bundesnetzagentur oder die Speedtest-App von Ookla). Dafür gelten die Datenschutzbestimmungen dieser Anbieter.

Wie bei jeder Internetverbindung sehen diese Gegenstellen dabei deine IP-Adresse. NetMonitor überträgt keine weiteren Daten an sie.

**Berechtigungen (Android).** *Internet* und *Netzwerkstatus / WLAN-Status*: für die Messungen und um Verbindungsart (WLAN, Mobilfunk, LAN), Signalstärke und Router-Adresse anzuzeigen. Der Name deines WLANs und dein Standort werden **nicht** abgefragt.

**Kinder.** Die App richtet sich nicht gezielt an Kinder und erhebt keine Daten.

**Kontakt.** Fragen bitte über die Issues des GitHub-Projekts.

---

## English

NetMonitor is an open-source tool for measuring ping, packet loss and internet speed (Windows, Linux, macOS and Android). Its source code is public.

**No data collection by the developer.** NetMonitor has no user accounts, no ads, no analytics or tracking services and no server of its own. No personal data is sent to the developer.

**Data on your device.** Measurements (ping results, sessions, speed test results) and settings are stored only locally on your device. On Android they live in the app's private storage and are removed when the app is uninstalled. You can delete them in the app at any time or export them yourself as CSV.

**Network connections.** To measure, the app connects to:
- the targets being pinged (by default Cloudflare `1.1.1.1`, Google `8.8.8.8`, your router and any addresses you enter),
- for the "Cloudflare" speed test: `speed.cloudflare.com` (Cloudflare, Inc.),
- a speed test provider you open yourself (e.g. a national regulator's test or Ookla's Speedtest app). Their own privacy policies apply.

As with any internet connection, these endpoints see your IP address. NetMonitor sends them no other data.

**Permissions (Android).** *Internet* and *network state / Wi-Fi state*: needed for measurements and to show the connection type (Wi-Fi, mobile, Ethernet), signal strength and router address. Your Wi-Fi network name and your location are **not** accessed.

**Children.** The app is not directed at children and collects no data.

**Contact.** Please use the GitHub project's issues.
