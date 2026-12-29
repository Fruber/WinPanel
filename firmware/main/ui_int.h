#pragma once
/* Parti interne dell'interfaccia */
#include "app.h"
#include "wd_fonts.h"

typedef struct {
    const char *id, *name;
    uint32_t bg, bg2;        /* sfondo (bg2 = fine sfumatura, uguale a bg = tinta unita) */
    uint32_t surface;        /* pulsanti e schede */
    uint32_t surface2;       /* pulsanti premuti, tracce */
    uint32_t primary;        /* accento principale (icone, valori) */
    uint32_t accent;         /* secondo accento (stati attivi) */
    uint32_t text, muted;
    uint32_t ok, warn, err;
    uint8_t radius;
    uint8_t border;          /* spessore bordo pulsanti */
    bool light;
    bool grad;               /* pulsanti con sfumatura */
} wd_theme_t;

extern const wd_theme_t WD_THEMES[];
extern const int WD_THEME_COUNT;
const wd_theme_t *theme_get(const char *id);
int theme_index(const char *id);

/* lingua dell'interfaccia (g_set.lang, decisa dal PC): TR("italiano", "English") */
static inline bool ui_lang_it(void) { return g_set.lang[0] == 'i' && g_set.lang[1] == 't'; }
#define TR(it, en) (ui_lang_it() ? (it) : (en))
const char *ui_day_name(int wday);     /* 0 = domenica */
/* data completa nella lingua corrente ("Lunedì 29 dicembre" / "Monday, December 29"), con l'anno se richiesto */
void ui_fmt_date(char *buf, size_t n, const struct tm *tm, bool year);

/* tema corrente */
extern const wd_theme_t *T;
static inline lv_color_t C(uint32_t hex) { return lv_color_hex(hex); }

#define TOPBAR_H 38
#define CONTENT_H (320 - TOPBAR_H)

/* utilita' */
lv_obj_t *ui_box(lv_obj_t *parent);   /* contenitore trasparente senza bordi ne' scorrimento */
lv_obj_t *ui_label(lv_obj_t *parent, const char *txt, const lv_font_t *font, uint32_t color);
lv_obj_t *ui_card(lv_obj_t *parent);  /* superficie con angoli del tema */
lv_obj_t *ui_round_btn(lv_obj_t *parent, const char *symbol, int size, uint32_t bg, uint32_t fg);
lv_color_t ui_contrast(lv_color_t bg);
void ui_send_cmd(const char *cmd, int value, bool has_value);
void ui_local_action(const char *action);
void ui_wake(void);

/* pagine */
lv_obj_t *page_grid_create(lv_obj_t *parent, cJSON *page);
void page_grid_set_state(cJSON *items);
void page_grid_reset(void);
void page_grid_fill(lv_obj_t *p, cJSON *page, int height, int force_rows);
void page_grid_forget(const char *page_id);

typedef struct {
    char state[12];        /* idle, working, waiting, done */
    char project[40], detail[120], activity[120], model[32];
    int sessions;          /* sessioni attive */
    int five_h, week;      /* % dei limiti del piano, -1 = sconosciuto */
    long five_h_reset, week_reset;   /* epoch UTC */
    long tokens_today, tokens_5h;
    int ctx;               /* % della finestra di contesto, -1 */
    bool valid;
} wd_claude_t;
extern wd_claude_t g_claude;
lv_obj_t *page_claude_create(lv_obj_t *parent, cJSON *page);
void page_claude_update(const wd_claude_t *c);
void page_claude_reset(void);

lv_obj_t *page_media_create(lv_obj_t *parent);
void page_media_update(const wd_media_t *m);
void page_media_volume(const wd_volume_t *v);
void page_media_reset(void);

lv_obj_t *page_stats_create(lv_obj_t *parent);
void page_stats_update(const wd_stats_t *s);
void page_stats_reset(void);

lv_obj_t *page_notif_create(lv_obj_t *parent);
void page_notif_refresh(void);
void page_notif_reset(void);

lv_obj_t *page_clock_create(lv_obj_t *parent);
void page_clock_tick(void);
void page_clock_reset(void);
void page_media_tick(void);
bool clock_local_at(long ts, struct tm *out);

/* notifiche in memoria */
#define NOTIF_MAX 20
typedef struct {
    char id[40], app[32], title[80], body[200];
    long ts;
} wd_notif_t;
int notif_count(void);
const wd_notif_t *notif_get(int i);   /* 0 = piu' recente */
void notif_remove(const char *id);    /* NULL = tutte; avvisa il PC */

/* ultimi dati ricevuti (per ricostruire le pagine) */
extern wd_stats_t g_stats;
extern wd_media_t g_media;
extern wd_volume_t g_volume;

void settings_open(void);
void settings_close(void);
bool settings_is_open(void);
void settings_refresh(void);
