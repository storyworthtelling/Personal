using System.Text.RegularExpressions;
using Codex.Domain.Music;

namespace Codex.Domain.Charts;

/// <summary>An opus or catalog number, "Op. 27 No. 2" being op, 27 and 2.</summary>
internal sealed record WorkNumber(string Kind, int Number, int? Part);

/// <summary>A key: its note from 0 for C, and major, minor or neither said.</summary>
internal sealed record WorkKey(int Note, bool? Minor);

/// <summary>What a title says once its spelling is set aside, the same way for a recording's and a score's.</summary>
internal sealed partial class Reading
{
    private static readonly string[] Romans = ["i", "ii", "iii", "iv", "v", "vi", "vii", "viii", "ix", "x"];
    private static readonly string[] OrdinalWords = ["first", "second", "third", "fourth", "fifth"];

    // One word for each thing the languages spell their own way.
    private static readonly Dictionary<string, string> Same = new(StringComparer.Ordinal)
    {
        ["praeludium"] = "prelude", ["preludium"] = "prelude", ["preludio"] = "prelude", ["fuga"] = "fugue", ["fughe"] = "fugue", ["sonate"] = "sonata",
        ["study"] = "etude", ["studie"] = "etude", ["etuden"] = "etude", ["klavier"] = "clavier", ["konzert"] = "concerto", ["concert"] = "concerto",
        ["symphonie"] = "symphony", ["sinfonie"] = "symphony", ["walzer"] = "waltz", ["valse"] = "waltz", ["menuetto"] = "minuet", ["menuett"] = "minuet",
        ["menuet"] = "minuet", ["wohltemperierte"] = "welltempered", ["wohltemperirte"] = "welltempered", ["tempered"] = "welltempered",
        ["kinderscenen"] = "kinderszenen", ["tema"] = "theme", ["thema"] = "theme", ["premiere"] = "1", ["deuxieme"] = "2", ["troisieme"] = "3",
        ["fantaisie"] = "fantasie", ["fantasia"] = "fantasie", ["fantasy"] = "fantasie", ["variazioni"] = "variation", ["traumerei"] = "traumerei",
    };

    /// <summary>The kinds of work there are, and the letters of each that Mutopia's titles share whatever the language.</summary>
    private static readonly Dictionary<string, string> Forms = new(StringComparer.Ordinal)
    {
        ["sonata"] = "sonat", ["symphony"] = "symphon", ["concerto"] = "concerto", ["nocturne"] = "nocturne", ["prelude"] = "lude", ["etude"] = "tude",
        ["mazurka"] = "mazurka", ["polonaise"] = "polonaise", ["waltz"] = "wal", ["suite"] = "suite", ["quartet"] = "quartet", ["quintet"] = "quintet",
        ["trio"] = "trio", ["fugue"] = "fug", ["ballade"] = "ballade", ["impromptu"] = "impromptu", ["bagatelle"] = "bagatelle", ["scherzo"] = "scherzo",
        ["rhapsody"] = "rhapsod", ["partita"] = "partita", ["invention"] = "invent", ["minuet"] = "men", ["sonatina"] = "sonatin", ["fantasie"] = "fanta",
        ["intermezzo"] = "intermezzo", ["consolation"] = "consolation", ["gnossienne"] = "gnossienne", ["gymnopedie"] = "gymnop", ["arabesque"] = "arabesque",
    };

    private static readonly Dictionary<string, string> PlayerWords = new(StringComparer.Ordinal)
    {
        ["piano"] = "piano", ["violin"] = "violin", ["viola"] = "viola", ["cello"] = "cello", ["violoncello"] = "cello", ["guitar"] = "guitar", ["flute"] = "flute",
        ["clarinet"] = "clarinet", ["oboe"] = "oboe", ["horn"] = "horn", ["trumpet"] = "trumpet", ["organ"] = "organ", ["harp"] = "harp", ["string"] = "string",
        ["orchestra"] = "orchestra", ["bassoon"] = "bassoon", ["lute"] = "lute", ["recorder"] = "recorder",
    };

