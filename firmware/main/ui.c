/* Interfaccia: schermo unico con barra superiore e pagine sotto. Le pagine vengono dal layout inviato dal PC.
 * Cambio pagina con swipe o dal titolo, senza transizioni (il disegno di LVGL e' il collo di bottiglia). */
#include <stdio.h>
#include <string.h>
#include "board.h"
#include "esp_log.h"
#include "ui_int.h"

static const char *TAG = "ui";

const wd_theme_t *T;
wd_stats_t g_stats;
wd_media_t g_media;
wd_volume_t g_volume;

#define MAX_PAGES 40
#define KEEP_BUILT 5   /* pagine tenute costruite: le altre si liberano e si ricostruiscono quando servono */

typedef struct {
    char id[24];
    char name[32];
    char type[16];
    lv_obj_t *obj;     /* contenitore: il contenuto si costruisce la prima volta che la pagina si mostra */
    cJSON *def;        /* definizione nel layout (s_layout) */
    bool built;
    uint32_t last_shown;
} page_t;

static cJSON *s_layout;
static page_t s_pages[MAX_PAGES];
static int s_npages, s_cur;
static char s_want_page[24];   /* pagina da mantenere dopo una ricostruzione */

static lv_obj_t *s_scr, *s_content, *s_title, *s_dots, *s_time, *s_bell, *s_ic_usb, *s_ic_wifi, *s_ic_ble;
static lv_obj_t *s_toast, *s_progress, *s_progress_bar, *s_progress_lbl, *s_saver, *s_picker;
static lv_timer_t *s_toast_timer;
static bool s_dimmed;

/* ---------------- utilita' ---------------- */

lv_obj_t *ui_box(lv_obj_t *parent)
{
    lv_obj_t *o = lv_obj_create(parent);
    lv_obj_remove_style_all(o);
    lv_obj_remove_flag(o, LV_OBJ_FLAG_SCROLLABLE);
    lv_obj_set_scrollbar_mode(o, LV_SCROLLBAR_MODE_OFF);
    return o;
}

lv_obj_t *ui_label(lv_obj_t *parent, const char *txt, const lv_font_t *font, uint32_t color)
{
    lv_obj_t *l = lv_label_create(parent);
    lv_label_set_text(l, txt ? txt : "");
    lv_obj_set_style_text_font(l, font, 0);
    lv_obj_set_style_text_color(l, C(color), 0);
    return l;
}

lv_obj_t *ui_card(lv_obj_t *parent)
{
    lv_obj_t *o = ui_box(parent);
    lv_obj_set_style_bg_color(o, C(T->surface), 0);
    lv_obj_set_style_bg_opa(o, LV_OPA_COVER, 0);
    lv_obj_set_style_radius(o, T->radius, 0);
    if (T->border) {
        lv_obj_set_style_border_width(o, 1, 0);
        lv_obj_set_style_border_color(o, C(T->surface2), 0);
    }
    return o;
}

lv_obj_t *ui_round_btn(lv_obj_t *parent, const char *symbol, int size, uint32_t bg, uint32_t fg)
{
    lv_obj_t *b = ui_box(parent);
    lv_obj_add_flag(b, LV_OBJ_FLAG_CLICKABLE);
    lv_obj_set_size(b, size, size);
    lv_obj_set_style_radius(b, LV_RADIUS_CIRCLE, 0);
    lv_obj_set_style_bg_color(b, C(bg), 0);
    lv_obj_set_style_bg_opa(b, LV_OPA_COVER, 0);
    lv_obj_set_style_bg_color(b, lv_color_mix(C(bg), C(T->text), 200), LV_STATE_PRESSED);
    lv_obj_t *l = ui_label(b, symbol, size >= 64 ? &lv_font_montserrat_28 : &lv_font_montserrat_20, fg);
    lv_obj_center(l);
    return b;
}

lv_color_t ui_contrast(lv_color_t bg)
{
    return lv_color_luminance(bg) > 160 ? lv_color_hex(0x111111) : lv_color_white();
}

void ui_send_cmd(const char *cmd, int value, bool has_value)
{
    char buf[96];
    if (has_value) snprintf(buf, sizeof(buf), "{\"t\":\"cmd\",\"cmd\":\"%s\",\"v\":%d}", cmd, value);
    else snprintf(buf, sizeof(buf), "{\"t\":\"cmd\",\"cmd\":\"%s\"}", cmd);
    link_send(buf);
}

/* ---------------- notifiche ---------------- */

static wd_notif_t s_notif[NOTIF_MAX];
static int s_nnotif;

int notif_count(void) { return s_nnotif; }
const wd_notif_t *notif_get(int i) { return i >= 0 && i < s_nnotif ? &s_notif[i] : NULL; }

static void update_bell(void)
{
    if (!s_bell) return;
    if (s_nnotif) {
        lv_label_set_text_fmt(s_bell, LV_SYMBOL_BELL " %d", s_nnotif);
        lv_obj_set_style_text_color(s_bell, C(T->warn), 0);
    } else {
        lv_label_set_text(s_bell, LV_SYMBOL_BELL);
        lv_obj_set_style_text_color(s_bell, C(T->muted), 0);
    }
}

