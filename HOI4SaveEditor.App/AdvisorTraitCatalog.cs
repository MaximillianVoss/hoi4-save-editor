using HOI4SaveEditor.Core;

namespace HOI4SaveEditor.App;

internal static class AdvisorTraitCatalog
{
    private static readonly IReadOnlyDictionary<string, string> DisplayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["head_of_intelligence"] = "Руководитель разведки",
        ["head_of_the_abwehr"] = "Глава Абвера",
        ["mastermind_code_cracker"] = "Мастер дешифровки",
        ["operative_missionary"] = "Куратор агентуры",
        ["silent_workhorse"] = "Тихая рабочая лошадка",
        ["dismal_enigma"] = "Мрачный гений",
        ["political_specialist"] = "Политический специалист"
    };

    public static IReadOnlyList<string> GetClassDisplayNames(IntelligenceAdvisorReference advisor)
    {
        if (advisor.TraitKeys.Count == 0)
        {
            return ["Без класса"];
        }

        return advisor.TraitKeys
            .Select(GetDisplayName)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    public static string GetPrimaryClassDisplayName(IntelligenceAdvisorReference advisor) =>
        GetClassDisplayNames(advisor).FirstOrDefault() ?? "Без класса";

    public static string GetDisplayName(string? traitKey)
    {
        if (string.IsNullOrWhiteSpace(traitKey))
        {
            return "Без класса";
        }

        return DisplayNames.TryGetValue(traitKey, out var displayName)
            ? displayName
            : SaveNameFormatter.ToDisplayName(traitKey);
    }
}
