using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HOI4SaveEditor.Core;

public sealed partial class SaveFileRenameService
{
    private static readonly IReadOnlyDictionary<int, string> MonthNames = new Dictionary<int, string>
    {
        [1] = "Январь",
        [2] = "Февраль",
        [3] = "Март",
        [4] = "Апрель",
        [5] = "Май",
        [6] = "Июнь",
        [7] = "Июль",
        [8] = "Август",
        [9] = "Сентябрь",
        [10] = "Октябрь",
        [11] = "Ноябрь",
        [12] = "Декабрь"
    };

    private readonly Hoi4SaveMetadataReader _metadataReader = new();

    public SaveFileRenameBatchResult RenameFolder(
        string directoryPath,
        Func<string?, string> countryLabelResolver,
        IProgress<SaveFileRenameProgress>? progress = null) =>
        ProcessFolder(directoryPath, countryLabelResolver, shouldRename: true, progress);

    public SaveFileRenameBatchResult PreviewFolder(
        string directoryPath,
        Func<string?, string> countryLabelResolver,
        IProgress<SaveFileRenameProgress>? progress = null) =>
        ProcessFolder(directoryPath, countryLabelResolver, shouldRename: false, progress);

    private SaveFileRenameBatchResult ProcessFolder(
        string directoryPath,
        Func<string?, string> countryLabelResolver,
        bool shouldRename,
        IProgress<SaveFileRenameProgress>? progress)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            throw new ArgumentException("Папка сохранений не указана.", nameof(directoryPath));
        }

        if (!Directory.Exists(directoryPath))
        {
            throw new DirectoryNotFoundException($"Папка не найдена: {directoryPath}");
        }

        var files = Directory
            .EnumerateFiles(directoryPath, "*.hoi4", SearchOption.TopDirectoryOnly)
            .OrderBy(path => path, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        var items = new List<SaveFileRenameItem>(files.Length);
        var renamedCount = 0;
        var unchangedCount = 0;
        var skippedCount = 0;
        var errorCount = 0;

        for (var index = 0; index < files.Length; index++)
        {
            var filePath = files[index];
            progress?.Report(new SaveFileRenameProgress(
                files.Length == 0 ? 100 : (int)Math.Round((index + 1d) / files.Length * 100d),
                shouldRename
                    ? $"Переименовываю сейвы: {index + 1}/{files.Length}"
                    : $"Готовлю предпросмотр: {index + 1}/{files.Length}"));

            try
            {
                var metadata = _metadataReader.Read(filePath);
                if (metadata is null || metadata.GameDate is null)
                {
                    skippedCount++;
                    items.Add(new SaveFileRenameItem(
                        Path.GetFileName(filePath),
                        Path.GetFileName(filePath),
                        "Пропущен",
                        "Не удалось определить игровую дату."));
                    continue;
                }

                var countryLabel = SanitizeFileSegment(countryLabelResolver(metadata.PlayerCountryTag));
                var title = BuildTitle(
                    Path.GetFileNameWithoutExtension(filePath),
                    countryLabel,
                    metadata.PlayerCountryTag,
                    metadata.GameDate.Value);
                var newFileName = $"{countryLabel}.{metadata.GameDate.Value.Year}.{ResolveMonthName(metadata.GameDate.Value.Month)}.{metadata.GameDate.Value.Day}.{title}.hoi4";
                var targetPath = BuildUniqueTargetPath(directoryPath, newFileName, filePath);

                if (string.Equals(filePath, targetPath, StringComparison.OrdinalIgnoreCase))
                {
                    unchangedCount++;
                    items.Add(new SaveFileRenameItem(
                        Path.GetFileName(filePath),
                        Path.GetFileName(targetPath),
                        "Без изменений",
                        "Имя уже соответствует шаблону."));
                    continue;
                }

                renamedCount++;
                if (shouldRename)
                {
                    File.Move(filePath, targetPath);
                }

                items.Add(new SaveFileRenameItem(
                    Path.GetFileName(filePath),
                    Path.GetFileName(targetPath),
                    shouldRename ? "Переименован" : "Готово",
                    shouldRename
                        ? $"Игрок: {countryLabel} · Дата: {metadata.GameDate.Value.Year}.{metadata.GameDate.Value.Month}.{metadata.GameDate.Value.Day}"
                        : $"Будет переименован · Игрок: {countryLabel} · Дата: {metadata.GameDate.Value.Year}.{metadata.GameDate.Value.Month}.{metadata.GameDate.Value.Day}"));
            }
            catch (Exception exception)
            {
                errorCount++;
                items.Add(new SaveFileRenameItem(
                    Path.GetFileName(filePath),
                    Path.GetFileName(filePath),
                    "Ошибка",
                    exception.Message));
            }
        }

        var summary = files.Length == 0
            ? "В выбранной папке нет сейвов `.hoi4`."
            : shouldRename
                ? $"Обработано {files.Length}: переименовано {renamedCount}, без изменений {unchangedCount}, пропущено {skippedCount}, ошибок {errorCount}."
                : $"Предпросмотр {files.Length}: к переименованию {renamedCount}, без изменений {unchangedCount}, пропущено {skippedCount}, ошибок {errorCount}.";

        return new SaveFileRenameBatchResult(summary, items);
    }

    private static string BuildTitle(
        string originalFileNameWithoutExtension,
        string countryLabel,
        string? countryTag,
        Hoi4GameDate gameDate)
    {
        var baseTitle = StripExistingGeneratedPrefix(originalFileNameWithoutExtension);
        baseTitle = StripCurrentNamingPrefix(baseTitle, countryLabel, countryTag, gameDate);
        baseTitle = ReplaceSeparatorsRegex().Replace(baseTitle, " ");
        baseTitle = CollapseWhitespace(baseTitle).Trim(' ', '.', '-', '_');

        if (string.IsNullOrWhiteSpace(baseTitle))
        {
            return "Сейв";
        }

        return CapitalizeFirst(baseTitle);
    }

    private static string StripExistingGeneratedPrefix(string fileNameWithoutExtension)
    {
        var trimmed = fileNameWithoutExtension.Trim();
        while (true)
        {
            var stripped = TryStripKnownPrefix(trimmed);
            if (string.Equals(stripped, trimmed, StringComparison.Ordinal))
            {
                return trimmed;
            }

            trimmed = stripped.Trim();
        }
    }

    private static string TryStripKnownPrefix(string value)
    {
        if (GeneratedPrefixRegex().Match(value) is { Success: true } generatedMatch)
        {
            return generatedMatch.Groups["title"].Value;
        }

        if (LegacyPrefixRegex().Match(value) is { Success: true } legacyMatch &&
            !string.IsNullOrWhiteSpace(legacyMatch.Groups["title"].Value))
        {
            return legacyMatch.Groups["title"].Value;
        }

        return value;
    }

    private static string StripCurrentNamingPrefix(
        string value,
        string countryLabel,
        string? countryTag,
        Hoi4GameDate gameDate)
    {
        var current = value.Trim();
        var countryTokens = new[]
        {
            countryLabel,
            countryTag
        }
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim())
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        var yearTokens = new[]
        {
            gameDate.Year.ToString(CultureInfo.InvariantCulture)
        };
        var monthTokens = new[]
        {
            ResolveMonthName(gameDate.Month),
            gameDate.Month.ToString(CultureInfo.InvariantCulture),
            gameDate.Month.ToString("00", CultureInfo.InvariantCulture)
        }
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        var dayTokens = new[]
        {
            gameDate.Day.ToString(CultureInfo.InvariantCulture),
            gameDate.Day.ToString("00", CultureInfo.InvariantCulture)
        }
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        if (countryTokens.Length == 0)
        {
            return current;
        }

        while (true)
        {
            var previous = current;

            current = StripLeadingToken(current, countryTokens);
            current = StripLeadingToken(current, yearTokens);
            current = StripLeadingToken(current, monthTokens);
            current = StripLeadingToken(current, dayTokens);

            if (string.Equals(previous, current, StringComparison.CurrentCultureIgnoreCase))
            {
                return current;
            }
        }
    }

    private static string StripLeadingToken(string value, IReadOnlyCollection<string> tokens)
    {
        var current = value.TrimStart(' ', '.', '-', '_');

        foreach (var token in tokens.OrderByDescending(item => item.Length))
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                continue;
            }

            if (!current.StartsWith(token, StringComparison.CurrentCultureIgnoreCase))
            {
                continue;
            }

            if (current.Length == token.Length)
            {
                return current;
            }

            var next = current[token.Length];
            if (next is not ('.' or '_' or '-' or ' '))
            {
                continue;
            }

            return current[(token.Length + 1)..].TrimStart(' ', '.', '-', '_');
        }

        return current;
    }

    private static string BuildUniqueTargetPath(string directoryPath, string targetFileName, string sourcePath)
    {
        var candidatePath = Path.Combine(directoryPath, targetFileName);
        if (string.Equals(candidatePath, sourcePath, StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(candidatePath))
        {
            return candidatePath;
        }

        var extension = Path.GetExtension(targetFileName);
        var nameWithoutExtension = Path.GetFileNameWithoutExtension(targetFileName);
        var counter = 2;

        while (true)
        {
            var nextCandidate = Path.Combine(directoryPath, $"{nameWithoutExtension} ({counter}){extension}");
            if (!File.Exists(nextCandidate))
            {
                return nextCandidate;
            }

            counter++;
        }
    }

    private static string ResolveMonthName(int month) =>
        MonthNames.TryGetValue(month, out var value) ? value : $"Месяц{month.ToString(CultureInfo.InvariantCulture)}";

    private static string SanitizeFileSegment(string? value)
    {
        var normalized = CollapseWhitespace(value ?? string.Empty)
            .Trim(' ', '.', '-', '_');

        if (string.IsNullOrWhiteSpace(normalized))
        {
            return "Неизвестная страна";
        }

        var invalidChars = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(normalized.Length);
        foreach (var character in normalized)
        {
            builder.Append(invalidChars.Contains(character) ? ' ' : character);
        }

        return CollapseWhitespace(builder.ToString()).Trim(' ', '.', '-', '_');
    }

    private static string CapitalizeFirst(string value)
    {
        for (var index = 0; index < value.Length; index++)
        {
            if (!char.IsLetter(value[index]))
            {
                continue;
            }

            var uppercase = char.ToUpper(value[index], CultureInfo.CurrentCulture);
            return value[..index] + uppercase + value[(index + 1)..];
        }

        return value;
    }

    private static string CollapseWhitespace(string value) =>
        string.Join(" ", value
            .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));

    [GeneratedRegex(@"^(?<country>[^.]+)\.(?<year>\d{4})\.(?<month>[^.]+)\.(?<day>\d{1,2})\.(?<title>.+)$", RegexOptions.Compiled)]
    private static partial Regex GeneratedPrefixRegex();

    [GeneratedRegex(@"^(?<country>[A-Z0-9]{3})[ _.-](?<year>\d{4})[ _.-](?<month>\d{1,2})[ _.-](?<day>\d{1,2})(?:[ _.-](?<hour>\d{1,2}))?[ _.-]+(?<title>.+)$", RegexOptions.Compiled)]
    private static partial Regex LegacyPrefixRegex();

    [GeneratedRegex(@"[_]+", RegexOptions.Compiled)]
    private static partial Regex ReplaceSeparatorsRegex();
}

