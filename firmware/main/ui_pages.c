/* Pagine integrate: Media, Stato PC, Notifiche, Orologio */
#include <stdio.h>
#include <string.h>
#include "esp_timer.h"
#include "ui_int.h"

static void fmt_time(char *buf, size_t n, int s)
{
    if (s < 0) s = 0;
    if (s >= 3600) snprintf(buf, n, "%d:%02d:%02d", s / 3600, (s / 60) % 60, s % 60);
    else snprintf(buf, n, "%d:%02d", s / 60, s % 60);
}

/* =============================== MEDIA =============================== */

static lv_obj_t *m_app, *m_title, *m_artist, *m_bar, *m_pos, *m_dur, *m_play, *m_play_lbl;
static lv_obj_t *m_vol, *m_vol_lbl, *m_mute, *m_mic;
static int64_t m_vol_touch;   /* ultimo movimento dello slider: gli aggiornamenti dal PC aspettano */
static int64_t m_last_send;
static int m_pos_s, m_dur_s;
static bool m_playing;

static void media_cmd_cb(lv_event_t *e) { ui_send_cmd(lv_event_get_user_data(e), 0, false); }

static void vol_cb(lv_event_t *e)
{
    lv_event_code_t code = lv_event_get_code(e);
    int v = lv_slider_get_value(m_vol);
    lv_label_set_text_fmt(m_vol_lbl, "%d%%", v);
    int64_t now = esp_timer_get_time() / 1000;
    m_vol_touch = now;
    if (code == LV_EVENT_RELEASED || now - m_last_send > 120) {
        m_last_send = now;
        ui_send_cmd("volume.set", v, true);
    }
}

static void set_toggle_style(lv_obj_t *b, bool on)
{
    lv_obj_set_style_bg_color(b, C(on ? T->err : T->surface2), 0);
}

