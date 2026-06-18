using System.Collections.ObjectModel;
using System.IO;
using System.Text.RegularExpressions;
using HOI4SaveEditor.Core;

namespace HOI4SaveEditor.App;

internal sealed partial class CountryLocalizationService
{
    private readonly Dictionary<string, string> _localizations = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, string> LoadRussianCountryNames(string gameDirectory)
    {
        if (_localizations.Count > 0)
        {
            return new ReadOnlyDictionary<string, string>(_localizations);
        }

        foreach (var localizationFile in EnumerateCountryLocalizationFiles(gameDirectory))
        {
            foreach (var rawLine in File.ReadLines(localizationFile))
            {
                if (CountryNameRegex().Match(rawLine) is not { Success: true } match)
                {
                    continue;
                }

                _localizations[match.Groups[1].Value] = match.Groups[2].Value;
            }
        }

        return new ReadOnlyDictionary<string, string>(_localizations);
    }

    public string? ResolveCountryName(CountrySave country) => CountryNameResolver.ResolveCountryName(country, _localizations);

    private static IEnumerable<string> EnumerateCountryLocalizationFiles(string gameDirectory)
    {
        if (!Directory.Exists(gameDirectory))
        {
            yield break;
        }

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in Directory.EnumerateFiles(gameDirectory, "*countries*_l_russian.yml", SearchOption.AllDirectories))
        {
            if (paths.Add(path))
            {
                yield return path;
            }
        }

        foreach (var path in Directory.EnumerateFiles(gameDirectory, "*country*_l_russian.yml", SearchOption.AllDirectories))
        {
            if (paths.Add(path))
            {
                yield return path;
            }
        }
    }

    [GeneratedRegex("^\\s*([A-Za-z0-9_]+):\\d*\\s*\"([^\"]+)\"\\s*$", RegexOptions.Compiled)]
    private static partial Regex CountryNameRegex();
}
