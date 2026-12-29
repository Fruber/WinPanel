/* Pagine a griglia: pulsanti configurati dal PC */
#include <string.h>
#include "esp_heap_caps.h"
#include "ui_int.h"

#define MAX_BTNS 600   /* pulsanti delle pagine costruite (le pagine non visitate di recente vengono liberate) */
#define MARGIN 8
#define GAP 8

typedef struct {
    char id[24];
    char page[24];
    char local[40];
    lv_obj_t *obj, *icon, *label, *sub, *dot, *badge;
    lv_color_t base;
} btn_t;

static btn_t *s_btns;
static int s_nbtns;
static cJSON *s_state;   /* ultimo stato ricevuto, per le ricostruzioni */

/* simboli integrati di LVGL utilizzabili con "sym" */
static const struct { const char *name, *sym; } SYMS[] = {
    {"audio", LV_SYMBOL_AUDIO}, {"video", LV_SYMBOL_VIDEO}, {"list", LV_SYMBOL_LIST}, {"ok", LV_SYMBOL_OK},
    {"close", LV_SYMBOL_CLOSE}, {"power", LV_SYMBOL_POWER}, {"settings", LV_SYMBOL_SETTINGS}, {"home", LV_SYMBOL_HOME},
    {"download", LV_SYMBOL_DOWNLOAD}, {"drive", LV_SYMBOL_DRIVE}, {"refresh", LV_SYMBOL_REFRESH},
    {"mute", LV_SYMBOL_MUTE}, {"volume_mid", LV_SYMBOL_VOLUME_MID}, {"volume_max", LV_SYMBOL_VOLUME_MAX},
    {"image", LV_SYMBOL_IMAGE}, {"tint", LV_SYMBOL_TINT}, {"prev", LV_SYMBOL_PREV}, {"play", LV_SYMBOL_PLAY},
    {"pause", LV_SYMBOL_PAUSE}, {"stop", LV_SYMBOL_STOP}, {"next", LV_SYMBOL_NEXT}, {"eject", LV_SYMBOL_EJECT},
    {"left", LV_SYMBOL_LEFT}, {"right", LV_SYMBOL_RIGHT}, {"plus", LV_SYMBOL_PLUS}, {"minus", LV_SYMBOL_MINUS},
    {"eye_open", LV_SYMBOL_EYE_OPEN}, {"eye_close", LV_SYMBOL_EYE_CLOSE}, {"warning", LV_SYMBOL_WARNING},
    {"shuffle", LV_SYMBOL_SHUFFLE}, {"up", LV_SYMBOL_UP}, {"down", LV_SYMBOL_DOWN}, {"loop", LV_SYMBOL_LOOP},
    {"directory", LV_SYMBOL_DIRECTORY}, {"upload", LV_SYMBOL_UPLOAD}, {"call", LV_SYMBOL_CALL},
    {"cut", LV_SYMBOL_CUT}, {"copy", LV_SYMBOL_COPY}, {"save", LV_SYMBOL_SAVE}, {"bars", LV_SYMBOL_BARS},
    {"envelope", LV_SYMBOL_ENVELOPE}, {"charge", LV_SYMBOL_CHARGE}, {"paste", LV_SYMBOL_PASTE},
    {"bell", LV_SYMBOL_BELL}, {"keyboard", LV_SYMBOL_KEYBOARD}, {"gps", LV_SYMBOL_GPS}, {"file", LV_SYMBOL_FILE},
    {"wifi", LV_SYMBOL_WIFI}, {"battery", LV_SYMBOL_BATTERY_FULL}, {"usb", LV_SYMBOL_USB},
    {"bluetooth", LV_SYMBOL_BLUETOOTH}, {"trash", LV_SYMBOL_TRASH}, {"edit", LV_SYMBOL_EDIT},
    {"backspace", LV_SYMBOL_BACKSPACE}, {"sd_card", LV_SYMBOL_SD_CARD}, {"new_line", LV_SYMBOL_NEW_LINE},
};

static const char *sym_lookup(const char *name)
{
    for (size_t i = 0; i < sizeof(SYMS) / sizeof(SYMS[0]); i++)
        if (!strcmp(SYMS[i].name, name)) return SYMS[i].sym;
    return NULL;
}

static const char *jstr(cJSON *o, const char *k)
{
    cJSON *v = cJSON_GetObjectItem(o, k);
    return cJSON_IsString(v) ? v->valuestring : "";
}

static int jint(cJSON *o, const char *k, int def)
{
    cJSON *v = cJSON_GetObjectItem(o, k);
    return cJSON_IsNumber(v) ? v->valueint : def;
}

