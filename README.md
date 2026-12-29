# WinPanel

**English** · [Italiano](README.it.md)

A programmable touch control panel for Windows, built on the **WT32-SC01-PLUS** board (ESP32-S3, 480×320 display,
capacitive touch), and usable from any **tablet or phone** through the web panel included in the app.
Pages of buttons with app launchers and shortcuts, program status, media controls, PC statistics, notifications,
a clock, a Claude Code status page and 17 themes. Works over **USB**, **WiFi** and **Bluetooth LE**.
User interface in **English and Italian**.

![The WinPanel editor](docs/screenshots/app-editor.png)

| Panel | Tablet (web panel) |
|---|---|
| ![The panel: Shortcuts page](docs/screenshots/panel-office.png) | ![YouTube Music page with the song playing](docs/screenshots/web-youtube-music.png) |

<!-- -->

| Phone (web panel) | Panel: Media |
|---|---|
| ![Apps page on a phone](docs/screenshots/web-phone-apps.png) | ![The panel: Media page](docs/screenshots/panel-media.png) |

The project has two parts:

| Folder | What | Technology |
|---|---|---|
| `firmware/` | panel firmware | ESP-IDF 6.1, LVGL 9, NimBLE |
| `windows/` | Windows app: editor, tray agent, web panel | .NET 10, WPF |
| `docs/PROTOCOL.md` | PC ↔ panel protocol | line-delimited JSON |

## Contents

