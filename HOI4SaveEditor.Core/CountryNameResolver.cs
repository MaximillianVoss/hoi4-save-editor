using System.Text.RegularExpressions;

namespace HOI4SaveEditor.Core;

public static partial class CountryNameResolver
{
    public static string? ResolveCountryName(CountrySave country, IReadOnlyDictionary<string, string> localizations)
    {
        ArgumentNullException.ThrowIfNull(country);
        ArgumentNullException.ThrowIfNull(localizations);

        foreach (var candidateKey in BuildCandidateKeys(country))
        {
            var resolved = ResolveLocalizationValue(candidateKey, country, localizations, 0, []);
            if (!string.IsNullOrWhiteSpace(resolved))
            {
                return resolved;
            }
        }

        return null;
    }

    private static string? ResolveLocalizationValue(
        string key,
        CountrySave country,
        IReadOnlyDictionary<string, string> localizations,
        int recursionDepth,
        HashSet<string> visitedKeys)
    {
        if (recursionDepth > 8 || !visitedKeys.Add(key))
        {
            return null;
        }

        try
        {
            if (!localizations.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var expanded = ExpandTokens(value, country, localizations, recursionDepth + 1, visitedKeys);
            return string.IsNullOrWhiteSpace(expanded) ? value : expanded;
        }
        finally
        {
            visitedKeys.Remove(key);
        }
    }

    private static string ExpandTokens(
        string value,
        CountrySave country,
        IReadOnlyDictionary<string, string> localizations,
        int recursionDepth,
        HashSet<string> visitedKeys)
    {
        if (recursionDepth > 8 || !value.Contains('$', StringComparison.Ordinal))
        {
            return value;
        }

        return LocalizationTokenRegex().Replace(
            value,
            match => ResolveToken(match.Groups["key"].Value, country, localizations, recursionDepth, visitedKeys) ?? match.Value);
    }

    private static string? ResolveToken(
        string token,
        CountrySave country,
        IReadOnlyDictionary<string, string> localizations,
        int recursionDepth,
        HashSet<string> visitedKeys)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        if (token.Equals("OVERLORD", StringComparison.OrdinalIgnoreCase))
        {
            return ResolveCountryReference(country.OverlordTag, localizations, recursionDepth, visitedKeys);
        }

        if (token.Equals("OVERLORDADJ", StringComparison.OrdinalIgnoreCase))
        {
            return ResolveCountryAdjective(country.OverlordTag, localizations, recursionDepth, visitedKeys);
        }

        if (localizations.ContainsKey(token))
        {
            return ResolveLocalizationValue(token, country, localizations, recursionDepth, visitedKeys) ?? localizations[token];
        }

        if (token.EndsWith("_ADJ", StringComparison.OrdinalIgnoreCase))
        {
            return ResolveCountryAdjective(token[..^4], localizations, recursionDepth, visitedKeys);
        }

        return ResolveCountryReference(token, localizations, recursionDepth, visitedKeys);
    }

    private static string? ResolveCountryReference(
        string? tagOrKey,
        IReadOnlyDictionary<string, string> localizations,
        int recursionDepth,
        HashSet<string> visitedKeys)
    {
        if (string.IsNullOrWhiteSpace(tagOrKey))
        {
            return null;
        }

        var reference = new CountrySave(
            tagOrKey,
            string.Empty,
            [],
            [],
            [],
            [],
            null,
            null,
            null,
            null,
            null);

        foreach (var candidateKey in BuildCandidateKeys(reference))
        {
            var value = ResolveLocalizationValue(candidateKey, reference, localizations, recursionDepth + 1, visitedKeys);
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    private static string? ResolveCountryAdjective(
        string? tagOrKey,
        IReadOnlyDictionary<string, string> localizations,
        int recursionDepth,
        HashSet<string> visitedKeys)
    {
        if (string.IsNullOrWhiteSpace(tagOrKey))
        {
            return null;
        }

        foreach (var adjectiveKey in BuildAdjectiveKeys(tagOrKey))
        {
            var value = ResolveLocalizationValue(adjectiveKey, new CountrySave(tagOrKey, string.Empty, [], [], [], [], null, null, null, null, null), localizations, recursionDepth + 1, visitedKeys);
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }

            if (localizations.TryGetValue(adjectiveKey, out value) && !string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    private static IEnumerable<string> BuildCandidateKeys(CountrySave country)
    {
        var emitted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var baseKey in BuildBaseKeys(country))
        {
            foreach (var candidate in BuildVariants(baseKey, country.RulingPartyKey, country.AutonomyState, country.OverlordTag))
            {
                if (emitted.Add(candidate))
                {
                    yield return candidate;
                }
            }
        }
    }

    private static IEnumerable<string> BuildBaseKeys(CountrySave country)
    {
        if (!string.IsNullOrWhiteSpace(country.CosmeticTag))
        {
            yield return country.CosmeticTag;
        }

        if (!string.IsNullOrWhiteSpace(country.OriginalTag))
        {
            yield return country.OriginalTag;
        }

        yield return country.Tag;
    }

    private static IEnumerable<string> BuildVariants(
        string baseKey,
        string? rulingPartyKey,
        string? autonomyState,
        string? overlordTag)
    {
        var hasSubjectContext =
            !string.IsNullOrWhiteSpace(autonomyState) ||
            !string.IsNullOrWhiteSpace(overlordTag);

        if (!string.IsNullOrWhiteSpace(autonomyState))
        {
            if (!string.IsNullOrWhiteSpace(overlordTag) && !string.IsNullOrWhiteSpace(rulingPartyKey))
            {
                yield return $"{baseKey}_{overlordTag}_{rulingPartyKey}_{autonomyState}";
            }

            if (!string.IsNullOrWhiteSpace(overlordTag))
            {
                yield return $"{baseKey}_{overlordTag}_{autonomyState}";
            }

            if (!string.IsNullOrWhiteSpace(rulingPartyKey))
            {
                yield return $"{baseKey}_{rulingPartyKey}_{autonomyState}";
            }

            yield return $"{baseKey}_{autonomyState}";
        }

        if (hasSubjectContext && !string.IsNullOrWhiteSpace(overlordTag) && !string.IsNullOrWhiteSpace(rulingPartyKey))
        {
            yield return $"{baseKey}_{overlordTag}_{rulingPartyKey}_subject";
        }

        if (hasSubjectContext && !string.IsNullOrWhiteSpace(overlordTag))
        {
            yield return $"{baseKey}_{overlordTag}_subject";
        }

        if (hasSubjectContext && !string.IsNullOrWhiteSpace(rulingPartyKey))
        {
            yield return $"{baseKey}_{rulingPartyKey}_subject";
        }

        if (!string.IsNullOrWhiteSpace(rulingPartyKey))
        {
            yield return $"{baseKey}_{rulingPartyKey}";
        }

        if (hasSubjectContext)
        {
            yield return $"{baseKey}_subject";
        }

        yield return baseKey;
    }

    private static IEnumerable<string> BuildAdjectiveKeys(string tagOrKey)
    {
        yield return $"{tagOrKey}_ADJ";
    }

    [GeneratedRegex(@"\$(?<key>[A-Za-z0-9_]+)\$", RegexOptions.Compiled)]
    private static partial Regex LocalizationTokenRegex();
}
