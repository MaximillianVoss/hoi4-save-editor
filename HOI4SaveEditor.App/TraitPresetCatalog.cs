using HOI4SaveEditor.Core;

namespace HOI4SaveEditor.App;

internal static class TraitPresetCatalog
{
    public static IReadOnlyList<TraitPresetDefinition> OperativePresets { get; } =
    [
        CreateOperativePreset(
            "Стандартный набор",
            "Ваш базовый комплект для универсального оперативника.",
            "operative_seducer",
            "operative_safe_cracker",
            "operative_commando",
            "operative_infiltrator",
            "operative_linguist"),
        CreateOperativePreset(
            "Полевой диверсант",
            "Набор под диверсии, побег и жёсткую полевую работу.",
            "operative_commando",
            "operative_infiltrator",
            "operative_demolition_expert",
            "operative_escape_artist",
            "operative_tough"),
        CreateOperativePreset(
            "Агент влияния",
            "Набор под вербовку, общение и мягкое проникновение.",
            "operative_seducer",
            "operative_well_groomed",
            "operative_natural_orator",
            "operative_linguist",
            "operative_infiltrator")
    ];

    public static IReadOnlyList<TraitPresetDefinition> ScientistPresets { get; } =
    [
        CreateScientistPreset(
            "Стандарт: Ядерка",
            "Базовый сильный набор под ядерное направление.",
            "scientist_trait_nuclear_specialist",
            "scientist_trait_genius",
            "scientist_trait_bright",
            "scientist_trait_brilliant_theorist",
            "scientist_trait_gifted_engineer"),
        CreateScientistPreset(
            "Стандарт: Сухопутка",
            "Базовый сильный набор под сухопутные проекты.",
            "scientist_trait_armored_specialist",
            "scientist_trait_genius",
            "scientist_trait_bright",
            "scientist_trait_brilliant_theorist",
            "scientist_trait_gifted_engineer"),
        CreateScientistPreset(
            "Стандарт: Авиация",
            "Базовый сильный набор под авиационные проекты.",
            "scientist_trait_aircraft_specialist",
            "scientist_trait_genius",
            "scientist_trait_bright",
            "scientist_trait_brilliant_theorist",
            "scientist_trait_gifted_engineer"),
        CreateScientistPreset(
            "Стандарт: Флот",
            "Базовый сильный набор под морские проекты.",
            "scientist_trait_submarine_specialist",
            "scientist_trait_genius",
            "scientist_trait_bright",
            "scientist_trait_brilliant_theorist",
            "scientist_trait_gifted_engineer"),
        CreateScientistPreset(
            "Стандарт: Ракеты",
            "Базовый сильный набор под ракеты и реактивную технику.",
            "scientist_trait_rocketry_specialist",
            "scientist_trait_genius",
            "scientist_trait_bright",
            "scientist_trait_brilliant_theorist",
            "scientist_trait_gifted_engineer")
    ];

    private static TraitPresetDefinition CreateOperativePreset(
        string name,
        string description,
        params string[] traitKeys) =>
        new(name, description, traitKeys, ResolveSummary(traitKeys, TraitCatalogs.OperativeTraits));

    private static TraitPresetDefinition CreateScientistPreset(
        string name,
        string description,
        params string[] traitKeys) =>
        new(name, description, traitKeys, ResolveSummary(traitKeys, TraitCatalogs.ScientistTraits));

    private static string ResolveSummary(
        IEnumerable<string> traitKeys,
        IReadOnlyList<TraitDefinition> catalog) =>
        string.Join(
            " · ",
            traitKeys.Select(key => catalog.FirstOrDefault(item => item.Key == key)?.DisplayName ?? key));
}

internal sealed record TraitPresetDefinition(
    string Name,
    string Description,
    IReadOnlyList<string> TraitKeys,
    string Summary);
