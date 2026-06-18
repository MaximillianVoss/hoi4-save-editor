using System.Text;
using System.Text.RegularExpressions;

namespace HOI4SaveEditor.Core;

public static partial class RussianNameLocalizer
{
    private static readonly IReadOnlyDictionary<string, string> WordOverrides =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["abram"] = "абрам",
            ["alexander"] = "александр",
            ["aleksander"] = "александр",
            ["amar"] = "амар",
            ["azarov"] = "азаров",
            ["braun"] = "браун",
            ["derenik"] = "дереник",
            ["dimitry"] = "дмитрий",
            ["dmitry"] = "дмитрий",
            ["gyorgy"] = "дьёрдь",
            ["heisenberg"] = "гейзенберг",
            ["hideki"] = "хидэки",
            ["ioffe"] = "иоффе",
            ["jake"] = "джейк",
            ["jendrassik"] = "ендрашшик",
            ["khoren"] = "хорен",
            ["klavdiya"] = "клавдия",
            ["kurchatov"] = "курчатов",
            ["kuzma"] = "кузьма",
            ["mercader"] = "меркадер",
            ["rado"] = "радо",
            ["richard"] = "рихард",
            ["sorge"] = "зорге",
            ["subasi"] = "субаши",
            ["thapa"] = "тапа",
            ["von"] = "фон",
            ["yukawa"] = "юкава"
        };

    private static readonly (string Latin, string Cyrillic)[] SequenceMap =
    [
        ("shch", "щ"),
        ("tsch", "ч"),
        ("sch", "ш"),
        ("zh", "ж"),
        ("kh", "х"),
        ("ts", "ц"),
        ("ch", "ч"),
        ("sh", "ш"),
        ("yo", "ё"),
        ("yu", "ю"),
        ("ya", "я"),
        ("ye", "е"),
        ("jo", "ё"),
        ("ju", "ю"),
        ("ja", "я"),
        ("je", "е"),
        ("ph", "ф"),
        ("th", "т"),
        ("qu", "кв"),
        ("ck", "к")
    ];

    public static string Russify(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return string.Empty;
        }

        var source = SaveNameFormatter.LooksLikeSaveToken(rawName)
            ? SaveNameFormatter.ToDisplayName(rawName)
            : NormalizeWhitespace(rawName);

        if (source.Any(IsCyrillic))
        {
            return NormalizeWhitespace(source);
        }

        var parts = SplitPartsRegex().Split(source);
        var builder = new StringBuilder(source.Length * 2);

        foreach (var part in parts)
        {
            if (string.IsNullOrEmpty(part))
            {
                continue;
            }

            builder.Append(IsSeparator(part[0]) ? part : TransliterateWord(part));
        }

        return NormalizeWhitespace(builder.ToString());
    }

    private static string TransliterateWord(string word)
    {
        var lowerWord = word.ToLowerInvariant();
        if (WordOverrides.TryGetValue(lowerWord, out var overrideValue))
        {
            return ApplyCapitalization(word, overrideValue);
        }

        var result = new StringBuilder(lowerWord.Length * 2);
        var index = 0;

        while (index < lowerWord.Length)
        {
            var sequence = MatchSequence(lowerWord, index);
            if (sequence is not null)
            {
                result.Append(sequence.Value.Cyrillic);
                index += sequence.Value.Latin.Length;
                continue;
            }

            var current = lowerWord[index];
            var next = index + 1 < lowerWord.Length ? lowerWord[index + 1] : '\0';
            result.Append(TransliterateChar(current, next, index == 0, index == lowerWord.Length - 1));
            index++;
        }

        return ApplyCapitalization(word, result.ToString());
    }

    private static (string Latin, string Cyrillic)? MatchSequence(string word, int index)
    {
        foreach (var item in SequenceMap)
        {
            if (word.AsSpan(index).StartsWith(item.Latin, StringComparison.Ordinal))
            {
                return item;
            }
        }

        return null;
    }

    private static string TransliterateChar(char current, char next, bool isWordStart, bool isWordEnd) =>
        current switch
        {
            'a' => "а",
            'b' => "б",
            'c' => next is 'e' or 'i' or 'y' ? "с" : "к",
            'd' => "д",
            'e' => isWordStart ? "э" : "е",
            'f' => "ф",
            'g' => "г",
            'h' => "х",
            'i' => "и",
            'j' => "дж",
            'k' => "к",
            'l' => "л",
            'm' => "м",
            'n' => "н",
            'o' => "о",
            'p' => "п",
            'q' => "к",
            'r' => "р",
            's' => "с",
            't' => "т",
            'u' => "у",
            'v' => "в",
            'w' => "в",
            'x' => "кс",
            'y' => isWordEnd ? "й" : "и",
            'z' => "з",
            _ => current.ToString()
        };

    private static string ApplyCapitalization(string sourceWord, string transliterated)
    {
        if (string.IsNullOrEmpty(transliterated))
        {
            return transliterated;
        }

        if (!char.IsLetter(sourceWord[0]) || !char.IsUpper(sourceWord[0]))
        {
            return transliterated;
        }

        return char.ToUpper(transliterated[0]) + transliterated[1..];
    }

    private static string NormalizeWhitespace(string value) =>
        string.Join(" ", value
            .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));

    private static bool IsSeparator(char value) =>
        char.IsWhiteSpace(value) || value is '-' or '\'';

    private static bool IsCyrillic(char value) =>
        value is >= '\u0400' and <= '\u04FF';

    [GeneratedRegex("([\\s\\-'])", RegexOptions.Compiled)]
    private static partial Regex SplitPartsRegex();
}
