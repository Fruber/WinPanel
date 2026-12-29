/* Protocollo: interpreta i messaggi del PC (vedi docs/PROTOCOL.md) */
#include <string.h>
#include <sys/time.h>
#include "app.h"
#include "ui_int.h"
#include "esp_app_desc.h"
#include "esp_heap_caps.h"
#include "esp_log.h"
#include "esp_system.h"
#include "esp_timer.h"
#include "freertos/FreeRTOS.h"
#include "freertos/task.h"
#include "mbedtls/base64.h"

static const char *TAG = "proto";
static char s_host[TR_COUNT][32];
static uint8_t *s_b64buf;   /* PSRAM, per decodificare i pezzi di icone e firmware */
#define B64BUF_SIZE (36 * 1024)

const char *link_host(void)
{
    for (int i = 0; i < TR_COUNT; i++)
        if (link_active(i) && s_host[i][0]) return s_host[i];
    return "";
}

static const char *jstr(cJSON *o, const char *k, const char *def)
{
    cJSON *v = cJSON_GetObjectItem(o, k);
    return cJSON_IsString(v) ? v->valuestring : def;
}

static double jnum(cJSON *o, const char *k, double def)
{
    cJSON *v = cJSON_GetObjectItem(o, k);
    return cJSON_IsNumber(v) ? v->valuedouble : def;
}

static bool jbool(cJSON *o, const char *k, bool def)
{
    cJSON *v = cJSON_GetObjectItem(o, k);
    return cJSON_IsBool(v) ? cJSON_IsTrue(v) : def;
}

static void ack(tr_id_t tr, const char *op, bool ok, const char *err, const char *id)
{
    cJSON *o = cJSON_CreateObject();
    cJSON_AddStringToObject(o, "t", "ack");
    cJSON_AddStringToObject(o, "op", op);
    cJSON_AddBoolToObject(o, "ok", ok);
    if (err) cJSON_AddStringToObject(o, "err", err);
    if (id) cJSON_AddStringToObject(o, "id", id);
    link_send_json_to(tr, o);
}

/* ---------- cattura dello schermo: l'app chiede "shot", poi scarica i pixel a pezzi con "shot_get" ---------- */

#define SHOT_CHUNK 3072
static lv_draw_buf_t *s_shot;
static char s_shot_b64[SHOT_CHUNK * 4 / 3 + 8];

static void shot_free(void)
{
    if (s_shot) lv_draw_buf_destroy(s_shot);
    s_shot = NULL;
}

static void handle_shot(tr_id_t tr)
{
    if (UI_LOCK()) {
        shot_free();
        s_shot = lv_snapshot_take(lv_screen_active(), LV_COLOR_FORMAT_RGB565);
        UI_UNLOCK();
    }
    cJSON *o = cJSON_CreateObject();
    cJSON_AddStringToObject(o, "t", "ack");
    cJSON_AddStringToObject(o, "op", "shot");
    cJSON_AddBoolToObject(o, "ok", s_shot != NULL);
    if (s_shot) {
        cJSON_AddNumberToObject(o, "w", s_shot->header.w);
        cJSON_AddNumberToObject(o, "h", s_shot->header.h);
        cJSON_AddNumberToObject(o, "stride", s_shot->header.stride);
        cJSON_AddNumberToObject(o, "size", s_shot->header.stride * s_shot->header.h);
        cJSON_AddStringToObject(o, "fmt", "rgb565");
    } else {
        cJSON_AddStringToObject(o, "err", "memory");
    }
    link_send_json_to(tr, o);
}