static void notif_remove_local(const char *id)
{
    if (!id) {
        s_nnotif = 0;
    } else {
        for (int i = 0; i < s_nnotif; i++) {
            if (strcmp(s_notif[i].id, id) == 0) {
                memmove(&s_notif[i], &s_notif[i + 1], (s_nnotif - i - 1) * sizeof(wd_notif_t));
                s_nnotif--;
                break;
            }
        }
    }
    update_bell();
    lv_async_call((lv_async_cb_t)page_notif_refresh, NULL);
}

void notif_remove(const char *id)
{
    char buf[96];
    if (id) {
        cJSON *o = cJSON_CreateObject();
        cJSON_AddStringToObject(o, "t", "notify_dismiss");
        cJSON_AddStringToObject(o, "id", id);
        link_send_json(o);
    } else {
        snprintf(buf, sizeof(buf), "{\"t\":\"notify_dismiss\"}");
        link_send(buf);
    }
    char copy[40];
    if (id) strlcpy(copy, id, sizeof(copy));
    notif_remove_local(id ? copy : NULL);
}

void ui_notify_clear(const char *id) { notif_remove_local(id); }

/* ---------------- toast ---------------- */

static void toast_hide_cb(lv_timer_t *t)
{
    if (s_toast) {
        lv_obj_delete_async(s_toast);
        s_toast = NULL;
    }
    s_toast_timer = NULL;
}

static void toast_click_cb(lv_event_t *e)
{
    toast_hide_cb(NULL);
    if (s_toast_timer) {
        lv_timer_delete(s_toast_timer);
        s_toast_timer = NULL;
    }
    for (int i = 0; i < s_npages; i++)
        if (!strcmp(s_pages[i].type, "notifications")) ui_show_page(s_pages[i].id);
}

static void show_toast(const char *head, const char *text, uint32_t accent, uint32_t ms)
{
    if (s_toast_timer) {
        lv_timer_delete(s_toast_timer);
        s_toast_timer = NULL;
    }
    if (s_toast) lv_obj_delete_async(s_toast);
    s_toast = ui_card(lv_layer_top());
    lv_obj_add_flag(s_toast, LV_OBJ_FLAG_CLICKABLE);
    lv_obj_set_size(s_toast, 440, LV_SIZE_CONTENT);
    lv_obj_set_style_pad_all(s_toast, 12, 0);
    lv_obj_set_style_pad_left(s_toast, 18, 0);
    lv_obj_set_style_border_side(s_toast, LV_BORDER_SIDE_LEFT, 0);
    lv_obj_set_style_border_width(s_toast, 5, 0);
    lv_obj_set_style_border_color(s_toast, C(accent), 0);
    lv_obj_set_style_shadow_width(s_toast, 24, 0);
    lv_obj_set_style_shadow_color(s_toast, lv_color_black(), 0);
    lv_obj_set_style_shadow_opa(s_toast, LV_OPA_50, 0);
    lv_obj_set_flex_flow(s_toast, LV_FLEX_FLOW_COLUMN);
    lv_obj_set_style_pad_row(s_toast, 2, 0);
    lv_obj_align(s_toast, LV_ALIGN_TOP_MID, 0, 6);
    if (head && head[0]) ui_label(s_toast, head, &wd_font_14, accent);
    lv_obj_t *l = ui_label(s_toast, text, &wd_font_16, T->text);
    lv_obj_set_width(l, lv_pct(100));
    lv_label_set_long_mode(l, LV_LABEL_LONG_MODE_DOTS);
    lv_obj_set_style_max_height(l, 60, 0);
    lv_obj_add_event_cb(s_toast, toast_click_cb, LV_EVENT_CLICKED, NULL);
    s_toast_timer = lv_timer_create(toast_hide_cb, ms, NULL);
    lv_timer_set_repeat_count(s_toast_timer, 1);
}

void ui_toast(const char *text) { show_toast(NULL, text, T->primary, 2500); }

void ui_notify(const char *id, const char *app, const char *title, const char *body, long ts)
{
    /* stessa id: si sostituisce */
    for (int i = 0; i < s_nnotif; i++) {
        if (id[0] && strcmp(s_notif[i].id, id) == 0) {
            memmove(&s_notif[i], &s_notif[i + 1], (s_nnotif - i - 1) * sizeof(wd_notif_t));
            s_nnotif--;
            break;
        }
    }
    if (s_nnotif == NOTIF_MAX) s_nnotif--;
    memmove(&s_notif[1], &s_notif[0], s_nnotif * sizeof(wd_notif_t));
    wd_notif_t *n = &s_notif[0];
    strlcpy(n->id, id, sizeof(n->id));
    strlcpy(n->app, app, sizeof(n->app));
    strlcpy(n->title, title, sizeof(n->title));
    strlcpy(n->body, body, sizeof(n->body));
    n->ts = ts;
    s_nnotif++;
    update_bell();
    page_notif_refresh();

    ui_wake();
    char text[300];
    if (title[0] && body[0]) snprintf(text, sizeof(text), "%s\n%s", title, body);
    else snprintf(text, sizeof(text), "%s", title[0] ? title : body);
    show_toast(app, text, T->warn, 6000);
}

