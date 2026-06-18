using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Pfim;

namespace HOI4SaveEditor.App;

internal sealed class TraitIconCatalogService
{
    private readonly Dictionary<string, string> _texturePathsBySpriteKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImageSource?> _previewCache = new(StringComparer.OrdinalIgnoreCase);

    public void LoadIcons(string gameDirectory)
    {
        if (_texturePathsBySpriteKey.Count > 0)
        {
            return;
        }

        var discoveredIcons = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var gfxFiles = Directory.EnumerateFiles(gameDirectory, "unitleaderwindow.gfx", SearchOption.AllDirectories).ToArray();
        Parallel.ForEach(gfxFiles, gfxFile => ParseGfxFile(gameDirectory, gfxFile, discoveredIcons));

        foreach (var icon in discoveredIcons)
        {
            _texturePathsBySpriteKey[icon.Key] = icon.Value;
        }
    }

    public ImageSource? GetIconForTrait(string? traitKey)
    {
        if (string.IsNullOrWhiteSpace(traitKey))
        {
            return null;
        }

        var spriteKey = BuildSpriteKey(traitKey);
        if (spriteKey is null || !_texturePathsBySpriteKey.TryGetValue(spriteKey, out var texturePath))
        {
            return null;
        }

        if (_previewCache.TryGetValue(spriteKey, out var cached))
        {
            return cached;
        }

        var preview = LoadPreviewFromDds(texturePath);
        _previewCache[spriteKey] = preview;
        return preview;
    }

    private static string? BuildSpriteKey(string traitKey) =>
        traitKey.StartsWith("scientist_trait_", StringComparison.OrdinalIgnoreCase)
            ? $"GFX_{traitKey}"
            : traitKey.StartsWith("operative_", StringComparison.OrdinalIgnoreCase)
                ? $"GFX_trait_{traitKey}"
                : null;

    private static void ParseGfxFile(string gameDirectory, string gfxFile, ConcurrentDictionary<string, string> iconsBySpriteKey)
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
                    !string.IsNullOrWhiteSpace(textureFile) &&
                    IsSupportedSprite(name))
                {
                    var absoluteTexturePath = ResolveTexturePath(gameDirectory, gfxFile, textureFile);
                    if (!string.IsNullOrWhiteSpace(absoluteTexturePath) && File.Exists(absoluteTexturePath))
                    {
                        iconsBySpriteKey[name] = absoluteTexturePath;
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

    private static bool IsSupportedSprite(string spriteName) =>
        spriteName.StartsWith("GFX_scientist_trait_", StringComparison.OrdinalIgnoreCase) ||
        spriteName.StartsWith("GFX_trait_operative_", StringComparison.OrdinalIgnoreCase);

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
}
