/* Memoria permanente:
 *  - impostazioni in NVS (namespace "wd")
 *  - layout JSON nella partizione "wdcfg": intestazione {magic, lunghezza, crc, hash} + testo
 *  - icone nella partizione "wdicons": intestazione e indice nei primi 16 KB, poi i dati; la partizione e'
 *    mappata in memoria e LVGL disegna le icone direttamente dalla flash
 *  - aggiornamento firmware (OTA) */
#include <string.h>
#include "app.h"
#include "esp_crc.h"
#include "esp_heap_caps.h"
#include "esp_log.h"
#include "esp_mac.h"
#include "esp_ota_ops.h"
#include "esp_partition.h"
#include "nvs.h"
#include "nvs_flash.h"

static const char *TAG = "store";

wd_settings_t g_set;
static char s_dev_id[13];

/* ---------------- impostazioni ---------------- */

static void get_str(nvs_handle_t h, const char *key, char *dst, size_t n, const char *def)
{
    size_t len = n;
    if (nvs_get_str(h, key, dst, &len) != ESP_OK) strlcpy(dst, def, n);
}

static void load_settings(void)
{
    uint8_t mac[6];
    esp_read_mac(mac, ESP_MAC_WIFI_STA);
    snprintf(s_dev_id, sizeof(s_dev_id), "%02x%02x%02x%02x%02x%02x", mac[0], mac[1], mac[2], mac[3], mac[4], mac[5]);
    char defname[24];
    snprintf(defname, sizeof(defname), "WinPanel-%02X%02X", mac[4], mac[5]);

    g_set.brightness = 80;
    g_set.dim_after = 120;
    g_set.dim_level = 10;
    g_set.ble = true;
    nvs_handle_t h;
    if (nvs_open("wd", NVS_READONLY, &h) == ESP_OK) {
        get_str(h, "theme", g_set.theme, sizeof(g_set.theme), "midnight");
        get_str(h, "lang", g_set.lang, sizeof(g_set.lang), "en");
        get_str(h, "name", g_set.name, sizeof(g_set.name), defname);
        get_str(h, "ssid", g_set.ssid, sizeof(g_set.ssid), "");
        get_str(h, "pass", g_set.pass, sizeof(g_set.pass), "");
        nvs_get_u8(h, "bright", &g_set.brightness);
        nvs_get_u16(h, "dim_after", &g_set.dim_after);
        nvs_get_u8(h, "dim_level", &g_set.dim_level);
        uint8_t b;
        if (nvs_get_u8(h, "ble", &b) == ESP_OK) g_set.ble = b;
        nvs_close(h);
    } else {
        strlcpy(g_set.theme, "midnight", sizeof(g_set.theme));
        strlcpy(g_set.lang, "en", sizeof(g_set.lang));
        strlcpy(g_set.name, defname, sizeof(g_set.name));
    }
    /* il progetto si chiamava WinDisplay: il nome predefinito salvato si aggiorna */
    if (strncmp(g_set.name, "WinDisplay-", 11) == 0) {
        char tail[14];
        strlcpy(tail, g_set.name + 11, sizeof(tail));
        snprintf(g_set.name, sizeof(g_set.name), "WinPanel-%s", tail);
    }
    if (g_set.brightness < 5) g_set.brightness = 5;
    if (g_set.brightness > 100) g_set.brightness = 100;
}

void store_save_settings(void)
{
    nvs_handle_t h;
    if (nvs_open("wd", NVS_READWRITE, &h) != ESP_OK) return;
    nvs_set_str(h, "theme", g_set.theme);
    nvs_set_str(h, "lang", g_set.lang);
    nvs_set_str(h, "name", g_set.name);
    nvs_set_str(h, "ssid", g_set.ssid);
    nvs_set_str(h, "pass", g_set.pass);
    nvs_set_u8(h, "bright", g_set.brightness);
    nvs_set_u16(h, "dim_after", g_set.dim_after);
    nvs_set_u8(h, "dim_level", g_set.dim_level);
    nvs_set_u8(h, "ble", g_set.ble);
    nvs_commit(h);
    nvs_close(h);
}

const char *store_device_id(void) { return s_dev_id; }

/* ---------------- layout ---------------- */

#define CFG_MAGIC 0x57444346u   /* "WDCF" */