lv_obj_t *page_media_create(lv_obj_t *parent)
{
    lv_obj_t *p = ui_box(parent);
    lv_obj_set_size(p, 480, CONTENT_H);

    lv_obj_t *card = ui_card(p);
    lv_obj_set_pos(card, 8, 4);
    lv_obj_set_size(card, 356, CONTENT_H - 12);
    lv_obj_set_style_pad_all(card, 16, 0);

    m_app = ui_label(card, TR("Nessuna riproduzione", "Nothing playing"), &wd_font_14, T->muted);
    lv_obj_set_pos(m_app, 0, 0);
    m_title = ui_label(card, "", &wd_font_28, T->text);
    lv_obj_set_width(m_title, 324);
    lv_label_set_long_mode(m_title, LV_LABEL_LONG_MODE_SCROLL_CIRCULAR);
    lv_obj_set_pos(m_title, 0, 22);
    m_artist = ui_label(card, "", &wd_font_20, T->primary);
    lv_obj_set_width(m_artist, 324);
    lv_label_set_long_mode(m_artist, LV_LABEL_LONG_MODE_DOTS);
    lv_obj_set_pos(m_artist, 0, 60);

    m_bar = lv_bar_create(card);
    lv_obj_set_size(m_bar, 324, 6);
    lv_obj_set_pos(m_bar, 0, 104);
    lv_obj_set_style_bg_color(m_bar, C(T->surface2), 0);
    lv_obj_set_style_bg_opa(m_bar, LV_OPA_COVER, 0);
    lv_obj_set_style_bg_color(m_bar, C(T->primary), LV_PART_INDICATOR);
    lv_bar_set_range(m_bar, 0, 1000);
    m_pos = ui_label(card, "", &wd_font_14, T->muted);
    lv_obj_set_pos(m_pos, 0, 116);
    m_dur = ui_label(card, "", &wd_font_14, T->muted);
    lv_obj_align(m_dur, LV_ALIGN_TOP_RIGHT, 0, 116);

    lv_obj_t *row = ui_box(card);
    lv_obj_set_size(row, 324, 90);
    lv_obj_align(row, LV_ALIGN_BOTTOM_MID, 0, 0);
    lv_obj_set_flex_flow(row, LV_FLEX_FLOW_ROW);
    lv_obj_set_flex_align(row, LV_FLEX_ALIGN_SPACE_EVENLY, LV_FLEX_ALIGN_CENTER, LV_FLEX_ALIGN_CENTER);
    lv_obj_t *b = ui_round_btn(row, LV_SYMBOL_PREV, 60, T->surface2, T->text);
    lv_obj_add_event_cb(b, media_cmd_cb, LV_EVENT_CLICKED, "media.prev");
    m_play = ui_round_btn(row, LV_SYMBOL_PLAY, 80, T->primary, 0);
    m_play_lbl = lv_obj_get_child(m_play, 0);
    lv_obj_set_style_text_color(m_play_lbl, ui_contrast(C(T->primary)), 0);
    lv_obj_add_event_cb(m_play, media_cmd_cb, LV_EVENT_CLICKED, "media.playpause");
    b = ui_round_btn(row, LV_SYMBOL_NEXT, 60, T->surface2, T->text);
    lv_obj_add_event_cb(b, media_cmd_cb, LV_EVENT_CLICKED, "media.next");

    /* volume */
    lv_obj_t *vc = ui_card(p);
    lv_obj_set_pos(vc, 372, 4);
    lv_obj_set_size(vc, 100, CONTENT_H - 12);
    m_vol_lbl = ui_label(vc, "--", &wd_font_16, T->text);
    lv_obj_align(m_vol_lbl, LV_ALIGN_TOP_MID, 0, 10);
    m_vol = lv_slider_create(vc);
    lv_obj_set_size(m_vol, 26, 140);
    lv_obj_align(m_vol, LV_ALIGN_TOP_MID, 0, 40);
    lv_slider_set_range(m_vol, 0, 100);
    lv_obj_set_style_bg_color(m_vol, C(T->surface2), 0);
    lv_obj_set_style_bg_color(m_vol, C(T->primary), LV_PART_INDICATOR);
    lv_obj_set_style_bg_color(m_vol, C(T->text), LV_PART_KNOB);
    lv_obj_set_style_pad_all(m_vol, 2, LV_PART_KNOB);
    lv_obj_set_ext_click_area(m_vol, 14);
    lv_obj_remove_flag(m_vol, LV_OBJ_FLAG_GESTURE_BUBBLE);
    lv_obj_add_event_cb(m_vol, vol_cb, LV_EVENT_VALUE_CHANGED, NULL);
    lv_obj_add_event_cb(m_vol, vol_cb, LV_EVENT_RELEASED, NULL);
    m_mute = ui_round_btn(vc, LV_SYMBOL_MUTE, 40, T->surface2, T->text);
    lv_obj_align(m_mute, LV_ALIGN_BOTTOM_LEFT, 4, -4);
    lv_obj_add_event_cb(m_mute, media_cmd_cb, LV_EVENT_CLICKED, "volume.mute");
    /* microfono: non c'e' un simbolo dedicato, si usa una "M" */
    m_mic = ui_round_btn(vc, "MIC", 40, T->surface2, T->text);
    lv_obj_set_style_text_font(lv_obj_get_child(m_mic, 0), &wd_font_14, 0);
    lv_obj_align(m_mic, LV_ALIGN_BOTTOM_RIGHT, -4, -4);
    lv_obj_add_event_cb(m_mic, media_cmd_cb, LV_EVENT_CLICKED, "mic.mute");
    return p;
}

static void media_draw_pos(void)
{
    if (!m_bar) return;
    char a[16], b[16];
    if (m_dur_s > 0) {
        lv_bar_set_value(m_bar, m_pos_s * 1000 / m_dur_s, LV_ANIM_OFF);
        fmt_time(a, sizeof(a), m_pos_s);
        fmt_time(b, sizeof(b), m_dur_s);
        lv_label_set_text(m_pos, a);
        lv_label_set_text(m_dur, b);
    } else {
        lv_bar_set_value(m_bar, 0, LV_ANIM_OFF);
        lv_label_set_text(m_pos, "");
        lv_label_set_text(m_dur, "");
    }
}

void page_media_update(const wd_media_t *m)
{
    m_pos_s = m->pos;
    m_dur_s = m->dur;
    m_playing = m->playing;
    if (!m_title) return;
    if (m->valid) {
        lv_label_set_text(m_app, m->app[0] ? m->app : TR("Multimedia", "Media"));
        lv_label_set_text(m_title, m->title[0] ? m->title : "—");
        lv_label_set_text(m_artist, m->artist);
    } else {
        lv_label_set_text(m_app, TR("Nessuna riproduzione", "Nothing playing"));
        lv_label_set_text(m_title, "");
        lv_label_set_text(m_artist, "");
    }
    lv_label_set_text(m_play_lbl, m->playing ? LV_SYMBOL_PAUSE : LV_SYMBOL_PLAY);
    media_draw_pos();
}

