/* Pagina Claude Code: stato della sessione (dagli hook), attivita' in corso, consumo e pulsanti di controllo */
#include <stdio.h>
#include <string.h>
#include "ui_int.h"

wd_claude_t g_claude;

/* altezze: schede in alto, riga dell'attivita', riga dei token, pulsanti (70 px) */
#define TOP_H 124
#define ACT_Y (TOP_H + 8)
#define ACT_H 36
#define INFO_Y (ACT_Y + ACT_H + 6)
#define BTN_Y 200   /* da qui in giu' i pulsanti: deve coincidere con l'anteprima dell'editor */

static lv_obj_t *c_dot, *c_state, *c_project, *c_detail, *c_more, *c_act, *c_act_icon;
static lv_obj_t *c_info;

lv_obj_t *page_claude_create(lv_obj_t *parent, cJSON *page)
{
    lv_obj_t *p = ui_box(parent);
    lv_obj_set_size(p, 480, CONTENT_H);

    /* stato */
    lv_obj_t *sc = ui_card(p);
    lv_obj_set_pos(sc, 8, 4);
    lv_obj_set_size(sc, 464, TOP_H);
    lv_obj_set_style_pad_all(sc, 12, 0);
    c_dot = ui_box(sc);
    lv_obj_set_size(c_dot, 14, 14);
    lv_obj_set_style_radius(c_dot, 7, 0);
    lv_obj_set_style_bg_opa(c_dot, LV_OPA_COVER, 0);
    lv_obj_set_pos(c_dot, 0, 6);
    c_state = ui_label(sc, "", &wd_font_20, T->text);
    lv_obj_set_pos(c_state, 22, 0);
    c_project = ui_label(sc, "", &wd_font_16, T->text);
    lv_obj_set_width(c_project, 440);
    lv_label_set_long_mode(c_project, LV_LABEL_LONG_MODE_DOTS);
    lv_obj_set_height(c_project, lv_font_get_line_height(&wd_font_16));
    lv_obj_set_pos(c_project, 0, 30);
    c_detail = ui_label(sc, "", &wd_font_14, T->muted);
    lv_obj_set_width(c_detail, 440);
    lv_label_set_long_mode(c_detail, LV_LABEL_LONG_MODE_DOTS);
    lv_obj_set_height(c_detail, 2 * lv_font_get_line_height(&wd_font_14));
    lv_obj_set_pos(c_detail, 0, 52);
    c_more = ui_label(sc, "", &wd_font_14, T->accent);
    lv_obj_align(c_more, LV_ALIGN_BOTTOM_LEFT, 0, 0);


    /* cosa sta facendo adesso */
    lv_obj_t *ac = ui_card(p);
    lv_obj_set_pos(ac, 8, ACT_Y);
    lv_obj_set_size(ac, 464, ACT_H);
    lv_obj_set_style_pad_hor(ac, 12, 0);
    c_act_icon = ui_label(ac, LV_SYMBOL_PLAY, &lv_font_montserrat_14, T->primary);
    lv_obj_align(c_act_icon, LV_ALIGN_LEFT_MID, 0, 0);
    c_act = ui_label(ac, "", &wd_font_16, T->text);
    lv_obj_set_width(c_act, 420);
    lv_label_set_long_mode(c_act, LV_LABEL_LONG_MODE_DOTS);
    lv_obj_set_height(c_act, lv_font_get_line_height(&wd_font_16));
    lv_obj_align(c_act, LV_ALIGN_LEFT_MID, 22, 0);

    /* consumo */
    c_info = ui_label(p, "", &wd_font_14, T->muted);
    lv_obj_set_width(c_info, 464);
    lv_label_set_long_mode(c_info, LV_LABEL_LONG_MODE_DOTS);
    lv_obj_set_pos(c_info, 10, INFO_Y);

    /* pulsanti di controllo configurabili: una riga */
    lv_obj_t *strip = ui_box(p);
    lv_obj_set_size(strip, 480, CONTENT_H - BTN_Y);
    lv_obj_set_pos(strip, 0, BTN_Y);
    page_grid_fill(strip, page, CONTENT_H - BTN_Y, 1);

    page_claude_update(&g_claude);
    return p;
}

static void fmt_tokens(char *b, size_t n, long t)
{
    if (t >= 1000000) snprintf(b, n, "%ld.%ldM", t / 1000000, (t / 100000) % 10);
    else if (t >= 1000) snprintf(b, n, "%ldk", t / 1000);
    else snprintf(b, n, "%ld", t);
}

void page_claude_update(const wd_claude_t *c)
{
    if (!c_state) return;
    const char *st = c->valid ? c->state : "idle";
    uint32_t col = T->muted;
    const char *txt = TR("Inattivo", "Idle");
    if (!strcmp(st, "working")) { col = T->primary; txt = TR("Al lavoro", "Working"); }
    else if (!strcmp(st, "waiting")) { col = T->warn; txt = TR("Aspetta te", "Waiting for you"); }
    else if (!strcmp(st, "done")) { col = T->ok; txt = TR("Ha finito", "Done"); }
    lv_obj_set_style_bg_color(c_dot, C(col), 0);
    lv_label_set_text(c_state, txt);
    lv_obj_set_style_text_color(c_state, C(col), 0);
    lv_label_set_text(c_project, c->valid && c->project[0] ? c->project : TR("Nessuna sessione", "No session"));
    lv_label_set_text(c_detail, c->valid ? c->detail : TR("Installa l'integrazione dall'app WinPanel", "Install the integration from the WinPanel app"));
    const char *act = c->valid && c->activity[0] ? c->activity : TR("Nessuna attività", "No activity");
    lv_label_set_text(c_act, act);
    lv_label_set_text(c_act_icon, !strcmp(st, "working") ? LV_SYMBOL_PLAY : !strcmp(st, "waiting") ? LV_SYMBOL_BELL
                                  : !strcmp(st, "done") ? LV_SYMBOL_OK : LV_SYMBOL_PAUSE);
    lv_obj_set_style_text_color(c_act_icon, C(col), 0);
    if (c->sessions > 1) lv_label_set_text_fmt(c_more, TR("%d sessioni aperte", "%d open sessions"), c->sessions);
    else lv_label_set_text(c_more, "");


    char today[16], h5[16], ctx[40] = "";
    fmt_tokens(today, sizeof(today), c->tokens_today);
    fmt_tokens(h5, sizeof(h5), c->tokens_5h);
    if (c->ctx >= 0) snprintf(ctx, sizeof(ctx), TR("  ·  contesto %d%%", "  ·  context %d%%"), c->ctx);
    if (c->valid)
        lv_label_set_text_fmt(c_info, TR("Token oggi %s  ·  ultime 5 ore %s%s%s%s", "Tokens today %s  ·  last 5 hours %s%s%s%s"), today, h5, ctx, c->model[0] ? "  ·  " : "", c->model);
    else
        lv_label_set_text(c_info, "");
}

void page_claude_reset(void)
{
    c_dot = c_state = c_project = c_detail = c_more = c_act = c_act_icon = NULL;
    c_info = NULL;
}