static bool parse_color(const char *s, lv_color_t *out)
{
    if (!s || s[0] != '#' || strlen(s) < 7) return false;
    *out = lv_color_hex(strtoul(s + 1, NULL, 16) & 0xFFFFFF);
    return true;
}

static void send_press(btn_t *b, bool lng)
{
    cJSON *o = cJSON_CreateObject();
    cJSON_AddStringToObject(o, "t", "press");
    cJSON_AddStringToObject(o, "id", b->id);
    cJSON_AddStringToObject(o, "page", b->page);
    if (lng) cJSON_AddBoolToObject(o, "long", true);
    link_send_json(o);
    if (!link_host()[0]) ui_toast(TR("PC non collegato", "PC not connected"));
}

static void btn_cb(lv_event_t *e)
{
    btn_t *b = lv_event_get_user_data(e);
    lv_event_code_t code = lv_event_get_code(e);
    if (code == LV_EVENT_SHORT_CLICKED) {
        if (b->local[0]) ui_local_action(b->local);
        else send_press(b, false);
    } else if (code == LV_EVENT_LONG_PRESSED) {
        if (!b->local[0]) send_press(b, true);
    }
}

static void apply_state(btn_t *b, cJSON *st)
{
    cJSON *on = cJSON_GetObjectItem(st, "on");
    if (cJSON_IsBool(on)) {
        bool v = cJSON_IsTrue(on);
        if (v) {
            lv_obj_remove_flag(b->dot, LV_OBJ_FLAG_HIDDEN);
            lv_obj_set_style_border_color(b->obj, C(T->accent), 0);
            lv_obj_set_style_border_width(b->obj, 2, 0);
        } else {
            lv_obj_add_flag(b->dot, LV_OBJ_FLAG_HIDDEN);
            lv_obj_set_style_border_color(b->obj, T->border ? lv_color_mix(C(T->text), b->base, 40) : b->base, 0);
            lv_obj_set_style_border_width(b->obj, T->border, 0);
        }
    }
    cJSON *label = cJSON_GetObjectItem(st, "label");
    if (cJSON_IsString(label) && b->label) lv_label_set_text(b->label, label->valuestring);
    cJSON *sub = cJSON_GetObjectItem(st, "sub");
    if (cJSON_IsString(sub) && b->sub) {
        lv_label_set_text(b->sub, sub->valuestring);
        if (sub->valuestring[0]) lv_obj_remove_flag(b->sub, LV_OBJ_FLAG_HIDDEN);
        else lv_obj_add_flag(b->sub, LV_OBJ_FLAG_HIDDEN);
    }
    cJSON *badge = cJSON_GetObjectItem(st, "badge");
    if (cJSON_IsString(badge)) {
        if (badge->valuestring[0]) {
            lv_label_set_text(lv_obj_get_child(b->badge, 0), badge->valuestring);
            lv_obj_remove_flag(b->badge, LV_OBJ_FLAG_HIDDEN);
        } else {
            lv_obj_add_flag(b->badge, LV_OBJ_FLAG_HIDDEN);
        }
    }
}

