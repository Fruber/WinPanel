/* Temi dell'interfaccia */
#include <string.h>
#include "ui_int.h"

const wd_theme_t WD_THEMES[] = {
    {.id = "midnight", .name = "Midnight", .bg = 0x0B1020, .bg2 = 0x141B34, .surface = 0x1B2340, .surface2 = 0x2A3560,
     .primary = 0x7C9CFF, .accent = 0x22D3EE, .text = 0xEEF2FF, .muted = 0x8A93B8, .ok = 0x34D399, .warn = 0xFBBF24,
     .err = 0xF87171, .radius = 14, .border = 1, .grad = true},
    {.id = "carbon", .name = "Carbon", .bg = 0x000000, .bg2 = 0x000000, .surface = 0x161616, .surface2 = 0x2A2A2A,
     .primary = 0xFF8A1F, .accent = 0xFFC247, .text = 0xF5F5F5, .muted = 0x8C8C8C, .ok = 0x4ADE80, .warn = 0xFACC15,
     .err = 0xEF4444, .radius = 10, .border = 1},
    {.id = "ocean", .name = "Ocean", .bg = 0x03181F, .bg2 = 0x06303B, .surface = 0x0A3442, .surface2 = 0x0F4C5E,
     .primary = 0x2DD4BF, .accent = 0x38BDF8, .text = 0xE6FFFB, .muted = 0x7FB2B5, .ok = 0x4ADE80, .warn = 0xFCD34D,
     .err = 0xFB7185, .radius = 16, .border = 0, .grad = true},
    {.id = "sunset", .name = "Sunset", .bg = 0x1A0B2E, .bg2 = 0x3B0F3F, .surface = 0x2E1450, .surface2 = 0x4A1D6E,
     .primary = 0xFF7A59, .accent = 0xFF3FA4, .text = 0xFFF1F7, .muted = 0xB792C9, .ok = 0x5EEAD4, .warn = 0xFFD166,
     .err = 0xFF5D73, .radius = 18, .border = 1, .grad = true},
    {.id = "forest", .name = "Forest", .bg = 0x07140D, .bg2 = 0x0D2418, .surface = 0x13301F, .surface2 = 0x1D4A30,
     .primary = 0x9BE15D, .accent = 0x4ADE80, .text = 0xF0FFF4, .muted = 0x86A893, .ok = 0x86EFAC, .warn = 0xFDE047,
     .err = 0xF87171, .radius = 12, .border = 0, .grad = true},
    {.id = "rose", .name = "Rose", .bg = 0x170A10, .bg2 = 0x2A0F1D, .surface = 0x2E1422, .surface2 = 0x4A1F36,
     .primary = 0xF472B6, .accent = 0xFDA4AF, .text = 0xFFF0F6, .muted = 0xB8899E, .ok = 0x6EE7B7, .warn = 0xFCD34D,
     .err = 0xFB7185, .radius = 20, .border = 1},
    {.id = "nord", .name = "Nordic", .bg = 0x2E3440, .bg2 = 0x2E3440, .surface = 0x3B4252, .surface2 = 0x4C566A,
     .primary = 0x88C0D0, .accent = 0xB48EAD, .text = 0xECEFF4, .muted = 0xA3ABB9, .ok = 0xA3BE8C, .warn = 0xEBCB8B,
     .err = 0xBF616A, .radius = 8, .border = 0},
    {.id = "paper", .name = "Paper", .bg = 0xF3F4F6, .bg2 = 0xE5E7EB, .surface = 0xFFFFFF, .surface2 = 0xDDE3EA,
     .primary = 0x2563EB, .accent = 0x7C3AED, .text = 0x111827, .muted = 0x6B7280, .ok = 0x16A34A, .warn = 0xD97706,
     .err = 0xDC2626, .radius = 14, .border = 1, .light = true},
    {.id = "mono", .name = "Mono", .bg = 0x000000, .bg2 = 0x000000, .surface = 0x000000, .surface2 = 0x333333,
     .primary = 0xFFFFFF, .accent = 0xFFFFFF, .text = 0xFFFFFF, .muted = 0x9A9A9A, .ok = 0xFFFFFF, .warn = 0xFFFFFF,
     .err = 0xFFFFFF, .radius = 6, .border = 2},
};
const int WD_THEME_COUNT = sizeof(WD_THEMES) / sizeof(WD_THEMES[0]);

int theme_index(const char *id)
{
    for (int i = 0; i < WD_THEME_COUNT; i++)
        if (id && strcmp(WD_THEMES[i].id, id) == 0) return i;
    return 0;
}

const wd_theme_t *theme_get(const char *id) { return &WD_THEMES[theme_index(id)]; }
