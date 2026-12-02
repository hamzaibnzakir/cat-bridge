using System.Collections.Generic;
using System.Windows.Input;

namespace DynamicIsland.Phone;

/// <summary>Keyboard usages for the iPhone (US layout). PC Ctrl and the Windows key both become ⌘, so Ctrl+C copies on the phone.</summary>
public static class HidKeys
{
    public const byte Ctrl = 0x01, Shift = 0x02, Alt = 0x04, Cmd = 0x08;

    public readonly record struct Stroke(byte Usage, byte Mods);

    static readonly Dictionary<char, Stroke> Chars = Build();

    static Dictionary<char, Stroke> Build()
    {
        var d = new Dictionary<char, Stroke>();
        for (int i = 0; i < 26; i++) { d[(char)('a' + i)] = new((byte)(4 + i), 0); d[(char)('A' + i)] = new((byte)(4 + i), Shift); }
        const string digits = "1234567890", shifted = "!@#$%^&*()";
        for (int i = 0; i < 10; i++) { d[digits[i]] = new((byte)(30 + i), 0); d[shifted[i]] = new((byte)(30 + i), Shift); }
        foreach (var (plain, shift, code) in new[] { ('-', '_', 45), ('=', '+', 46), ('[', '{', 47), (']', '}', 48), ('\\', '|', 49),
                                                     (';', ':', 51), ('\'', '"', 52), ('`', '~', 53), (',', '<', 54), ('.', '>', 55), ('/', '?', 56) })
        { d[plain] = new((byte)code, 0); d[shift] = new((byte)code, Shift); }
        d[' '] = new(44, 0); d['\n'] = new(40, 0); d['\r'] = new(40, 0); d['\t'] = new(43, 0);
        return d;
    }

    public static Stroke? ForChar(char c) => Chars.TryGetValue(c, out var s) ? s : null;

    /// The HID usage for a key on the PC keyboard (by position, US layout), or 0 when the iPhone has no such key.
    public static byte ForKey(Key k)
    {
        if (k >= Key.A && k <= Key.Z) return (byte)(4 + (k - Key.A));
        if (k >= Key.D1 && k <= Key.D9) return (byte)(30 + (k - Key.D1));
        if (k >= Key.NumPad1 && k <= Key.NumPad9) return (byte)(30 + (k - Key.NumPad1));
        if (k >= Key.F1 && k <= Key.F12) return (byte)(58 + (k - Key.F1));
        return k switch
        {
            Key.D0 or Key.NumPad0 => 39,
            Key.Enter => 40, Key.Escape => 41, Key.Back => 42, Key.Tab => 43, Key.Space => 44,
            Key.OemMinus or Key.Subtract => 45, Key.OemPlus or Key.Add => 46,
            Key.OemOpenBrackets => 47, Key.OemCloseBrackets => 48, Key.OemPipe or Key.OemBackslash => 49,
            Key.OemSemicolon => 51, Key.OemQuotes => 52, Key.OemTilde => 53, Key.OemComma => 54,
            Key.OemPeriod or Key.Decimal => 55, Key.OemQuestion or Key.Divide => 56, Key.Multiply => 37 /* 8 with shift: close enough */,
            Key.CapsLock => 57,
            Key.Insert => 73, Key.Home => 74, Key.PageUp => 75, Key.Delete => 76, Key.End => 77, Key.PageDown => 78,
            Key.Right => 79, Key.Left => 80, Key.Down => 81, Key.Up => 82,
            _ => 0,
        };
    }

    /// Modifier bits from the keys held right now (Ctrl and Win → ⌘, Alt → ⌥).
    public static byte Modifiers()
    {
        byte m = 0;
        if (Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl) || Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) m |= Cmd;
        if (Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift)) m |= Shift;
        if (Keyboard.IsKeyDown(Key.LeftAlt) || Keyboard.IsKeyDown(Key.RightAlt)) m |= Alt;
        return m;
    }

    public static bool IsModifier(Key k) => k is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin or Key.System;
}