/* ---------------- barra di avanzamento ---------------- */

void ui_progress(const char *text, int percent)
{
    if (percent < 0) {
        if (s_progress) lv_obj_delete(s_progress);
        s_progress = NULL;
        return;
    }
    if (!s_progress) {
        s_progress = ui_box(lv_layer_top());
        lv_obj_set_size(s_progress, 480, 320);
        lv_obj_add_flag(s_progress, LV_OBJ_FLAG_CLICKABLE);   /* blocca i tocchi */
        lv_obj_set_style_bg_color(s_progress, lv_color_black(), 0);
        lv_obj_set_style_bg_opa(s_progress, LV_OPA_70, 0);
        lv_obj_t *card = ui_card(s_progress);
        lv_obj_set_size(card, 320, 110);
        lv_obj_center(card);
        s_progress_lbl = ui_label(card, "", &wd_font_20, T->text);
        lv_obj_align(s_progress_lbl, LV_ALIGN_TOP_MID, 0, 20);
        s_progress_bar = lv_bar_create(card);
        lv_obj_set_size(s_progress_bar, 260, 12);
        lv_obj_align(s_progress_bar, LV_ALIGN_BOTTOM_MID, 0, -24);
        lv_obj_set_style_bg_color(s_progress_bar, C(T->surface2), 0);
        lv_obj_set_style_bg_color(s_progress_bar, C(T->primary), LV_PART_INDICATOR);
    }
    if (text) lv_label_set_text(s_progress_lbl, text);
    lv_bar_set_value(s_progress_bar, percent, LV_ANIM_OFF);
}

/* ---------------- inattivita' e salvaschermo ---------------- */

static lv_obj_t *s_saver_time, *s_saver_date, *s_saver_media;

static const char *DAYS_IT[] = {"Domenica", "Lunedì", "Martedì", "Mercoledì", "Giovedì", "Venerdì", "Sabato"};
static const char *DAYS_EN[] = {"Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"};
static const char *MONTHS_IT[] = {"gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio",
                                  "agosto", "settembre", "ottobre", "novembre", "dicembre"};
static const char *MONTHS_EN[] = {"January", "February", "March", "April", "May", "June", "July",
                                  "August", "September", "October", "November", "December"};

const char *ui_day_name(int wday) { return (ui_lang_it() ? DAYS_IT : DAYS_EN)[((wday % 7) + 7) % 7]; }

void ui_fmt_date(char *buf, size_t n, const struct tm *tm, bool year)
{
    int m = tm->tm_mon < 0 || tm->tm_mon > 11 ? 0 : tm->tm_mon;
    if (ui_lang_it()) {
        if (year) snprintf(buf, n, "%s %d %s %d", ui_day_name(tm->tm_wday), tm->tm_mday, MONTHS_IT[m], tm->tm_year + 1900);
        else snprintf(buf, n, "%s %d %s", ui_day_name(tm->tm_wday), tm->tm_mday, MONTHS_IT[m]);
    } else {
        if (year) snprintf(buf, n, "%s, %s %d, %d", ui_day_name(tm->tm_wday), MONTHS_EN[m], tm->tm_mday, tm->tm_year + 1900);
        else snprintf(buf, n, "%s, %s %d", ui_day_name(tm->tm_wday), MONTHS_EN[m], tm->tm_mday);
    }
}

static void saver_update(void)
{
    if (!s_saver) return;
    struct tm tm;
    if (clock_local(&tm)) {
        lv_label_set_text_fmt(s_saver_time, "%02d:%02d", tm.tm_hour, tm.tm_min);
        char date[48];
        ui_fmt_date(date, sizeof(date), &tm, false);
        lv_label_set_text(s_saver_date, date);
    } else {
        lv_label_set_text(s_saver_time, "--:--");
        lv_label_set_text(s_saver_date, link_host()[0] ? "" : TR("PC non collegato", "PC not connected"));
    }
    if (g_media.valid && g_media.playing) {
        lv_label_set_text_fmt(s_saver_media, LV_SYMBOL_AUDIO "  %s%s%s", g_media.title, g_media.artist[0] ? " - " : "",
                              g_media.artist);
    } else {
        lv_label_set_text(s_saver_media, "");
    }
    /* sposta leggermente l'orologio per non segnare lo schermo */
    static int k;
    k = (k + 1) % 60;
    if (k == 0) lv_obj_align(lv_obj_get_parent(s_saver_time), LV_ALIGN_CENTER, (int)(lv_rand(0, 40)) - 20,
                             (int)(lv_rand(0, 30)) - 15);
}

static void saver_click_cb(lv_event_t *e) { ui_wake(); }

/* qualsiasi tocco registrato dal touch sveglia lo schermo, anche se non arriva a un oggetto */
static void indev_press_cb(lv_event_t *e)
{
    if (s_dimmed) {
        ESP_LOGI(TAG, "tocco durante il salvaschermo: risveglio");
        ui_wake();
    }
}