static void handle_shot_get(tr_id_t tr, size_t off)
{
    cJSON *o = cJSON_CreateObject();
    cJSON_AddStringToObject(o, "t", "ack");
    cJSON_AddStringToObject(o, "op", "shot_get");
    size_t size = s_shot ? s_shot->header.stride * s_shot->header.h : 0;
    if (!s_shot || off >= size) {
        cJSON_AddBoolToObject(o, "ok", false);
        cJSON_AddStringToObject(o, "err", s_shot ? "offset" : "no_shot");
    } else {
        size_t n = size - off < SHOT_CHUNK ? size - off : SHOT_CHUNK;
        size_t out = 0;
        mbedtls_base64_encode((unsigned char *)s_shot_b64, sizeof(s_shot_b64), &out, s_shot->data + off, n);
        s_shot_b64[out] = 0;
        cJSON_AddBoolToObject(o, "ok", true);
        cJSON_AddNumberToObject(o, "off", off);
        cJSON_AddStringToObject(o, "d", s_shot_b64);
        if (off + n >= size) shot_free();   /* ultimo pezzo: si libera la PSRAM */
    }
    link_send_json_to(tr, o);
}

static void send_hello(tr_id_t tr)
{
    cJSON *o = cJSON_CreateObject();
    cJSON_AddStringToObject(o, "t", "hello");
    cJSON_AddStringToObject(o, "fw", esp_app_get_description()->version);
    cJSON_AddNumberToObject(o, "proto", WD_PROTO_VERSION);
    cJSON_AddStringToObject(o, "name", g_set.name);
    cJSON_AddStringToObject(o, "id", store_device_id());
    cJSON_AddStringToObject(o, "via", link_tr_name(tr));
    cJSON_AddStringToObject(o, "cfg_hash", store_cfg_hash());
    cJSON_AddStringToObject(o, "icons_hash", store_icons_hash());
    cJSON_AddNumberToObject(o, "w", 480);
    cJSON_AddNumberToObject(o, "h", 320);
    cJSON_AddStringToObject(o, "theme", g_set.theme);
    cJSON_AddNumberToObject(o, "brightness", g_set.brightness);
    cJSON_AddNumberToObject(o, "dim_after", g_set.dim_after);
    cJSON_AddNumberToObject(o, "dim_level", g_set.dim_level);
    cJSON_AddBoolToObject(o, "ble", g_set.ble);
    cJSON_AddStringToObject(o, "wifi", wifi_tr_state_name(wifi_tr_state()));
    cJSON_AddStringToObject(o, "ssid", g_set.ssid);
    cJSON_AddStringToObject(o, "ip", wifi_tr_ip());
    static const char *RESET[] = {"unknown", "poweron", "ext", "sw", "panic", "int_wdt", "task_wdt", "wdt",
                                  "deepsleep", "brownout", "sdio", "usb", "jtag", "efuse", "pwr_glitch", "cpu_lockup"};
    int rr = esp_reset_reason();
    cJSON_AddStringToObject(o, "reset", rr < (int)(sizeof(RESET) / sizeof(RESET[0])) ? RESET[rr] : "other");
    cJSON_AddNumberToObject(o, "free_internal", heap_caps_get_free_size(MALLOC_CAP_INTERNAL));
    cJSON_AddNumberToObject(o, "min_internal", heap_caps_get_minimum_free_size(MALLOC_CAP_INTERNAL));
    cJSON_AddNumberToObject(o, "free_psram", heap_caps_get_free_size(MALLOC_CAP_SPIRAM));
    link_send_json_to(tr, o);
}

void proto_send_settings(void)
{
    cJSON *o = cJSON_CreateObject();
    cJSON_AddStringToObject(o, "t", "settings");
    cJSON_AddStringToObject(o, "theme", g_set.theme);
    cJSON_AddNumberToObject(o, "brightness", g_set.brightness);
    cJSON_AddNumberToObject(o, "dim_after", g_set.dim_after);
    cJSON_AddNumberToObject(o, "dim_level", g_set.dim_level);
    link_send_json(o);
}

