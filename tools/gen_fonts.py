#!/usr/bin/env python3
"""Genera i font LVGL 9 (lv_font_fmt_txt, 4 bpp, senza kerning) con ASCII + Latin-1 + punteggiatura tipografica,
cosi' il pannello mostra le lettere accentate di titoli, notifiche e nomi dei brani.

Uso:  python tools/gen_fonts.py
Fonte: tools/fonts/Montserrat-Medium.ttf (SIL Open Font License, vedi tools/fonts/license).
Uscita: firmware/main/fonts/wd_font_<size>.c e wd_fonts.h. Richiede Pillow.
I simboli LV_SYMBOL_* arrivano dal font Montserrat integrato in LVGL impostato come fallback.
"""
import os

from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
TTF = os.path.join(ROOT, "tools", "fonts", "Montserrat-Medium.ttf")
OUT = os.path.join(ROOT, "firmware", "main", "fonts")

# (dimensione, font LVGL integrato usato come fallback per i simboli)
SIZES = [(12, 14, None), (14, 14, None), (16, 16, None), (20, 20, None), (28, 28, None), (48, 48, None),
         (96, 48, "0123456789:")]   # solo cifre per l'orologio grande

CODEPOINTS = list(range(0x20, 0x7F)) + list(range(0xA0, 0x100)) + [
    0x152, 0x153, 0x160, 0x161, 0x178, 0x17D, 0x17E,  # Œ œ Š š Ÿ Ž ž
    0x2013, 0x2014, 0x2018, 0x2019, 0x201A, 0x201C, 0x201D, 0x201E,  # – — ‘ ’ ‚ “ ” „
    0x2022, 0x2026, 0x2030, 0x2039, 0x203A, 0x20AC, 0x2122,  # • … ‰ ‹ › € ™
]


def ranges(cps):
    out, start, prev = [], cps[0], cps[0]
    for c in cps[1:]:
        if c != prev + 1:
            out.append((start, prev))
            start = c
        prev = c
    out.append((start, prev))
    return out


def gen(size, fallback, charset=None):
    font = ImageFont.truetype(TTF, size)
    ascent, descent = font.getmetrics()
    bitmap = bytearray()
    glyphs = []
    cps = []
    for cp in (sorted(ord(c) for c in charset) if charset else CODEPOINTS):
        ch = chr(cp)
        try:
            mask = font.getmask(ch)
        except Exception:
            continue
        cps.append(cp)
        adv = round(font.getlength(ch) * 16)
        # disegno su una tela ampia con l'origine (sinistra, linea di base) in (pad, pad + size) e ritaglio stretto
        pad = size
        canvas = Image.new("L", (size * 4, size * 3), 0)
        ImageDraw.Draw(canvas).text((pad, pad + size), ch, font=font, fill=255, anchor="ls")
        bb = canvas.getbbox()
        if not bb:
            glyphs.append((len(bitmap), adv, 0, 0, 0, 0))
            continue
        x0, y0, x1, y1 = bb
        w, h = x1 - x0, y1 - y0
        l, b = x0 - pad, y1 - (pad + size)
        img = canvas.crop(bb)
        px = list(img.get_flattened_data()) if hasattr(img, "get_flattened_data") else list(img.getdata())
        nib = [p >> 4 for p in px]
        if len(nib) % 2:
            nib.append(0)
        start = len(bitmap)
        for i in range(0, len(nib), 2):
            bitmap.append((nib[i] << 4) | nib[i + 1])
        glyphs.append((start, adv, w, h, l, -b))

    name = f"wd_font_{size}"
    lines = []
    lines.append(f"/* Generato da tools/gen_fonts.py: Montserrat Medium {size}px, 4 bpp, Latin-1. Non modificare. */")
    lines.append('#include "lvgl.h"\n')
    lines.append("static LV_ATTRIBUTE_LARGE_CONST const uint8_t glyph_bitmap[] = {")
    for i in range(0, len(bitmap), 16):
        lines.append("    " + ", ".join(f"0x{b:02x}" for b in bitmap[i:i + 16]) + ",")
    if not bitmap:
        lines.append("    0")
    lines.append("};\n")
    lines.append("static const lv_font_fmt_txt_glyph_dsc_t glyph_dsc[] = {")
    lines.append("    {.bitmap_index = 0, .adv_w = 0, .box_w = 0, .box_h = 0, .ofs_x = 0, .ofs_y = 0},")
    for (bi, adv, w, h, ox, oy) in glyphs:
        lines.append(f"    {{.bitmap_index = {bi}, .adv_w = {adv}, .box_w = {w}, .box_h = {h}, .ofs_x = {ox}, .ofs_y = {oy}}},")
    lines.append("};\n")
    lines.append("static const lv_font_fmt_txt_cmap_t cmaps[] = {")
    gid = 1
    rs = ranges(cps)
    for (a, b) in rs:
        n = b - a + 1
        lines.append(f"    {{.range_start = {a}, .range_length = {n}, .glyph_id_start = {gid}, .unicode_list = NULL, "
                     f".glyph_id_ofs_list = NULL, .list_length = 0, .type = LV_FONT_FMT_TXT_CMAP_FORMAT0_TINY}},")
        gid += n
    lines.append("};\n")
    lines.append("static const lv_font_fmt_txt_dsc_t font_dsc = {")
    lines.append("    .glyph_bitmap = glyph_bitmap, .glyph_dsc = glyph_dsc, .cmaps = cmaps, .kern_dsc = NULL,")
    lines.append(f"    .kern_scale = 0, .cmap_num = {len(rs)}, .bpp = 4, .kern_classes = 0, .bitmap_format = 0,")
    lines.append("};\n")
    lines.append(f"const lv_font_t {name} = {{")
    lines.append("    .get_glyph_dsc = lv_font_get_glyph_dsc_fmt_txt,")
    lines.append("    .get_glyph_bitmap = lv_font_get_bitmap_fmt_txt,")
    lines.append(f"    .line_height = {ascent + descent},")
    lines.append(f"    .base_line = {descent},")
    lines.append("    .subpx = LV_FONT_SUBPX_NONE,")
    lines.append("    .underline_position = -1,")
    lines.append("    .underline_thickness = 1,")
    lines.append("    .dsc = &font_dsc,")
    lines.append(f"    .fallback = &lv_font_montserrat_{fallback},")
    lines.append("};")
    with open(os.path.join(OUT, name + ".c"), "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(lines) + "\n")
    return name


def main():
    os.makedirs(OUT, exist_ok=True)
    names = [gen(s, fb, cs) for s, fb, cs in SIZES]
    with open(os.path.join(OUT, "wd_fonts.h"), "w", encoding="utf-8", newline="\n") as f:
        f.write("#pragma once\n#include \"lvgl.h\"\n\n")
        for n in names:
            f.write(f"extern const lv_font_t {n};\n")
    print("generati:", ", ".join(names))


if __name__ == "__main__":
    main()