static void saver_show(void)
{
    if (s_saver) return;
    s_saver = ui_box(lv_layer_top());
    lv_obj_set_size(s_saver, 480, 320);
    lv_obj_add_flag(s_saver, LV_OBJ_FLAG_CLICKABLE);
    lv_obj_set_style_bg_color(s_saver, lv_color_black(), 0);
    lv_obj_set_style_bg_opa(s_saver, LV_OPA_COVER, 0);
    lv_obj_add_event_cb(s_saver, saver_click_cb, LV_EVENT_PRESSED, NULL);
    lv_obj_t *col = ui_box(s_saver);
    lv_obj_set_size(col, 440, LV_SIZE_CONTENT);
    lv_obj_set_flex_flow(col, LV_FLEX_FLOW_COLUMN);
    lv_obj_set_flex_align(col, LV_FLEX_ALIGN_CENTER, LV_FLEX_ALIGN_CENTER, LV_FLEX_ALIGN_CENTER);
    lv_obj_align(col, LV_ALIGN_CENTER, 0, 0);
    s_saver_time = ui_label(col, "", &wd_font_96, T->light ? 0xDDDDDD : T->text);
    s_saver_date = ui_label(col, "", &wd_font_20, T->light ? 0x999999 : T->muted);
    s_saver_media = ui_label(col, "", &wd_font_16, T->light ? 0x6B9BFF : T->primary);
    lv_obj_set_width(s_saver_media, 420);
    lv_obj_set_style_text_align(s_saver_media, LV_TEXT_ALIGN_CENTER, 0);
    lv_label_set_long_mode(s_saver_media, LV_LABEL_LONG_MODE_DOTS);
    saver_update();
}

void ui_wake(void)
{
    lv_display_trigger_activity(NULL);
    if (s_saver) {
        lv_obj_delete_async(s_saver);
        s_saver = NULL;
    }
    if (s_dimmed) {
        s_dimmed = false;
        board_set_backlight(g_set.brightness);
    }
}

static void idle_timer_cb(lv_timer_t *t)
{
    uint32_t idle = lv_display_get_inactive_time(NULL);
    if (g_set.dim_after && idle > (uint32_t)g_set.dim_after * 1000 && !s_dimmed && !s_progress) {
        ESP_LOGI(TAG, "salvaschermo");
        s_dimmed = true;
        board_set_backlight(g_set.dim_level);
        saver_show();
    }
    if (s_saver) saver_update();
    ui_time_tick();
}

/* ---------------- barra superiore ---------------- */

/* indicatore di pagina: linea sottile lungo il bordo inferiore della barra, con un segmento largo 1/N che si sposta
 * sulla pagina corrente (con molte pagine una fila di pallini copriva titolo e icone) */
static lv_obj_t *s_dot_ind;

static void update_dots(void)
{
    if (!s_dots || !s_dot_ind) return;
    if (s_npages <= 1) {
        lv_obj_add_flag(s_dots, LV_OBJ_FLAG_HIDDEN);
        return;
    }
    lv_obj_remove_flag(s_dots, LV_OBJ_FLAG_HIDDEN);
    int w = 480 / s_npages;
    if (w < 12) w = 12;
    lv_obj_set_width(s_dot_ind, w);
    lv_obj_set_x(s_dot_ind, s_npages > 1 ? s_cur * (480 - w) / (s_npages - 1) : 0);
}

void ui_conn_changed(void)
{
    if (!s_ic_usb) return;
    lv_obj_set_style_text_color(s_ic_usb, C(link_active(TR_USB) ? T->ok : T->surface2), 0);
    uint32_t wc = link_active(TR_TCP) ? T->ok : wifi_tr_state() == WIFI_CONNECTED ? T->muted : T->surface2;
    lv_obj_set_style_text_color(s_ic_wifi, C(wc), 0);
    if (ble_tr_enabled()) {
        lv_obj_remove_flag(s_ic_ble, LV_OBJ_FLAG_HIDDEN);
        uint32_t bc = link_active(TR_BLE) ? T->ok : ble_tr_connected() ? T->primary : T->muted;
        lv_obj_set_style_text_color(s_ic_ble, C(bc), 0);
    } else {
        lv_obj_add_flag(s_ic_ble, LV_OBJ_FLAG_HIDDEN);
    }
    if (settings_is_open()) settings_refresh();
}

void ui_time_tick(void)
{
    struct tm tm;
    if (s_time) {
        if (clock_local(&tm)) lv_label_set_text_fmt(s_time, "%02d:%02d", tm.tm_hour, tm.tm_min);
        else lv_label_set_text(s_time, "");
    }
    page_clock_tick();
    ui_conn_changed();   /* le sessioni scadono senza eventi */
}

static void picker_close(void)
{
    if (s_picker) lv_obj_delete_async(s_picker);
    s_picker = NULL;
}

static void picker_item_cb(lv_event_t *e)
{
    int i = (int)(intptr_t)lv_event_get_user_data(e);
    picker_close();
    if (i >= 0 && i < s_npages) ui_show_page(s_pages[i].id);
}

static void picker_bg_cb(lv_event_t *e)
{
    if (lv_event_get_target(e) == lv_event_get_current_target(e)) picker_close();
}

