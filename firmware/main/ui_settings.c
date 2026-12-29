/* Impostazioni sul pannello: tema, luminosita', spegnimento, informazioni sui collegamenti */
#include <stdio.h>
#include <string.h>
#include "board.h"
#include "esp_app_desc.h"
#include "esp_heap_caps.h"
#include "esp_system.h"
#include "ui_int.h"

static lv_obj_t *s_root, *s_info, *s_bright_lbl, *s_dim_lbl;

bool settings_is_open(void) { return s_root != NULL; }

void settings_close(void)
{
    if (s_root) lv_obj_delete_async(s_root);
    s_root = NULL;
    s_info = NULL;
}

static void back_cb(lv_event_t *e) { settings_close(); }

static void changed(void)
{
    store_save_settings();
    proto_send_settings();
}

static void theme_cb(lv_event_t *e)
{
    int i = (int)(intptr_t)lv_event_get_user_data(e);
    strlcpy(g_set.theme, WD_THEMES[i].id, sizeof(g_set.theme));
    changed();
    ui_apply_settings();   /* ricostruzione differita, le impostazioni si riaprono */
}

static void bright_cb(lv_event_t *e)
{
    lv_obj_t *s = lv_event_get_target_obj(e);
    g_set.brightness = lv_slider_get_value(s);
    board_set_backlight(g_set.brightness);
    lv_label_set_text_fmt(s_bright_lbl, "%d%%", g_set.brightness);
    if (lv_event_get_code(e) == LV_EVENT_RELEASED) changed();
}

static void dimlevel_cb(lv_event_t *e)
{
    lv_obj_t *s = lv_event_get_target_obj(e);
    g_set.dim_level = lv_slider_get_value(s);
    lv_label_set_text_fmt(s_dim_lbl, "%d%%", g_set.dim_level);
    if (lv_event_get_code(e) == LV_EVENT_RELEASED) changed();
}

static const uint16_t DIM_VALUES[] = {0, 30, 60, 120, 300, 600};
static const char *DIM_MAP_IT[] = {"Mai", "30 s", "1 min", "2 min", "5 min", "10 min", ""};
static const char *DIM_MAP_EN[] = {"Never", "30 s", "1 min", "2 min", "5 min", "10 min", ""};

static void dimafter_cb(lv_event_t *e)
{
    lv_obj_t *m = lv_event_get_target_obj(e);
    uint32_t i = lv_buttonmatrix_get_selected_button(m);
    if (i < 6) {
        g_set.dim_after = DIM_VALUES[i];
        changed();
    }
}

static void reboot_cb(lv_event_t *e) { esp_restart(); }

static lv_obj_t *section(lv_obj_t *parent, const char *title)
{
    lv_obj_t *l = ui_label(parent, title, &wd_font_14, T->primary);
    lv_obj_set_style_pad_top(l, 6, 0);
    lv_obj_t *c = ui_card(parent);
    lv_obj_set_size(c, lv_pct(100), LV_SIZE_CONTENT);
    lv_obj_set_style_pad_all(c, 12, 0);
    return c;
}

static lv_obj_t *slider_row(lv_obj_t *parent, const char *name, int min, int max, int val, lv_event_cb_t cb,
                            lv_obj_t **lbl)
{
    lv_obj_t *row = ui_box(parent);
    lv_obj_set_size(row, lv_pct(100), 40);
    lv_obj_t *n = ui_label(row, name, &wd_font_16, T->text);
    lv_obj_align(n, LV_ALIGN_LEFT_MID, 0, 0);
    lv_obj_t *s = lv_slider_create(row);
    lv_obj_set_size(s, 200, 10);
    lv_obj_align(s, LV_ALIGN_RIGHT_MID, -60, 0);
    lv_slider_set_range(s, min, max);
    lv_slider_set_value(s, val, LV_ANIM_OFF);
    lv_obj_set_style_bg_color(s, C(T->surface2), 0);
    lv_obj_set_style_bg_color(s, C(T->primary), LV_PART_INDICATOR);
    lv_obj_set_style_bg_color(s, C(T->text), LV_PART_KNOB);
    lv_obj_set_ext_click_area(s, 14);
    lv_obj_remove_flag(s, LV_OBJ_FLAG_GESTURE_BUBBLE);
    lv_obj_add_event_cb(s, cb, LV_EVENT_VALUE_CHANGED, NULL);
    lv_obj_add_event_cb(s, cb, LV_EVENT_RELEASED, NULL);
    *lbl = ui_label(row, "", &wd_font_16, T->muted);
    lv_label_set_text_fmt(*lbl, "%d%%", val);
    lv_obj_align(*lbl, LV_ALIGN_RIGHT_MID, 0, 0);
    return row;
}