typedef struct {
    uint32_t magic;
    uint32_t len;
    uint32_t crc;
    char hash[52];
} cfg_hdr_t;

static const esp_partition_t *s_cfg_part;
static char s_cfg_hash[52];

bool store_cfg_save(const char *json, size_t len, const char *hash)
{
    if (!s_cfg_part || len + sizeof(cfg_hdr_t) > s_cfg_part->size) return false;
    cfg_hdr_t h = {.magic = CFG_MAGIC, .len = len, .crc = esp_crc32_le(0, (const uint8_t *)json, len)};
    strlcpy(h.hash, hash ? hash : "", sizeof(h.hash));
    size_t total = (sizeof(h) + len + 4095) & ~4095u;
    if (esp_partition_erase_range(s_cfg_part, 0, total) != ESP_OK) return false;
    if (esp_partition_write(s_cfg_part, sizeof(h), json, len) != ESP_OK) return false;
    if (esp_partition_write(s_cfg_part, 0, &h, sizeof(h)) != ESP_OK) return false;   /* intestazione per ultima */
    strlcpy(s_cfg_hash, h.hash, sizeof(s_cfg_hash));
    return true;
}

char *store_cfg_load(void)
{
    cfg_hdr_t h;
    if (!s_cfg_part || esp_partition_read(s_cfg_part, 0, &h, sizeof(h)) != ESP_OK) return NULL;
    if (h.magic != CFG_MAGIC || h.len == 0 || h.len + sizeof(h) > s_cfg_part->size) return NULL;
    char *s = heap_caps_malloc(h.len + 1, MALLOC_CAP_SPIRAM | MALLOC_CAP_8BIT);
    if (!s) return NULL;
    if (esp_partition_read(s_cfg_part, sizeof(h), s, h.len) != ESP_OK ||
        esp_crc32_le(0, (const uint8_t *)s, h.len) != h.crc) {
        free(s);
        return NULL;
    }
    s[h.len] = 0;
    h.hash[sizeof(h.hash) - 1] = 0;
    strlcpy(s_cfg_hash, h.hash, sizeof(s_cfg_hash));
    return s;
}

const char *store_cfg_hash(void) { return s_cfg_hash; }

/* ---------------- icone ---------------- */

#define ICON_MAGIC   0x57444943u   /* "WDIC" */
#define ICON_MAX     240
#define ICON_DATA_AT (16 * 1024)
#define ICON_ID_LEN  28

enum { FMT_A8 = 1, FMT_RGB565A8 = 2 };

typedef struct {
    char id[ICON_ID_LEN];
    uint32_t offset, size;
    uint16_t w, h;
    uint8_t fmt, pad[3];
} icon_entry_t;   /* 44 byte */

typedef struct {
    uint32_t magic;
    uint32_t count;
    char hash[52];
} icon_hdr_t;

static const esp_partition_t *s_icon_part;
static const uint8_t *s_icon_map;
static esp_partition_mmap_handle_t s_icon_map_handle;
static icon_entry_t *s_entries;   /* in PSRAM */
static lv_image_dsc_t *s_dscs;
static int s_icon_count;
static char s_icons_hash[52];
static char s_pending_hash[52];   /* hash del set in arrivo: diventa quello attuale solo a invio completo */
static bool s_writing;
static size_t s_wp, s_erased;

static void icons_unmap(void)
{
    s_icon_count = 0;   /* prima di smappare: nessuno deve piu' trovare le icone */
    if (s_icon_map) {
        esp_partition_munmap(s_icon_map_handle);
        s_icon_map = NULL;
    }
    s_icon_count = 0;
}