/* applica le impostazioni presenti nell'oggetto; true se qualcosa e' cambiato */
static bool apply_settings(cJSON *o)
{
    bool ch = false;
    const char *th = jstr(o, "theme", NULL);
    if (th && strcmp(th, g_set.theme) != 0) {
        strlcpy(g_set.theme, th, sizeof(g_set.theme));
        ch = true;
    }
    const char *lang = jstr(o, "lang", NULL);
    if (lang && (!strcmp(lang, "it") || !strcmp(lang, "en")) && strcmp(lang, g_set.lang) != 0) {
        strlcpy(g_set.lang, lang, sizeof(g_set.lang));
        ch = true;
    }
    double v;
    if ((v = jnum(o, "brightness", -1)) >= 0) {
        int b = v < 5 ? 5 : v > 100 ? 100 : (int)v;
        if (b != g_set.brightness) { g_set.brightness = b; ch = true; }
    }
    if ((v = jnum(o, "dim_after", -1)) >= 0 && (int)v != g_set.dim_after) { g_set.dim_after = (int)v; ch = true; }
    if ((v = jnum(o, "dim_level", -1)) >= 0 && (int)v != g_set.dim_level) { g_set.dim_level = v > 100 ? 100 : (int)v; ch = true; }
    cJSON *ble = cJSON_GetObjectItem(o, "ble");
    if (cJSON_IsBool(ble) && cJSON_IsTrue(ble) != g_set.ble) { g_set.ble = cJSON_IsTrue(ble); ch = true; }
    const char *name = jstr(o, "name", NULL);
    if (name && name[0] && strcmp(name, g_set.name) != 0) { strlcpy(g_set.name, name, sizeof(g_set.name)); ch = true; }
    return ch;
}

static size_t b64_decode(const char *src, const char **err)
{
    size_t out = 0;
    if (!src || mbedtls_base64_decode(s_b64buf, B64BUF_SIZE, &out, (const unsigned char *)src, strlen(src)) != 0) {
        *err = "base64";
        return 0;
    }
    return out;
}

static void handle_cfg(tr_id_t tr, cJSON *msg)
{
    cJSON *data = cJSON_DetachItemFromObject(msg, "data");
    if (!cJSON_IsObject(data)) {
        cJSON_Delete(data);
        ack(tr, "cfg", false, "no_data", NULL);
        return;
    }
    char *s = cJSON_PrintUnformatted(data);
    bool ok = s && store_cfg_save(s, strlen(s), jstr(msg, "hash", ""));
    if (s) cJSON_free(s);
    /* le impostazioni nel layout valgono come comando "set" */
    if (apply_settings(data)) store_save_settings();
    /* conferma subito: la ricostruzione dell'interfaccia puo' richiedere un po' */
    ack(tr, "cfg", ok, ok ? NULL : "save", NULL);
    if (UI_LOCK()) {
        ui_set_layout(data);   /* ne prende possesso */
        ui_apply_settings();
        UI_UNLOCK();
    } else {
        cJSON_Delete(data);
    }
}

static int s_icons_total, s_icons_done;

