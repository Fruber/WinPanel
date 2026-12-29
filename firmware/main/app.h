#pragma once
/* Dichiarazioni condivise del firmware WinPanel */
#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>
#include "cJSON.h"
#include <time.h>
#include "esp_lvgl_port.h"
#include "lvgl.h"

#define WD_PROTO_VERSION 1
#define WD_TCP_PORT      47901
#define WD_UDP_PORT      47900
#define WD_MAX_LINE      (48 * 1024)

/* ---------------- link: canali e righe JSON ---------------- */

typedef enum { TR_USB = 0, TR_TCP, TR_BLE, TR_COUNT } tr_id_t;

void link_init(void);
/* i trasporti consegnano i byte ricevuti: il link ricompone le righe */
void link_rx(tr_id_t tr, const uint8_t *data, size_t len);
/* il trasporto ha perso il collegamento (TCP chiuso, BLE disconnesso) */
void link_tr_closed(tr_id_t tr);
/* invia una riga (senza \n) a tutti i canali con una sessione attiva */
void link_send(const char *line);
void link_send_to(tr_id_t tr, const char *line);
/* invia un oggetto JSON (lo libera) */
void link_send_json(cJSON *obj);
void link_send_json_to(tr_id_t tr, cJSON *obj);
bool link_active(tr_id_t tr);
const char *link_tr_name(tr_id_t tr);
const char *link_host(void);   /* nome del PC collegato ("" se nessuno) */

/* scritture dei singoli trasporti (chiamate solo dal task di invio del link) */
int usb_tr_write(const uint8_t *data, size_t len);
int tcp_tr_write(const uint8_t *data, size_t len);
int ble_tr_write(const uint8_t *data, size_t len);

/* ---------------- trasporti ---------------- */

void usb_tr_init(void);

void wifi_tr_init(void);
void wifi_tr_set_credentials(const char *ssid, const char *pass);
typedef enum { WIFI_OFF = 0, WIFI_CONNECTING, WIFI_CONNECTED, WIFI_FAILED } wifi_state_t;
wifi_state_t wifi_tr_state(void);
const char *wifi_tr_state_name(wifi_state_t s);
const char *wifi_tr_ip(void);
const char *wifi_tr_ssid(void);
int wifi_tr_rssi(void);
void wifi_tr_report(void);   /* invia il messaggio "net" */

void ble_tr_init(void);
bool ble_tr_enabled(void);
bool ble_tr_connected(void);
const char *ble_tr_name(void);

/* ---------------- protocollo ---------------- */

void proto_init(void);
void proto_handle(tr_id_t tr, char *line);   /* chiamato dal task del link */
void proto_send_settings(void);

/* ---------------- memoria: impostazioni, layout, icone ---------------- */

typedef struct {
    char theme[16];
    char lang[4];         /* lingua dell'interfaccia: "it" o "en" (la decide il PC) */
    uint8_t brightness;   /* 5-100 */
    uint16_t dim_after;   /* secondi, 0 = mai */
    uint8_t dim_level;    /* luminosita' in attesa, 0 = spento */
    bool ble;
    char name[24];        /* nome del pannello (BLE, scoperta) */
    char ssid[33];
    char pass[65];
} wd_settings_t;

extern wd_settings_t g_set;

void store_init(void);
void store_save_settings(void);
void store_factory_reset(void);   /* da chiamare con il lock di LVGL, poi riavviare */
const char *store_device_id(void);   /* MAC in esadecimale */

/* layout JSON (stringa) salvato nella partizione wdcfg */
bool store_cfg_save(const char *json, size_t len, const char *hash);
char *store_cfg_load(void);   /* da liberare con free(), NULL se assente */
const char *store_cfg_hash(void);

bool store_icons_begin(const char *hash, int count);
bool store_icon_chunk(const char *id, int w, int h, const char *fmt, size_t off, size_t size,
                      const uint8_t *data, size_t len, const char **err);
bool store_icons_end(void);
const lv_image_dsc_t *store_icon_get(const char *id);
const char *store_icons_hash(void);
int store_icons_count(void);

/* aggiornamento firmware */
bool ota_begin(size_t size, const char **err);
bool ota_write(size_t off, const uint8_t *data, size_t len, const char **err);
bool ota_end(const char **err);

/* ---------------- dati ricevuti dal PC ---------------- */

typedef struct {
    int cpu, ram, gpu, disk;       /* percentuali, -1 = non disponibile */
    double up, down;               /* byte/s */
    int ram_used, ram_total;       /* MB */
    long uptime;                   /* s */
    int cpu_temp;                  /* °C, -1 */
    char host[32];
    bool valid;
} wd_stats_t;

typedef struct {
    char title[96], artist[64], album[64], app[32];
    bool playing, valid;
    int pos, dur;   /* s */
} wd_media_t;

typedef struct {
    int volume;
    bool mute, mic_mute, valid;
} wd_volume_t;

/* ---------------- interfaccia ---------------- */

/* tutte le funzioni ui_* vanno chiamate con il lock di LVGL (UI_LOCK/UI_UNLOCK) */
#define UI_LOCK()   lvgl_port_lock(0)
#define UI_UNLOCK() lvgl_port_unlock()

void ui_init(void);
void ui_set_layout(cJSON *layout);   /* prende possesso del layout e ricostruisce */
void ui_rebuild(void);
void ui_icons_suspend(void);         /* prima di riscrivere le icone */
void ui_show_page(const char *id);
void ui_set_state(cJSON *items);
void ui_set_stats(const wd_stats_t *s);
void ui_set_media(const wd_media_t *m);
void ui_set_volume(const wd_volume_t *v);
void ui_notify(const char *id, const char *app, const char *title, const char *body, long ts);
void ui_notify_clear(const char *id);
void ui_conn_changed(void);          /* aggiorna le icone dei canali */
void ui_apply_settings(void);        /* tema / luminosita' cambiati */
void ui_progress(const char *text, int percent);   /* percent < 0 = nascondi */
void ui_toast(const char *text);
void ui_time_tick(void);

/* ora: il PC invia epoch UTC e offset del fuso */
void clock_set(long long epoch, int tz_offset);
bool clock_valid(void);
bool clock_local(struct tm *out);
