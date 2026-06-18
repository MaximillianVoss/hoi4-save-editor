namespace HOI4SaveEditor.App;

internal static class ScientistBonusCatalog
{
    private static readonly IReadOnlyDictionary<string, ScientistBonusEffect[]> EffectsByTrait =
        new Dictionary<string, ScientistBonusEffect[]>(StringComparer.Ordinal)
        {
            ["scientist_trait_genius"] =
            [
                new("Скорость исследований спецпроектов", 10),
                new("Ежедневный прорыв от пассивных исследований", 5),
                new("Бонус к скорости обычных исследований от пассивных исследований", 5)
            ],
            ["scientist_trait_brilliant_theorist"] =
            [
                new("Скорость исследований спецпроектов", 5),
                new("Ежедневный прорыв от пассивных исследований", 2)
            ],
            ["scientist_trait_gifted_engineer"] =
            [
                new("Скорость исследований спецпроектов", 5),
                new("Бонус к скорости обычных исследований от пассивных исследований", 2)
            ],
            ["scientist_trait_bright"] =
            [
                new("Скорость исследований спецпроектов", 5),
                new("Прирост опыта учёного", 5)
            ],
            ["scientist_trait_fast_learner"] =
            [
                new("Прирост опыта учёного", 10)
            ],
            ["scientist_trait_resourceful"] =
            [
                new("Потребление снабжения исследовательскими комплексами", -10)
            ],
            ["scientist_trait_aircraft_specialist"] =
            [
                new("Скорость исследований авиационных спецпроектов", 5)
            ],
            ["scientist_trait_rocketry_specialist"] =
            [
                new("Скорость исследований ракетных спецпроектов", 5)
            ],
            ["scientist_trait_electronics_specialist"] =
            [
                new("Скорость исследований радарных спецпроектов", 5)
            ],
            ["scientist_trait_helicopter_expert"] =
            [
                new("Скорость исследований вертолётных спецпроектов", 15)
            ],
            ["scientist_trait_jet_expert"] =
            [
                new("Скорость исследований реактивных спецпроектов", 10)
            ],
            ["scientist_trait_bombs_expert"] =
            [
                new("Скорость исследований бомбовых спецпроектов", 10)
            ],
            ["scientist_trait_guidance_systems_expert"] =
            [
                new("Скорость исследований управляемых бомб", 10)
            ],
            ["scientist_trait_armored_specialist"] =
            [
                new("Скорость исследований танковых спецпроектов", 5)
            ],
            ["scientist_trait_artillery_specialist"] =
            [
                new("Скорость исследований артиллерийских спецпроектов", 5)
            ],
            ["scientist_trait_submarine_specialist"] =
            [
                new("Скорость исследований подводных спецпроектов", 5)
            ],
            ["scientist_trait_surface_ship_specialist"] =
            [
                new("Скорость исследований надводных спецпроектов", 5)
            ],
            ["scientist_trait_nuclear_specialist"] =
            [
                new("Скорость исследований ядерных спецпроектов", 5)
            ],
            ["scientist_trait_nuclear_warfare_expert"] =
            [
                new("Скорость исследований ядерного вооружения", 10)
            ],
            ["scientist_trait_nuclear_power_expert"] =
            [
                new("Скорость исследований ядерной энергетики", 10)
            ]
        };

    public static string BuildSummary(IEnumerable<string> traitKeys)
    {
        var totals = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
        var notes = new List<string>();

        foreach (var traitKey in traitKeys.Distinct(StringComparer.Ordinal))
        {
            if (string.Equals(traitKey, "scientist_trait_schrodingers_trait", StringComparison.Ordinal))
            {
                notes.Add("Черта Шредингера: декоративный визуальный эффект.");
                continue;
            }

            if (!EffectsByTrait.TryGetValue(traitKey, out var effects))
            {
                continue;
            }

            foreach (var effect in effects)
            {
                totals[effect.Label] = totals.GetValueOrDefault(effect.Label) + effect.Value;
            }
        }

        var lines = totals
            .OrderBy(item => item.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(item => $"{item.Key}: {FormatSignedPercent(item.Value)}")
            .ToList();

        lines.AddRange(notes);

        return lines.Count == 0
            ? "Суммарные бонусы пока не определены."
            : string.Join(Environment.NewLine, lines);
    }

    private static string FormatSignedPercent(int value) =>
        value > 0 ? $"+{value}%" : $"{value}%";
}

internal sealed record ScientistBonusEffect(string Label, int Value);