void settings_refresh(void)
{
    if (!s_info) return;
    const char *ws = TR("spento", "off");
    switch (wifi_tr_state()) {
    case WIFI_CONNECTING: ws = TR("connessione...", "connecting..."); break;
    case WIFI_CONNECTED: ws = TR("connesso", "connected"); break;
    case WIFI_FAILED: ws = TR("errore", "error"); break;
    default: break;
    }
    char wifi[96];
    if (g_set.ssid[0]) snprintf(wifi, sizeof(wifi), "%s (%s) %s", g_set.ssid, ws, wifi_tr_ip());
    else snprintf(wifi, sizeof(wifi), "%s", TR("non configurato", "not configured"));
    const char *host = link_host();
    lv_label_set_text_fmt(s_info,
                          TR("Nome:  %s\n"
                             "Firmware:  %s\n"
                             "PC:  %s\n"
                             "USB:  %s\n"
                             "WiFi:  %s%s\n"
                             "Bluetooth:  %s\n"
                             "Icone:  %d\n"
                             "Memoria libera:  %d KB interna, %d KB PSRAM",
                             "Name:  %s\n"
                             "Firmware:  %s\n"
                             "PC:  %s\n"
                             "USB:  %s\n"
                             "WiFi:  %s%s\n"
                             "Bluetooth:  %s\n"
                             "Icons:  %d\n"
                             "Free memory:  %d KB internal, %d KB PSRAM"),
                          g_set.name, esp_app_get_description()->version, host[0] ? host : TR("non collegato", "not connected"),
                          link_active(TR_USB) ? TR("attiva", "active") : "-", wifi, link_active(TR_TCP) ? TR(" - attiva", " - active") : "",
                          !ble_tr_enabled() ? TR("spento", "off") : link_active(TR_BLE) ? TR("attivo", "active")
                          : ble_tr_connected() ? TR("collegato", "connected") : TR("visibile", "visible"),
                          store_icons_count(), (int)(heap_caps_get_free_size(MALLOC_CAP_INTERNAL) / 1024),
                          (int)(heap_caps_get_free_size(MALLOC_CAP_SPIRAM) / 1024));
}

