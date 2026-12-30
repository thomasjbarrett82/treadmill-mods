using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using RDR2.Native;
using RedDeadRun2.Core;

namespace RedDeadRun2;

/// Draws the mod's texts and menu. The game only draws single lines from a left-hand corner, so the rest is done here.
/// Heights are parts of the screen's height, and widths are too: X() turns them into parts of its width.
public sealed class Screen
{
    const int Rows = 12;
    const float Line = 0.026f, Row = 0.032f, Pad = 0.010f;
    /// The game's text size for a line this high.
    const float TextScale = 0.34f;
    const string Hint = "Type, or paste with Ctrl+V. Enter saves, Delete cancels.";
    static readonly Color Back = Color.FromArgb(200, 18, 15, 13), Bar = Color.FromArgb(235, 140, 25, 20), Chosen = Color.FromArgb(235, 232, 226, 212),
        Light = Color.White, Dim = Color.FromArgb(255, 212, 205, 195), Dark = Color.FromArgb(255, 20, 16, 14);

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    static extern bool GetClientRect(IntPtr window, out Rect rect);

    readonly List<(string Text, Stopwatch Age)> notices = new();
    readonly Stopwatch sinceShape = new();
    float shape = 16 / 9f; // width over height
    string[] hud = Array.Empty<string>();
    MenuStack? menu;

    /// Shows a message for a few seconds.
    public void Notice(string text) => notices.Add((text, Stopwatch.StartNew()));

    public void Hud(string text) => hud = text == "" ? Array.Empty<string>() : text.Split('\n');

    public void Menu(MenuStack stack) => menu = stack;

    /// Call at the end of every tick.
    public void Draw()
    {
        UpdateShape();
        float top = 0.03f;
        foreach (string line in hud)
        {
            Text(line, 0.036f + 0.0012f, top + 0.0012f, Dark); // a shadow
            Text(line, 0.036f, top, Light);
            top += Line;
        }

        notices.RemoveAll(n => n.Age.Elapsed.TotalSeconds > 4 + n.Text.Length / 20.0);
        const float Width = 0.6f;
        top = 0.03f;
        foreach (var (text, _) in notices.Skip(notices.Count - 4))
            top += Paragraph(text, (shape - Width) / 2, top, Width, Light) + 0.008f;
        DrawMenu(0.036f, 0.2f, 0.62f);
    }

    void DrawMenu(float left, float top, float width)
    {
        if (menu?.Entry is { } entry)
        {
            Heading(entry.Title, "", left, top, width);
            Item(entry.Shown + "_", "", true, left, top + Row, width);
            Paragraph(Hint, left, top + 2 * Row + 0.005f, width, Dim);
            return;
        }
        if (menu?.Current is not { } page) return;
        int first = MenuStack.FirstLine(page.Selected, page.Items.Count, Rows);
        Heading(page.Title, page.Items.Count > Rows ? $"{page.Selected + 1} / {page.Items.Count}" : "", left, top, width);
        for (int i = first; i < Math.Min(first + Rows, page.Items.Count); i++)
            Item(page.Items[i].Title, page.Items[i].Value(), i == page.Selected, left, top += Row, width);
        string description = page.Items.Count > 0 ? page.Items[page.Selected].Description() : "";
        if (description != "") Paragraph(description, left, top + Row + 0.005f, width, Dim);
    }

    void Heading(string title, string note, float left, float top, float width) => Pair(title, note, left, top, width, Bar, Light);

    void Item(string title, string value, bool selected, float left, float top, float width) =>
        Pair(title, value, left, top, width, selected ? Chosen : Back, selected ? Dark : Light);

    /// A row with a text at each end.
    void Pair(string text, string right, float left, float top, float width, Color back, Color colour)
    {
        Box(left, top, width, Row, back);
        Text(text, left + Pad, top + (Row - Line) / 2, colour);
        if (right != "") Text(right, left + width - Pad - (float)TextLayout.Width(right) * Line, top + (Row - Line) / 2, colour);
    }

    /// Text in a box as high as it needs. Returns the height.
    float Paragraph(string text, float left, float top, float width, Color colour)
    {
        var lines = TextLayout.Wrap(text, (width - 2 * Pad) / Line);
        float height = lines.Count * Line + Pad;
        Box(left, top, width, height, Back);
        for (int i = 0; i < lines.Count; i++) Text(lines[i], left + Pad, top + Pad / 2 + i * Line, colour);
        return height;
    }

    float X(float x) => x / shape;

    void Box(float left, float top, float width, float height, Color c) =>
        GRAPHICS.DRAW_RECT(X(left + width / 2), top + height / 2, X(width), height, c.R, c.G, c.B, c.A, false, false);

    void Text(string text, float left, float top, Color c)
    {
        if (text == "") return;
        UIDEBUG._BG_SET_TEXT_SCALE(TextScale, TextScale);
        UIDEBUG._BG_SET_TEXT_COLOR(c.R, c.G, c.B, c.A);
        Function.Call(0x16794E044C9EFB58, Natives.Literal(text), X(left), top); // _BG_DISPLAY_TEXT
    }

    void UpdateShape()
    {
        if (sinceShape.IsRunning && sinceShape.ElapsedMilliseconds < 3000) return;
        sinceShape.Restart();
        using var game = Process.GetCurrentProcess();
        if (GetClientRect(game.MainWindowHandle, out var r) && r.Bottom > 0 && r.Right > 0) shape = (float)r.Right / r.Bottom;
    }
}