static void icons_map(void)
{
    icons_unmap();
    icon_hdr_t h;
    if (esp_partition_read(s_icon_part, 0, &h, sizeof(h)) != ESP_OK || h.magic != ICON_MAGIC || h.count > ICON_MAX) {
        s_icons_hash[0] = 0;
        return;
    }
    if (esp_partition_read(s_icon_part, sizeof(h), s_entries, h.count * sizeof(icon_entry_t)) != ESP_OK) return;
    const void *ptr;
    if (esp_partition_mmap(s_icon_part, 0, s_icon_part->size, ESP_PARTITION_MMAP_DATA, &ptr, &s_icon_map_handle) != ESP_OK) {
        ESP_LOGE(TAG, "mmap icone fallita");
        return;
    }
    s_icon_map = ptr;
    h.hash[sizeof(h.hash) - 1] = 0;
    strlcpy(s_icons_hash, h.hash, sizeof(s_icons_hash));
    for (uint32_t i = 0; i < h.count; i++) {
        icon_entry_t *e = &s_entries[i];
        e->id[ICON_ID_LEN - 1] = 0;
        lv_image_dsc_t *d = &s_dscs[i];
        memset(d, 0, sizeof(*d));
        d->header.magic = LV_IMAGE_HEADER_MAGIC;
        d->header.w = e->w;
        d->header.h = e->h;
        if (e->fmt == FMT_A8) {
            d->header.cf = LV_COLOR_FORMAT_A8;
            d->header.stride = e->w;
        } else {
            d->header.cf = LV_COLOR_FORMAT_RGB565A8;
            d->header.stride = e->w * 2;
        }
        d->data_size = e->size;
        d->data = s_icon_map + e->offset;
    }
    s_icon_count = h.count;
    ESP_LOGI(TAG, "%d icone caricate", s_icon_count);
}

const lv_image_dsc_t *store_icon_get(const char *id)
{
    if (!id || !id[0] || s_writing) return NULL;
    for (int i = 0; i < s_icon_count; i++)
        if (strcmp(s_entries[i].id, id) == 0) return &s_dscs[i];
    return NULL;
}

const char *store_icons_hash(void) { return s_icons_hash; }
int store_icons_count(void) { return s_icon_count; }

/* cancella i settori fino a "end" (prima di scriverci) */
static bool ensure_erased(size_t end)
{
    if (end <= s_erased) return true;
    size_t to = (end + 4095) & ~4095u;
    /* blocchi da 64 KB quando possibile: piu' veloce */
    while (s_erased < to) {
        size_t n = ((s_erased & 0xFFFF) == 0 && to - s_erased >= 0x10000) ? 0x10000 : 4096;
        if (esp_partition_erase_range(s_icon_part, s_erased, n) != ESP_OK) return false;
        s_erased += n;
    }
    return true;
}

bool store_icons_begin(const char *hash, int count)
{
    if (!s_icon_part) return false;
    s_writing = true;
    icons_unmap();
    s_erased = 0;
    s_wp = ICON_DATA_AT;
    s_icon_count = 0;
    s_icons_hash[0] = 0;   /* finche' l'invio non e' completo il pannello dichiara di non avere icone */
    strlcpy(s_pending_hash, hash ? hash : "", sizeof(s_pending_hash));
    /* l'intestazione si cancella subito: se l'invio si interrompe le icone risultano assenti */
    return ensure_erased(ICON_DATA_AT);
}

bool store_icon_chunk(const char *id, int w, int h, const char *fmt, size_t off, size_t size, const uint8_t *data,
                      size_t len, const char **err)
{
    if (!s_writing) { *err = "no_begin"; return false; }
    icon_entry_t *e = NULL;
    if (off == 0) {
        if (s_icon_count >= ICON_MAX) { *err = "too_many"; return false; }
        uint8_t f = strcmp(fmt, "a8") == 0 ? FMT_A8 : FMT_RGB565A8;
        size_t expect = (size_t)w * h * (f == FMT_A8 ? 1 : 3);
        if (w <= 0 || h <= 0 || w > 128 || h > 128 || size != expect) { *err = "bad_size"; return false; }
        if (s_wp + size > s_icon_part->size) { *err = "full"; return false; }
        e = &s_entries[s_icon_count++];
        memset(e, 0, sizeof(*e));
        strlcpy(e->id, id, sizeof(e->id));
        e->w = w;
        e->h = h;
        e->fmt = f;
        e->size = size;
        e->offset = s_wp;
        s_wp = (s_wp + size + 3) & ~3u;
    } else {
        if (s_icon_count == 0) { *err = "no_icon"; return false; }
        e = &s_entries[s_icon_count - 1];
        if (strcmp(e->id, id) != 0) { *err = "wrong_id"; return false; }
    }
    if (off + len > e->size) { *err = "overflow"; return false; }
    if (!ensure_erased(e->offset + off + len)) { *err = "erase"; return false; }
    if (esp_partition_write(s_icon_part, e->offset + off, data, len) != ESP_OK) { *err = "write"; return false; }
    return true;
}

