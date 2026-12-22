using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace WinDisplay.Services;

/// <summary>Simulazione di tastiera con SendInput: combinazioni ("Ctrl+Shift+Esc") e testo Unicode.</summary>
public static class InputSim
{
    [StructLayout(LayoutKind.Sequential)]
    struct INPUT
    {
        public uint type;
        public InputUnion u;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT
    {
        public int dx, dy;
        public uint mouseData, dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KEYBDINPUT
    {
        public ushort wVk, wScan;
        public uint dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    const uint INPUT_KEYBOARD = 1;
    const uint KEYEVENTF_EXTENDEDKEY = 0x1, KEYEVENTF_KEYUP = 0x2, KEYEVENTF_UNICODE = 0x4;

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint n, INPUT[] inputs, int size);

    [DllImport("user32.dll")]
    static extern short VkKeyScanW(char ch);

    static readonly Dictionary<string, ushort> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ctrl"] = 0x11, ["control"] = 0x11, ["ctrl_l"] = 0xA2, ["ctrl_r"] = 0xA3,
        ["shift"] = 0x10, ["alt"] = 0x12, ["altgr"] = 0xA5, ["win"] = 0x5B, ["windows"] = 0x5B,
        ["enter"] = 0x0D, ["invio"] = 0x0D, ["return"] = 0x0D, ["esc"] = 0x1B, ["escape"] = 0x1B,
        ["tab"] = 0x09, ["space"] = 0x20, ["spazio"] = 0x20, ["backspace"] = 0x08, ["delete"] = 0x2E, ["del"] = 0x2E, ["canc"] = 0x2E,
        ["insert"] = 0x2D, ["ins"] = 0x2D, ["home"] = 0x24, ["end"] = 0x23, ["fine"] = 0x23, ["pageup"] = 0x21, ["pgup"] = 0x21,
        ["pagedown"] = 0x22, ["pgdn"] = 0x22, ["up"] = 0x26, ["down"] = 0x28, ["left"] = 0x25, ["right"] = 0x27,
        ["su"] = 0x26, ["giu"] = 0x28, ["sinistra"] = 0x25, ["destra"] = 0x27,
        ["printscreen"] = 0x2C, ["prtsc"] = 0x2C, ["stamp"] = 0x2C, ["pause"] = 0x13, ["capslock"] = 0x14, ["numlock"] = 0x90,
        ["scrolllock"] = 0x91, ["apps"] = 0x5D, ["menu"] = 0x5D,
        ["volumeup"] = 0xAF, ["volumedown"] = 0xAE, ["volumemute"] = 0xAD,
        ["medianext"] = 0xB0, ["mediaprev"] = 0xB1, ["mediastop"] = 0xB2, ["mediaplaypause"] = 0xB3,
        ["browserback"] = 0xA6, ["browserforward"] = 0xA7, ["browserrefresh"] = 0xA8, ["browserhome"] = 0xAC,
        ["mail"] = 0xB4, ["calculator"] = 0xB7,
        ["num0"] = 0x60, ["num1"] = 0x61, ["num2"] = 0x62, ["num3"] = 0x63, ["num4"] = 0x64, ["num5"] = 0x65,
        ["num6"] = 0x66, ["num7"] = 0x67, ["num8"] = 0x68, ["num9"] = 0x69, ["multiply"] = 0x6A, ["add"] = 0x6B,
        ["subtract"] = 0x6D, ["decimal"] = 0x6E, ["divide"] = 0x6F,
        ["plus"] = 0xBB, ["minus"] = 0xBD, ["comma"] = 0xBC, ["period"] = 0xBE,
    };

    static readonly HashSet<ushort> Extended = new()
    {
        0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2D, 0x2E, 0x5B, 0x5C, 0x5D, 0x6F, 0xA3, 0xA5, 0x90, 0x2C,
        0xAD, 0xAE, 0xAF, 0xB0, 0xB1, 0xB2, 0xB3, 0xA6, 0xA7, 0xA8, 0xAC, 0xB4, 0xB7,
    };

    static INPUT Key(ushort vk, bool up) => new()
    {
        type = INPUT_KEYBOARD,
        u = new InputUnion
        {
            ki = new KEYBDINPUT
            {
                wVk = vk,
                dwFlags = (up ? KEYEVENTF_KEYUP : 0) | (Extended.Contains(vk) ? KEYEVENTF_EXTENDEDKEY : 0),
            },
        },
    };

    /// <summary>Converte un nome di tasto in virtual key; null se sconosciuto.</summary>
    public static ushort? ParseKey(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return null;
        if (Names.TryGetValue(name, out var vk)) return vk;
        if (name.Length > 1 && (name[0] == 'F' || name[0] == 'f') && int.TryParse(name[1..], out var f) && f is >= 1 and <= 24)
            return (ushort)(0x70 + f - 1);
        if (name.Length == 1)
        {
            char c = char.ToUpperInvariant(name[0]);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9') return c;
            short s = VkKeyScanW(name[0]);
            if (s != -1) return (ushort)(s & 0xFF);
        }
        return null;
    }

    /// <summary>Premi una combinazione: "Ctrl+Shift+S". Piu' combinazioni separate da spazio vengono premute in sequenza.</summary>
    public static void SendCombo(string combos)
    {
        foreach (var combo in combos.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            // "+" come tasto: "Ctrl++" -> Ctrl e "+"
            var parts = combo.EndsWith("++") ? combo[..^2].Split('+').Append("plus").ToList() : combo.Split('+').ToList();
            var keys = new List<ushort>();
            foreach (var p in parts.Where(p => p.Length > 0))
            {
                var vk = ParseKey(p) ?? throw new ArgumentException($"tasto sconosciuto: {p}");
                keys.Add(vk);
            }
            var inputs = new List<INPUT>();
            foreach (var k in keys) inputs.Add(Key(k, false));
            foreach (var k in Enumerable.Reverse(keys)) inputs.Add(Key(k, true));
            SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
            Thread.Sleep(30);
        }
    }

    public static void SendVk(ushort vk) => SendInput(2, new[] { Key(vk, false), Key(vk, true) }, Marshal.SizeOf<INPUT>());

    /// <summary>Digita testo Unicode (anche accenti ed emoji). "\n" diventa Invio.</summary>
    public static void TypeText(string text)
    {
        var inputs = new List<INPUT>();
        foreach (var ch in text.Replace("\r\n", "\n"))
        {
            if (ch == '\n')
            {
                inputs.Add(Key(0x0D, false));
                inputs.Add(Key(0x0D, true));
                continue;
            }
            foreach (var up in new[] { false, true })
                inputs.Add(new INPUT
                {
                    type = INPUT_KEYBOARD,
                    u = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = KEYEVENTF_UNICODE | (up ? KEYEVENTF_KEYUP : 0) } },
                });
        }
        // a blocchi: alcune applicazioni perdono caratteri con input molto lunghi
        for (int i = 0; i < inputs.Count; i += 64)
        {
            var part = inputs.Skip(i).Take(64).ToArray();
            SendInput((uint)part.Length, part, Marshal.SizeOf<INPUT>());
            Thread.Sleep(5);
        }
    }
}
