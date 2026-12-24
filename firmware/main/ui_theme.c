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
    {.id = "aurora", .name = "Aurora", .bg = 0x0A0F1F, .bg2 = 0x10233A, .surface = 0x14213D, .surface2 = 0x1E3354,
     .primary = 0x4ADE80, .accent = 0xA78BFA, .text = 0xECFDF5, .muted = 0x8AA3B8, .ok = 0x4ADE80, .warn = 0xFACC15,
     .err = 0xF87171, .radius = 16, .border = 0, .grad = true},
    {.id = "ember", .name = "Ember", .bg = 0x1A0F0A, .bg2 = 0x2B140C, .surface = 0x33190F, .surface2 = 0x4A2414,
     .primary = 0xF59E0B, .accent = 0xEF4444, .text = 0xFFF4E6, .muted = 0xC2A38A, .ok = 0x84CC16, .warn = 0xFBBF24,
     .err = 0xF87171, .radius = 12, .border = 1, .grad = true},
    {.id = "neon", .name = "Neon", .bg = 0x05010F, .bg2 = 0x0F0524, .surface = 0x140A2E, .surface2 = 0x2A1650,
     .primary = 0x00F0FF, .accent = 0xFF2BD6, .text = 0xF5F3FF, .muted = 0x9C8FC9, .ok = 0x39FF88, .warn = 0xFFE600,
     .err = 0xFF3B6B, .radius = 10, .border = 1, .grad = true},
    {.id = "amethyst", .name = "Amethyst", .bg = 0x140B22, .bg2 = 0x22123A, .surface = 0x2A1846, .surface2 = 0x40246A,
     .primary = 0xC084FC, .accent = 0x67E8F9, .text = 0xF5EDFF, .muted = 0xA892C4, .ok = 0x6EE7B7, .warn = 0xFCD34D,
     .err = 0xFB7185, .radius = 18, .border = 0, .grad = true},
    {.id = "slate", .name = "Slate", .bg = 0x1E2229, .bg2 = 0x1E2229, .surface = 0x2A2F38, .surface2 = 0x3A414D,
     .primary = 0x60A5FA, .accent = 0xF472B6, .text = 0xE5E7EB, .muted = 0x9CA3AF, .ok = 0x4ADE80, .warn = 0xFBBF24,
     .err = 0xF87171, .radius = 10, .border = 0},
    {.id = "matrix", .name = "Matrix", .bg = 0x000500, .bg2 = 0x000500, .surface = 0x041A08, .surface2 = 0x0A3315,
     .primary = 0x22FF55, .accent = 0x9BFF5C, .text = 0xC8FFD2, .muted = 0x5FA36E, .ok = 0x22FF55, .warn = 0xE6FF3C,
     .err = 0xFF5555, .radius = 4, .border = 1},
    {.id = "arctic", .name = "Arctic", .bg = 0xEEF6FB, .bg2 = 0xDCEBF5, .surface = 0xFFFFFF, .surface2 = 0xD3E4F0,
     .primary = 0x0284C7, .accent = 0x14B8A6, .text = 0x0F172A, .muted = 0x64748B, .ok = 0x059669, .warn = 0xD97706,
     .err = 0xDC2626, .radius = 16, .border = 1, .light = true},
    {.id = "sand", .name = "Sand", .bg = 0xF7F1E8, .bg2 = 0xEDE3D3, .surface = 0xFFFBF5, .surface2 = 0xE4D8C4,
     .primary = 0xB45309, .accent = 0x0F766E, .text = 0x292524, .muted = 0x78716C, .ok = 0x15803D, .warn = 0xC2410C,
     .err = 0xB91C1C, .radius = 14, .border = 1, .light = true},
};
const int WD_THEME_COUNT = sizeof(WD_THEMES) / sizeof(WD_THEMES[0]);

int theme_index(const char *id)
{
    for (int i = 0; i < WD_THEME_COUNT; i++)
        if (id && strcmp(WD_THEMES[i].id, id) == 0) return i;
    return 0;
}

const wd_theme_t *theme_get(const char *id) { return &WD_THEMES[theme_index(id)]; }
