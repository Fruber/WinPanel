# WinPanel

[English](README.md) · **Italiano**

Tastierino touch programmabile per Windows sulla scheda **WT32-SC01-PLUS** (ESP32-S3, display 480×320, touch capacitivo).
Pagine di pulsanti con lanci rapidi e scorciatoie, stato dei programmi, controlli multimediali, statistiche del PC,
notifiche, orologio e 17 temi. Funziona via **USB**, **WiFi** e **Bluetooth LE**, e anche da **tablet e telefoni**
con il pannello web compreso nell'app. Interfaccia in **italiano e inglese**.

Il progetto ha due parti:

| Cartella | Cosa | Tecnologia |
|---|---|---|
| `firmware/` | firmware del pannello | ESP-IDF 6.1, LVGL 9, NimBLE |
| `windows/` | app per Windows: editor, agente in area di notifica | .NET 10, WPF |
| `docs/PROTOCOL.md` | protocollo tra PC e pannello | JSON a righe |

## Funzioni

**Pannello**
- Pagine di pulsanti configurabili (griglia da 1×1 a 8×6, pulsanti su più celle), icone a colori o monocromatiche,
  colore per pulsante, indicatore di stato (programma aperto, muto...) e badge.
- Pressione breve e **pressione lunga** con azioni diverse.
- Pagine **Esplora file** (indietro, avanti, su, aggiorna, indirizzo, cerca, nuova cartella, rinomina, elimina,
  proprietà, copia percorso, file nascosti, schede, anteprima, dettagli, apri il terminale o VS Code nella cartella)
  e **Terminale** (schede, riquadri, copia/incolla, interrompi, pulisci, riesegui l'ultimo comando, cerca, zoom);
  si aprono da sole con una finestra di Esplora file (non il desktop) o con il Terminale/PowerShell/cmd in primo piano.
- Pagine **YouTube Music** (apri l'app, brano precedente/successivo, play/pausa, volume: controlli multimediali di
  Windows, funzionano anche con la finestra in secondo piano) e **VLC** (play, stop, salti di 10 s e 1 min,
  velocità, volume, sottotitoli, traccia audio, istantanea).
- Pagina **Browser** pronta (si apre da sola quando Chrome, Edge, Firefox, Brave, Opera o Vivaldi sono in primo piano).
- Pagina **VS Code** pronta (riga di comando, apri file, salva, esplora, cerca, Git, terminale, formatta, commenta,
  rinomina, definizione, debug passo passo); si apre da sola quando Visual Studio Code è in primo piano.
- Pagina **Visual Studio** pronta (compila, ricompila, avvia con e senza debug, riavvia, stop, passo, entra, esci,
  breakpoint, fino al cursore, hot reload, commenta, formatta, rinomina, definizione, riferimenti); si apre da sola
  quando Visual Studio è in primo piano.
- Pagina **Eclipse** pronta (salva, apri risorsa, accesso rapido, cerca, formatta, commenta, correzione rapida,
  rinomina, dichiarazione, breakpoint, compila, debug, esegui, passo, entra, riprendi, termina); si apre da sola con
  Eclipse, STM32CubeIDE o CodeWarrior in primo piano.
- Pagina **Notepad++** pronta (nuovo, apri, salva, chiudi, riapri, trova, sostituisci, cerca nei file, vai alla riga,
  segnalibri, duplica/elimina/sposta righe, commenta, macro: tocco = esegui, pressione lunga = registra/ferma);
  si apre da sola quando Notepad++ è in primo piano.
- Pagine **Word** (grassetto, corsivo, sottolineato, evidenzia, pulisci, copia formato, allineamenti, elenchi,
  Titolo 1/2, Normale, revisioni, commento, salva) ed **Excel** (somma, ordina, filtro, unisci, a capo, contabilità,
  percentuale, decimali, blocca riquadri, tabella, inserisci/elimina righe e colonne, incolla valori, salva); si aprono
  da sole quando Word o Excel sono in primo piano.
- Pagina **PowerPoint** (presentazione dall'inizio o da qui, avanti, indietro, prima, ultima, schermo nero, penna,
  termina, nuova/duplica/nascondi diapositiva, grassetto, corsivo, testo, immagine, sequenza, salva): durante la
  presentazione i comandi passano dal modello a oggetti di PowerPoint, quindi funzionano anche a schermo intero.
- Pagine **Teams** e **Google Meet** (microfono, videocamera, alza la mano, condividi/chat, sottotitoli, accetta o
  rifiuta chiamate, microfono del PC con indicatore). Prima dei tasti l'app porta in primo piano la finestra della
  riunione (Teams) o la scheda di Meet (dal titolo). **Esci** funziona solo con la pressione lunga.
- Pagina **Outlook** pronta (nuova, rispondi, rispondi a tutti, inoltra, invia, elimina, letto/da leggere,
  contrassegna, archivia, sposta, cerca, posta, calendario, contatti, attività, appuntamento, invia/ricevi); si apre
  da sola con il nuovo Outlook o Outlook classico in primo piano.
- Pagine integrate: **Multimedia** (titolo, artista, avanzamento, play/pausa, precedente, successivo, volume
  sincronizzato, muto, microfono), **Stato PC** (CPU, RAM, GPU, disco, grafico, rete, accensione), **Notifiche**
  (toast a comparsa + elenco, tocca per eliminare), **Orologio**.
- Pagina **Claude**: stato della sessione (al lavoro, aspetta te, ha finito) con progetto e ultima richiesta, una riga
  con cosa sta facendo in quel momento, token di oggi e delle ultime 5 ore, contesto, modello, e
  una riga di pulsanti configurabili (Conferma, Interrompi, Modalità, /compact, /clear). Quando Claude aspetta una
  risposta lo schermo si riaccende, compare una notifica e si apre la pagina (disattivabili).
- Swipe tra le pagine, elenco pagine toccando il titolo, barra con stato di USB/WiFi/Bluetooth, campanella e ora.
- 17 temi, scelti dal pannello (Impostazioni) o dal PC: Midnight, Carbon, Ocean, Sunset, Forest, Rose, Nordic, Mono,
  Aurora, Ember, Neon, Amethyst, Slate, Matrix e i chiari Paper, Arctic, Sand.

  ![Temi](docs/themes.png)
- Salvaschermo con orologio grande e brano in riproduzione, luminosità ridotta in attesa.
- Lettere accentate nei testi (font Montserrat Latin-1 generati da `tools/gen_fonts.py`).
- Aggiornamento del firmware dall'app (via USB, WiFi o Bluetooth), con ritorno automatico alla versione precedente
  se la nuova non parte.

**App Windows**
- Editor visuale con anteprima fedele del pannello nel tema scelto; trascina i pulsanti per spostarli.
- **Pagine automatiche**: nel campo «Mostra automaticamente con» vanno nomi di processo (`chrome`, `code`) oppure
  `title:testo` per riconoscere la finestra dal titolo, utile per le app web che hanno il processo del browser
  (es. `title:YouTube Music`); le voci con il titolo hanno la precedenza.
- **Disabilita scheda**: la scheda resta nell'editor con i suoi pulsanti ma non viene inviata al pannello.
- Azioni: combinazioni di tasti (con registrazione), modifica (copia, taglia, incolla, annulla, ripeti, seleziona,
  salva, trova...), avvio programmi (o porta in primo piano se già aperti), URL e URI (`ms-settings:`, `shell:`...),
  cartelle, comandi PowerShell, multimediali, volume, microfono, sistema (blocca, sospendi, spegni, desktop, cattura,
  desktop virtuali, monitor spento...), finestre e schede, **browser** (indietro, avanti, aggiorna, schede,
  zoom, preferiti, cronologia, download, finestra privata; i tasti si adattano a Chrome/Edge o Firefox),
  **Visual Studio Code** (40 comandi; quelli che dipendono dal layout della tastiera passano dalla riga di comando),
  **Visual Studio** (40 comandi, profilo tastiera Generale; quelli che dipendono dal layout passano dalla Finestra
  di comando),
  **Notepad++** (40 comandi con le scorciatoie predefinite),
  **Eclipse** e IDE derivati (44 comandi; le viste senza scorciatoia si aprono con l'Accesso rapido Ctrl+3),
  **Word** ed **Excel** (oltre 40 comandi ciascuno: usano i comandi interni di Office, quindi funzionano con Office in
  qualunque lingua, dove le scorciatoie cambiano),
  **Outlook** (27 comandi con le scorciatoie standard, valide nel nuovo Outlook e in quello classico), testo da digitare, **macro**.
- Icone: oltre 150 glifi di Segoe Fluent Icons con ricerca (o tutto il font), icone reali di programmi e collegamenti,
  immagini.
- Pagine automatiche: ogni pagina può comparire quando un certo programma è in primo piano (es. `photoshop`, `code`).
- Notifiche di Windows inoltrate al pannello (se consentito) e **API locale** per script:
  `http://localhost:47902/notify?title=...&body=...`, `/page?id=...`, `/state?id=...&on=true&sub=...&badge=...`.
  `/sync` forza il reinvio di icone e pagine, `/screenshot` restituisce in PNG quello che mostra il pannello. Anche da riga di comando: `WinPanel.exe --notify "Titolo" "Testo"`.
- Area di notifica, avvio con Windows, importa/esporta configurazione.

## Schermate

### Pannello

Catture reali del display (*Pannello e connessione → Schermata*, o `/screenshot` dall'API locale), con l'app in inglese.

| | |
|---|---|
| ![Scorciatoie](docs/screenshots/panel-office.png) | ![Programmi](docs/screenshots/panel-apps.png) |
| ![Multimedia](docs/screenshots/panel-media.png) | ![Stato PC](docs/screenshots/panel-stats.png) |
| ![Notifiche](docs/screenshots/panel-notif.png) | ![Orologio](docs/screenshots/panel-clock.png) |
| ![Claude](docs/screenshots/panel-claude.png) | ![YouTube Music](docs/screenshots/panel-ytmusic.png) |
| ![Tema Sunset](docs/screenshots/panel-theme-sunset.png) | ![Tema Paper](docs/screenshots/panel-theme-paper.png) |

### Pannello web

| | |
|---|---|
| ![YouTube Music](docs/screenshots/web-youtube-music.png) | ![Impostazioni](docs/screenshots/web-settings.png) |
| ![Multimedia](docs/screenshots/web-media.png) | ![Telefono](docs/screenshots/web-phone-apps.png) |

## Lingua

App, pannello e pannello web sono in italiano e in inglese. In automatico la lingua è l'italiano se Windows è in
italiano, altrimenti l'inglese; si cambia in *Pannello e connessione → Applicazione → Lingua* (serve il riavvio
dell'app, con il pulsante accanto). Il pannello e il pannello web prendono la lingua dell'app. Le pagine pronte
(nomi e pulsanti) si creano nella lingua dell'app: quelle già presenti restano come sono.

## Sicurezza

Il pannello invia al PC solo l'**id** del pulsante toccato: le azioni vere stanno nella configurazione sul PC
(`%APPDATA%\WinPanel\config.json`). Chi si collega al pannello può al massimo «premere» pulsanti già configurati.
Il canale WiFi (TCP 47901) e il Bluetooth non sono cifrati né autenticati: usare una rete fidata.

## Firmware

Requisiti: ESP-IDF 6.1 (come per SvegliaEsp). In PowerShell:

```powershell
. C:\Espressif\tools\Microsoft.v6.1.PowerShell_profile.ps1
```

```powershell
cd firmware; idf.py build
```

```powershell
idf.py -p COM5 flash
```

La prima compilazione richiede più di 10 minuti. La USB-C della scheda (USB-Serial-JTAG) serve sia per programmare sia
per il collegamento con l'app: **chiudere WinPanel sul PC prima di `idf.py flash`**, che altrimenti non trova la porta
libera. I log del firmware vanno sulla UART0 e, con l'app collegata, nella finestra *Log* dell'app.

### Aggiornamento e ripristino dall'app

In *Pannello e connessione → Firmware* l'app usa il firmware compreso nel pacchetto (cartella `firmware` accanto a
`WinPanel.exe`; durante lo sviluppo, se manca, `firmware/build`) e ne mostra la versione:
- **Aggiornamento automatico**: a ogni collegamento via USB o WiFi, se il pannello ha un firmware più vecchio di
  quello compreso nell'app, l'app lo aggiorna da sola (circa 30 s via USB) e avvisa con una notifica di Windows. Via
  Bluetooth si limita ad avvisare. I pannelli con il firmware 1.1.5, che non si aggiorna via OTA, vengono aggiornati
  via USB con esptool mantenendo impostazioni, pagine e icone. Si disattiva in *Pannello e connessione → Applicazione*.
- **Aggiorna (OTA)**: invia il firmware al pannello via USB, WiFi o Bluetooth (via USB circa 50 s) e avvisa se il
  file è della stessa versione o più vecchio. Se la nuova versione non parte, il pannello torna a quella precedente.
- **Ripristino di fabbrica**: cancella impostazioni (anche il WiFi), pagine e icone; il firmware resta.
- **Cancella e ricarica** (via USB): cancella tutta la flash e scrive bootloader, partizioni e firmware con esptool
  (quello compreso nel pacchetto, quello di ESP-IDF o `esptool.exe` nel PATH). Serve per pannelli con un altro firmware o altre partizioni, ad
  esempio SvegliaEsp. L'app libera la porta COM durante l'operazione e poi rimanda pagine e icone.

La versione è unica: `PROJECT_VER` in `firmware/CMakeLists.txt`. L'app la riprende in compilazione (la legge
`WinPanel.csproj`), quindi app e firmware hanno sempre la stessa versione; va incrementata a ogni rilascio.

### Diagnosi dei crash

Il firmware salva un core dump nella partizione `coredump`. Dopo un riavvio inatteso (nel log dell'app compare
«ultimo riavvio: panic») si legge con l'app chiusa:

```powershell
idf.py -p COM10 coredump-info
```

Partizioni (16 MB): due slot app da 3 MB (OTA), `wdcfg` 128 KB per il layout, `wdicons` 2 MB per le icone
(fino a 240 icone, disegnate direttamente dalla flash mappata in memoria), `coredump` 256 KB. Fino a 40 pagine e 600 pulsanti;
le pagine si costruiscono quando si mostrano e il pannello tiene costruite solo le ultime 5 visitate (le altre si
liberano e si ricostruiscono alla visita successiva). Se l'interfaccia resta bloccata il watchdog riavvia il pannello
e salva un core dump; ogni 30 s il pannello scrive nel log dell'app la memoria libera. Memoria (misurata con 16 pagine e 112 icone): circa 74 KB di RAM interna liberi
(minimo 40 KB), 1,6 MB di PSRAM liberi; lo stack del task LVGL è di 12 KB.

## App Windows

Requisiti: .NET 10 SDK, Windows 10 2004 o successivo.

```powershell
cd windows; dotnet build -c Release
```

```powershell
dotnet publish windows/WinPanel/WinPanel.csproj -c Release -r win-x64 --self-contained false -o dist
```

## Pannello web (tablet e telefoni)

Un tablet o un telefono nella stessa rete può fare da pannello, senza installare nulla: la webapp è compresa in
`WinPanel.exe` e mostra le stesse pagine (pulsanti, stato dei programmi, Multimedia, Stato PC, Notifiche, Orologio,
Claude) adattandole allo schermo; in verticale le pagine larghe si ridispongono su meno colonne.

1. In **Pannello e connessione › Pannello web** attiva «Attiva il pannello web nella rete locale». L'app chiede di
   aprire la porta (TCP 47903, solo reti private) nel firewall di Windows: conferma la richiesta di amministratore.
2. Sul tablet scansiona il QR o apri l'indirizzo mostrato: per nome del PC (`http://nomepc:47903/?k=codice`, non cambia se cambia l'IP; se il tablet non lo trova c'è anche nomepc.dominio-della-rete) o per IP.
3. Per averla come app a tutto schermo:
   - **Chrome su Android**: «Installa app» compare solo per i siti sicuri (HTTPS). Apri `chrome://flags`, cerca
     «Insecure origins treated as secure», aggiungi l'indirizzo mostrato dall'app (es. `http://nomepc:47903`), imposta *Enabled* e riavvia Chrome:
     poi dal menu ⋮ scegli «Installa app» (o «Aggiungi a schermata Home» › Installa).
     Chrome può trasformare in app vera (WebAPK) solo i siti raggiungibili da Internet: per un indirizzo della rete
     di casa crea un collegamento che si apre come scheda. Per questo la webapp va a tutto schermo da sola al primo
     tocco (opzione nel menu ☰) e non ripropone l'installazione: il pulsante «Installa app» è nel menu.
   - **iPad / iPhone (Safari)**: Condividi › «Aggiungi alla schermata Home» funziona anche senza HTTPS.

Il codice nell'indirizzo è richiesto per collegarsi e per le icone; il browser lo ricorda. «Nuovo codice» lo cambia e
scollega i dispositivi. Tema, vibrazione, schermo intero e «segui il programma in primo piano» si scelgono per ogni
dispositivo dal menu ☰ della webapp. Il collegamento è HTTP non cifrato: usare una rete fidata. Alcune funzioni del
browser (schermo sempre acceso) sono disponibili solo con HTTPS: impostare lo spegnimento dello schermo del tablet.

## Claude Code

In *Pannello e connessione → Claude Code* il pulsante **Installa integrazione** aggiunge a `~/.claude/settings.json`
(dopo averne salvato una copia in `settings.json.winpanel-backup`):
- hook di tipo `http` verso `http://127.0.0.1:47902/claude` per SessionStart, UserPromptSubmit, PreToolUse,
  PostToolUse, Notification, Stop e SessionEnd: WinPanel risponde con corpo vuoto, quindi gli hook non cambiano il
  comportamento di Claude Code, e se WinPanel è chiuso l'errore non blocca nulla;
- una status line (solo se non ne hai già una) che mostra in Claude Code, nel terminale, modello e contesto.

I token si leggono dai file delle sessioni in `~/.claude/projects`. *Rimuovi* toglie solo le voci di WinPanel.
I pulsanti della pagina inviano tasti alla finestra in primo piano: tieni attivo il terminale con Claude Code.

## Pacchetto da distribuire

```powershell
.\tools\package.ps1 -IncludeEsptool
```

Compila firmware e app e crea `dist\WinPanel-<versione>.zip` con `WinPanel.exe` e la cartella `firmware`
(firmware, bootloader, partizioni, `flash_args`): sul PC di destinazione non servono né il sorgente né ESP-IDF.
Opzioni: `-IncludeEsptool` aggiunge `esptool.exe` (scaricato dalle release di Espressif) per la ricarica da zero,
`-SelfContained` include il runtime .NET, `-SkipFirmwareBuild` usa il firmware già compilato.
Anche una normale compilazione dell'app copia il firmware di `firmware\build` nella cartella `firmware` dell'output.

## Primo avvio

1. Programma il firmware e collega il pannello al PC con il cavo USB-C.
2. Avvia `WinPanel.exe`: trova il pannello da solo (porte COM Espressif, VID 303A) e gli invia pagine e icone.
3. Per usarlo senza cavo: **Pannello e connessione → WiFi del pannello**, inserisci rete e password e premi
   *Invia al pannello*. Da quel momento l'app lo trova anche in rete (scoperta UDP). Il Bluetooth è attivo
   per impostazione predefinita: in modalità *Automatica* l'ordine è USB, WiFi, Bluetooth.
4. Modifica le pagine nell'editor e premi **Salva e invia al pannello**.

Per inoltrare le notifiche di Windows serve il permesso *Accesso alle notifiche* (Impostazioni → Privacy e sicurezza →
Notifiche). Su alcune versioni di Windows la lettura delle notifiche è riservata alle app pacchettizzate: in quel
caso resta disponibile l'API locale.

## Da verificare sull'hardware

Provato sulla scheda: collegamento USB (la porta si apre senza riavviare la scheda), sessione, invio di 34 icone
(circa 2 s) e del layout, notifiche dall'API locale. Ancora da provare: aspetto e tocco sul display (orientamento in
`board.c`, preso da SvegliaEsp), WiFi, Bluetooth (velocità con le icone) e la RAM interna con WiFi e BLE attivi insieme.