static void title_cb(lv_event_t *e)
{
    if (s_picker) { picker_close(); return; }
    s_picker = ui_box(lv_layer_top());
    lv_obj_set_size(s_picker, 480, 320);
    lv_obj_add_flag(s_picker, LV_OBJ_FLAG_CLICKABLE);
    lv_obj_set_style_bg_color(s_picker, lv_color_black(), 0);
    lv_obj_set_style_bg_opa(s_picker, LV_OPA_50, 0);
    lv_obj_add_event_cb(s_picker, picker_bg_cb, LV_EVENT_CLICKED, NULL);
    lv_obj_t *list = ui_card(s_picker);
    lv_obj_set_size(list, 240, LV_SIZE_CONTENT);
    lv_obj_set_style_max_height(list, 300, 0);
    lv_obj_add_flag(list, LV_OBJ_FLAG_SCROLLABLE);
    lv_obj_set_scrollbar_mode(list, LV_SCROLLBAR_MODE_AUTO);
    lv_obj_set_style_pad_all(list, 6, 0);
    lv_obj_set_flex_flow(list, LV_FLEX_FLOW_COLUMN);
    lv_obj_set_style_pad_row(list, 4, 0);
    lv_obj_align(list, LV_ALIGN_TOP_LEFT, 6, TOPBAR_H);
    for (int i = 0; i < s_npages; i++) {
        lv_obj_t *b = ui_box(list);
        lv_obj_add_flag(b, LV_OBJ_FLAG_CLICKABLE);
        lv_obj_set_size(b, lv_pct(100), 40);
        lv_obj_set_style_radius(b, T->radius / 2, 0);
        lv_obj_set_style_bg_opa(b, i == s_cur ? LV_OPA_COVER : LV_OPA_TRANSP, 0);
        lv_obj_set_style_bg_color(b, C(T->surface2), 0);
        lv_obj_set_style_bg_opa(b, LV_OPA_COVER, LV_STATE_PRESSED);
        lv_obj_t *l = ui_label(b, s_pages[i].name, &wd_font_16, i == s_cur ? T->primary : T->text);
        lv_obj_align(l, LV_ALIGN_LEFT_MID, 12, 0);
        lv_obj_add_event_cb(b, picker_item_cb, LV_EVENT_CLICKED, (void *)(intptr_t)i);
    }
}

static void gear_cb(lv_event_t *e) { settings_open(); }
static void bell_cb(lv_event_t *e)
{
    for (int i = 0; i < s_npages; i++)
        if (!strcmp(s_pages[i].type, "notifications")) ui_show_page(s_pages[i].id);
}

static lv_obj_t *topbar_icon(lv_obj_t *row, const char *sym, lv_event_cb_t cb)
{
    lv_obj_t *l = ui_label(row, sym, &lv_font_montserrat_16, T->muted);
    if (cb) {
        lv_obj_add_flag(l, LV_OBJ_FLAG_CLICKABLE);
        lv_obj_set_ext_click_area(l, 10);
        lv_obj_add_event_cb(l, cb, LV_EVENT_CLICKED, NULL);
    }
    return l;
}

static void build_topbar(void)
{
    lv_obj_t *bar = ui_box(s_scr);
    lv_obj_set_size(bar, 480, TOPBAR_H);
    lv_obj_set_pos(bar, 0, 0);

    lv_obj_t *tb = ui_box(bar);
    lv_obj_add_flag(tb, LV_OBJ_FLAG_CLICKABLE);
    lv_obj_set_size(tb, 270, TOPBAR_H);
    lv_obj_set_pos(tb, 0, 0);
    lv_obj_add_event_cb(tb, title_cb, LV_EVENT_CLICKED, NULL);
    /* titolo e freccia in riga: la freccia segue la lunghezza del titolo */
    lv_obj_set_flex_flow(tb, LV_FLEX_FLOW_ROW);
    lv_obj_set_flex_align(tb, LV_FLEX_ALIGN_START, LV_FLEX_ALIGN_CENTER, LV_FLEX_ALIGN_CENTER);
    lv_obj_set_style_pad_left(tb, 12, 0);
    lv_obj_set_style_pad_column(tb, 6, 0);
    s_title = ui_label(tb, "", &wd_font_20, T->text);
    lv_obj_set_width(s_title, LV_SIZE_CONTENT);
    lv_obj_set_style_max_width(s_title, 230, 0);
    lv_label_set_long_mode(s_title, LV_LABEL_LONG_MODE_DOTS);
    lv_obj_set_height(s_title, lv_font_get_line_height(&wd_font_20));
    ui_label(tb, LV_SYMBOL_DOWN, &lv_font_montserrat_14, T->muted);

    s_dots = ui_box(bar);
    lv_obj_set_size(s_dots, 480, 3);
    lv_obj_set_pos(s_dots, 0, TOPBAR_H - 3);
    lv_obj_set_style_bg_opa(s_dots, LV_OPA_COVER, 0);
    lv_obj_set_style_bg_color(s_dots, C(T->surface2), 0);
    s_dot_ind = ui_box(s_dots);
    lv_obj_set_size(s_dot_ind, 40, 3);
    lv_obj_set_style_radius(s_dot_ind, 2, 0);
    lv_obj_set_style_bg_opa(s_dot_ind, LV_OPA_COVER, 0);
    lv_obj_set_style_bg_color(s_dot_ind, C(T->primary), 0);

    lv_obj_t *row = ui_box(bar);
    lv_obj_set_size(row, LV_SIZE_CONTENT, TOPBAR_H);
    lv_obj_set_flex_flow(row, LV_FLEX_FLOW_ROW);
    lv_obj_set_flex_align(row, LV_FLEX_ALIGN_END, LV_FLEX_ALIGN_CENTER, LV_FLEX_ALIGN_CENTER);
    lv_obj_set_style_pad_column(row, 12, 0);
    lv_obj_align(row, LV_ALIGN_RIGHT_MID, -10, 0);
    s_ic_usb = topbar_icon(row, LV_SYMBOL_USB, NULL);
    s_ic_wifi = topbar_icon(row, LV_SYMBOL_WIFI, NULL);
    s_ic_ble = topbar_icon(row, LV_SYMBOL_BLUETOOTH, NULL);
    s_bell = topbar_icon(row, LV_SYMBOL_BELL, bell_cb);
    topbar_icon(row, LV_SYMBOL_SETTINGS, gear_cb);
    s_time = ui_label(row, "", &wd_font_20, T->text);
    update_bell();
    ui_conn_changed();
    ui_time_tick();
}