    // Said of many works, so none of them names one: tempos, joining words, and what editions add.
    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "adagio", "allegro", "allegretto", "andante", "andantino", "presto", "prestissimo", "largo", "larghetto", "lento", "grave", "vivace", "moderato", "maestoso",
        "sostenuto", "cantabile", "molto", "con", "brio", "poco", "piu", "non", "troppo", "assai", "ma", "e", "ed", "et", "und", "and", "the", "a", "an", "of", "in", "for",
        "to", "from", "by", "on", "der", "die", "das", "de", "la", "le", "les", "du", "des", "del", "au", "aux", "no", "nr", "op", "opus", "major", "minor", "flat", "sharp",
        "movement", "mvt", "satz", "book", "vol", "volume", "part", "act", "arr", "arranged", "transcribed", "reduction", "version", "live", "remastered", "remaster",
        "variation", "aria", "theme", "canon", "air", "song", "march", "dance", "solo", "complete", "dur", "moll", "deux", "trois", "l", "d", "s", "n", "b",
    };

    /// <summary>Every opus or catalog number it gives.</summary>
    public List<WorkNumber> Numbers { get; } = [];

    /// <summary>The number of its kind, the 14 of "Sonata No. 14".</summary>
    public int? FormNumber { get; private set; }

    public int? Movement { get; private set; }

    public WorkKey? Key { get; private set; }

    /// <summary>All its words and numbers but the joining ones.</summary>
    public HashSet<string> Tokens { get; } = new(StringComparer.Ordinal);

    /// <summary>The words that name this work and few others: "moonlight", "elise".</summary>
    public HashSet<string> Named { get; private set; } = new(StringComparer.Ordinal);

    /// <summary>The instruments its title names.</summary>
    public HashSet<string> TitlePlayers { get; } = new(StringComparer.Ordinal);

    /// <summary>The instruments it names anywhere.</summary>
    public HashSet<string> Players { get; } = new(StringComparer.Ordinal);

    public bool HasForm => Tokens.Overlaps(Forms.Keys);

    public string? FormStem => Tokens.FirstOrDefault(Forms.ContainsKey) is { } form ? Forms[form] : null;

    public bool SharesForm(Reading other) => Tokens.Any(token => Forms.ContainsKey(token) && other.Tokens.Contains(token));

    public static bool KeysAgree(WorkKey? mine, WorkKey? theirs) =>
        mine is null || theirs is null || (mine.Note == theirs.Note && (mine.Minor is null || theirs.Minor is null || mine.Minor == theirs.Minor));

    public static Reading Of(string title, string opus, string instruments = "")
    {
        var read = new Reading();
        read.TakeMovement(ref title);
        var text = Composers.Folded(title);
        text = Movements().Replace(text, found =>
        {
            read.Movement ??= Ordinal(found.Groups["named"].Value) ?? Ordinal(found.Groups["counted"].Value);
            return " ";
        });
        text = read.TakeNumbers(text);
        read.TakeNumbers(Composers.Folded(opus));
        text = CountedPlayers().Replace(read.TakeKey(text), " ${who}");

        if (FormNumbers().Match(text) is { Success: true } counted)
        {
            read.FormNumber = int.Parse(counted.Groups["n"].Value);
        }

        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var said = Canonical(word);
            if (PlayerWords.TryGetValue(said, out var player))
            {
                read.TitlePlayers.Add(player);
                read.Players.Add(player);
            }
            else if (char.IsAsciiDigit(said[0]))
            {
                read.Tokens.Add(said.TrimStart('0'));
            }
            else if (!Romans.Contains(said))
            {
                if (!Common.Contains(said) || said is "aria" or "theme" or "variation" or "reduction")
                {
                    read.Tokens.Add(said);
                }
                if (!Common.Contains(said) && !Forms.ContainsKey(said))
                {
                    read.Named.Add(said);
                }
            }
        }

        // "Arabesque No. 2" and "Deuxième Arabesque" count the same way.
        if (read.FormNumber is null && read.HasForm && read.Tokens.Where(token => int.TryParse(token, out _)).ToList() is [var only])
        {
            read.FormNumber = int.Parse(only);
        }

        foreach (var word in Composers.Folded(instruments).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (PlayerWords.TryGetValue(Canonical(word), out var player))
            {
                read.Players.Add(player);
            }
        }
        return read;
    }

    /// <summary>The same with the composer's name taken out of what names the work.</summary>
    public Reading Without(Composer? composer)
    {
        if (composer is not null)
        {
            Named = [.. Named.Where(name => !composer.NameWords.Contains(name))];
        }
        return this;
    }

    /// <summary>A folded word as every language is taken to spell it.</summary>
    public static string Canonical(string word)
    {
        var one = word.Length > 4 && word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal) ? word[..^1] : word;
        return Same.GetValueOrDefault(word) ?? Same.GetValueOrDefault(one) ?? one;
    }

    // "…: III. Rondo": a Roman number that starts a part.
    private void TakeMovement(ref string title)
    {
        if (RomanMovement().Match(title) is { Success: true } found)
        {
            Movement = Array.IndexOf(Romans, found.Groups["n"].Value.ToLowerInvariant()) + 1;
            title = title[..found.Index] + ": " + title[(found.Index + found.Length)..];
        }
    }

    private string TakeNumbers(string text) => CatalogNumbers().Replace(text, found =>
    {
        var kind = found.Groups["kind"].Value switch { "opus" or "o" => "op", "kv" => "k", var other => other };
        int? part = found.Groups["part"].Success ? int.Parse(found.Groups["part"].Value) : null;
        var number = int.Parse(found.Groups["n"].Value);
        var known = Numbers.FindIndex(one => one.Kind == kind && one.Number == number);
        if (known < 0)
        {
            Numbers.Add(new WorkNumber(kind, number, part));
        }
        else if (Numbers[known].Part is null)
        {
            Numbers[known] = new WorkNumber(kind, number, part);
        }
        return " ";
    });

    private string TakeKey(string text) => Keys().Replace(text, found =>
    {
        var note = "c d ef g a b".IndexOf(found.Groups["note"].Value[0]);
        note += found.Groups["bend"].Value.Trim() switch { "b" or "flat" => -1, "sharp" => 1, _ => 0 };
        Key ??= new WorkKey((note + 12) % 12, found.Groups["mode"].Success ? found.Groups["mode"].Value == "minor" : null);
        return " ";
    });

    private static int? Ordinal(string text) =>
        text.Length == 0 ? null
        : char.IsAsciiDigit(text[0]) ? text[0] - '0'
        : Array.IndexOf(OrdinalWords, text) is >= 0 and var at ? at + 1 : null;

    [GeneratedRegex(@"[:\-–—,]\s*(?<n>I|II|III|IV|V|VI|VII|VIII|IX|X)\.\s")]
    private static partial Regex RomanMovement();

    [GeneratedRegex(@"\b(?:(?<named>first|second|third|fourth|fifth|\d(?:st|nd|rd|th)) (?:movement|mvt)|(?:movement|mvt) (?<counted>\d))\b")]
    private static partial Regex Movements();

    [GeneratedRegex(@"\b(?<kind>opus|op|o|bwv anh|bwv|kv|k|woo|hwv|rv|s|l|d|h) ?(?<n>\d{1,4})[a-z]?\b(?: (?:no|nr|n) ?(?<part>\d{1,3})\b)?")]
    private static partial Regex CatalogNumbers();

    [GeneratedRegex(@"\b(?:(?:in )?(?<note>[a-g])(?<bend>b| flat| sharp)? (?<mode>major|minor)|in (?<note>[a-g])(?<bend>b| flat| sharp)?)\b")]
    private static partial Regex Keys();

    // "for 2 guitars" counts players, not works.
    [GeneratedRegex(@"\b\d (?<who>guitars?|violins?|cellos|pianos?|flutes|hands|voices)\b")]
    private static partial Regex CountedPlayers();

    [GeneratedRegex(@"\b(?:sonat\w*|symphon\w*|concert\w*|konzert|nocturnes?|prelud\w*|praeludium|etudes?|mazurkas?|polonaises?|waltz|valse|suite|quartet|quintet|trio|ballades?|impromptu|bagatelle|scherzo|rhapsody|partita|gnossienne|gymnopedie|arabesque|consolation|invention) (?:(?:no|nr|number) ?)?(?<n>\d{1,3})\b")]
    private static partial Regex FormNumbers();
}