void proto_handle(tr_id_t tr, char *line)
{
    cJSON *msg = cJSON_Parse(line);
    if (!msg) {
        ESP_LOGW(TAG, "JSON non valido da %s", link_tr_name(tr));
        return;
    }
    const char *t = jstr(msg, "t", "");

    if (!strcmp(t, "ping")) {
        link_send_to(tr, "{\"t\":\"pong\"}");
        /* diagnosi: memoria libera ogni ~30 s (il PC invia un ping ogni 5 s) */
        static int pings;
        if (++pings % 6 == 0)
            ESP_LOGI("heap", "libera: interna %u KB (min %u), PSRAM %u KB (blocco max %u KB)",
                     (unsigned)(heap_caps_get_free_size(MALLOC_CAP_INTERNAL) / 1024),
                     (unsigned)(heap_caps_get_minimum_free_size(MALLOC_CAP_INTERNAL) / 1024),
                     (unsigned)(heap_caps_get_free_size(MALLOC_CAP_SPIRAM) / 1024),
                     (unsigned)(heap_caps_get_largest_free_block(MALLOC_CAP_SPIRAM) / 1024));
    } else if (!strcmp(t, "hello")) {
        strlcpy(s_host[tr], jstr(msg, "host", "PC"), sizeof(s_host[tr]));
        ESP_LOGI(TAG, "sessione %s da %s", link_tr_name(tr), s_host[tr]);
        send_hello(tr);
        if (UI_LOCK()) { ui_conn_changed(); UI_UNLOCK(); }
    } else if (!strcmp(t, "cfg")) {
        handle_cfg(tr, msg);
    } else if (!strcmp(t, "icons_begin")) {
        s_icons_total = (int)jnum(msg, "count", 0);
        s_icons_done = 0;
        bool ok = false;
        if (UI_LOCK()) {
            /* prima si smettono di usare le icone mappate (store_icon_get -> NULL), poi si ricostruisce
             * l'interfaccia senza: con il lock LVGL non disegna nel frattempo */
            ok = store_icons_begin(jstr(msg, "hash", ""), s_icons_total);
            ui_icons_suspend();
            ui_progress(TR("Ricezione icone...", "Receiving icons..."), 0);
            UI_UNLOCK();
        }
        ack(tr, "icons_begin", ok, ok ? NULL : "begin", NULL);
    } else if (!strcmp(t, "icon")) {
        const char *err = NULL;
        const char *id = jstr(msg, "id", "");
        size_t n = b64_decode(jstr(msg, "d", NULL), &err);
        size_t off = (size_t)jnum(msg, "off", 0), size = (size_t)jnum(msg, "size", 0);
        int64_t t0 = esp_timer_get_time();
        bool ok = !err && store_icon_chunk(id, (int)jnum(msg, "w", 0), (int)jnum(msg, "h", 0), jstr(msg, "fmt", "a8"),
                                           off, size, s_b64buf, n, &err);
        int64_t t1 = esp_timer_get_time();
        if (ok && off + n >= size) {
            s_icons_done++;
            if (UI_LOCK()) {
                ui_progress(TR("Ricezione icone...", "Receiving icons..."), s_icons_total ? s_icons_done * 100 / s_icons_total : 50);
                UI_UNLOCK();
            }
        }
        int64_t t2 = esp_timer_get_time();
        if (t2 - t0 > 1000000)
            ESP_LOGW(TAG, "icona %s lenta: scrittura %d ms, interfaccia %d ms", id, (int)((t1 - t0) / 1000), (int)((t2 - t1) / 1000));
        ack(tr, "icon", ok, err, id);
    } else if (!strcmp(t, "icons_end")) {
        bool ok = store_icons_end();
        ack(tr, "icons_end", ok, ok ? NULL : "end", NULL);
        if (UI_LOCK()) {
            ui_progress(NULL, -1);
            ui_rebuild();
            UI_UNLOCK();
        }
    } else if (!strcmp(t, "state")) {
        cJSON *items = cJSON_GetObjectItem(msg, "items");
        if (cJSON_IsObject(items) && UI_LOCK()) {
            ui_set_state(items);
            UI_UNLOCK();
        }
    } else if (!strcmp(t, "stats")) {
        wd_stats_t s = {0};
        s.cpu = (int)jnum(msg, "cpu", -1);
        s.ram = (int)jnum(msg, "ram", -1);
        s.gpu = (int)jnum(msg, "gpu", -1);
        s.disk = (int)jnum(msg, "disk", -1);
        s.up = jnum(msg, "up", 0);
        s.down = jnum(msg, "down", 0);
        s.ram_used = (int)jnum(msg, "ram_used", 0);
        s.ram_total = (int)jnum(msg, "ram_total", 0);
        s.uptime = (long)jnum(msg, "uptime", 0);
        s.cpu_temp = (int)jnum(msg, "cpu_temp", -1);
        strlcpy(s.host, jstr(msg, "host", ""), sizeof(s.host));
        s.valid = true;
        if (UI_LOCK()) { ui_set_stats(&s); UI_UNLOCK(); }
    } else if (!strcmp(t, "claude")) {
        wd_claude_t c = {0};
        strlcpy(c.state, jstr(msg, "state", "idle"), sizeof(c.state));
        strlcpy(c.project, jstr(msg, "project", ""), sizeof(c.project));
        strlcpy(c.detail, jstr(msg, "detail", ""), sizeof(c.detail));
        strlcpy(c.activity, jstr(msg, "activity", ""), sizeof(c.activity));
        strlcpy(c.model, jstr(msg, "model", ""), sizeof(c.model));
        c.sessions = (int)jnum(msg, "sessions", 0);
        c.five_h = (int)jnum(msg, "five_h", -1);
        c.week = (int)jnum(msg, "week", -1);
        c.five_h_reset = (long)jnum(msg, "five_h_reset", 0);
        c.week_reset = (long)jnum(msg, "week_reset", 0);
        c.tokens_today = (long)jnum(msg, "tokens_today", 0);
        c.tokens_5h = (long)jnum(msg, "tokens_5h", 0);
        c.ctx = (int)jnum(msg, "ctx", -1);
        c.valid = true;
        bool waiting = !strcmp(c.state, "waiting") && strcmp(g_claude.state, "waiting") != 0;
        if (UI_LOCK()) {
            g_claude = c;
            page_claude_update(&c);
            if (waiting) ui_wake();   /* Claude aspetta una risposta: si riaccende lo schermo */
            UI_UNLOCK();
        }
    } else if (!strcmp(t, "time")) {
        clock_set((long long)jnum(msg, "epoch", 0), (int)jnum(msg, "tz", 0));
    } else if (!strcmp(t, "media")) {
        wd_media_t m = {0};
        strlcpy(m.title, jstr(msg, "title", ""), sizeof(m.title));
        strlcpy(m.artist, jstr(msg, "artist", ""), sizeof(m.artist));
        strlcpy(m.album, jstr(msg, "album", ""), sizeof(m.album));
        strlcpy(m.app, jstr(msg, "app", ""), sizeof(m.app));
        m.playing = jbool(msg, "playing", false);
        m.pos = (int)jnum(msg, "pos", 0);
        m.dur = (int)jnum(msg, "dur", 0);
        m.valid = m.title[0] || m.app[0];
        if (UI_LOCK()) { ui_set_media(&m); UI_UNLOCK(); }
    } else if (!strcmp(t, "volume")) {
        wd_volume_t v = {.volume = (int)jnum(msg, "v", 0), .mute = jbool(msg, "mute", false),
                         .mic_mute = jbool(msg, "mic_mute", false), .valid = true};
        if (UI_LOCK()) { ui_set_volume(&v); UI_UNLOCK(); }
    } else if (!strcmp(t, "notify")) {
        if (UI_LOCK()) {
            ui_notify(jstr(msg, "id", ""), jstr(msg, "app", ""), jstr(msg, "title", ""), jstr(msg, "body", ""),
                      (long)jnum(msg, "ts", 0));
            UI_UNLOCK();
        }
    } else if (!strcmp(t, "notify_clear")) {
        if (UI_LOCK()) { ui_notify_clear(jstr(msg, "id", NULL)); UI_UNLOCK(); }
    } else if (!strcmp(t, "page")) {
        if (UI_LOCK()) { ui_show_page(jstr(msg, "id", "")); UI_UNLOCK(); }
    } else if (!strcmp(t, "set")) {
        bool old_ble = g_set.ble;
        char old_name[24];
        strlcpy(old_name, g_set.name, sizeof(old_name));
        if (apply_settings(msg)) {
            store_save_settings();
            if (UI_LOCK()) { ui_apply_settings(); UI_UNLOCK(); }
        }
        ack(tr, "set", true, NULL, NULL);
        if (old_ble != g_set.ble || strcmp(old_name, g_set.name) != 0) {
            /* Bluetooth e nome si applicano al riavvio */
            vTaskDelay(pdMS_TO_TICKS(300));
            esp_restart();
        }
    } else if (!strcmp(t, "shot")) {
        handle_shot(tr);
    } else if (!strcmp(t, "shot_get")) {
        handle_shot_get(tr, (size_t)jnum(msg, "off", 0));
    } else if (!strcmp(t, "wifi")) {
        wifi_tr_set_credentials(jstr(msg, "ssid", ""), jstr(msg, "pass", ""));
        ack(tr, "wifi", true, NULL, NULL);
    } else if (!strcmp(t, "ota_begin")) {
        const char *err = NULL;
        bool ok = ota_begin((size_t)jnum(msg, "size", 0), &err);
        if (ok && UI_LOCK()) { ui_progress(TR("Aggiornamento firmware...", "Updating firmware..."), 0); UI_UNLOCK(); }
        ack(tr, "ota_begin", ok, err, NULL);
    } else if (!strcmp(t, "ota")) {
        const char *err = NULL;
        size_t n = b64_decode(jstr(msg, "d", NULL), &err);
        size_t off = (size_t)jnum(msg, "off", 0);
        bool ok = !err && ota_write(off, s_b64buf, n, &err);
        int total = (int)jnum(msg, "size", 0);
        if (ok && total > 0 && UI_LOCK()) {
            ui_progress(TR("Aggiornamento firmware...", "Updating firmware..."), (int)((off + n) * 100 / total));
            UI_UNLOCK();
        }
        ack(tr, "ota", ok, err, NULL);
        if (!ok && UI_LOCK()) { ui_progress(NULL, -1); UI_UNLOCK(); }
    } else if (!strcmp(t, "ota_end")) {
        const char *err = NULL;
        bool ok = ota_end(&err);
        ack(tr, "ota_end", ok, err, NULL);
        if (UI_LOCK()) {
            ui_progress(ok ? TR("Riavvio...", "Restarting...") : NULL, ok ? 100 : -1);
            UI_UNLOCK();
        }
        if (ok) {
            vTaskDelay(pdMS_TO_TICKS(500));
            esp_restart();
        }
    } else if (!strcmp(t, "factory_reset")) {
        ack(tr, "factory_reset", true, NULL, NULL);
        vTaskDelay(pdMS_TO_TICKS(300));   /* il tempo di inviare la conferma */
        if (UI_LOCK()) {
            ui_progress(TR("Ripristino di fabbrica...", "Factory reset..."), 50);
            store_factory_reset();
            esp_restart();   /* con il lock ancora preso: LVGL non deve disegnare le icone smappate */
        }
        esp_restart();
    } else if (!strcmp(t, "reboot")) {
        vTaskDelay(pdMS_TO_TICKS(200));
        esp_restart();
    } else if (!strcmp(t, "get_net")) {
        wifi_tr_report();
    } else {
        ESP_LOGW(TAG, "messaggio sconosciuto: %s", t);
    }
    cJSON_Delete(msg);
}

