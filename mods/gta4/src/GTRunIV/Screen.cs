using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using GTA;
using GTRunIV.Core;
using Font = GTA.Font;
using Graphics = GTA.Graphics;

namespace GTRunIV;

/// Draws the mod's texts and menu. Tick says what to show, because the game's functions are better not called while drawing.
public sealed class Screen
{
    const int Rows = 12;
    static readonly Color Back = Color.FromArgb(190, 15, 18, 24), Bar = Color.FromArgb(230, 60, 120, 190), Dim = Color.FromArgb(255, 200, 205, 212);

    sealed class Panel
    {
        public string Title = "", Footer = "", Description = "";
        public (string Title, string Value, bool Selected)[] Lines = Array.Empty<(string, string, bool)>();
    }

    readonly List<(string Text, Stopwatch Age)> notices = new();
    Font? font, bold;
    float unit; // the height of a line of text
    int fontsFor; // the screen height they were made for
    string[] hud = Array.Empty<string>();
    Panel? panel;

    /// Shows a message for a few seconds.
    public void Notice(string text)
    {
        lock (notices) notices.Add((text, Stopwatch.StartNew()));
    }

    public void Hud(string text) => hud = text == "" ? Array.Empty<string>() : text.Split('\n');

    /// Takes over what the menu shows now.
    public void Menu(MenuStack menu)
    {
        if (menu.Entry is { } entry)
        {
            panel = new Panel { Title = entry.Title, Lines = new[] { (entry.Shown + "_", "", true) }, Description = "Type, or paste with Ctrl+V. Enter saves, Delete cancels." };
            return;
        }
        if (menu.Current is not { } page) { panel = null; return; }
        int first = MenuStack.FirstLine(page.Selected, page.Items.Count, Rows);
        panel = new Panel
        {
            Title = page.Title,
            Lines = page.Items.Skip(first).Take(Rows).Select((item, i) => (item.Title, item.Value(), first + i == page.Selected)).ToArray(),
            Description = page.Items.Count > 0 ? page.Items[page.Selected].Description() : "",
            Footer = page.Items.Count > Rows ? $"{page.Selected + 1} / {page.Items.Count}" : "",
        };
    }

    public void Draw(Graphics g)
    {
        g.Scaling = FontScaling.Pixel;
        var resolution = Game.Resolution;
        float height = resolution.Height, width = resolution.Width;
        // Compare whole numbers. In a 32-bit program, unit != height * 0.026f can stay true for ever, and ScriptHookDotNet
        // never frees a font: new ones in every frame used up the game's memory within a minute.
        if (font == null || fontsFor != resolution.Height)
        {
            fontsFor = resolution.Height;
            unit = height * 0.026f;
            font = new Font("Arial", unit * 0.8f, FontScaling.Pixel) { Effect = FontEffect.Shadow, EffectSize = 1, EffectColor = Color.Black };
            bold = new Font("Arial", unit * 0.8f, FontScaling.Pixel, true, false);
        }
        float left = width * 0.02f, top = height * 0.03f;
        foreach (string line in hud) { g.DrawText(line, left, top, Color.White, font); top += unit; }

        // The game draws on another thread.
        (string Text, Stopwatch Age)[] shown;
        lock (notices)
        {
            notices.RemoveAll(n => n.Age.Elapsed.TotalSeconds > 4 + n.Text.Length / 20.0);
            shown = notices.Skip(notices.Count - 4).ToArray();
        }
        top = height * 0.03f;
        foreach (var (text, _) in shown)
        {
            var box = new RectangleF(width * 0.34f, top, width * 0.32f, Lines(text, width * 0.32f) * unit);
            g.DrawRectangle(box, Back);
            g.DrawText(text, Inside(box), TextAlignment.WordBreak, Color.White, font);
            top = box.Bottom + unit * 0.3f;
        }
        if (panel is { } p) DrawPanel(g, p, left, height * 0.2f, Math.Min(width * 0.32f, unit * 22));
    }

    void DrawPanel(Graphics g, Panel p, float left, float top, float width)
    {
        const TextAlignment Middle = TextAlignment.VerticalCenter | TextAlignment.SingleLine;
        float row = unit * 1.25f;
        var box = new RectangleF(left, top, width, row);
        g.DrawRectangle(box, Bar);
        g.DrawText(p.Title, Inside(box), TextAlignment.Left | Middle, Color.White, bold!);
        g.DrawText(p.Footer, Inside(box), TextAlignment.Right | Middle, Color.White, font!);
        foreach (var (title, value, selected) in p.Lines)
        {
            box.Y += row;
            g.DrawRectangle(box, selected ? Color.FromArgb(230, 230, 232, 236) : Back);
            var colour = selected ? Color.Black : Color.White;
            g.DrawText(title, Inside(box), TextAlignment.Left | Middle, colour, bold!);
            g.DrawText(value, Inside(box), TextAlignment.Right | Middle, colour, bold!);
        }
        if (p.Description == "") return;
        box = new RectangleF(left, box.Bottom + unit * 0.2f, width, Lines(p.Description, width) * unit);
        g.DrawRectangle(box, Back);
        g.DrawText(p.Description, Inside(box), TextAlignment.WordBreak, Dim, font!);
    }

    RectangleF Inside(RectangleF box) => new(box.X + unit * 0.4f, box.Y, box.Width - unit * 0.8f, box.Height);

    /// About how many lines a text takes, with some room to spare.
    int Lines(string text, float width) => 1 + (int)(text.Length * unit * 0.42f / (width - unit));
}
