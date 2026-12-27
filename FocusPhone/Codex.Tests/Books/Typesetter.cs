using Codex.Domain.Books;

namespace Codex.Tests.Books;

/// <summary>
/// Sets invented pages the way a printer would and hands back what a phone would read off them: letters with boxes, no
/// more. Every letter is as wide as every other, which is all these tests need.
/// </summary>
internal sealed class Typesetter
{
    public const double Width = 1000;
    public const double Height = 1500;
    public const double Body = 20;

    private const double Leading = 1.9;

    private readonly List<ReadLine> lines = [];
    private readonly List<Box> pictures = [];
    private readonly List<PageRule> rules = [];
    private double foot = 130;

    public double Left { get; set; } = 120;

    public double Right { get; set; } = 880;

    /// <summary>How far each line slides to the right of the one above, as on a page photographed at a slant.</summary>
    public double Slant { get; init; }

    public static double LetterWidth(double size) => size * 0.62;

    public ReadPage Page() => new(Width, Height, lines, pictures) { Rules = rules };

    /// <summary>Goes on in a column with these edges, from this far down.</summary>
    public Typesetter Column(double left, double right, double top)
    {
        (Left, Right, foot) = (left, right, top);
        return this;
    }

    /// <summary>A line ruled across the whole page.</summary>
    public Typesetter Rule(double height)
    {
        rules.Add(new PageRule(60, height, 940, height));
        return this;
    }

    /// <summary>A Bible chapter's opening: its number two lines tall, with the text set round it.</summary>
    public Typesetter Chapter(int number, string text, double size)
    {
        var tall = size * 2.4;
        var wide = WidthOf($"{number}", tall);
        Put($"{number}", Left, foot + size * Leading * 2, tall);
        return Paragraph(text, wide + size * 0.5, size, lines: 2);
    }

    public Typesetter Sink(double by)
    {
        foot += by;
        return this;
    }

    public Typesetter At(double height)
    {
        foot = height;
        return this;
    }

    public Typesetter Head(string left, string right)
    {
        Put(left, Left, 90, 15);
        Put(right, Right - WidthOf(right, 15), 90, 15);
        return this;
    }

    public Typesetter Folio(int number)
    {
        Put($"{number}", (Left + Right) / 2 - 10, 1440, 15);
        return this;
    }

    public Typesetter Centered(string text, double size = Body, double above = 0)
    {
        foot += above + size * Leading;
        Put(text, (Left + Right) / 2 - WidthOf(text, size) / 2, foot, size);
        return this;
    }

    /// <summary>One line just as it is given.</summary>
    public Typesetter Line(string text, double indent = 0, double size = Body, double above = 0)
    {
        foot += above + size * Leading;
        Put(text, Left + indent, foot, size);
        return this;
    }

    /// <summary>
    /// A paragraph set to the measure. <c>^12^</c> raises a mark, <c>~</c> marks a place a word may be broken, and
    /// <c>¿word</c> is a word the phone wasn't sure of.
    /// </summary>
    public Typesetter Paragraph(string text, double indent = 30, double size = Body, double inset = 0, int lines = 1)
    {
        var measure = Right - Left - inset * 2;
        var line = "";
        var set = 0;
        void Send(string words)
        {
            foot += size * Leading;
            Put(words, Left + inset + (set < lines ? indent : 0), foot, size);
            set++;
        }

        foreach (var word in text.Split(' '))
        {
            var room = measure - (set < lines ? indent : 0);
            var whole = word.Replace("~", "");
            if (WidthOf(line.Length == 0 ? whole : $"{line} {whole}", size) <= room)
            {
                line = line.Length == 0 ? whole : $"{line} {whole}";
                continue;
            }
            var parts = word.Split('~');
            if (parts.Length == 2 && WidthOf($"{line} {parts[0]}-", size) <= room)
            {
                Send($"{line} {parts[0]}-");
                line = parts[1];
                continue;
            }
            Send(line);
            line = whole;
        }
        Send(line);
        return this;
    }

    public Typesetter Foot(params string[] notes)
    {
        const double size = Body * 0.78;
        var measure = (int)((Right - Left) / LetterWidth(size));
        foot = 1400 - notes.Sum(note => Math.Ceiling(note.Length / (measure * 0.85))) * size * Leading;
        foreach (var note in notes)
        {
            Paragraph(note, 0, size);
        }
        return this;
    }

    public Typesetter Picture(double height)
    {
        pictures.Add(new Box(Left + 50, foot + 20, Right - 50, foot + 20 + height));
        foot += height + 40;
        return this;
    }

    private static double WidthOf(string text, double size) => text.Where(letter => letter is not ('^' or '¿')).Count() * LetterWidth(size);

    private void Put(string text, double left, double baseline, double size)
    {
        var words = new List<IReadOnlyList<ReadSymbol>>();
        var word = new List<ReadSymbol>();
        var (raised, sure) = (false, 1.0);
        var at = left + Slant * baseline;
        foreach (var letter in text)
        {
            switch (letter)
            {
                case '^':
                    raised = !raised;
                    continue;
                case '¿':
                    sure = 0.2;
                    continue;
                case ' ':
                    words.Add([.. word]);
                    word.Clear();
                    at += LetterWidth(size);
                    sure = 1;
                    continue;
            }
            var tall = raised ? size * 0.6 : "acemnorsuvwxz".Contains(letter) ? size * 0.68 : size;
            var bottom = raised ? baseline - size * 0.5 : ".,".Contains(letter) ? baseline + 2 : baseline;
            word.Add(new ReadSymbol($"{letter}", new Box(at, bottom - (".,".Contains(letter) ? 4 : tall), at + LetterWidth(size) * 0.9, bottom), sure));
            at += LetterWidth(size);
        }
        words.Add(word);
        if (LineReader.From(words) is { } line)
        {
            lines.Add(line);
        }
    }
}