void page_media_tick(void)
{
    if (m_playing && m_dur_s > 0 && m_pos_s < m_dur_s) {
        m_pos_s++;
        media_draw_pos();
    }
}

void page_media_volume(const wd_volume_t *v)
{
    if (!m_vol) return;
    if (esp_timer_get_time() / 1000 - m_vol_touch > 1500 && !lv_obj_has_state(m_vol, LV_STATE_PRESSED)) {
        lv_slider_set_value(m_vol, v->volume, LV_ANIM_OFF);
        lv_label_set_text_fmt(m_vol_lbl, "%d%%", v->volume);
    }
    set_toggle_style(m_mute, v->mute);
    set_toggle_style(m_mic, v->mic_mute);
}

void page_media_reset(void)
{
    m_app = m_title = m_artist = m_bar = m_pos = m_dur = m_play = m_play_lbl = NULL;
    m_vol = m_vol_lbl = m_mute = m_mic = NULL;
}

/* =============================== STATO PC =============================== */

#define HIST 40
static lv_obj_t *s_arc[4], *s_arc_val[4], *s_chart, *s_net, *s_ram, *s_up, *s_host;
static lv_chart_series_t *s_ser_cpu, *s_ser_ram;
static const char *ARC_NAMES_IT[4] = {"CPU", "RAM", "GPU", "Disco"};
static const char *ARC_NAMES_EN[4] = {"CPU", "RAM", "GPU", "Disk"};

static void fmt_rate(char *buf, size_t n, double bps)
{
    if (bps >= 1e6) snprintf(buf, n, "%d.%d MB/s", (int)(bps / 1e6), (int)(bps / 1e5) % 10);
    else if (bps >= 1e3) snprintf(buf, n, "%d KB/s", (int)(bps / 1e3));
    else snprintf(buf, n, "%d B/s", (int)bps);
}

lv_obj_t *page_stats_create(lv_obj_t *parent)
{
    lv_obj_t *p = ui_box(parent);
    lv_obj_set_size(p, 480, CONTENT_H);
    uint32_t cols[4] = {T->primary, T->accent, T->ok, T->warn};
    for (int i = 0; i < 4; i++) {
        lv_obj_t *c = ui_card(p);
        lv_obj_set_size(c, 110, 126);
        lv_obj_set_pos(c, 8 + i * 118, 4);
        s_arc[i] = lv_arc_create(c);
        lv_obj_set_size(s_arc[i], 86, 86);
        lv_obj_align(s_arc[i], LV_ALIGN_TOP_MID, 0, 8);
        lv_arc_set_rotation(s_arc[i], 135);
        lv_arc_set_bg_angles(s_arc[i], 0, 270);
        lv_arc_set_range(s_arc[i], 0, 100);
        lv_arc_set_value(s_arc[i], 0);
        lv_obj_remove_style(s_arc[i], NULL, LV_PART_KNOB);
        lv_obj_remove_flag(s_arc[i], LV_OBJ_FLAG_CLICKABLE);
        lv_obj_set_style_arc_width(s_arc[i], 9, 0);
        lv_obj_set_style_arc_width(s_arc[i], 9, LV_PART_INDICATOR);
        lv_obj_set_style_arc_color(s_arc[i], C(T->surface2), 0);
        lv_obj_set_style_arc_color(s_arc[i], C(cols[i]), LV_PART_INDICATOR);
        s_arc_val[i] = ui_label(s_arc[i], "--", &wd_font_20, T->text);
        lv_obj_center(s_arc_val[i]);
        lv_obj_t *n = ui_label(c, TR(ARC_NAMES_IT, ARC_NAMES_EN)[i], &wd_font_14, T->muted);
        lv_obj_align(n, LV_ALIGN_BOTTOM_MID, 0, -6);
    }

    lv_obj_t *cc = ui_card(p);
    lv_obj_set_pos(cc, 8, 138);
    lv_obj_set_size(cc, 282, CONTENT_H - 146);
    lv_obj_t *t = ui_label(cc, "CPU / RAM", &wd_font_14, T->muted);
    lv_obj_set_pos(t, 10, 6);
    s_chart = lv_chart_create(cc);
    lv_obj_set_size(s_chart, 262, CONTENT_H - 146 - 34);
    lv_obj_set_pos(s_chart, 10, 26);
    lv_chart_set_type(s_chart, LV_CHART_TYPE_LINE);
    lv_chart_set_point_count(s_chart, HIST);
    lv_chart_set_axis_range(s_chart, LV_CHART_AXIS_PRIMARY_Y, 0, 100);
    lv_chart_set_div_line_count(s_chart, 3, 0);
    lv_obj_set_style_bg_opa(s_chart, LV_OPA_TRANSP, 0);
    lv_obj_set_style_border_width(s_chart, 0, 0);
    lv_obj_set_style_pad_all(s_chart, 0, 0);
    lv_obj_set_style_line_color(s_chart, C(T->surface2), 0);
    lv_obj_set_style_width(s_chart, 0, LV_PART_INDICATOR);
    lv_obj_set_style_height(s_chart, 0, LV_PART_INDICATOR);
    lv_obj_set_style_line_width(s_chart, 2, LV_PART_ITEMS);
    s_ser_cpu = lv_chart_add_series(s_chart, C(T->primary), LV_CHART_AXIS_PRIMARY_Y);
    s_ser_ram = lv_chart_add_series(s_chart, C(T->accent), LV_CHART_AXIS_PRIMARY_Y);
    lv_chart_set_all_values(s_chart, s_ser_cpu, LV_CHART_POINT_NONE);
    lv_chart_set_all_values(s_chart, s_ser_ram, LV_CHART_POINT_NONE);

    lv_obj_t *ic = ui_card(p);
    lv_obj_set_pos(ic, 298, 138);
    lv_obj_set_size(ic, 174, CONTENT_H - 146);
    lv_obj_set_style_pad_all(ic, 10, 0);
    lv_obj_set_flex_flow(ic, LV_FLEX_FLOW_COLUMN);
    lv_obj_set_style_pad_row(ic, 4, 0);
    s_host = ui_label(ic, TR("PC non collegato", "PC not connected"), &wd_font_16, T->text);
    lv_obj_set_width(s_host, 154);
    lv_label_set_long_mode(s_host, LV_LABEL_LONG_MODE_DOTS);
    s_net = ui_label(ic, "", &wd_font_14, T->muted);
    s_ram = ui_label(ic, "", &wd_font_14, T->muted);
    s_up = ui_label(ic, "", &wd_font_14, T->muted);
    return p;
}

