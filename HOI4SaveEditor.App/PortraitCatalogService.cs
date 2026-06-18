using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Pfim;

namespace HOI4SaveEditor.App;

internal sealed class PortraitCatalogService
{
    private readonly Dictionary<string, PortraitOption> _portraitsByKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImageSource?> _previewCache = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<PortraitOption> LoadPortraits(string gameDirectory)
    {
        if (_portraitsByKey.Count > 0)
        {
            return _portraitsByKey.Values.OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();
        }

        var discoveredPortraits = new ConcurrentDictionary<string, PortraitOption>(StringComparer.OrdinalIgnoreCase);
        var gfxFiles = Directory.EnumerateFiles(gameDirectory, "*.gfx", SearchOption.AllDirectories).ToArray();

        Parallel.ForEach(gfxFiles, gfxFile => ParseGfxFile(gameDirectory, gfxFile, discoveredPortraits));

        foreach (var portrait in discoveredPortraits.Values)
        {
            _portraitsByKey[portrait.Key] = portrait;
        }

        return _portraitsByKey.Values
            .OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    public ImageSource? GetPreview(string? portraitKey)
    {
        if (string.IsNullOrWhiteSpace(portraitKey))
        {
            return null;
        }

        var normalizedKey = NormalizePortraitKey(portraitKey);
        if (!_portraitsByKey.TryGetValue(normalizedKey, out var portrait))
        {
            return null;
        }

        if (_previewCache.TryGetValue(normalizedKey, out var cached))
        {
            return cached;
        }

        var preview = LoadPreviewFromDds(portrait.TexturePath);
        _previewCache[normalizedKey] = preview;
        return preview;
    }

    public bool IsGenericPortraitKey(string? portraitKey)
    {
        if (string.IsNullOrWhiteSpace(portraitKey))
        {
            return false;
        }

        var normalizedKey = NormalizePortraitKey(portraitKey);
        if (_portraitsByKey.TryGetValue(normalizedKey, out var portrait))
        {
            return portrait.IsGeneric;
        }

        return normalizedKey.Contains("generic_", StringComparison.OrdinalIgnoreCase);
    }

    public IReadOnlyList<PortraitOption> GetGenericPortraits() =>
        _portraitsByKey.Values
            .Where(item => item.IsGeneric)
            .OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

    public IReadOnlyList<PortraitOption> GetOperativePortraits() =>
        _portraitsByKey.Values
            .Where(item => item.Kind == PortraitKind.GenericOperative)
            .OrderBy(item => item.RegionSortKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

    public IReadOnlyList<PortraitOption> GetScientistPortraits() =>
        _portraitsByKey.Values
            .Where(item => item.Kind == PortraitKind.GenericScientist)
            .OrderBy(item => item.RegionSortKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

    private static void ParseGfxFile(string gameDirectory, string gfxFile, ConcurrentDictionary<string, PortraitOption> portraitsByKey)
    {
        var depth = 0;
        var inSpriteType = false;
        var spriteDepth = -1;
        string? name = null;
        string? textureFile = null;

        foreach (var rawLine in File.ReadLines(gfxFile))
        {
            var trimmed = rawLine.Trim();
            var openCount = rawLine.Count(ch => ch == '{');
            var closeCount = rawLine.Count(ch => ch == '}');
            var nextDepth = depth + openCount - closeCount;

            if (!inSpriteType &&
                trimmed.StartsWith("spriteType", StringComparison.OrdinalIgnoreCase) &&
                !trimmed.StartsWith("spriteTypes", StringComparison.OrdinalIgnoreCase) &&
                rawLine.Contains('{'))
            {
                inSpriteType = true;
                spriteDepth = nextDepth;
                name = null;
                textureFile = null;
            }
            else if (inSpriteType)
            {
                if (trimmed.StartsWith("name", StringComparison.OrdinalIgnoreCase))
                {
                    name = ParseGfxValue(trimmed);
                }
                else if (trimmed.StartsWith("texturefile", StringComparison.OrdinalIgnoreCase))
                {
                    textureFile = ParseGfxValue(trimmed);
                }
            }

            if (inSpriteType && nextDepth < spriteDepth)
            {
                if (!string.IsNullOrWhiteSpace(name) &&
                    IsSupportedSpriteKey(name) &&
                    !string.IsNullOrWhiteSpace(textureFile))
                {
                    var absoluteTexturePath = ResolveTexturePath(gameDirectory, gfxFile, textureFile);

                    if (!string.IsNullOrWhiteSpace(absoluteTexturePath) && File.Exists(absoluteTexturePath))
                    {
                        var normalizedKey = NormalizePortraitKey(name);
                        var kind = ClassifyPortrait(normalizedKey, absoluteTexturePath);
                        var regionKey = ExtractRegionKey(normalizedKey, absoluteTexturePath, kind);
                        var genderKey = ExtractGenderKey(normalizedKey, absoluteTexturePath);
                        var candidate = new PortraitOption(
                            normalizedKey,
                            absoluteTexturePath,
                            FormatDisplayName(name),
                            kind,
                            regionKey,
                            FormatRegionName(regionKey),
                            genderKey,
                            FormatGenderName(genderKey),
                            CalculateSourcePriority(absoluteTexturePath, kind));

                        portraitsByKey.AddOrUpdate(
                            normalizedKey,
                            candidate,
                            (_, existing) => ChoosePreferredPortrait(existing, candidate));
                    }
                }

                inSpriteType = false;
                spriteDepth = -1;
                name = null;
                textureFile = null;
            }

            depth = nextDepth;
        }
    }

    private static PortraitKind ClassifyPortrait(string portraitKey, string texturePath)
    {
        if (portraitKey.StartsWith("GFX_idea_", StringComparison.OrdinalIgnoreCase))
        {
            return PortraitKind.AdvisorIdea;
        }

        if (portraitKey.Contains("_generic_operative_", StringComparison.OrdinalIgnoreCase) ||
            texturePath.Contains("_generic_operative_", StringComparison.OrdinalIgnoreCase))
        {
            return PortraitKind.GenericOperative;
        }

        if (portraitKey.StartsWith("GFX_portrait_generic_", StringComparison.OrdinalIgnoreCase) &&
            !portraitKey.Contains("_operative_", StringComparison.OrdinalIgnoreCase))
        {
            return PortraitKind.GenericScientist;
        }

        return portraitKey.Contains("generic_", StringComparison.OrdinalIgnoreCase) ||
               texturePath.Contains("generic", StringComparison.OrdinalIgnoreCase)
            ? PortraitKind.GenericOther
            : PortraitKind.Unique;
    }

    private static string? ExtractRegionKey(string portraitKey, string texturePath, PortraitKind kind)
    {
        if (kind == PortraitKind.GenericOperative)
        {
            const string prefix = "GFX_portrait_";
            const string marker = "_generic_operative_";
            if (portraitKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var body = portraitKey[prefix.Length..];
                var markerIndex = body.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (markerIndex > 0)
                {
                    return body[..markerIndex].ToLowerInvariant();
                }
            }
        }

        if (kind == PortraitKind.GenericScientist)
        {
            const string prefix = "GFX_portrait_generic_";
            if (portraitKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var body = portraitKey[prefix.Length..];
                var lastFemaleIndex = body.LastIndexOf("_female_", StringComparison.OrdinalIgnoreCase);
                var lastMaleIndex = body.LastIndexOf("_male_", StringComparison.OrdinalIgnoreCase);
                var markerIndex = Math.Max(lastFemaleIndex, lastMaleIndex);
                if (markerIndex > 0)
                {
                    return body[..markerIndex].ToLowerInvariant();
                }
            }
        }

        var directoryName = Path.GetFileName(Path.GetDirectoryName(texturePath));
        return string.IsNullOrWhiteSpace(directoryName) ? null : directoryName.Replace(' ', '_').ToLowerInvariant();
    }

    private static string FormatRegionName(string? regionKey)
    {
        if (string.IsNullOrWhiteSpace(regionKey))
        {
            return "Без региона";
        }

        return regionKey.ToLowerInvariant() switch
        {
            "africa" => "Африка",
            "arabia" => "Аравия",
            "asia" => "Азия",
            "australia" => "Австралия",
            "brazil" => "Бразилия",
            "china" => "Китай",
            "europe" => "Европа",
            "india" => "Индия",
            "japan" => "Япония",
            "north_america" => "Северная Америка",
            "south_america" => "Южная Америка",
            "southamerica" => "Южная Америка",
            "south america" => "Южная Америка",
            "north america" => "Северная Америка",
            _ => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(regionKey.Replace('_', ' ').ToLower(CultureInfo.CurrentCulture))
        };
    }

    private static string? ResolveTexturePath(string gameDirectory, string gfxFile, string textureFile)
    {
        var normalizedTexturePath = textureFile.Replace('/', Path.DirectorySeparatorChar);
        var rootRelativePath = Path.Combine(gameDirectory, normalizedTexturePath);
        if (File.Exists(rootRelativePath))
        {
            return rootRelativePath;
        }

        var gfxDirectory = Path.GetDirectoryName(gfxFile);
        if (string.IsNullOrWhiteSpace(gfxDirectory))
        {
            return null;
        }

        var currentDirectory = new DirectoryInfo(gfxDirectory);
        while (currentDirectory is not null &&
               currentDirectory.FullName.StartsWith(gameDirectory, StringComparison.OrdinalIgnoreCase))
        {
            var candidate = Path.Combine(currentDirectory.FullName, normalizedTexturePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            currentDirectory = currentDirectory.Parent;
        }

        return null;
    }

    private static string ParseGfxValue(string line)
    {
        var separatorIndex = line.IndexOf('=');
        if (separatorIndex < 0)
        {
            return string.Empty;
        }

        var rawValue = line[(separatorIndex + 1)..].Trim();
        if (rawValue.StartsWith('"'))
        {
            var endIndex = rawValue.LastIndexOf('"');
            if (endIndex > 0)
            {
                return rawValue[1..endIndex];
            }
        }

        return rawValue;
    }

    private static string FormatDisplayName(string portraitKey)
    {
        var normalized = NormalizePortraitKey(portraitKey)
            .Replace("GFX_portrait_", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("GFX_idea_", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace('_', ' ');

        return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(normalized.ToLower(CultureInfo.CurrentCulture));
    }

    private static bool IsSupportedSpriteKey(string key) =>
        key.StartsWith("GFX_portrait_", StringComparison.OrdinalIgnoreCase) ||
        key.StartsWith("GFX_idea_", StringComparison.OrdinalIgnoreCase);

    private static string NormalizePortraitKey(string portraitKey) =>
        portraitKey.EndsWith("_small", StringComparison.OrdinalIgnoreCase)
            ? portraitKey[..^6]
            : portraitKey;

    private static ImageSource? LoadPreviewFromDds(string texturePath)
    {
        try
        {
            using var image = Pfimage.FromFile(texturePath);
            var (buffer, pixelFormat, stride) = ConvertToWpfBuffer(image);
            if (buffer.Length == 0)
            {
                return null;
            }

            var bitmap = BitmapSource.Create(
                image.Width,
                image.Height,
                96,
                96,
                pixelFormat,
                null,
                buffer,
                stride);

            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }

    private static (byte[] Buffer, PixelFormat Format, int Stride) ConvertToWpfBuffer(IImage image) =>
        image.Format switch
        {
            ImageFormat.Rgba32 => (image.Data, PixelFormats.Bgra32, image.Stride),
            ImageFormat.Rgb24 => (image.Data, PixelFormats.Bgr24, image.Stride),
            ImageFormat.R5g6b5 => (image.Data, PixelFormats.Bgr565, image.Stride),
            ImageFormat.R5g5b5 or ImageFormat.R5g5b5a1 => (image.Data, PixelFormats.Bgr555, image.Stride),
            _ => ([], PixelFormats.Default, 0)
        };

    private static string? ExtractGenderKey(string portraitKey, string texturePath)
    {
        if (portraitKey.Contains("_female_", StringComparison.OrdinalIgnoreCase) ||
            texturePath.Contains("_female_", StringComparison.OrdinalIgnoreCase))
        {
            return "female";
        }

        if (portraitKey.Contains("_male_", StringComparison.OrdinalIgnoreCase) ||
            texturePath.Contains("_male_", StringComparison.OrdinalIgnoreCase))
        {
            return "male";
        }

        return null;
    }

    private static string FormatGenderName(string? genderKey) =>
        genderKey?.ToLowerInvariant() switch
        {
            "female" => "Женский",
            "male" => "Мужской",
            _ => "Не указан"
        };

    private static int CalculateSourcePriority(string texturePath, PortraitKind kind)
    {
        var priority = 0;
        if (!texturePath.Contains("unknown", StringComparison.OrdinalIgnoreCase))
        {
            priority += 1000;
        }

        if (kind == PortraitKind.Unique)
        {
            priority += 200;
        }

        if (texturePath.Contains($"{Path.DirectorySeparatorChar}dlc{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
        {
            priority += 100;
        }

        if (texturePath.Contains("scientists", StringComparison.OrdinalIgnoreCase))
        {
            priority += 50;
        }

        if (texturePath.Contains("generic", StringComparison.OrdinalIgnoreCase))
        {
            priority -= 25;
        }

        return priority;
    }

    private static PortraitOption ChoosePreferredPortrait(PortraitOption existing, PortraitOption candidate)
    {
        if (candidate.SourcePriority != existing.SourcePriority)
        {
            return candidate.SourcePriority > existing.SourcePriority ? candidate : existing;
        }

        return candidate.TexturePath.Length > existing.TexturePath.Length ? candidate : existing;
    }
}

internal enum PortraitKind
{
    Unique,
    AdvisorIdea,
    GenericOperative,
    GenericScientist,
    GenericOther
}

internal sealed record PortraitOption(
    string Key,
    string TexturePath,
    string DisplayName,
    PortraitKind Kind,
    string? RegionKey,
    string RegionDisplayName,
    string? GenderKey,
    string GenderDisplayName,
    int SourcePriority)
{
    public bool IsGeneric => Kind is PortraitKind.GenericOperative or PortraitKind.GenericScientist or PortraitKind.GenericOther;

    public string RegionSortKey => RegionKey ?? "zzzz";
}