void settings_open(void)
{
    if (s_root) return;
    s_root = ui_box(lv_layer_top());
    lv_obj_set_size(s_root, 480, 320);
    lv_obj_add_flag(s_root, LV_OBJ_FLAG_CLICKABLE);
    lv_obj_set_style_bg_color(s_root, C(T->bg), 0);
    lv_obj_set_style_bg_opa(s_root, LV_OPA_COVER, 0);

    lv_obj_t *head = ui_box(s_root);
    lv_obj_set_size(head, 480, TOPBAR_H);
    lv_obj_t *back = ui_box(head);
    lv_obj_add_flag(back, LV_OBJ_FLAG_CLICKABLE);
    lv_obj_set_size(back, 200, TOPBAR_H);
    lv_obj_add_event_cb(back, back_cb, LV_EVENT_CLICKED, NULL);
    lv_obj_t *bl = ui_label(back, TR(LV_SYMBOL_LEFT "  Impostazioni", LV_SYMBOL_LEFT "  Settings"), &wd_font_20, T->text);
    lv_obj_align(bl, LV_ALIGN_LEFT_MID, 12, 0);

    lv_obj_t *body = ui_box(s_root);
    lv_obj_set_size(body, 480, 320 - TOPBAR_H);
    lv_obj_set_pos(body, 0, TOPBAR_H);
    lv_obj_add_flag(body, LV_OBJ_FLAG_SCROLLABLE);
    lv_obj_set_scroll_dir(body, LV_DIR_VER);
    lv_obj_set_scrollbar_mode(body, LV_SCROLLBAR_MODE_ACTIVE);
    lv_obj_set_flex_flow(body, LV_FLEX_FLOW_COLUMN);
    lv_obj_set_style_pad_hor(body, 10, 0);
    lv_obj_set_style_pad_bottom(body, 12, 0);
    lv_obj_set_style_pad_row(body, 6, 0);

    /* temi */
    lv_obj_t *tc = section(body, TR("TEMA", "THEME"));
    lv_obj_set_flex_flow(tc, LV_FLEX_FLOW_ROW_WRAP);
    lv_obj_set_style_pad_row(tc, 8, 0);
    lv_obj_set_style_pad_column(tc, 8, 0);
    int cur = theme_index(g_set.theme);
    for (int i = 0; i < WD_THEME_COUNT; i++) {
        const wd_theme_t *th = &WD_THEMES[i];
        lv_obj_t *b = ui_box(tc);
        lv_obj_add_flag(b, LV_OBJ_FLAG_CLICKABLE);
        lv_obj_set_size(b, 134, 58);
        lv_obj_set_style_radius(b, th->radius / 2 + 4, 0);
        lv_obj_set_style_bg_opa(b, LV_OPA_COVER, 0);
        lv_obj_set_style_bg_color(b, C(th->bg), 0);
        lv_obj_set_style_bg_grad_color(b, C(th->surface2), 0);
        lv_obj_set_style_bg_grad_dir(b, LV_GRAD_DIR_HOR, 0);
        lv_obj_set_style_border_width(b, i == cur ? 3 : 1, 0);
        lv_obj_set_style_border_color(b, C(i == cur ? T->primary : T->surface2), 0);
        lv_obj_t *dot1 = ui_box(b);
        lv_obj_set_size(dot1, 14, 14);
        lv_obj_set_style_radius(dot1, 7, 0);
        lv_obj_set_style_bg_opa(dot1, LV_OPA_COVER, 0);
        lv_obj_set_style_bg_color(dot1, C(th->primary), 0);
        lv_obj_align(dot1, LV_ALIGN_TOP_RIGHT, -26, 8);
        lv_obj_t *dot2 = ui_box(b);
        lv_obj_set_size(dot2, 14, 14);
        lv_obj_set_style_radius(dot2, 7, 0);
        lv_obj_set_style_bg_opa(dot2, LV_OPA_COVER, 0);
        lv_obj_set_style_bg_color(dot2, C(th->accent), 0);
        lv_obj_align(dot2, LV_ALIGN_TOP_RIGHT, -8, 8);
        lv_obj_t *n = ui_label(b, th->name, &wd_font_16, th->text);
        lv_obj_align(n, LV_ALIGN_BOTTOM_LEFT, 10, -8);
        lv_obj_add_event_cb(b, theme_cb, LV_EVENT_CLICKED, (void *)(intptr_t)i);
    }

    /* schermo */
    lv_obj_t *sc = section(body, TR("SCHERMO", "SCREEN"));
    lv_obj_set_flex_flow(sc, LV_FLEX_FLOW_COLUMN);
    slider_row(sc, TR("Luminosità", "Brightness"), 5, 100, g_set.brightness, bright_cb, &s_bright_lbl);
    slider_row(sc, TR("In attesa", "Dimmed"), 0, 50, g_set.dim_level, dimlevel_cb, &s_dim_lbl);
    lv_obj_t *l = ui_label(sc, TR("Salvaschermo dopo", "Screensaver after"), &wd_font_16, T->text);
    (void)l;
    lv_obj_t *bm = lv_buttonmatrix_create(sc);
    lv_buttonmatrix_set_map(bm, TR(DIM_MAP_IT, DIM_MAP_EN));
    lv_buttonmatrix_set_button_ctrl_all(bm, LV_BUTTONMATRIX_CTRL_CHECKABLE);
    lv_buttonmatrix_set_one_checked(bm, true);
    int sel = 0;
    for (int i = 0; i < 6; i++)
        if (DIM_VALUES[i] == g_set.dim_after) sel = i;
    lv_buttonmatrix_set_button_ctrl(bm, sel, LV_BUTTONMATRIX_CTRL_CHECKED);
    lv_obj_set_size(bm, lv_pct(100), 44);
    lv_obj_set_style_bg_opa(bm, LV_OPA_TRANSP, 0);
    lv_obj_set_style_border_width(bm, 0, 0);
    lv_obj_set_style_pad_all(bm, 0, 0);
    lv_obj_set_style_pad_column(bm, 4, 0);
    lv_obj_set_style_bg_color(bm, C(T->surface2), LV_PART_ITEMS);
    lv_obj_set_style_bg_color(bm, C(T->primary), LV_PART_ITEMS | LV_STATE_CHECKED);
    lv_obj_set_style_text_color(bm, C(T->text), LV_PART_ITEMS);
    lv_obj_set_style_text_color(bm, ui_contrast(C(T->primary)), LV_PART_ITEMS | LV_STATE_CHECKED);
    lv_obj_set_style_text_font(bm, &wd_font_14, LV_PART_ITEMS);
    lv_obj_set_style_radius(bm, 8, LV_PART_ITEMS);
    lv_obj_set_style_shadow_width(bm, 0, LV_PART_ITEMS);
    lv_obj_remove_flag(bm, LV_OBJ_FLAG_GESTURE_BUBBLE);
    lv_obj_add_event_cb(bm, dimafter_cb, LV_EVENT_VALUE_CHANGED, NULL);

    /* informazioni */
    lv_obj_t *ic = section(body, TR("COLLEGAMENTI", "CONNECTIONS"));
    s_info = ui_label(ic, "", &wd_font_14, T->text);
    lv_obj_set_style_text_line_space(s_info, 4, 0);
    lv_obj_t *hint = ui_label(ic, TR("WiFi, Bluetooth e nome si configurano dall'app WinPanel sul PC.",
                                      "WiFi, Bluetooth and name are set from the WinPanel app on the PC."), &wd_font_14, T->muted);
    lv_obj_set_width(hint, lv_pct(100));
    lv_label_set_long_mode(hint, LV_LABEL_LONG_MODE_WRAP);
    lv_obj_set_flex_flow(ic, LV_FLEX_FLOW_COLUMN);
    lv_obj_set_style_pad_row(ic, 8, 0);
    settings_refresh();

    lv_obj_t *rb = ui_box(body);
    lv_obj_add_flag(rb, LV_OBJ_FLAG_CLICKABLE);
    lv_obj_set_size(rb, lv_pct(100), 44);
    lv_obj_set_style_radius(rb, T->radius, 0);
    lv_obj_set_style_bg_opa(rb, LV_OPA_COVER, 0);
    lv_obj_set_style_bg_color(rb, C(T->surface2), 0);
    lv_obj_set_style_bg_color(rb, C(T->err), LV_STATE_PRESSED);
    lv_obj_t *rl = ui_label(rb, TR(LV_SYMBOL_REFRESH "  Riavvia pannello", LV_SYMBOL_REFRESH "  Restart panel"), &wd_font_16, T->text);
    lv_obj_center(rl);
    lv_obj_add_event_cb(rb, reboot_cb, LV_EVENT_LONG_PRESSED, NULL);
    lv_obj_t *rh = ui_label(body, TR("Tieni premuto per riavviare", "Hold to restart"), &wd_font_14, T->muted);
    (void)rh;
}