void page_stats_update(const wd_stats_t *s)
{
    if (!s_chart) return;
    int v[4] = {s->cpu, s->ram, s->gpu, s->disk};
    for (int i = 0; i < 4; i++) {
        if (v[i] >= 0) {
            lv_arc_set_value(s_arc[i], v[i]);
            lv_label_set_text_fmt(s_arc_val[i], "%d%%", v[i]);
        } else {
            lv_arc_set_value(s_arc[i], 0);
            lv_label_set_text(s_arc_val[i], "--");
        }
    }
    if (s->cpu >= 0) lv_chart_set_next_value(s_chart, s_ser_cpu, s->cpu);
    if (s->ram >= 0) lv_chart_set_next_value(s_chart, s_ser_ram, s->ram);
    lv_label_set_text(s_host, s->host[0] ? s->host : "PC");
    char up[24], dn[24];
    fmt_rate(up, sizeof(up), s->up);
    fmt_rate(dn, sizeof(dn), s->down);
    lv_label_set_text_fmt(s_net, LV_SYMBOL_DOWNLOAD " %s\n" LV_SYMBOL_UPLOAD " %s", dn, up);
    if (s->ram_total > 0)
        lv_label_set_text_fmt(s_ram, "RAM %d.%d / %d GB", s->ram_used / 1024, (s->ram_used % 1024) * 10 / 1024,
                              (s->ram_total + 512) / 1024);
    long u = s->uptime;
    char up_s[48];
    snprintf(up_s, sizeof(up_s), TR("Acceso da %ldg %ldh %ldm", "Up %ldd %ldh %ldm"), u / 86400, (u / 3600) % 24, (u / 60) % 60);
    if (s->cpu_temp > 0) lv_label_set_text_fmt(s_up, "%s\nCPU %d °C", up_s, s->cpu_temp);
    else lv_label_set_text(s_up, up_s);
}

void page_stats_reset(void)
{
    memset(s_arc, 0, sizeof(s_arc));
    s_chart = s_net = s_ram = s_up = s_host = NULL;
}

/* =============================== NOTIFICHE =============================== */

static lv_obj_t *n_list, *n_count;

