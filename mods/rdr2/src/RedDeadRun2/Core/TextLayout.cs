using System.Collections.Generic;
using System.Linq;

namespace RedDeadRun2.Core;

/// Breaks and measures text, which the game does not do for scripts. Widths are estimates, in line heights.
public static class TextLayout
{
    public static double Width(string text) => text.Sum(c =>
        "ijltfrI .,:;'|!()[]-".IndexOf(c) >= 0 ? 0.24 :
        "mwMW@%".IndexOf(c) >= 0 ? 0.62 :
        char.IsUpper(c) ? 0.48 : 0.4);

    /// Breaks between words, or within one that is longer than a line.
    public static List<string> Wrap(string text, double width)
    {
        var lines = new List<string>();
        foreach (string paragraph in text.Split('\n'))
        {
            string line = "";
            foreach (string whole in paragraph.Split(' '))
            {
                string word = whole;
                if (line != "" && Width(line + " " + word) <= width) { line += " " + word; continue; }
                if (line != "") lines.Add(line);
                while (Width(word) > width && word.Length > 1)
                {
                    int fits = 1;
                    while (Width(word.Substring(0, fits + 1)) <= width) fits++;
                    lines.Add(word.Substring(0, fits));
                    word = word.Substring(fits);
                }
                line = word;
            }
            lines.Add(line);
        }
        return lines;
    }
}
