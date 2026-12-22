namespace WinDisplay.Model;

/// <summary>Temi del pannello (stessi valori di firmware/main/ui_theme.c), per l'anteprima nell'editor.</summary>
public sealed record PanelTheme(string Id, string Name, uint Bg, uint Bg2, uint Surface, uint Surface2, uint Primary,
    uint Accent, uint Text, uint Muted, uint Ok, int Radius, int Border, bool Light, bool Grad);

public static class Themes
{
    public static readonly PanelTheme[] All =
    {
        new("midnight", "Midnight", 0x0B1020, 0x141B34, 0x1B2340, 0x2A3560, 0x7C9CFF, 0x22D3EE, 0xEEF2FF, 0x8A93B8, 0x34D399, 14, 1, false, true),
        new("carbon", "Carbon", 0x000000, 0x000000, 0x161616, 0x2A2A2A, 0xFF8A1F, 0xFFC247, 0xF5F5F5, 0x8C8C8C, 0x4ADE80, 10, 1, false, false),
        new("ocean", "Ocean", 0x03181F, 0x06303B, 0x0A3442, 0x0F4C5E, 0x2DD4BF, 0x38BDF8, 0xE6FFFB, 0x7FB2B5, 0x4ADE80, 16, 0, false, true),
        new("sunset", "Sunset", 0x1A0B2E, 0x3B0F3F, 0x2E1450, 0x4A1D6E, 0xFF7A59, 0xFF3FA4, 0xFFF1F7, 0xB792C9, 0x5EEAD4, 18, 1, false, true),
        new("forest", "Forest", 0x07140D, 0x0D2418, 0x13301F, 0x1D4A30, 0x9BE15D, 0x4ADE80, 0xF0FFF4, 0x86A893, 0x86EFAC, 12, 0, false, true),
        new("rose", "Rose", 0x170A10, 0x2A0F1D, 0x2E1422, 0x4A1F36, 0xF472B6, 0xFDA4AF, 0xFFF0F6, 0xB8899E, 0x6EE7B7, 20, 1, false, false),
        new("nord", "Nordic", 0x2E3440, 0x2E3440, 0x3B4252, 0x4C566A, 0x88C0D0, 0xB48EAD, 0xECEFF4, 0xA3ABB9, 0xA3BE8C, 8, 0, false, false),
        new("paper", "Paper", 0xF3F4F6, 0xE5E7EB, 0xFFFFFF, 0xDDE3EA, 0x2563EB, 0x7C3AED, 0x111827, 0x6B7280, 0x16A34A, 14, 1, true, false),
        new("mono", "Mono", 0x000000, 0x000000, 0x000000, 0x333333, 0xFFFFFF, 0xFFFFFF, 0xFFFFFF, 0x9A9A9A, 0xFFFFFF, 6, 2, false, false),
    };

    public static PanelTheme Get(string id)
    {
        foreach (var t in All) if (t.Id == id) return t;
        return All[0];
    }
}