- [Features](#features)
- [Screenshots](#screenshots)
- [Getting started](#getting-started)
- [Web panel (tablets and phones)](#web-panel-tablets-and-phones)
- [Language](#language)
- [Claude Code](#claude-code)
- [Local API](#local-api)
- [Security](#security)
- [Building the firmware](#building-the-firmware)
- [Building the Windows app](#building-the-windows-app)
- [Distribution package](#distribution-package)

## Features

### Panel

- Configurable button pages: grids from 1×1 to 8×6, buttons spanning several cells, color or monochrome icons,
  a color per button, a status indicator (program open, muted...) and badges.
- Short press and **long press** with different actions.
- Swipe between pages, a page list from the title, a top bar with USB/WiFi/Bluetooth status, bell and clock.
- Screen saver with a big clock and the song playing; dimmed backlight when idle.
- Up to 40 pages and 600 buttons; pages are built when shown and only the last 5 visited are kept in memory.
- Firmware update from the app over USB, WiFi or Bluetooth, with automatic rollback if the new version does not start.

### Ready-made pages

Each one opens by itself when its program is in the foreground (see *Automatic pages* below).

| Page | Commands |
|---|---|
| **Shortcuts** | copy, cut, paste, undo, redo, select all, save, search, clipboard history, emoji, desktop, snip, task view, explorer, lock |
| **Apps** | launchers that bring the window to the front if the program is already open; the dot shows which ones are running |
| **File Explorer** | back, forward, up, refresh, address bar, search, new folder, rename, delete, properties, copy path, hidden files, tabs, preview, details, open a terminal or VS Code in the folder |
| **Terminal** | tabs, panes, copy/paste, interrupt, clear, repeat the last command, search, zoom (Windows Terminal, PowerShell, cmd) |
| **Browser** | back, forward, refresh, tabs, zoom, bookmarks, history, downloads, private window, developer tools (Chrome, Edge, Firefox, Brave, Opera, Vivaldi) |
| **VS Code** | command palette, open file, save, explorer, search, Git, terminal, format, comment, rename, go to definition, step-by-step debugging |
| **Visual Studio** | build, rebuild, start with/without debugging, restart, stop, step over/into/out, breakpoint, run to cursor, hot reload, comment, format, rename, definition, references |
| **Eclipse** | save, open resource, quick access, search, format, comment, quick fix, rename, declaration, breakpoint, build, debug, run, step, resume, terminate (also STM32CubeIDE, CodeWarrior) |
| **Notepad++** | new, open, save, close, find, replace, find in files, go to line, bookmarks, duplicate/delete/move lines, comment, macros |
| **Word**, **Excel** | formatting, alignment, lists, styles, track changes, comments; sum, sort, filter, merge, wrap, number formats, freeze panes, table, insert/delete rows and columns, paste values. They use Office's internal commands, so they work with Office in any language |
| **PowerPoint** | start the slide show from the beginning or the current slide, next, previous, first, last, black screen, pen, end, new/duplicate/hide slide, formatting; during the show commands go through PowerPoint's object model, so they work full screen too |
| **Outlook** | new, reply, reply all, forward, send, delete, read/unread, flag, archive, move, search, mail, calendar, contacts, tasks, appointment, send/receive (new and classic Outlook) |
| **Teams**, **Google Meet** | microphone, camera, raise hand, share/chat, captions, accept or decline calls, PC microphone with indicator; the meeting window or Meet tab is brought to the front first. *Leave* works only with a long press |
| **YouTube Music**, **VLC** | open the app, previous/next, play/pause, volume (Windows media controls, they work with the window in the background); VLC: stop, 10 s and 1 min jumps, speed, subtitles, audio track, snapshot |
| **Audio** | media keys, volume, mute, microphone |

Built-in pages: **Media** (title, artist, cover art, progress, play/pause, previous, next, synchronized volume, mute,
microphone), **PC Status** (CPU, RAM, GPU, disk, CPU/RAM chart, network, uptime), **Notifications** (pop-up toasts
and a list; tap to dismiss), **Clock**, and **Claude** (see [Claude Code](#claude-code)).

### Windows app

- Visual editor with a faithful preview of the panel in the chosen theme; drag buttons to move or swap them.
- **Automatic pages**: in *Show automatically with* enter process names (`chrome`, `code`) or `title:text` to
  recognize a window by its title, useful for web apps that run in the browser process (e.g. `title:YouTube Music`);
  title entries take precedence. The automatic page switch can be turned off with the icon next to the title.
- **Disable page**: the page stays in the editor with its buttons but is not sent to the panel.
- Actions: key combinations (with recording), editing commands, launching programs (or bringing them to the front if
  already open; open programs are recognized by their windows, including File Explorer, Store apps, the Command
  Prompt inside Windows Terminal and browser web apps), URLs and URIs (`ms-settings:`, `shell:`...), folders,
  PowerShell commands, media, volume, microphone, system (lock, sleep, shut down, show desktop, snip, virtual
  desktops, monitor off...), windows and tabs, browser, VS Code, Visual Studio, Notepad++, Eclipse, Word, Excel,
  PowerPoint, Outlook, File Explorer, Terminal, VLC, Teams and Meet commands, text to type, and **macros**.
- Icons: over 150 Segoe Fluent Icons glyphs with search in both languages (or the whole font), real icons of
  programs and shortcuts, images.
- **Panel screenshot**: *Panel and connection → Screenshot* saves a PNG of what the panel is showing.
- Windows notifications forwarded to the panel (if allowed), tray icon, start with Windows, import/export of the
  configuration, automatic panel firmware update.

## Screenshots

### Panel

Real captures of the WT32-SC01-PLUS display (*Panel and connection → Screenshot*, or `/screenshot` from the local API).

| | |
|---|---|
| ![Shortcuts](docs/screenshots/panel-office.png) **Shortcuts** | ![Apps](docs/screenshots/panel-apps.png) **Apps**: the dot marks open programs |
| ![Media](docs/screenshots/panel-media.png) **Media** with synchronized volume | ![PC Status](docs/screenshots/panel-stats.png) **PC Status** |
| ![Notifications](docs/screenshots/panel-notif.png) **Notifications** | ![Clock](docs/screenshots/panel-clock.png) **Clock** |
| ![Claude](docs/screenshots/panel-claude.png) **Claude** | ![YouTube Music](docs/screenshots/panel-ytmusic.png) **YouTube Music** |
| ![VS Code](docs/screenshots/panel-vscode.png) **VS Code** (6×3 grid) | ![File Explorer](docs/screenshots/panel-explorer.png) **File Explorer** |
| ![Sunset theme](docs/screenshots/panel-theme-sunset.png) **Sunset** theme | ![Paper theme](docs/screenshots/panel-theme-paper.png) **Paper** theme |

### Web panel

| | |
|---|---|
| ![Shortcuts page](docs/screenshots/web-shortcuts.png) **Shortcuts** | ![Apps page](docs/screenshots/web-apps.png) **Apps**: the dot marks open programs |
| ![Media page](docs/screenshots/web-media.png) **Media** with cover art | ![PC Status page](docs/screenshots/web-stats.png) **PC Status** |
| ![Claude page](docs/screenshots/web-claude.png) **Claude**: session status and activity | ![Clock page](docs/screenshots/web-clock.png) **Clock** |
| ![Page list](docs/screenshots/web-page-picker.png) **Page list**: tap the page name | ![Settings](docs/screenshots/web-settings.png) **Settings**: themes and device options |
| ![Sunset theme](docs/screenshots/web-theme-sunset.png) **Sunset** theme | ![Paper theme](docs/screenshots/web-theme-paper.png) **Paper** theme |

Themes: Midnight, Carbon, Ocean, Sunset, Forest, Rose, Nordic, Mono, Aurora, Ember, Neon, Amethyst, Slate, Matrix and
the light Paper, Arctic and Sand. The panel and the web panel use the same themes; each web device can also pick
its own.

<img src="docs/screenshots/web-phone-media.png" alt="Media page on a phone" width="260">

## Getting started

1. Flash the firmware (see [Building the firmware](#building-the-firmware)) and connect the panel to the PC with the
   USB-C cable.
2. Start `WinPanel.exe`: it finds the panel by itself (Espressif COM ports, VID 303A) and sends it pages and icons.
   If the panel firmware is older than the one included in the app, the app updates it automatically.
3. To use it without the cable: **Panel and connection → Panel WiFi**, enter network and password and press
   *Send to panel*. From then on the app also finds it on the network (UDP discovery). Bluetooth is on by default; in
   *Automatic* mode the order is USB, WiFi, Bluetooth.
4. Edit the pages in the editor and press **Save and send to panel**.

Forwarding Windows notifications requires the *Notification access* permission (Settings → Privacy & security →
Notifications). On some Windows versions reading notifications is reserved to packaged apps: the local API is still
available.

## Web panel (tablets and phones)

A tablet or phone on the same network can act as a panel, with nothing to install: the web app is embedded in
`WinPanel.exe` and shows the same pages (buttons, program status, Media, PC Status, Notifications, Clock, Claude),
adapted to the screen; in portrait, wide pages reflow onto fewer columns.

1. In **Panel and connection → Web panel** tick *Enable the web panel on the local network*. The app asks to open
   the port (TCP 47903, private networks only) in Windows Firewall: confirm the administrator request.
2. On the tablet scan the QR code or open the address shown, by PC name (`http://pcname:47903/?k=code`, which does
   not change when the IP does; if the device cannot resolve it there is also `pcname.network-domain`) or by IP.
3. To use it as a full-screen app:
   - **Chrome on Android**: *Install app* is offered only for secure (HTTPS) sites. Open `chrome://flags`, search for
     *Insecure origins treated as secure*, add the address shown by the app (e.g. `http://pcname:47903`), set it to
     *Enabled* and restart Chrome; then choose *Install app* from the ⋮ menu. Chrome can turn into a real app only
     sites reachable from the Internet, so for a home-network address it creates a shortcut that opens as a tab: for
     this reason the web app goes full screen by itself on the first touch, does not keep asking to be installed
     (*Install app* is in its menu), and has full-screen and automatic page switch icons in the top bar.
   - **iPad / iPhone (Safari)**: Share → *Add to Home Screen* works without HTTPS.

The page list opens by tapping the page name; the ☰ menu holds the theme grid (*Same as PC* or a theme for this
device only), vibration, automatic full screen and the screen saver. The access code in the address is required to
connect and to load icons; the browser remembers it. *New code* changes it and disconnects all devices. Choosing a
page in the editor shows it on the web panel too. The connection is unencrypted HTTP: use a trusted network. Some
browser features (keeping the screen on) need HTTPS: set the tablet's screen timeout instead.

## Language

The app, the panel and the web panel are in English and Italian. By default the language is Italian if Windows is
in Italian, English otherwise; change it in **Panel and connection → Application → Language** (the app restarts
with the button next to it). The panel and the web panel follow the app's language. Ready-made pages (names and
buttons) are created in the app's language; existing pages keep their names.

## Claude Code

In **Panel and connection → Claude Code**, *Install integration* adds to `~/.claude/settings.json` (after saving a
copy in `settings.json.winpanel-backup`):
- `http` hooks to `http://127.0.0.1:47902/claude` for SessionStart, UserPromptSubmit, PreToolUse, PostToolUse,
  Notification, Stop and SessionEnd. WinPanel answers with an empty body, so the hooks do not change Claude Code's
  behavior, and if WinPanel is closed the error blocks nothing;
- a status line (only if you do not already have one) showing model and context in Claude Code's terminal.

The **Claude** page shows the session state (working, waiting for you, done) with project and last request, what it
is doing right now, tokens used today and in the last 5 hours, context and model, plus a row of configurable buttons
(Confirm, Interrupt, Mode, /compact, /clear). When Claude waits for an answer the screen wakes up, a notification
appears and the page opens (both can be turned off). Tokens are read from the session files in `~/.claude/projects`.
The page buttons send keys to the foreground window: keep the terminal with Claude Code active. *Remove* takes out
only WinPanel's entries.

## Local API

For scripts and other programs, on `http://localhost:47902/`:

| Endpoint | Effect |
|---|---|
| `/notify?title=...&body=...&app=...` | shows a notification (also `POST` JSON `{app, title, body}`) |
| `/page?id=...` | shows a page |
| `/state?id=...&on=true&sub=...&badge=...&label=...` | sets a button's indicator, subtitle, badge or label |
| `/sync` | sends icons and pages again |
| `/screenshot` | returns a PNG of what the panel is showing |

From the command line: `WinPanel.exe --notify "Title" "Text"`.

## Security

The panel sends the PC only the **id** of the button touched: the real actions live in the configuration on the PC
(`%APPDATA%\WinPanel\config.json`). Whoever connects to the panel can at most "press" buttons already configured.
The WiFi channel (TCP 47901) and Bluetooth are neither encrypted nor authenticated, and the web panel uses plain HTTP
with an access code: use a trusted network.

## Building the firmware

Requirements: ESP-IDF 6.1. In PowerShell:

```powershell
. C:\Espressif\tools\Microsoft.v6.1.PowerShell_profile.ps1
```

```powershell
cd firmware; idf.py build
```

```powershell
idf.py -p COM5 flash
```

The first build takes more than 10 minutes. The board's USB-C (USB-Serial-JTAG) is used both for flashing and for
the connection with the app: **close WinPanel before `idf.py flash`**, otherwise the port is busy. Firmware logs go to
UART0 and, with the app connected, to the app's *Log* window.

**Version**: there is a single version number, `PROJECT_VER` in `firmware/CMakeLists.txt`. The app takes it at build
time (`WinPanel.csproj` reads it), so app and firmware always have the same version; bump it for every release.

### Update and recovery from the app

In **Panel and connection → Firmware** the app uses the firmware included in the package (the `firmware` folder next
to `WinPanel.exe`; during development, `firmware/build`) and shows its version:
- **Automatic update**: on every USB or WiFi connection, if the panel has an older firmware than the one included,
  the app updates it (about 30 s over USB) and shows a Windows notification. Over Bluetooth it only notifies. Panels
  with firmware 1.1.5, which cannot update over the air, are updated over USB with esptool, keeping settings, pages
  and icons. It can be turned off in *Panel and connection → Application*.
- **Update (OTA)**: sends the firmware over USB, WiFi or Bluetooth and warns if the file is the same version or
  older. If the new version does not start, the panel goes back to the previous one.
- **Factory reset**: erases settings (WiFi included), pages and icons; the firmware stays.
- **Erase and flash** (over USB): erases the whole flash and writes bootloader, partitions and firmware with esptool
  (the one included in the package, ESP-IDF's, or `esptool.exe` in the PATH). For panels with another firmware or
  other partitions. The app frees the COM port during the operation and then sends pages and icons again.

### Crash diagnosis

The firmware saves a core dump in the `coredump` partition. After an unexpected restart (the app's log shows
"last restart: panic") read it with the app closed and the matching build:

```powershell
idf.py -p COM10 coredump-info
```

Partitions (16 MB): two 3 MB app slots (OTA), `wdcfg` 128 KB for the layout, `wdicons` 2 MB for icons (drawn
directly from memory-mapped flash), `coredump` 256 KB. If the UI hangs the watchdog restarts the panel and saves a
core dump; every 30 s the panel writes its free memory to the app's log.

## Building the Windows app

Requirements: .NET 10 SDK, Windows 10 2004 or later.

```powershell
cd windows; dotnet build -c Release
```

A build of the app also copies the firmware from `firmware\build` into the output's `firmware` folder.

## Distribution package

```powershell
.\tools\package.ps1 -IncludeEsptool
```

Builds firmware and app and creates `dist\WinPanel-<app version>.zip` with `WinPanel.exe` and the `firmware` folder
(firmware, bootloader, partitions, `flash_args`): the target PC needs neither the sources nor ESP-IDF, only the
.NET 10 Desktop runtime. Options: `-IncludeEsptool` adds `esptool.exe` (downloaded from Espressif's releases) for full
reflashing, `-SelfContained` includes the .NET runtime, `-SkipFirmwareBuild` uses the firmware already built. The
version is the firmware's `PROJECT_VER`, shared by app and firmware.