/// <summary>A composer as recordings and Mutopia name them.</summary>
/// <param name="Code">Mutopia's own code, or null when it has nothing of theirs.</param>
/// <param name="Names">What a recording may call them, folded; any one of them is enough.</param>
internal sealed record Composer(string Name, string? Code, params string[] Names)
{
    /// <summary>Every word of every name, for taking out of a title.</summary>
    public HashSet<string> NameWords { get; } = [.. Names.SelectMany(name => name.Split(' ')).Select(Reading.Canonical)];

    /// <summary>Whether Mutopia's name for the composer of a score is this one's.</summary>
    public bool Wrote(string composer)
    {
        var folded = Composers.Folded(composer);
        return Code is not null && Composers.Named(folded, leads: false) is { } other ? other.Code == Code : false;
    }
}

internal static partial class Composers
{
    // Those whose names mean them alone. A surname many people have is here only with its first name.
    private static readonly IReadOnlyList<Composer> Known =
    [
        new("C. P. E. Bach", "BachCPE", "carl philipp emanuel bach", "c p e bach", "cpe bach"),
        new("Bach", "BachJS", "johann sebastian bach", "j s bach", "js bach", "bach"),
        new("Beethoven", "BeethovenLv", "beethoven"),
        new("Mozart", "MozartWA", "mozart"),
        new("Chopin", "ChopinFF", "chopin"),
        new("Debussy", "DebussyC", "debussy"),
        new("Satie", "SatieE", "satie"),
        new("Schubert", "SchubertF", "schubert"),
        new("Schumann", "SchumannR", "schumann"),
        new("Brahms", "BrahmsJ", "brahms"),
        new("Liszt", "LisztF", "liszt"),
        new("Michael Haydn", "HaydnJM", "michael haydn", "j m haydn"),
        new("Haydn", "HaydnFJ", "haydn"),
        new("Handel", "HandelGF", "handel", "haendel"),
        new("Vivaldi", "VivaldiA", "vivaldi"),
        new("Tchaikovsky", "TchaikovskyPI", "tchaikovsky", "tschaikowsky", "tchaikowsky", "chaikovsky"),
        new("Rachmaninoff", "RachmaninoffS", "rachmaninoff", "rachmaninov"),
        new("Mendelssohn", "Mendelssohn-BartholdyF", "mendelssohn"),
        new("Grieg", "GriegE", "grieg"),
        new("Dvořák", "DvorakA", "dvorak"),
        new("Scarlatti", "ScarlattiD", "scarlatti"),
        new("Pachelbel", "PachelbelJ", "pachelbel"),
        new("Purcell", "PurcellH", "henry purcell", "h purcell"),
        new("Telemann", "TelemannGP", "telemann"),
        new("Clementi", "ClementiM", "clementi"),
        new("Czerny", "CzernyC", "czerny"),
        new("Kuhlau", "KuhlauF", "kuhlau"),
        new("Burgmüller", "BurgmullerJFF", "burgmuller", "burgmueller"),
        new("Diabelli", "DiabelliA", "diabelli"),
        new("Scriabin", "ScriabinA", "scriabin", "skrjabin"),
        new("Mussorgsky", "MussorgskyM", "mussorgsky", "moussorgsky"),
        new("Rimsky-Korsakov", "Rimsky-KorsakovN", "rimsky korsakov"),
        new("Saint-Saëns", "Saint-SaensC", "saint saens"),
        new("Fauré", "FaureG", "faure"),
        new("Bizet", "BizetG", "bizet"),
        new("Gounod", "GounodC", "gounod"),
        new("Franck", "FranckC", "cesar franck", "c franck"),
        new("Lully", "LullyJB", "lully"),
        new("Rameau", "RameauJP", "rameau"),
        new("Couperin", "CouperinF", "couperin"),
        new("Corelli", "CorelliA", "arcangelo corelli", "a corelli"),
        new("Albéniz", "AlbenizIMF", "albeniz"),
        new("Granados", "GranadosE", "enrique granados"),
        new("Tárrega", "TarregaF", "tarrega"),
        new("Sor", "SorF", "fernando sor", "f sor"),
        new("Giuliani", "GiulianiM", "mauro giuliani", "m giuliani"),
        new("Carcassi", "CarcassiM", "carcassi"),
        new("Carulli", "CarulliF", "carulli"),
        new("Paganini", "PaganiniN", "paganini"),
        new("Verdi", "VerdiG", "verdi"),
        new("Rossini", "RossiniG", "rossini"),
        new("Donizetti", "DonizettiG", "donizetti"),
        new("Monteverdi", "MonteverdiC", "monteverdi"),
        new("Bruckner", "BrucknerA", "bruckner"),
        new("Bruch", "BruchM", "max bruch", "m bruch"),
        new("Elgar", "ElgarE", "elgar"),
        new("Holst", "HolstGT", "holst"),
        new("Bartók", "BartokB", "bartok"),
        new("Joplin", "JoplinS", "scott joplin", "s joplin"),
        new("Gershwin", "GershwinG", "gershwin"),
        new("Gottschalk", "GottschalkLM", "gottschalk"),
        new("Johann Strauss", "StraussJJ", "johann strauss", "j strauss"),
        new("Buxtehude", "BuxtehudeD", "buxtehude"),
        new("Froberger", "FrobergerJJ", "froberger"),
        new("Pergolesi", "PergolesiGB", "pergolesi"),
        new("Dowland", "DowlandJ", "dowland"),
        new("Tallis", "TallisT", "tallis"),
        new("Alkan", "AlkanCV", "alkan"),
        new("Dukas", "DukasP", "dukas"),
        new("Glazunov", "GlazunovA", "glazunov"),
        new("Humperdinck", "HumperdinckE", "engelbert humperdinck"),
        new("Ravel", null, "ravel"),
        new("Mahler", null, "mahler"),
        new("Wagner", null, "richard wagner"),
        new("Sibelius", null, "sibelius"),
        new("Shostakovich", null, "shostakovich"),
        new("Prokofiev", null, "prokofiev"),
        new("Stravinsky", null, "stravinsky"),
        new("Richard Strauss", null, "richard strauss"),
        new("Smetana", null, "smetana"),
        new("Borodin", null, "borodin"),
        new("Puccini", null, "puccini"),
        new("Janáček", null, "janacek"),
        new("Vaughan Williams", null, "vaughan williams"),
    ];

    /// <param name="leads">Whether the name has to come first, set off by a colon or a dash, as "Beethoven: Für Elise" is.</param>
    public static Composer? Named(string text, bool leads)
    {
        if (leads && Lead().Match(text) is not { Success: true })
        {
            return null;
        }
        var folded = $" {Folded(leads ? Lead().Match(text).Groups["name"].Value : text)} ";
        if (folded.Contains(" sebastian bach ", StringComparison.Ordinal) && !folded.Contains(" johann ", StringComparison.Ordinal))
        {
            return null; // the rock singer
        }
        return Known.FirstOrDefault(composer => composer.Names.Any(name => folded.Contains($" {name} ", StringComparison.Ordinal)));
    }

    /// <summary>A title in plain lower-case words, its sharps and flats said.</summary>
    public static string Folded(string text) => SectionFinder.Folded(text.Replace("♯", " sharp ").Replace("#", " sharp ").Replace("♭", " flat "));

    [GeneratedRegex(@"^(?<name>[^:–—]{3,40}?)(?::|\s[-–—]\s)")]
    private static partial Regex Lead();
}
