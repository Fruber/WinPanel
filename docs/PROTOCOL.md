# Protocollo WinPanel (v1)

Lo stesso protocollo vale per i tre canali:

| Canale | Trasporto | Chi apre |
|---|---|---|
| USB | USB-Serial-JTAG dell'ESP32-S3 (porta COM, VID `303A`), 115200 nominali | PC |
| WiFi | TCP porta **47901**; scoperta con UDP broadcast su porta **47900** | PC (client) |
| Bluetooth | BLE GATT, servizio Nordic UART (`6E400001-B5A3-F393-E0A9-E50E24DCCA9E`): RX `...0002` (write, PC→pannello), TX `...0003` (notify, pannello→PC) | PC (central) |

## Formato

Testo UTF-8, **un oggetto JSON per riga**, terminato da `\n`. Le righe che non iniziano con `{` vanno ignorate
(sulla USB possono comparire i messaggi del bootloader). Lunghezza massima di una riga: 48 KB.
Il campo `t` indica il tipo di messaggio.

Scoperta WiFi: il PC invia in broadcast UDP `WINPANEL?` sulla porta 47900, il pannello risponde con
`{"t":"here","name":"WinPanel-AB12","ip":"192.168.1.50","port":47901,"id":"aabbccddeeff","fw":"1.0.0"}`.

## Il pannello non esegue niente sul PC

Il pannello invia solo l'**id** del pulsante premuto. L'azione associata (avvio programma, scorciatoia, comando...)
e' nella configurazione salvata sul PC: chi si collega al pannello non puo' far eseguire al PC azioni diverse da
quelle configurate. Le azioni "locali" (cambio pagina, luminosita', tema) sono gestite dal pannello.

## PC → pannello

| `t` | Campi | Significato |
|---|---|---|
| `hello` | `app`, `ver` | apertura sessione; il pannello risponde `hello` |
| `ping` | | il pannello risponde `pong` (keepalive, ogni 5 s) |
| `cfg` | `hash`, `data` (layout, vedi sotto) | nuova configurazione; risposta `ack` `op:"cfg"` |
| `icons_begin` | `hash`, `count` | inizio invio icone (cancella le precedenti) |
| `icon` | `id`, `w`, `h`, `fmt` (`a8` o `rgb565a8`), `off`, `size`, `d` (base64) | un pezzo di icona; risposta `ack` `op:"icon"` |
| `icons_end` | | fine invio; il pannello ricarica le icone |
| `state` | `items`: `{ "<id pulsante>": {"on":bool,"label":str,"sub":str,"badge":str} }` | stato dinamico dei pulsanti (programma in esecuzione, muto, contatori) |
| `stats` | `cpu`,`ram`,`gpu`,`disk` (%), `up`,`down` (byte/s), `ram_used`,`ram_total` (MB), `uptime` (s), `host` | dati per la pagina Stato |
| `time` | `epoch` (UTC), `tz` (offset in secondi) | ora per l'orologio |
| `media` | `title`,`artist`,`album`,`app`,`playing`,`pos`,`dur`,`art` | brano in riproduzione (`art`: id della copertina, usato dal pannello web) |
| `volume` | `v` (0-100), `mute`, `mic_mute` | volume di sistema |
| `notify` | `id`,`app`,`title`,`body`,`ts` | nuova notifica (toast + elenco) |
| `claude` | `state` (`idle`,`working`,`waiting`,`done`), `project`, `detail`, `sessions`, `model`, `five_h`, `five_h_reset`, `week`, `week_reset` (%, epoch UTC; -1 = sconosciuto), `tokens_today`, `tokens_5h`, `ctx` | stato di Claude Code per la pagina `claude` |
| `notify_clear` | `id` (assente = tutte) | rimozione notifiche |
| `page` | `id` | mostra una pagina (es. cambio automatico per programma in primo piano) |
| `set` | `theme`,`brightness`,`dim_after`,`dim_level`,`lang` (`it`/`en`),`ble`,`name` | impostazioni del pannello (inviate anche a ogni collegamento) |
| `wifi` | `ssid`,`pass` | credenziali WiFi (vuote = WiFi spento) |
| `reboot` | | riavvio |
| `shot` | | cattura dello schermo; risposta `ack` `op:"shot"` con `w`,`h`,`stride`,`size`,`fmt:"rgb565"` |
| `shot_get` | `off` | pezzo della cattura (3072 byte); risposta `ack` `op:"shot_get"` con `off` e `d` (base64). Dopo l'ultimo pezzo il pannello libera la memoria |

## Pannello → PC

| `t` | Campi | Significato |
|---|---|---|
| `hello` | `fw`,`proto`,`name`,`id`,`via`,`cfg_hash`,`icons_hash`,`w`,`h`,`theme`,`brightness` | risposta a `hello` |
| `pong` | | |
| `ack` | `op`, `ok`, `err`, `id` | conferma |
| `press` | `id`, `page`, `long` | pulsante premuto (long = pressione prolungata) |
| `cmd` | `cmd`, `v` | comandi delle pagine integrate: `media.playpause`, `media.next`, `media.prev`, `volume.set` (v), `volume.mute`, `mic.mute` |
| `notify_dismiss` | `id` (assente = tutte) | notifica eliminata dal pannello |
| `settings` | `theme`,`brightness`,`dim_after`,`dim_level` | impostazioni cambiate dal pannello |
| `net` | `wifi` (`off`,`connecting`,`connected`,`failed`), `ssid`, `ip`, `rssi` | stato della rete |
| `log` | `m` | riga di log del firmware |

## Layout (`cfg.data`)

```json
{
  "theme": "midnight", "brightness": 80, "dim_after": 120, "dim_level": 10, "lang": "it",
  "pages": [
    { "id": "p1", "name": "Home", "type": "grid", "cols": 5, "rows": 3,
      "buttons": [
        { "id": "b1", "pos": 0, "w": 1, "h": 1, "label": "Copia", "icon": "copy",
          "color": "#2563EB", "local": "" }
      ] },
    { "id": "media", "name": "Media", "type": "media" },
    { "id": "stats", "name": "Stato", "type": "stats" },
    { "id": "notif", "name": "Notifiche", "type": "notifications" },
    { "id": "claude", "name": "Claude Code", "type": "claude", "cols": 5, "buttons": [ ... ] }
  ]
}
```

- La pagina `claude` mostra stato e limiti in alto e una riga di `cols` pulsanti in basso (stesso formato di `grid`).
- `pos` = indice della cella (riga * cols + colonna), `w`/`h` = celle occupate.
- `color` vuoto = colore del tema.
- `local`: azione eseguita sul pannello invece di inviare `press`: `page:<id>`, `page_next`, `page_prev`,
  `brightness_up`, `brightness_down`, `theme_next`, `settings`.

## Icone

Le icone sono generate dal PC (glifi Segoe Fluent Icons, icone degli eseguibili, immagini) e salvate nella
flash del pannello. Formati: `a8` (solo trasparenza, colorata dal tema) e `rgb565a8` (RGB565 little-endian
seguito dal piano alfa A8, formato LVGL). Ogni icona viaggia in pezzi `icon` con `off`/`size` (byte totali);
il PC aspetta l'`ack` di ogni pezzo prima del successivo. Se `icons_hash` del pannello coincide con quello
del PC, le icone non vengono reinviate.