static void make_button(lv_obj_t *page, cJSON *jb, const char *page_id, int cols, int rows, int cw, int ch)
{
    /* posto libero (lasciato da una pagina liberata) o nuovo in fondo: i posti non si spostano mai, perche'
     * l'indirizzo di ogni btn_t e' il dato degli eventi dei suoi pulsanti */
    int slot = -1;
    for (int i = 0; i < s_nbtns; i++)
        if (!s_btns[i].obj) { slot = i; break; }
    if (slot < 0) {
        if (s_nbtns >= MAX_BTNS) return;
        slot = s_nbtns++;
    }
    int pos = jint(jb, "pos", -1);
    if (pos < 0 || pos >= cols * rows) return;
    int w = jint(jb, "w", 1), h = jint(jb, "h", 1);
    int col = pos % cols, row = pos / cols;
    if (w < 1) w = 1;
    if (h < 1) h = 1;
    if (col + w > cols) w = cols - col;
    if (row + h > rows) h = rows - row;

    btn_t *b = &s_btns[slot];
    memset(b, 0, sizeof(*b));
    strlcpy(b->id, jstr(jb, "id"), sizeof(b->id));
    strlcpy(b->page, page_id, sizeof(b->page));
    strlcpy(b->local, jstr(jb, "local"), sizeof(b->local));

    lv_color_t col_bg;
    bool colored = parse_color(jstr(jb, "color"), &col_bg);
    if (!colored) col_bg = C(T->surface);
    b->base = col_bg;
    lv_color_t fg = colored ? ui_contrast(col_bg) : C(T->text);
    lv_color_t icon_col = colored ? fg : C(T->primary);

    lv_obj_t *o = ui_box(page);
    b->obj = o;
    lv_obj_add_flag(o, LV_OBJ_FLAG_CLICKABLE);
    lv_obj_set_pos(o, MARGIN + col * (cw + GAP), 4 + row * (ch + GAP));
    lv_obj_set_size(o, w * cw + (w - 1) * GAP, h * ch + (h - 1) * GAP);
    lv_obj_set_style_radius(o, T->radius, 0);
    lv_obj_set_style_bg_opa(o, LV_OPA_COVER, 0);
    lv_obj_set_style_bg_color(o, col_bg, 0);
    if (T->grad) {
        lv_obj_set_style_bg_grad_color(o, lv_color_darken(col_bg, 40), 0);
        lv_obj_set_style_bg_grad_dir(o, LV_GRAD_DIR_VER, 0);
    }
    lv_obj_set_style_border_width(o, T->border, 0);
    lv_obj_set_style_border_color(o, T->border ? lv_color_mix(C(T->text), col_bg, 40) : col_bg, 0);
    lv_color_t pressed = T->light ? lv_color_darken(col_bg, 50) : lv_color_lighten(col_bg, 60);
    lv_obj_set_style_bg_color(o, pressed, LV_STATE_PRESSED);
    lv_obj_set_style_bg_grad_color(o, pressed, LV_STATE_PRESSED);
    lv_obj_set_style_border_color(o, C(T->primary), LV_STATE_PRESSED);
    lv_obj_set_flex_flow(o, LV_FLEX_FLOW_COLUMN);
    lv_obj_set_flex_align(o, LV_FLEX_ALIGN_CENTER, LV_FLEX_ALIGN_CENTER, LV_FLEX_ALIGN_CENTER);
    lv_obj_set_style_pad_row(o, ch < 80 ? 2 : 6, 0);
    lv_obj_set_style_pad_all(o, 4, 0);
    /* nelle celle strette (6 colonne) piu' spazio orizzontale per le etichette */
    int bw = w * cw + (w - 1) * GAP;
    int padh = bw < 80 ? 1 : 4;
    lv_obj_set_style_pad_hor(o, padh, 0);
    lv_obj_add_event_cb(o, btn_cb, LV_EVENT_SHORT_CLICKED, b);
    lv_obj_add_event_cb(o, btn_cb, LV_EVENT_LONG_PRESSED, b);

    const char *label = jstr(jb, "label");
    const lv_image_dsc_t *img = store_icon_get(jstr(jb, "icon"));
    const char *sym = sym_lookup(jstr(jb, "sym"));
    bool has_icon = img || sym;
    if (img) {
        b->icon = lv_image_create(o);
        lv_image_set_src(b->icon, img);
        if (img->header.cf == LV_COLOR_FORMAT_A8) {
            lv_obj_set_style_image_recolor(b->icon, icon_col, 0);
            lv_obj_set_style_image_recolor_opa(b->icon, LV_OPA_COVER, 0);
        }
        /* nelle celle basse l'icona da 48 px si riduce */
        int avail = (h * ch) - (label[0] ? 26 : 8);
        if (avail < img->header.h && avail > 16) lv_image_set_scale(b->icon, 256 * avail / img->header.h);
    } else if (sym) {
        b->icon = ui_label(o, sym, &lv_font_montserrat_28, 0);
        lv_obj_set_style_text_color(b->icon, icon_col, 0);
    }
    if (label[0] || !has_icon) {
        /* con l'icona: una sola riga (troncata con "...") per non spostare l'icona */
        const lv_font_t *f = has_icon ? (ch < 80 || bw < 130 ? &wd_font_14 : &wd_font_16) : &wd_font_20;
        if (has_icon) {
            /* se l'etichetta non entra nella cella prova un carattere piu' piccolo prima di troncarla */
            int room = bw - 2 * padh - 2 * T->border;
            const lv_font_t *smaller[] = { &wd_font_14, &wd_font_12 };
            for (int i = 0; i < 2; i++) {
                lv_point_t sz;
                lv_text_get_size(&sz, label, f, 0, 0, LV_COORD_MAX, LV_TEXT_FLAG_NONE);
                if (sz.x <= room || f == &wd_font_12) break;
                if (smaller[i]->line_height < f->line_height) f = smaller[i];
            }
        }
        b->label = ui_label(o, label, f, 0);
        lv_obj_set_style_text_color(b->label, fg, 0);
        lv_obj_set_style_text_align(b->label, LV_TEXT_ALIGN_CENTER, 0);
        lv_obj_set_width(b->label, lv_pct(100));
        if (has_icon) {
            lv_label_set_long_mode(b->label, LV_LABEL_LONG_MODE_DOTS);
            lv_obj_set_height(b->label, lv_font_get_line_height(f));
        } else {
            lv_label_set_long_mode(b->label, LV_LABEL_LONG_MODE_WRAP);
        }
    }
    b->sub = ui_label(o, "", &wd_font_14, 0);
    lv_obj_set_style_text_color(b->sub, colored ? fg : C(T->accent), 0);
    lv_obj_add_flag(b->sub, LV_OBJ_FLAG_HIDDEN);

    /* indicatore "attivo" e contatore: fuori dal flusso */
    b->dot = ui_box(o);
    lv_obj_add_flag(b->dot, LV_OBJ_FLAG_IGNORE_LAYOUT | LV_OBJ_FLAG_HIDDEN);
    lv_obj_set_size(b->dot, 10, 10);
    lv_obj_set_style_radius(b->dot, 5, 0);
    lv_obj_set_style_bg_opa(b->dot, LV_OPA_COVER, 0);
    lv_obj_set_style_bg_color(b->dot, C(T->ok), 0);
    lv_obj_align(b->dot, LV_ALIGN_TOP_LEFT, 4, 4);

    b->badge = ui_box(o);
    lv_obj_add_flag(b->badge, LV_OBJ_FLAG_IGNORE_LAYOUT | LV_OBJ_FLAG_HIDDEN);
    lv_obj_set_size(b->badge, LV_SIZE_CONTENT, 20);
    lv_obj_set_style_min_width(b->badge, 20, 0);
    lv_obj_set_style_pad_hor(b->badge, 6, 0);
    lv_obj_set_style_radius(b->badge, 10, 0);
    lv_obj_set_style_bg_opa(b->badge, LV_OPA_COVER, 0);
    lv_obj_set_style_bg_color(b->badge, C(T->err), 0);
    lv_obj_t *bl = ui_label(b->badge, "", &wd_font_14, 0xFFFFFF);
    lv_obj_center(bl);
    lv_obj_align(b->badge, LV_ALIGN_TOP_RIGHT, 2, -2);

    cJSON *st = s_state ? cJSON_GetObjectItem(s_state, b->id) : NULL;
    if (st) apply_state(b, st);
}