/* ---------------- pagine ---------------- */

/* costruzione al bisogno: con molte pagine costruirle tutte insieme richiedeva decine di secondi e molta memoria */
/* libera il contenuto di una pagina costruita (memoria di LVGL), che si ricostruira' alla prossima visita */
static void unbuild_page(page_t *pg)
{
    if (!pg->built) return;
    const char *type = pg->type;
    if (!strcmp(type, "media")) page_media_reset();
    else if (!strcmp(type, "stats")) page_stats_reset();
    else if (!strcmp(type, "notifications")) page_notif_reset();
    else if (!strcmp(type, "clock")) page_clock_reset();
    else if (!strcmp(type, "claude")) page_claude_reset();
    page_grid_forget(pg->id);
    lv_obj_clean(pg->obj);
    pg->built = false;
}

/* senza limite, dopo aver visitato molte pagine la memoria di LVGL si esauriva e l'interfaccia si bloccava */
static void limit_built(page_t *keep)
{
    for (;;) {
        int built = 0;
        page_t *oldest = NULL;
        for (int i = 0; i < s_npages; i++) {
            page_t *p = &s_pages[i];
            if (!p->built) continue;
            built++;
            if (p != keep && (!oldest || p->last_shown < oldest->last_shown)) oldest = p;
        }
        if (built < KEEP_BUILT || !oldest) return;
        unbuild_page(oldest);
    }
}

static void build_page(page_t *pg)
{
    if (pg->built) return;
    limit_built(pg);
    pg->built = true;
    const char *type = pg->type;
    if (!strcmp(type, "media")) {
        page_media_create(pg->obj);
        if (g_media.valid) page_media_update(&g_media);
        if (g_volume.valid) page_media_volume(&g_volume);
    } else if (!strcmp(type, "stats")) {
        page_stats_create(pg->obj);
        if (g_stats.valid) page_stats_update(&g_stats);
    } else if (!strcmp(type, "notifications")) {
        page_notif_create(pg->obj);
    } else if (!strcmp(type, "clock")) {
        page_clock_create(pg->obj);
    } else if (!strcmp(type, "claude")) {
        page_claude_create(pg->obj, pg->def);
    } else {
        page_grid_create(pg->obj, pg->def);
    }
}

static uint32_t s_show_counter;

static void show_index(int i)
{
    if (i < 0 || i >= s_npages) return;
    s_pages[i].last_shown = ++s_show_counter;
    build_page(&s_pages[i]);
    s_cur = i;
    for (int k = 0; k < s_npages; k++) {
        if (k == i) lv_obj_remove_flag(s_pages[k].obj, LV_OBJ_FLAG_HIDDEN);
        else lv_obj_add_flag(s_pages[k].obj, LV_OBJ_FLAG_HIDDEN);
    }
    lv_label_set_text(s_title, s_pages[i].name);
    strlcpy(s_want_page, s_pages[i].id, sizeof(s_want_page));
    update_dots();
}

void ui_show_page(const char *id)
{
    if (settings_is_open()) settings_close();
    for (int i = 0; i < s_npages; i++) {
        if (strcmp(s_pages[i].id, id) == 0) {
            show_index(i);
            return;
        }
    }
}

static void gesture_cb(lv_event_t *e)
{
    lv_indev_t *indev = lv_indev_active();
    if (!indev || settings_is_open()) return;
    lv_dir_t dir = lv_indev_get_gesture_dir(indev);
    if (s_npages == 0) return;
    /* lo swipe non deve diventare un clic sul pulsante da cui e' partito il dito:
     * al rilascio LVGL invia PRESS_LOST invece di CLICKED */
    if (dir == LV_DIR_LEFT || dir == LV_DIR_RIGHT) lv_indev_wait_release(indev);
    if (dir == LV_DIR_LEFT) show_index((s_cur + 1) % s_npages);
    else if (dir == LV_DIR_RIGHT) show_index((s_cur + s_npages - 1) % s_npages);
}

