using HOI4SaveEditor.Core;

namespace HOI4SaveEditor.App;

internal static class ScientistRoleCatalog
{
    private static readonly ScientistRoleDefinition[] RoleDefinitions =
    [
        new("scientist_trait_helicopter_expert", "Специалист по вертолётам"),
        new("scientist_trait_aircraft_specialist", "Специалист по авиации"),
        new("scientist_trait_rocketry_specialist", "Специалист по ракетам"),
        new("scientist_trait_electronics_specialist", "Специалист по электронике и радарам"),
        new("scientist_trait_jet_expert", "Эксперт по реактивной авиации"),
        new("scientist_trait_bombs_expert", "Эксперт по бомбовому вооружению"),
        new("scientist_trait_guidance_systems_expert", "Эксперт по системам наведения"),
        new("scientist_trait_armored_specialist", "Специалист по бронетехнике"),
        new("scientist_trait_artillery_specialist", "Специалист по артиллерии"),
        new("scientist_trait_surface_ship_specialist", "Специалист по надводным кораблям"),
        new("scientist_trait_submarine_specialist", "Специалист по подводным лодкам"),
        new("scientist_trait_nuclear_warfare_expert", "Эксперт по ядерному оружию"),
        new("scientist_trait_nuclear_power_expert", "Эксперт по ядерной энергетике"),
        new("scientist_trait_nuclear_specialist", "Ядерный специалист")
    ];

    public static ScientistRoleDescriptor Describe(ScientistSave scientist) =>
        Describe(scientist.CurrentTraits, scientist.Specializations);

    public static ScientistRoleDescriptor Describe(ScientistReference scientist) =>
        Describe(scientist.Traits, scientist.Specializations);

    private static ScientistRoleDescriptor Describe(
        IEnumerable<string> traits,
        IReadOnlyDictionary<string, int> specializations)
    {
        var traitSet = traits.ToHashSet(StringComparer.Ordinal);
        foreach (var definition in RoleDefinitions)
        {
            if (traitSet.Contains(definition.TraitKey))
            {
                return new ScientistRoleDescriptor(definition.TraitKey, definition.DisplayName);
            }
        }

        var specialization = specializations
            .OrderByDescending(item => item.Value)
            .ThenBy(item => item.Key, StringComparer.Ordinal)
            .Select(item => item.Key)
            .FirstOrDefault();

        return specialization switch
        {
            "specialization_air" => new ScientistRoleDescriptor("scientist_trait_aircraft_specialist", "Специалист по воздушным проектам"),
            "specialization_helicopter" => new ScientistRoleDescriptor("scientist_trait_helicopter_expert", "Специалист по вертолётам"),
            "specialization_aircraft" => new ScientistRoleDescriptor("scientist_trait_aircraft_specialist", "Специалист по авиации"),
            "specialization_rocketry" => new ScientistRoleDescriptor("scientist_trait_rocketry_specialist", "Специалист по ракетам"),
            "specialization_electronics" => new ScientistRoleDescriptor("scientist_trait_electronics_specialist", "Специалист по электронике и радарам"),
            "specialization_jet" => new ScientistRoleDescriptor("scientist_trait_jet_expert", "Эксперт по реактивной авиации"),
            "specialization_bombs" => new ScientistRoleDescriptor("scientist_trait_bombs_expert", "Эксперт по бомбовому вооружению"),
            "specialization_guidance_systems" => new ScientistRoleDescriptor("scientist_trait_guidance_systems_expert", "Эксперт по системам наведения"),
            "specialization_land" => new ScientistRoleDescriptor("scientist_trait_armored_specialist", "Специалист по сухопутным проектам"),
            "specialization_armored" => new ScientistRoleDescriptor("scientist_trait_armored_specialist", "Специалист по бронетехнике"),
            "specialization_artillery" => new ScientistRoleDescriptor("scientist_trait_artillery_specialist", "Специалист по артиллерии"),
            "specialization_naval" => new ScientistRoleDescriptor("scientist_trait_surface_ship_specialist", "Специалист по морским проектам"),
            "specialization_surface_ship" => new ScientistRoleDescriptor("scientist_trait_surface_ship_specialist", "Специалист по надводным кораблям"),
            "specialization_submarine" => new ScientistRoleDescriptor("scientist_trait_submarine_specialist", "Специалист по подводным лодкам"),
            "specialization_nuclear" => new ScientistRoleDescriptor("scientist_trait_nuclear_specialist", "Ядерный специалист"),
            _ => new ScientistRoleDescriptor(null, "Учёный широкого профиля")
        };
    }
}

internal sealed record ScientistRoleDescriptor(string? IconTraitKey, string DisplayName)
{
    public string BadgeText => DisplayName;
}

internal sealed record ScientistRoleDefinition(string TraitKey, string DisplayName);