/* ---------------- ora ---------------- */

static int s_tz;
static bool s_clock_ok;

void clock_set(long long epoch, int tz_offset)
{
    if (epoch <= 0) return;
    struct timeval tv = {.tv_sec = (time_t)epoch};
    settimeofday(&tv, NULL);
    s_tz = tz_offset;
    s_clock_ok = true;
}

bool clock_valid(void) { return s_clock_ok; }

bool clock_local_at(long ts, struct tm *out)
{
    time_t t = (time_t)ts + s_tz;
    gmtime_r(&t, out);
    return true;
}

bool clock_local(struct tm *out)
{
    if (!s_clock_ok) return false;
    time_t t = time(NULL) + s_tz;
    gmtime_r(&t, out);
    return true;
}

/* cJSON in PSRAM */
static void *psram_malloc(size_t n)
{
    void *p = heap_caps_malloc(n, MALLOC_CAP_SPIRAM | MALLOC_CAP_8BIT);
    return p ? p : malloc(n);
}

void proto_init(void)
{
    cJSON_Hooks hooks = {.malloc_fn = psram_malloc, .free_fn = free};
    cJSON_InitHooks(&hooks);
    s_b64buf = heap_caps_malloc(B64BUF_SIZE, MALLOC_CAP_SPIRAM | MALLOC_CAP_8BIT);
}