void ui_local_action(const char *a)
{
    if (s_npages == 0) return;
    if (!strncmp(a, "page:", 5)) {
        ui_show_page(a + 5);
    } else if (!strcmp(a, "page_next")) {
        show_index((s_cur + 1) % s_npages);
    } else if (!strcmp(a, "page_prev")) {
        show_index((s_cur + s_npages - 1) % s_npages);
    } else if (!strcmp(a, "brightness_up") || !strcmp(a, "brightness_down")) {
        int b = g_set.brightness + (a[11] == 'u' ? 10 : -10);
        g_set.brightness = b < 5 ? 5 : b > 100 ? 100 : b;
        board_set_backlight(g_set.brightness);
        store_save_settings();
        proto_send_settings();
        char t[32];
        snprintf(t, sizeof(t), TR("Luminosità %d%%", "Brightness %d%%"), g_set.brightness);
        ui_toast(t);
    } else if (!strcmp(a, "theme_next")) {
        int i = (theme_index(g_set.theme) + 1) % WD_THEME_COUNT;
        strlcpy(g_set.theme, WD_THEMES[i].id, sizeof(g_set.theme));
        store_save_settings();
        proto_send_settings();
        ui_apply_settings();
    } else if (!strcmp(a, "settings")) {
        settings_open();
    } else if (!strcmp(a, "saver")) {
        s_dimmed = true;
        board_set_backlight(g_set.dim_level);
        saver_show();
    }
}

/* layout predefinito (nessuna configurazione dal PC), in italiano e in inglese */
static const char *DEFAULT_LAYOUT_IT =
    "{\"pages\":["
    "{\"id\":\"clock\",\"name\":\"Orologio\",\"type\":\"clock\"},"
    "{\"id\":\"home\",\"name\":\"Pannello\",\"type\":\"grid\",\"cols\":3,\"rows\":2,\"buttons\":["
    "{\"id\":\"l1\",\"pos\":0,\"label\":\"Impostazioni\",\"sym\":\"settings\",\"local\":\"settings\"},"
    "{\"id\":\"l2\",\"pos\":1,\"label\":\"Tema\",\"sym\":\"image\",\"local\":\"theme_next\"},"
    "{\"id\":\"l3\",\"pos\":2,\"label\":\"Salvaschermo\",\"sym\":\"eye_close\",\"local\":\"saver\"},"
    "{\"id\":\"l4\",\"pos\":3,\"label\":\"Luminosità -\",\"sym\":\"minus\",\"local\":\"brightness_down\"},"
    "{\"id\":\"l5\",\"pos\":4,\"label\":\"Luminosità +\",\"sym\":\"plus\",\"local\":\"brightness_up\"},"
    "{\"id\":\"l6\",\"pos\":5,\"label\":\"Notifiche\",\"sym\":\"bell\",\"local\":\"page:notif\"}]},"
    "{\"id\":\"media\",\"name\":\"Media\",\"type\":\"media\"},"
    "{\"id\":\"stats\",\"name\":\"Stato PC\",\"type\":\"stats\"},"
    "{\"id\":\"notif\",\"name\":\"Notifiche\",\"type\":\"notifications\"}]}";

static const char *DEFAULT_LAYOUT_EN =
    "{\"pages\":["
    "{\"id\":\"clock\",\"name\":\"Clock\",\"type\":\"clock\"},"
    "{\"id\":\"home\",\"name\":\"Panel\",\"type\":\"grid\",\"cols\":3,\"rows\":2,\"buttons\":["
    "{\"id\":\"l1\",\"pos\":0,\"label\":\"Settings\",\"sym\":\"settings\",\"local\":\"settings\"},"
    "{\"id\":\"l2\",\"pos\":1,\"label\":\"Theme\",\"sym\":\"image\",\"local\":\"theme_next\"},"
    "{\"id\":\"l3\",\"pos\":2,\"label\":\"Screensaver\",\"sym\":\"eye_close\",\"local\":\"saver\"},"
    "{\"id\":\"l4\",\"pos\":3,\"label\":\"Brightness -\",\"sym\":\"minus\",\"local\":\"brightness_down\"},"
    "{\"id\":\"l5\",\"pos\":4,\"label\":\"Brightness +\",\"sym\":\"plus\",\"local\":\"brightness_up\"},"
    "{\"id\":\"l6\",\"pos\":5,\"label\":\"Notifications\",\"sym\":\"bell\",\"local\":\"page:notif\"}]},"
    "{\"id\":\"media\",\"name\":\"Media\",\"type\":\"media\"},"
    "{\"id\":\"stats\",\"name\":\"PC Stats\",\"type\":\"stats\"},"
    "{\"id\":\"notif\",\"name\":\"Notifications\",\"type\":\"notifications\"}]}";

/* true se il layout in uso e' quello predefinito: si rigenera quando cambia la lingua */
static bool s_default_layout;
static char s_built_lang[4];

static void load_default_layout(void)
{
    if (s_layout) cJSON_Delete(s_layout);
    s_layout = cJSON_Parse(TR(DEFAULT_LAYOUT_IT, DEFAULT_LAYOUT_EN));
    s_default_layout = true;
}