public sealed class Hoi4SaveMetadataReader
{
    private static readonly Regex PlayerCountryRegex = new(@"^player=""?([A-Z0-9]{3})""?$", RegexOptions.Compiled);
    private static readonly Regex CountryTagRegex = new(@"^([A-Z0-9]{3})=\{$", RegexOptions.Compiled);
    private static readonly Regex SaveDateRegex = new(@"^date=""?(\d{4})\.(\d{1,2})\.(\d{1,2})(?:\.(\d+))?""?$", RegexOptions.Compiled);

    static Hoi4SaveMetadataReader()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public Hoi4SaveMetadata? Read(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        var encoding = DetectEncoding(path);
        string? playerCountryTag = null;
        Hoi4GameDate? gameDate = null;
        var depth = 0;
        var inPlayerCountries = false;
        var playerCountriesDepth = -1;

        foreach (var line in File.ReadLines(path, encoding))
        {
            var trimmed = line.Trim();
            if (gameDate is null && SaveDateRegex.Match(trimmed) is { Success: true } dateMatch)
            {
                gameDate = new Hoi4GameDate(
                    int.Parse(dateMatch.Groups[1].Value, CultureInfo.InvariantCulture),
                    int.Parse(dateMatch.Groups[2].Value, CultureInfo.InvariantCulture),
                    int.Parse(dateMatch.Groups[3].Value, CultureInfo.InvariantCulture),
                    dateMatch.Groups[4].Success
                        ? int.Parse(dateMatch.Groups[4].Value, CultureInfo.InvariantCulture)
                        : null);
            }

            if (playerCountryTag is null && PlayerCountryRegex.Match(trimmed) is { Success: true } playerMatch)
            {
                playerCountryTag = playerMatch.Groups[1].Value;
            }

            var openCount = CountBraces(line, '{');
            var closeCount = CountBraces(line, '}');
            var nextDepth = depth + openCount - closeCount;

            if (!inPlayerCountries && depth == 0 && trimmed.Equals("player_countries={", StringComparison.Ordinal))
            {
                inPlayerCountries = true;
                playerCountriesDepth = nextDepth;
            }
            else if (playerCountryTag is null &&
                     inPlayerCountries &&
                     depth == playerCountriesDepth &&
                     CountryTagRegex.Match(trimmed) is { Success: true } playerCountryMatch)
            {
                playerCountryTag = playerCountryMatch.Groups[1].Value;
            }

            if (inPlayerCountries && nextDepth < playerCountriesDepth)
            {
                inPlayerCountries = false;
                playerCountriesDepth = -1;
            }

            depth = nextDepth;

            if (playerCountryTag is not null && gameDate is not null)
            {
                break;
            }
        }

        return new Hoi4SaveMetadata(path, playerCountryTag, gameDate);
    }

    private static Encoding DetectEncoding(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 4)
        {
            if (bytes[0] == 0xFF && bytes[1] == 0xFE)
            {
                return Encoding.Unicode;
            }

            if (bytes[0] == 0xFE && bytes[1] == 0xFF)
            {
                return Encoding.BigEndianUnicode;
            }
        }

        try
        {
            _ = new UTF8Encoding(false, true).GetString(bytes);
            return new UTF8Encoding(false);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.GetEncoding(1251);
        }
    }

    private static int CountBraces(string line, char brace) => line.Count(ch => ch == brace);
}

public readonly record struct Hoi4GameDate(int Year, int Month, int Day, int? Hour);

public sealed record Hoi4SaveMetadata(string FilePath, string? PlayerCountryTag, Hoi4GameDate? GameDate);

public sealed record SaveFileRenameProgress(int Percent, string Message);

public sealed record SaveFileRenameItem(string SourceFileName, string TargetFileName, string Status, string Details);

public sealed record SaveFileRenameBatchResult(string Summary, IReadOnlyList<SaveFileRenameItem> Items);
