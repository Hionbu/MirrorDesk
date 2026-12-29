using System;
using System.Collections.Generic;
using System.Windows.Input;

namespace MirrorDesk;

// HOGP report characteristics carry the payload only. Report Reference identifies the ID and type.
internal static class InputReports
{
    internal static readonly byte[] Map = [
        // Report 1: three mouse buttons, relative X/Y and vertical wheel.
        0x05,1, 0x09,2, 0xA1,1, 0x85,1, 0x09,1, 0xA1,0,
        0x05,9, 0x19,1, 0x29,3, 0x15,0, 0x25,1, 0x95,3, 0x75,1, 0x81,2,
        0x95,1, 0x75,5, 0x81,1, 0x05,1, 0x09,0x30, 0x09,0x31, 0x09,0x38,
        0x15,0x81, 0x25,0x7F, 0x75,8, 0x95,3, 0x81,6, 0xC0, 0xC0,
        // Report 2: keyboard modifiers, reserved byte, six usage codes and one output LED byte.
        0x05,1, 0x09,6, 0xA1,1, 0x85,2, 0x05,7, 0x19,0xE0, 0x29,0xE7,
        0x15,0, 0x25,1, 0x75,1, 0x95,8, 0x81,2, 0x95,1, 0x75,8, 0x81,1,
        0x95,5, 0x75,1, 0x05,8, 0x19,1, 0x29,5, 0x91,2,
        0x95,1, 0x75,3, 0x91,1, 0x95,6, 0x75,8, 0x15,0, 0x25,0x65,
        0x05,7, 0x19,0, 0x29,0x65, 0x81,0, 0xC0
    ];
    internal static byte[] Pointer(byte buttons, int dx, int dy, int wheel) =>
        [(byte)(buttons & 7), Axis(dx), Axis(dy), Axis(wheel)];
    private static byte Axis(int n) => unchecked((byte)Math.Clamp(n,-127,127));

    internal static byte[] Keyboard(IEnumerable<Key> pressed)
    {
        var report = new byte[8];
        int index = 2;
        foreach (var key in pressed)
        {
            int code = Usage(key);
            if (code >= 224) report[0] |= (byte)(1 << (code-224));
            else if (code > 0 && index < 8) report[index++] = (byte)code;
        }
        return report;
    }
    internal static int Usage(Key k) => k switch {
        >= Key.A and <= Key.Z => 4 + (k-Key.A),
        >= Key.D1 and <= Key.D9 => 30 + (k-Key.D1),
        Key.D0 => 39, Key.Return => 40, Key.Back => 42, Key.Tab => 43, Key.Space => 44,
        Key.OemMinus => 45, Key.OemPlus => 46, Key.OemOpenBrackets => 47,
        Key.OemCloseBrackets => 48, Key.OemPipe => 49, Key.OemSemicolon => 51,
        Key.OemQuotes => 52, Key.OemTilde => 53, Key.OemComma => 54, Key.OemPeriod => 55,
        Key.OemQuestion => 56, Key.CapsLock => 57, Key.Home => 74, Key.PageUp => 75,
        Key.Delete => 76, Key.End => 77, Key.PageDown => 78, Key.Right => 79,
        Key.Left => 80, Key.Down => 81, Key.Up => 82, Key.LeftCtrl => 224, Key.LeftShift => 225,
        Key.RightCtrl => 228, Key.RightShift => 229, _ => 0
    };
}