void ui_rebuild(void)
{
    T = theme_get(g_set.theme);
    if (s_default_layout && strcmp(s_built_lang, g_set.lang) != 0) load_default_layout();
    strlcpy(s_built_lang, g_set.lang, sizeof(s_built_lang));
    picker_close();
    if (settings_is_open()) settings_close();
    page_grid_reset();
    page_media_reset();
    page_stats_reset();
    page_notif_reset();
    page_clock_reset();
    page_claude_reset();

    lv_obj_t *old = s_scr;
    s_scr = lv_obj_create(NULL);
    lv_obj_remove_flag(s_scr, LV_OBJ_FLAG_SCROLLABLE);
    lv_obj_set_scrollbar_mode(s_scr, LV_SCROLLBAR_MODE_OFF);
    lv_obj_set_style_bg_color(s_scr, C(T->bg), 0);
    lv_obj_set_style_bg_opa(s_scr, LV_OPA_COVER, 0);
    if (T->bg2 != T->bg) {
        lv_obj_set_style_bg_grad_color(s_scr, C(T->bg2), 0);
        lv_obj_set_style_bg_grad_dir(s_scr, LV_GRAD_DIR_VER, 0);
    }
    lv_obj_add_event_cb(s_scr, gesture_cb, LV_EVENT_GESTURE, NULL);

    s_content = ui_box(s_scr);
    lv_obj_set_size(s_content, 480, CONTENT_H);
    lv_obj_set_pos(s_content, 0, TOPBAR_H);

    s_npages = 0;
    cJSON *pages = cJSON_GetObjectItem(s_layout, "pages");
    cJSON *p;
    cJSON_ArrayForEach(p, pages) {
        if (s_npages >= MAX_PAGES) break;
        cJSON *jid = cJSON_GetObjectItem(p, "id"), *jname = cJSON_GetObjectItem(p, "name"),
              *jtype = cJSON_GetObjectItem(p, "type");
        const char *type = cJSON_IsString(jtype) ? jtype->valuestring : "grid";
        lv_obj_t *obj = ui_box(s_content);
        lv_obj_set_size(obj, 480, CONTENT_H);
        page_t *pg = &s_pages[s_npages++];
        pg->def = p;
        pg->built = false;
        strlcpy(pg->id, cJSON_IsString(jid) ? jid->valuestring : "", sizeof(pg->id));
        strlcpy(pg->name, cJSON_IsString(jname) ? jname->valuestring : "", sizeof(pg->name));
        strlcpy(pg->type, type, sizeof(pg->type));
        pg->obj = obj;
        lv_obj_add_flag(obj, LV_OBJ_FLAG_HIDDEN);
    }

    build_topbar();
    ESP_LOGI(TAG, "%d pagine", s_npages);
    lv_screen_load(s_scr);
    if (old) lv_obj_delete(old);

    /* ripristina la pagina che era visibile */
    int idx = 0;
    for (int i = 0; i < s_npages; i++)
        if (!strcmp(s_pages[i].id, s_want_page)) idx = i;
    if (s_npages) show_index(idx);
}

void ui_set_layout(cJSON *layout)
{
    if (s_layout) cJSON_Delete(s_layout);
    s_layout = layout;
    s_default_layout = false;
    ui_rebuild();
}

void ui_icons_suspend(void)
{
    /* le icone stanno per essere riscritte: si ricostruisce senza (store_icon_get restituisce NULL) */
    ui_rebuild();
}

static void rebuild_async(void *arg)
{
    bool reopen = settings_is_open();
    ui_rebuild();
    if (reopen) settings_open();
}

/* la ricostruzione e' differita: puo' essere chiamata dall'evento di un oggetto che verra' eliminato */
void ui_apply_settings(void)
{
    if (!s_dimmed) board_set_backlight(g_set.brightness);
    if (T != theme_get(g_set.theme) || strcmp(s_built_lang, g_set.lang) != 0) lv_async_call(rebuild_async, NULL);
    else if (settings_is_open()) settings_refresh();
}

void ui_set_state(cJSON *items) { page_grid_set_state(items); }

void ui_set_stats(const wd_stats_t *s)
{
    g_stats = *s;
    page_stats_update(s);
}

void ui_set_media(const wd_media_t *m)
{
    g_media = *m;
    page_media_update(m);
}

void ui_set_volume(const wd_volume_t *v)
{
    g_volume = *v;
    page_media_volume(v);
}

void ui_init(void)
{
    char *saved = store_cfg_load();
    if (saved) {
        s_layout = cJSON_Parse(saved);
        free(saved);
    }
    if (!s_layout) {
        ESP_LOGI(TAG, "nessun layout salvato: uso quello predefinito");
        load_default_layout();
    }
    board_set_backlight(g_set.brightness);
    ui_rebuild();
    lv_timer_create(idle_timer_cb, 1000, NULL);
    for (lv_indev_t *in = lv_indev_get_next(NULL); in; in = lv_indev_get_next(in))
        lv_indev_add_event_cb(in, indev_press_cb, LV_EVENT_PRESSED, NULL);
}