bool store_icons_end(void)
{
    if (!s_writing) return false;
    icon_hdr_t h = {.magic = ICON_MAGIC, .count = s_icon_count};
    strlcpy(h.hash, s_pending_hash, sizeof(h.hash));
    bool ok = esp_partition_write(s_icon_part, sizeof(h), s_entries, s_icon_count * sizeof(icon_entry_t)) == ESP_OK &&
              esp_partition_write(s_icon_part, 0, &h, sizeof(h)) == ESP_OK;
    s_writing = false;
    icons_map();
    return ok;
}

/* ---------------- ripristino di fabbrica ---------------- */

/* cancella impostazioni (NVS, anche il WiFi), layout e indice delle icone; il firmware resta */
void store_factory_reset(void)
{
    if (s_cfg_part) esp_partition_erase_range(s_cfg_part, 0, 4096);
    if (s_icon_part) {
        s_writing = true;   /* nessuno deve piu' usare le icone mappate */
        icons_unmap();
        esp_partition_erase_range(s_icon_part, 0, ICON_DATA_AT);
    }
    nvs_flash_deinit();
    nvs_flash_erase();
}

/* ---------------- OTA ---------------- */

static esp_ota_handle_t s_ota;
static const esp_partition_t *s_ota_part;
static size_t s_ota_size, s_ota_done;

bool ota_begin(size_t size, const char **err)
{
    if (s_ota) esp_ota_abort(s_ota);
    s_ota = 0;
    s_ota_part = esp_ota_get_next_update_partition(NULL);
    if (!s_ota_part || size == 0 || size > s_ota_part->size) { *err = "size"; return false; }
    /* cancellazione un settore alla volta durante la scrittura: cancellare tutta l'immagine qui (1,7 MB, molti
     * secondi a flash bloccata) fa scattare il watchdog e riavvia il pannello a meta' aggiornamento */
    if (esp_ota_begin(s_ota_part, OTA_WITH_SEQUENTIAL_WRITES, &s_ota) != ESP_OK) { *err = "begin"; s_ota = 0; return false; }
    s_ota_size = size;
    s_ota_done = 0;
    return true;
}

bool ota_write(size_t off, const uint8_t *data, size_t len, const char **err)
{
    if (!s_ota) { *err = "no_begin"; return false; }
    if (off != s_ota_done) { *err = "offset"; return false; }
    if (off == 0 && len >= sizeof(esp_image_header_t) + sizeof(esp_image_segment_header_t) + sizeof(esp_app_desc_t)) {
        const esp_app_desc_t *d = (const esp_app_desc_t *)(data + sizeof(esp_image_header_t) + sizeof(esp_image_segment_header_t));
        if (strncmp(d->project_name, esp_app_get_description()->project_name, sizeof(d->project_name)) != 0) {
            *err = "not_winpanel";
            esp_ota_abort(s_ota);
            s_ota = 0;
            return false;
        }
    }
    if (esp_ota_write(s_ota, data, len) != ESP_OK) { *err = "write"; return false; }
    s_ota_done += len;
    return true;
}

bool ota_end(const char **err)
{
    if (!s_ota) { *err = "no_begin"; return false; }
    esp_err_t e = esp_ota_end(s_ota);
    s_ota = 0;
    if (e != ESP_OK) { *err = "verify"; return false; }
    if (esp_ota_set_boot_partition(s_ota_part) != ESP_OK) { *err = "boot"; return false; }
    return true;
}

/* ---------------- avvio ---------------- */

void store_init(void)
{
    esp_err_t err = nvs_flash_init();
    if (err == ESP_ERR_NVS_NO_FREE_PAGES || err == ESP_ERR_NVS_NEW_VERSION_FOUND) {
        nvs_flash_erase();
        err = nvs_flash_init();
    }
    ESP_ERROR_CHECK(err);
    load_settings();
    s_cfg_part = esp_partition_find_first(0x40, 0x00, "wdcfg");
    s_icon_part = esp_partition_find_first(0x40, 0x01, "wdicons");
    s_entries = heap_caps_calloc(ICON_MAX, sizeof(icon_entry_t), MALLOC_CAP_SPIRAM);
    s_dscs = heap_caps_calloc(ICON_MAX, sizeof(lv_image_dsc_t), MALLOC_CAP_SPIRAM);
    if (s_icon_part) icons_map();
    else ESP_LOGE(TAG, "partizione icone mancante");
}