/* griglia di pulsanti in un contenitore alto "height" (rows = 0: dal layout) */
void page_grid_fill(lv_obj_t *p, cJSON *page, int height, int force_rows)
{
    if (!s_btns) s_btns = heap_caps_calloc(MAX_BTNS, sizeof(btn_t), MALLOC_CAP_SPIRAM);
    int cols = jint(page, "cols", 4), rows = force_rows ? force_rows : jint(page, "rows", 3);
    if (cols < 1) cols = 1;
    if (cols > 8) cols = 8;
    if (rows < 1) rows = 1;
    if (rows > 6) rows = 6;
    int cw = (480 - 2 * MARGIN - (cols - 1) * GAP) / cols;
    int ch = (height - 4 - MARGIN - (rows - 1) * GAP) / rows;
    const char *pid = jstr(page, "id");
    cJSON *jb;
    cJSON_ArrayForEach(jb, cJSON_GetObjectItem(page, "buttons")) make_button(p, jb, pid, cols, rows, cw, ch);
}

lv_obj_t *page_grid_create(lv_obj_t *parent, cJSON *page)
{
    lv_obj_t *p = ui_box(parent);
    lv_obj_set_size(p, 480, CONTENT_H);
    page_grid_fill(p, page, CONTENT_H, 0);
    return p;
}

void page_grid_set_state(cJSON *items)
{
    if (!s_state) s_state = cJSON_CreateObject();
    cJSON *it;
    cJSON_ArrayForEach(it, items) {
        if (!it->string) continue;
        /* unione con lo stato precedente dello stesso pulsante */
        cJSON *prev = cJSON_GetObjectItem(s_state, it->string);
        if (!prev) {
            prev = cJSON_CreateObject();
            cJSON_AddItemToObject(s_state, it->string, prev);
        }
        cJSON *f;
        cJSON_ArrayForEach(f, it) {
            if (!f->string) continue;
            cJSON_DeleteItemFromObject(prev, f->string);
            cJSON_AddItemToObject(prev, f->string, cJSON_Duplicate(f, true));
        }
        for (int i = 0; i < s_nbtns; i++)
            if (s_btns[i].obj && !strcmp(s_btns[i].id, it->string)) apply_state(&s_btns[i], it);
    }
}

void page_grid_reset(void) { s_nbtns = 0; }

/* la pagina e' stata liberata: i suoi posti tornano disponibili */
void page_grid_forget(const char *page_id)
{
    for (int i = 0; i < s_nbtns; i++)
        if (s_btns[i].obj && !strcmp(s_btns[i].page, page_id)) memset(&s_btns[i], 0, sizeof(btn_t));
}