static void notif_click_cb(lv_event_t *e)
{
    const char *id = lv_event_get_user_data(e);
    char copy[40];
    strlcpy(copy, id, sizeof(copy));
    notif_remove(copy);
}

static void clear_all_cb(lv_event_t *e) { notif_remove(NULL); }

lv_obj_t *page_notif_create(lv_obj_t *parent)
{
    lv_obj_t *p = ui_box(parent);
    lv_obj_set_size(p, 480, CONTENT_H);
    n_count = ui_label(p, "", &wd_font_16, T->muted);
    lv_obj_set_pos(n_count, 14, 8);
    lv_obj_t *clr = ui_box(p);
    lv_obj_add_flag(clr, LV_OBJ_FLAG_CLICKABLE);
    lv_obj_set_size(clr, LV_SIZE_CONTENT, 30);
    lv_obj_set_style_pad_hor(clr, 14, 0);
    lv_obj_set_style_radius(clr, 15, 0);
    lv_obj_set_style_bg_opa(clr, LV_OPA_COVER, 0);
    lv_obj_set_style_bg_color(clr, C(T->surface2), 0);
    lv_obj_set_style_bg_color(clr, C(T->err), LV_STATE_PRESSED);
    lv_obj_t *cl = ui_label(clr, TR(LV_SYMBOL_TRASH "  Cancella tutte", LV_SYMBOL_TRASH "  Clear all"), &wd_font_14, T->text);
    lv_obj_center(cl);
    lv_obj_align(clr, LV_ALIGN_TOP_RIGHT, -8, 2);
    lv_obj_add_event_cb(clr, clear_all_cb, LV_EVENT_CLICKED, NULL);

    n_list = ui_box(p);
    lv_obj_set_size(n_list, 480, CONTENT_H - 40);
    lv_obj_set_pos(n_list, 0, 38);
    lv_obj_add_flag(n_list, LV_OBJ_FLAG_SCROLLABLE);
    lv_obj_set_scroll_dir(n_list, LV_DIR_VER);
    lv_obj_set_scrollbar_mode(n_list, LV_SCROLLBAR_MODE_ACTIVE);
    lv_obj_set_flex_flow(n_list, LV_FLEX_FLOW_COLUMN);
    lv_obj_set_style_pad_hor(n_list, 8, 0);
    lv_obj_set_style_pad_bottom(n_list, 8, 0);
    lv_obj_set_style_pad_row(n_list, 6, 0);
    page_notif_refresh();
    return p;
}

void page_notif_refresh(void)
{
    if (!n_list) return;
    lv_obj_clean(n_list);
    int n = notif_count();
    if (n == 0) lv_label_set_text(n_count, TR("Nessuna notifica", "No notifications"));
    else if (n == 1) lv_label_set_text(n_count, TR("1 notifica", "1 notification"));
    else lv_label_set_text_fmt(n_count, TR("%d notifiche", "%d notifications"), n);
    if (n == 0) {
        lv_obj_t *e = ui_label(n_list, LV_SYMBOL_BELL, &lv_font_montserrat_48, T->surface2);
        lv_obj_set_width(e, lv_pct(100));
        lv_obj_set_style_text_align(e, LV_TEXT_ALIGN_CENTER, 0);
        lv_obj_set_style_pad_top(e, 60, 0);
        return;
    }
    struct tm now;
    bool have_now = clock_local(&now);
    for (int i = 0; i < n; i++) {
        const wd_notif_t *nt = notif_get(i);
        lv_obj_t *c = ui_card(n_list);
        lv_obj_add_flag(c, LV_OBJ_FLAG_CLICKABLE);
        lv_obj_add_flag(c, LV_OBJ_FLAG_SCROLL_ON_FOCUS);
        lv_obj_set_size(c, lv_pct(100), LV_SIZE_CONTENT);
        lv_obj_set_style_pad_all(c, 10, 0);
        lv_obj_set_style_pad_left(c, 14, 0);
        lv_obj_set_style_border_side(c, LV_BORDER_SIDE_LEFT, 0);
        lv_obj_set_style_border_width(c, 4, 0);
        lv_obj_set_style_border_color(c, C(T->primary), 0);
        lv_obj_set_style_bg_color(c, C(T->surface2), LV_STATE_PRESSED);
        lv_obj_set_flex_flow(c, LV_FLEX_FLOW_COLUMN);
        lv_obj_set_style_pad_row(c, 2, 0);
        lv_obj_add_event_cb(c, notif_click_cb, LV_EVENT_CLICKED, (void *)nt->id);
        lv_obj_t *head = ui_label(c, nt->app[0] ? nt->app : TR("Notifica", "Notification"), &wd_font_14, T->primary);
        if (have_now && nt->ts > 0) {
            struct tm tm;
            clock_local_at(nt->ts, &tm);
            lv_obj_t *tl = ui_label(c, "", &wd_font_14, T->muted);
            lv_label_set_text_fmt(tl, "%02d:%02d", tm.tm_hour, tm.tm_min);
            lv_obj_add_flag(tl, LV_OBJ_FLAG_IGNORE_LAYOUT);
            lv_obj_align(tl, LV_ALIGN_TOP_RIGHT, 0, 0);
        }
        (void)head;
        if (nt->title[0]) {
            lv_obj_t *l = ui_label(c, nt->title, &wd_font_16, T->text);
            lv_obj_set_width(l, lv_pct(100));
            lv_label_set_long_mode(l, LV_LABEL_LONG_MODE_DOTS);
        }
        if (nt->body[0]) {
            lv_obj_t *l = ui_label(c, nt->body, &wd_font_14, T->muted);
            lv_obj_set_width(l, lv_pct(100));
            lv_obj_set_style_max_height(l, 36, 0);
            lv_label_set_long_mode(l, LV_LABEL_LONG_MODE_DOTS);
        }
    }
}

