using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace RedDeadRun2;

/// Turns keys into text, by the user's keyboard layout.
sealed class Keyboard
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int ToUnicode(uint key, uint scanCode, byte[] state, [Out] StringBuilder text, int size, uint flags);

    [DllImport("user32.dll")]
    static extern uint MapVirtualKey(uint key, uint kind);

    /// The character that a key gives, or "".
    public string Text(Keys key, bool shift, bool control, bool alt)
    {
        if (control != alt) return ""; // a shortcut. Both together are Alt Gr
        var state = new byte[256];
        if (shift) state[(int)Keys.ShiftKey] = 0x80;
        if (control) state[(int)Keys.ControlKey] = state[(int)Keys.Menu] = 0x80;
        var text = new StringBuilder(8);
        int length = ToUnicode((uint)key, MapVirtualKey((uint)key, 0), state, text, text.Capacity, 0);
        return length > 0 ? text.ToString(0, length) : "";
    }

    /// The text on the clipboard, or "".
    public static string Clipboard()
    {
        string text = "";
        // Windows only gives it to a thread of this kind.
        var thread = new Thread(() =>
        {
            try { text = System.Windows.Forms.Clipboard.GetText(); }
            catch (Exception) { } // in use by another program
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return thread.Join(1000) ? text.Trim() : "";
    }
}