void page_notif_reset(void) { n_list = n_count = NULL; }

/* =============================== OROLOGIO =============================== */

static lv_obj_t *k_time, *k_date, *k_info, *k_sec;

lv_obj_t *page_clock_create(lv_obj_t *parent)
{
    lv_obj_t *p = ui_box(parent);
    lv_obj_set_size(p, 480, CONTENT_H);
    lv_obj_t *col = ui_box(p);
    lv_obj_set_size(col, 460, LV_SIZE_CONTENT);
    lv_obj_set_flex_flow(col, LV_FLEX_FLOW_COLUMN);
    lv_obj_set_flex_align(col, LV_FLEX_ALIGN_CENTER, LV_FLEX_ALIGN_CENTER, LV_FLEX_ALIGN_CENTER);
    lv_obj_set_style_pad_row(col, 4, 0);
    lv_obj_align(col, LV_ALIGN_CENTER, 0, -10);
    k_time = ui_label(col, "--:--", &wd_font_96, T->text);
    k_sec = lv_bar_create(col);
    lv_obj_set_size(k_sec, 220, 4);
    lv_bar_set_range(k_sec, 0, 59);
    lv_obj_set_style_bg_color(k_sec, C(T->surface2), 0);
    lv_obj_set_style_bg_color(k_sec, C(T->primary), LV_PART_INDICATOR);
    k_date = ui_label(col, "", &wd_font_20, T->muted);
    lv_obj_set_style_pad_top(k_date, 8, 0);
    k_info = ui_label(col, "", &wd_font_16, T->primary);
    lv_obj_set_width(k_info, 440);
    lv_obj_set_style_text_align(k_info, LV_TEXT_ALIGN_CENTER, 0);
    lv_label_set_long_mode(k_info, LV_LABEL_LONG_MODE_DOTS);
    page_clock_tick();
    return p;
}

void page_media_tick(void);

void page_clock_tick(void)
{
    page_media_tick();
    if (!k_time) return;
    struct tm tm;
    if (clock_local(&tm)) {
        lv_label_set_text_fmt(k_time, "%02d:%02d", tm.tm_hour, tm.tm_min);
        char date[56];
        ui_fmt_date(date, sizeof(date), &tm, true);
        lv_label_set_text(k_date, date);
        lv_bar_set_value(k_sec, tm.tm_sec, LV_ANIM_OFF);
    } else {
        lv_label_set_text(k_time, "--:--");
        lv_label_set_text(k_date, TR("In attesa del PC...", "Waiting for the PC..."));
    }
    if (g_media.valid && g_media.playing)
        lv_label_set_text_fmt(k_info, LV_SYMBOL_AUDIO "  %s%s%s", g_media.title, g_media.artist[0] ? " - " : "", g_media.artist);
    else if (g_stats.valid)
        lv_label_set_text_fmt(k_info, "CPU %d%%   RAM %d%%", g_stats.cpu, g_stats.ram);
    else
        lv_label_set_text(k_info, "");
}

void page_clock_reset(void) { k_time = k_date = k_info = k_sec = NULL; }
