using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;

namespace HOI4SaveEditor.Core;

public sealed class Hoi4SaveGame
{
    public Hoi4SaveGame(
        string sourcePath,
        string[] lines,
        Encoding encoding,
        IReadOnlyList<CountrySave> countries,
        string? playerCountryTag,
        IReadOnlyDictionary<int, ScientistReference> scientistDirectory,
        IReadOnlyList<IntelligenceAdvisorReference> intelligenceAdvisors,
        IReadOnlyDictionary<string, int> factionIdsByCountry)
    {
        SourcePath = sourcePath;
        Lines = lines;
        Encoding = encoding;
        Countries = countries;
        PlayerCountryTag = playerCountryTag;
        ScientistDirectory = scientistDirectory;
        IntelligenceAdvisors = intelligenceAdvisors;
        FactionIdsByCountry = factionIdsByCountry;
    }

    public string SourcePath { get; }

    public string[] Lines { get; }

    public Encoding Encoding { get; }

    public IReadOnlyList<CountrySave> Countries { get; }

    public string? PlayerCountryTag { get; }

    public IReadOnlyDictionary<int, ScientistReference> ScientistDirectory { get; }

    public IReadOnlyList<IntelligenceAdvisorReference> IntelligenceAdvisors { get; }

    public IReadOnlyDictionary<string, int> FactionIdsByCountry { get; }

    public IEnumerable<OperativeSave> AllOperatives => Countries.SelectMany(country => country.Operatives);

    public IEnumerable<ScientistSave> AllScientists => Countries.SelectMany(country => country.Scientists);

    public IEnumerable<AllianceIntelligenceSlotSave> AllAllianceIntelligenceSlots =>
        Countries.SelectMany(country => country.AllianceIntelligenceSlots);

    public int? GetFactionId(string countryTag) =>
        FactionIdsByCountry.TryGetValue(countryTag, out var factionId) ? factionId : null;

    public IReadOnlyCollection<string> GetFactionMembers(string countryTag)
    {
        var factionId = GetFactionId(countryTag);
        if (factionId is null)
        {
            return Array.Empty<string>();
        }

        return FactionIdsByCountry
            .Where(item => item.Value == factionId.Value)
            .Select(item => item.Key)
            .OrderBy(item => item, StringComparer.Ordinal)
            .ToArray();
    }

    public void ResetAllChanges()
    {
        foreach (var operative in AllOperatives)
        {
            operative.ResetChanges();
        }

        foreach (var scientist in AllScientists)
        {
            scientist.ResetChanges();
        }

        foreach (var country in Countries)
        {
            country.ResetOperativeOrder();

            foreach (var program in country.ResearchPrograms)
            {
                program.ResetChanges();
            }

            country.ResetResearchProgramsOrder();

            foreach (var slot in country.AllianceIntelligenceSlots)
            {
                slot.ResetChanges();
            }
        }
    }
}

public sealed class CountrySave
{
    private readonly List<OperativeSave> _operatives;
    private readonly int[] _originalActiveOperativeOrder;
    private readonly int[] _originalRecruitableOperativeOrder;
    private readonly List<ResearchProgramSave> _researchPrograms;
    private readonly int[] _originalProgramOrder;

    public CountrySave(
        string tag,
        string agencyName,
        IReadOnlyList<OperativeSave> operatives,
        IReadOnlyList<ScientistSave> scientists,
        IReadOnlyList<ResearchProgramSave> researchPrograms,
        IReadOnlyList<AllianceIntelligenceSlotSave> allianceIntelligenceSlots,
        string? rulingPartyKey,
        string? cosmeticTag,
        string? autonomyState,
        string? overlordTag,
        string? originalTag)
    {
        Tag = tag;
        AgencyName = agencyName;
        Scientists = scientists;
        AllianceIntelligenceSlots = allianceIntelligenceSlots;
        RulingPartyKey = rulingPartyKey;
        CosmeticTag = cosmeticTag;
        AutonomyState = autonomyState;
        OverlordTag = overlordTag;
        OriginalTag = originalTag;
        _operatives = [.. operatives];
        _originalActiveOperativeOrder = BuildOperativeOrder(OperativeRosterSource.ActiveAgency);
        _originalRecruitableOperativeOrder = BuildOperativeOrder(OperativeRosterSource.RecruitablePool);
        _researchPrograms = [.. researchPrograms];
        _originalProgramOrder = _researchPrograms.Select(program => program.Id).ToArray();
    }

    public string Tag { get; }

    public string AgencyName { get; }

    public IReadOnlyList<OperativeSave> Operatives => _operatives;

    public IReadOnlyList<ScientistSave> Scientists { get; }

    public IReadOnlyList<AllianceIntelligenceSlotSave> AllianceIntelligenceSlots { get; }

    public string? RulingPartyKey { get; }

    public string? CosmeticTag { get; }

    public string? AutonomyState { get; }

    public string? OverlordTag { get; }

    public string? OriginalTag { get; }

    public IReadOnlyList<ResearchProgramSave> ResearchPrograms => _researchPrograms;

    public bool AreOperativesDirty =>
        IsOperativeOrderDirty || _operatives.Any(operative => operative.IsDirty);

    public bool AreResearchProgramsDirty =>
        IsResearchProgramOrderDirty || _researchPrograms.Any(program => program.IsDirty);

    public bool AreAllianceIntelligenceSlotsDirty =>
        AllianceIntelligenceSlots.Any(slot => slot.IsDirty);

    public bool IsOperativeOrderDirty =>
        IsOperativeOrderDirtyFor(OperativeRosterSource.ActiveAgency) ||
        IsOperativeOrderDirtyFor(OperativeRosterSource.RecruitablePool);

    public bool IsResearchProgramOrderDirty =>
        !_researchPrograms.Select(program => program.Id).SequenceEqual(_originalProgramOrder);

    public bool IsOperativeOrderDirtyFor(OperativeRosterSource source)
    {
        var originalOrder = source == OperativeRosterSource.ActiveAgency
            ? _originalActiveOperativeOrder
            : _originalRecruitableOperativeOrder;

        return !_operatives
            .Where(operative => operative.Source == source)
            .Select(operative => operative.Id)
            .SequenceEqual(originalOrder);
    }

    public void MoveOperative(OperativeRosterSource source, int oldIndex, int newIndex)
    {
        var sourceOperatives = _operatives
            .Where(operative => operative.Source == source)
            .ToList();

        if (oldIndex < 0 || oldIndex >= sourceOperatives.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(oldIndex));
        }

        if (newIndex < 0 || newIndex >= sourceOperatives.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(newIndex));
        }

        if (oldIndex == newIndex)
        {
            return;
        }

        var operative = sourceOperatives[oldIndex];
        sourceOperatives.RemoveAt(oldIndex);
        sourceOperatives.Insert(newIndex, operative);
        ReplaceOperativesForSource(source, sourceOperatives);
    }

    public void ResetOperativeOrder()
    {
        if (!IsOperativeOrderDirty)
        {
            return;
        }

        ResetOperativeOrderForSource(OperativeRosterSource.ActiveAgency, _originalActiveOperativeOrder);
        ResetOperativeOrderForSource(OperativeRosterSource.RecruitablePool, _originalRecruitableOperativeOrder);
    }

    public void MoveResearchProgram(int oldIndex, int newIndex)
    {
        if (oldIndex < 0 || oldIndex >= _researchPrograms.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(oldIndex));
        }

        if (newIndex < 0 || newIndex >= _researchPrograms.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(newIndex));
        }

        if (oldIndex == newIndex)
        {
            return;
        }

        var program = _researchPrograms[oldIndex];
        _researchPrograms.RemoveAt(oldIndex);
        _researchPrograms.Insert(newIndex, program);
    }

    public void ResetResearchProgramsOrder()
    {
        if (!AreResearchProgramsDirty)
        {
            return;
        }

        var ordered = _originalProgramOrder
            .Select(id => _researchPrograms.First(program => program.Id == id))
            .ToArray();

        _researchPrograms.Clear();
        _researchPrograms.AddRange(ordered);
    }

    private int[] BuildOperativeOrder(OperativeRosterSource source) =>
        _operatives
            .Where(operative => operative.Source == source)
            .Select(operative => operative.Id)
            .ToArray();

    private void ResetOperativeOrderForSource(OperativeRosterSource source, IReadOnlyList<int> originalOrder)
    {
        if (originalOrder.Count == 0)
        {
            return;
        }

        var ordered = originalOrder
            .Select(id => _operatives.First(operative => operative.Id == id))
            .ToList();

        ReplaceOperativesForSource(source, ordered);
    }

    private void ReplaceOperativesForSource(OperativeRosterSource source, IReadOnlyList<OperativeSave> orderedSourceOperatives)
    {
        var sourceIndex = 0;
        for (var index = 0; index < _operatives.Count; index++)
        {
            if (_operatives[index].Source != source)
            {
                continue;
            }

            _operatives[index] = orderedSourceOperatives[sourceIndex++];
        }
    }
}

public sealed class OperativeSave : TraitEditableEntity
{
    private readonly List<string> _originalNationalities;
    private readonly List<string> _currentNationalities;
    private readonly int _originalSkill;
    private int _currentSkill;

    internal OperativeSave(
        int id,
        string rawName,
        IEnumerable<NameEditLocation> nameLocations,
        int skill,
        SkillLineLocation? skillLocation,
        string state,
        OperativeRosterSource source,
        IEnumerable<string> traits,
        TraitBlockLocation? traitLocation,
        BlockEditLocation? traitContainerLocation,
        IEnumerable<string> nationalities,
        NationalityBlockLocation? nationalityLocation,
        string? portraitKey,
        PortraitEditLocation? portraitLocation)
        : base(rawName, nameLocations, traits, traitLocation, traitContainerLocation, portraitKey, portraitLocation)
    {
        Id = id;
        _originalSkill = NormalizeSkill(skill);
        _currentSkill = _originalSkill;
        SkillLocation = skillLocation;
        State = state;
        Source = source;
        _originalNationalities = NormalizeNationalities(nationalities);
        _currentNationalities = [.. _originalNationalities];
        NationalityLocation = nationalityLocation;
    }

    public int Id { get; }

    public string RawName => CurrentRawName;

    public string OriginalRawName => OriginalName;

    public string DisplayName => SaveNameFormatter.ToDisplayName(RawName);

    public int Skill => _currentSkill;

    public int OriginalSkill => _originalSkill;

    public string State { get; }

    public OperativeRosterSource Source { get; }

    public IReadOnlyList<string> CurrentNationalities => _currentNationalities.ToArray();

    public bool CanEditNationalities => NationalityLocation is not null || TraitContainerLocation is not null;

    public bool CanEditSkill => SkillLocation is not null || TraitContainerLocation is not null;

    internal SkillLineLocation? SkillLocation { get; }

    internal NationalityBlockLocation? NationalityLocation { get; }

    internal bool AreNationalitiesDirty => !_currentNationalities.SequenceEqual(_originalNationalities, StringComparer.OrdinalIgnoreCase);

    internal bool IsSkillDirty => _currentSkill != _originalSkill;

    protected override bool HasExtendedDirtyState => AreNationalitiesDirty || IsSkillDirty;

    public bool HasNationality(string? tag)
    {
        var normalized = NormalizeNationality(tag);
        return normalized is not null && _currentNationalities.Contains(normalized, StringComparer.OrdinalIgnoreCase);
    }

    public void AddNationality(string? tag)
    {
        var normalized = NormalizeNationality(tag);
        if (normalized is null || HasNationality(normalized))
        {
            return;
        }

        _currentNationalities.Add(normalized);
    }

    public void RemoveNationality(string? tag)
    {
        var normalized = NormalizeNationality(tag);
        if (normalized is null)
        {
            return;
        }

        _currentNationalities.RemoveAll(item => string.Equals(item, normalized, StringComparison.OrdinalIgnoreCase));
    }

    public void SetNationalities(IEnumerable<string> nationalities)
    {
        _currentNationalities.Clear();
        _currentNationalities.AddRange(NormalizeNationalities(nationalities));
    }

    public void SetSkill(int skill) => _currentSkill = NormalizeSkill(skill);

    protected override void ResetExtendedChanges()
    {
        _currentSkill = _originalSkill;
        _currentNationalities.Clear();
        _currentNationalities.AddRange(_originalNationalities);
    }

    private static int NormalizeSkill(int skill) => Math.Clamp(skill <= 0 ? 1 : skill, 1, 2);

    private static List<string> NormalizeNationalities(IEnumerable<string> nationalities)
    {
        var normalized = new List<string>();
        foreach (var tag in nationalities)
        {
            var normalizedTag = NormalizeNationality(tag);
            if (normalizedTag is null || normalized.Contains(normalizedTag, StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            normalized.Add(normalizedTag);
        }

        return normalized;
    }

    private static string? NormalizeNationality(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return null;
        }

        var normalized = tag
            .Trim()
            .Trim('"')
            .ToUpperInvariant();

        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }
}

public sealed class ScientistSave : TraitEditableEntity
{
    internal ScientistSave(
        int characterId,
        string token,
        string rawName,
        IEnumerable<NameEditLocation> nameLocations,
        string countryTag,
        ScientistRosterSource source,
        bool isAssigned,
        bool isInjured,
        IReadOnlyDictionary<string, int> specializations,
        IReadOnlyList<ResearchProgramSave> assignments,
        IEnumerable<string> traits,
        TraitBlockLocation? traitLocation,
        BlockEditLocation? traitContainerLocation,
        string? portraitKey,
        PortraitEditLocation? portraitLocation)
        : base(rawName, nameLocations, traits, traitLocation, traitContainerLocation, portraitKey, portraitLocation)
    {
        CharacterId = characterId;
        Token = token;
        CountryTag = countryTag;
        Source = source;
        IsAssigned = isAssigned;
        IsInjured = isInjured;
        Specializations = new ReadOnlyDictionary<string, int>(new Dictionary<string, int>(specializations, StringComparer.Ordinal));
        Assignments = assignments;
    }

    public int CharacterId { get; }

    public string Token { get; }

    public string RawName => CurrentRawName;

    public string OriginalRawName => OriginalName;

    public string CountryTag { get; }

    public ScientistRosterSource Source { get; }

    public bool IsAssigned { get; }

    public bool IsInjured { get; }

    public IReadOnlyDictionary<string, int> Specializations { get; }

    public IReadOnlyList<ResearchProgramSave> Assignments { get; }

    public string DisplayName => SaveNameFormatter.ToDisplayName(RawName);
}

public sealed class ResearchProgramSave
{
    private readonly int?[] _originalSupportScientistIds;
    private readonly int?[] _currentSupportScientistIds;

    internal ResearchProgramSave(
        int id,
        string projectKey,
        string buildingKey,
        int provinceId,
        int? scientistCharacterId,
        IReadOnlyList<int> supportScientistCharacterIds,
        ProgramBlockLocation? blockLocation)
    {
        Id = id;
        ProjectKey = projectKey;
        BuildingKey = buildingKey;
        ProvinceId = provinceId;
        ScientistCharacterId = scientistCharacterId;
        _originalSupportScientistIds = NormalizeSupportScientists(supportScientistCharacterIds);
        _currentSupportScientistIds = NormalizeSupportScientists(supportScientistCharacterIds);
        BlockLocation = blockLocation;
    }

    public int Id { get; }

    public string ProjectKey { get; }

    public string BuildingKey { get; }

    public int ProvinceId { get; }

    public int? ScientistCharacterId { get; }

    public IReadOnlyList<int> SupportScientistCharacterIds =>
        _currentSupportScientistIds.OfType<int>().ToArray();

    public bool IsDirty => !_currentSupportScientistIds.SequenceEqual(_originalSupportScientistIds);

    public int? GetSupportScientistId(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= _currentSupportScientistIds.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex));
        }

        return _currentSupportScientistIds[slotIndex];
    }

    public void SetSupportScientist(int slotIndex, int? scientistCharacterId)
    {
        if (slotIndex < 0 || slotIndex >= _currentSupportScientistIds.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex));
        }

        if (scientistCharacterId == ScientistCharacterId)
        {
            scientistCharacterId = null;
        }

        for (var index = 0; index < _currentSupportScientistIds.Length; index++)
        {
            if (index == slotIndex)
            {
                continue;
            }

            if (_currentSupportScientistIds[index] == scientistCharacterId)
            {
                _currentSupportScientistIds[index] = null;
            }
        }

        _currentSupportScientistIds[slotIndex] = scientistCharacterId;
    }

    public void ResetChanges()
    {
        Array.Copy(_originalSupportScientistIds, _currentSupportScientistIds, _originalSupportScientistIds.Length);
    }

    public string BuildingDisplayName =>
        BuildingKey switch
        {
            "nuclear_facility" => "Ядерный комплекс",
            "air_facility" => "Авиационный комплекс",
            "land_facility" => "Сухопутный комплекс",
            "naval_facility" => "Морской комплекс",
            "rocket_site" => "Ракетный комплекс",
            "" => "Неизвестный комплекс",
            _ => SaveNameFormatter.ToDisplayName(BuildingKey)
        };

    internal ProgramBlockLocation? BlockLocation { get; }

    private static int?[] NormalizeSupportScientists(IEnumerable<int> scientistIds)
    {
        var values = scientistIds
            .Distinct()
            .Take(3)
            .Cast<int?>()
            .ToList();

        while (values.Count < 3)
        {
            values.Add(null);
        }

        return values.ToArray();
    }
}

public sealed class AllianceIntelligenceSlotSave
{
    private readonly string? _originalAdvisorKey;
    private string? _currentAdvisorKey;

    internal AllianceIntelligenceSlotSave(
        int slotIndex,
        string ownerTag,
        string slotName,
        string summaryText,
        string? advisorKey,
        AdvisorLineLocation? advisorLocation,
        BlockEditLocation blockLocation)
    {
        SlotIndex = slotIndex;
        OwnerTag = ownerTag;
        SlotName = slotName;
        SummaryText = summaryText;
        _originalAdvisorKey = NormalizeAdvisorKey(advisorKey);
        _currentAdvisorKey = NormalizeAdvisorKey(advisorKey);
        AdvisorLocation = advisorLocation;
        BlockLocation = blockLocation;
    }

    public int SlotIndex { get; }

    public string OwnerTag { get; }

    public string SlotName { get; }

    public string SummaryText { get; }

    public string? CurrentAdvisorKey => _currentAdvisorKey;

    public bool IsDirty => !string.Equals(_currentAdvisorKey, _originalAdvisorKey, StringComparison.Ordinal);

    internal AdvisorLineLocation? AdvisorLocation { get; }

    internal BlockEditLocation BlockLocation { get; }

    public void SetAdvisorKey(string? advisorKey) => _currentAdvisorKey = NormalizeAdvisorKey(advisorKey);

    public void ResetChanges() => _currentAdvisorKey = _originalAdvisorKey;

    private static string? NormalizeAdvisorKey(string? advisorKey) =>
        string.IsNullOrWhiteSpace(advisorKey) ? null : advisorKey.Trim();
}

public abstract class TraitEditableEntity
{
    private readonly string _originalName;
    private readonly List<string> _originalTraits;
    private readonly List<string> _currentTraits;
    private readonly NameEditLocation[] _nameLocations;
    private string _currentName;
    private readonly string? _originalPortraitKey;
    private string? _currentPortraitKey;

    internal TraitEditableEntity(
        string rawName,
        IEnumerable<NameEditLocation> nameLocations,
        IEnumerable<string> traits,
        TraitBlockLocation? traitLocation,
        BlockEditLocation? traitContainerLocation,
        string? portraitKey,
        PortraitEditLocation? portraitLocation)
    {
        _originalName = NormalizeName(rawName);
        _currentName = _originalName;
        _nameLocations = nameLocations
            .DistinctBy(location => location.LineIndex)
            .ToArray();
        _originalTraits = NormalizeTraits(traits);
        _currentTraits = [.. _originalTraits];
        TraitLocation = traitLocation;
        TraitContainerLocation = traitContainerLocation;
        _originalPortraitKey = NormalizePortraitKey(portraitKey);
        _currentPortraitKey = NormalizePortraitKey(portraitKey);
        PortraitLocation = portraitLocation;
    }

    internal bool AreTraitsDirty => !_currentTraits.SequenceEqual(_originalTraits);

    public bool IsNameDirty => !string.Equals(_currentName, _originalName, StringComparison.Ordinal);

    internal bool IsPortraitDirty => !string.Equals(_currentPortraitKey, _originalPortraitKey, StringComparison.Ordinal);

    protected virtual bool HasExtendedDirtyState => false;

    public bool IsDirty => IsNameDirty || AreTraitsDirty || IsPortraitDirty || HasExtendedDirtyState;

    public bool CanEditName => _nameLocations.Length > 0;

    public bool CanEditTraits => TraitLocation is not null || TraitContainerLocation is not null;

    public bool CanEditPortrait => PortraitLocation is not null;

    internal TraitBlockLocation? TraitLocation { get; }

    internal BlockEditLocation? TraitContainerLocation { get; }

    internal PortraitEditLocation? PortraitLocation { get; }

    internal IReadOnlyList<NameEditLocation> NameLocations => _nameLocations;

    public string CurrentRawName => _currentName;

    public string OriginalName => _originalName;

    public IReadOnlyList<string> CurrentTraits => _currentTraits.ToArray();

    public string? CurrentPortraitKey => _currentPortraitKey;

    public string? OriginalPortraitKey => _originalPortraitKey;

    public bool HasTrait(string key) => _currentTraits.Contains(key);

    public void SetRawName(string rawName)
    {
        var normalized = NormalizeName(rawName);
        if (!string.IsNullOrWhiteSpace(normalized))
        {
            _currentName = normalized;
        }
    }

    public void SetTrait(string key, bool isSelected)
    {
        if (isSelected)
        {
            if (!_currentTraits.Contains(key))
            {
                _currentTraits.Add(key);
            }
        }
        else
        {
            _currentTraits.Remove(key);
        }
    }

    public void SetTraits(IEnumerable<string> keys)
    {
        _currentTraits.Clear();
        _currentTraits.AddRange(NormalizeTraits(keys));
    }

    public void MoveTrait(string key, int direction)
    {
        var currentIndex = _currentTraits.FindIndex(item => string.Equals(item, key, StringComparison.Ordinal));
        if (currentIndex < 0)
        {
            return;
        }

        var targetIndex = Math.Clamp(currentIndex + direction, 0, _currentTraits.Count - 1);
        if (targetIndex == currentIndex)
        {
            return;
        }

        var trait = _currentTraits[currentIndex];
        _currentTraits.RemoveAt(currentIndex);
        _currentTraits.Insert(targetIndex, trait);
    }

    public void SetPortraitKey(string? portraitKey) => _currentPortraitKey = NormalizePortraitKey(portraitKey);

    public void ResetChanges()
    {
        _currentName = _originalName;
        _currentTraits.Clear();
        _currentTraits.AddRange(_originalTraits);

        _currentPortraitKey = _originalPortraitKey;
        ResetExtendedChanges();
    }

    protected virtual void ResetExtendedChanges()
    {
    }

    private static string NormalizeName(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return string.Empty;
        }

        return string.Join(" ", rawName
            .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            .Trim();
    }

    private static List<string> NormalizeTraits(IEnumerable<string> traits)
    {
        var orderedTraits = new List<string>();
        var knownTraits = new HashSet<string>(StringComparer.Ordinal);

        foreach (var trait in traits)
        {
            if (string.IsNullOrWhiteSpace(trait) || !knownTraits.Add(trait))
            {
                continue;
            }

            orderedTraits.Add(trait);
        }

        return orderedTraits;
    }

    private static string? NormalizePortraitKey(string? portraitKey)
    {
        if (string.IsNullOrWhiteSpace(portraitKey))
        {
            return null;
        }

        return portraitKey.EndsWith("_small", StringComparison.OrdinalIgnoreCase)
            ? portraitKey[..^6]
            : portraitKey;
    }
}

public sealed record TraitDefinition(string Key, string DisplayName, string Description);

public sealed record ScientistReference(
    int CharacterId,
    string Token,
    string RawName,
    string CountryTag,
    IReadOnlyDictionary<string, int> Specializations,
    IReadOnlyCollection<string> Traits,
    string? PortraitKey)
{
    public string DisplayName => SaveNameFormatter.ToDisplayName(string.IsNullOrWhiteSpace(RawName) ? Token : RawName);
}

public sealed record IntelligenceAdvisorReference(
    int CharacterId,
    string AdvisorKey,
    string Token,
    string RawName,
    string CountryTag,
    string? PortraitKey,
    string AdvisorSlotKey,
    IReadOnlyList<string> TraitKeys)
{
    public string DisplayName => SaveNameFormatter.ToDisplayName(string.IsNullOrWhiteSpace(RawName) ? Token : RawName);
}

public static class TraitCatalogs
{
    public static IReadOnlyList<TraitDefinition> OperativeTraits { get; } =
    [
        new("operative_commando", "Коммандо", "Этот агент прошёл курсы подготовки коммандос."),
        new("operative_seducer", "Соблазнитель", "Этот агент проявил способность влезать другим в голову — иногда через спальню."),
        new("operative_infiltrator", "Мастер внедрения", "Этот агент быстро приспосабливается к любой обстановке и безупречно сливается с толпой."),
        new("operative_master_interrogator", "Мастер допросов", "Этот агент умеет разговорить людей."),
        new("operative_linguist", "Лингвист", "Этот агент быстро осваивает новые языки."),
        new("operative_double_agent", "Двойной агент", "Этот агент перешел к вам на службу от врага."),
        new("operative_tough", "Крутой", "Этот агент не сдаётся под пытками."),
        new("operative_safe_cracker", "Взломщик сейфов", "Этот агент привлёк наше внимание способностью взламывать сейфы и замки."),
        new("operative_well_groomed", "Модник", "Этот агент содержит безупречный гардероб и тщательно следит за причёской."),
        new("operative_natural_orator", "Прирождённый оратор", "Этот агент умеет найти правильные слова."),
        new("operative_escape_artist", "Мастер побега", "Не построили ещё тюрьму, из которой не мог бы сбежать этот агент."),
        new("operative_demolition_expert", "Эксперт-подрывник", "Этот агент отлично владеет разными способами устраивать взрывы.")
    ];

    public static IReadOnlyList<TraitDefinition> ScientistTraits { get; } =
    [
        new("scientist_trait_genius", "Гений", "Визионер, раздвигающий границы науки и технологии."),
        new("scientist_trait_brilliant_theorist", "Превосходный теоретик", "Мастер абстрактных концепций и теорий, способный произвести революцию в военной стратегии и научных изысканиях."),
        new("scientist_trait_gifted_engineer", "Талантливый инженер", "Талантливый инженер, способный решать сложные технические задачи в самых разных областях."),
        new("scientist_trait_bright", "Талантливый", "Ученый с острым умом, отлично схватывающий новые концепции и эффективно применяющий их."),
        new("scientist_trait_fast_learner", "Легкообучаемый", "Быстро приспосабливается к новым испытаниям, учится быстрее других и достигает больших успехов."),
        new("scientist_trait_resourceful", "Находчивый", "Всегда находит креативный подход даже при недостатке ресурсов."),
        new("scientist_trait_schrodingers_trait", "Черта Шредингера", "Декоративная черта с квантовой иронией."),
        new("scientist_trait_aircraft_specialist", "Специалист по авиации", "Специалист по аэродинамике и проектированию самолетов."),
        new("scientist_trait_rocketry_specialist", "Специалист по ракетам", "Специализируется на ракетной технике и двигателях."),
        new("scientist_trait_electronics_specialist", "Специалист по электронике", "Специалист по связи, радарам и вычислительным системам."),
        new("scientist_trait_helicopter_expert", "Эксперт по вертолетам", "Новатор в области вертолетной техники."),
        new("scientist_trait_jet_expert", "Эксперт по реактивным самолетам", "Эксперт по реактивной технике и ранним реактивным двигателям."),
        new("scientist_trait_bombs_expert", "Эксперт по бомбам", "Мастер по разработке взрывных устройств и высокоточных бомб."),
        new("scientist_trait_guidance_systems_expert", "Эксперт по системам наведения", "Эксперт по ранним системам наведения и управляемым боеприпасам."),
        new("scientist_trait_armored_specialist", "Специалист по бронетехнике", "Опытный инженер по танкам и бронемашинам."),
        new("scientist_trait_artillery_specialist", "Специалист по артиллерии", "Специалист по дальнобойным и крупнокалиберным системам."),
        new("scientist_trait_submarine_specialist", "Специалист по подводным лодкам", "Специалист по скрытной подводной войне и технологиям подлодок."),
        new("scientist_trait_surface_ship_specialist", "Специалист по кораблям", "Специализируется на разработке крупных кораблей и новых морских технологий."),
        new("scientist_trait_nuclear_specialist", "Специалист-ядерщик", "Физик, глубоко погруженный в деление ядра и цепные реакции."),
        new("scientist_trait_nuclear_warfare_expert", "Эксперт по ядерной войне", "Эксперт по применению ядерной физики в создании оружия."),
        new("scientist_trait_nuclear_power_expert", "Эксперт по ядерной энергетике", "Специалист по добыче энергии из деления ядра.")
    ];

    public static IReadOnlyDictionary<string, int> OperativeOrder { get; } = BuildOrder(OperativeTraits);

    public static IReadOnlyDictionary<string, int> ScientistOrder { get; } = BuildOrder(ScientistTraits);

    public static TraitDefinition? FindOperative(string key) =>
        OperativeTraits.FirstOrDefault(trait => string.Equals(trait.Key, key, StringComparison.Ordinal));

    public static TraitDefinition? FindScientist(string key) =>
        ScientistTraits.FirstOrDefault(trait => string.Equals(trait.Key, key, StringComparison.Ordinal));

    private static IReadOnlyDictionary<string, int> BuildOrder(IReadOnlyList<TraitDefinition> traits) =>
        new ReadOnlyDictionary<string, int>(
            traits
                .Select((trait, index) => new KeyValuePair<string, int>(trait.Key, index))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
}

public enum OperativeRosterSource
{
    ActiveAgency,
    RecruitablePool
}

[Flags]
public enum ScientistRosterSource
{
    None = 0,
    ActiveRoster = 1,
    RecruitmentPool = 2
}

public static class SaveNameFormatter
{
    public static bool LooksLikeSaveToken(string rawValue) =>
        !string.IsNullOrWhiteSpace(rawValue) && rawValue.Contains('_');

    public static string ToDisplayName(string rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue))
        {
            return "Без имени";
        }

        if (!LooksLikeSaveToken(rawValue))
        {
            return rawValue;
        }

        var normalized = rawValue;
        if (normalized.Length > 4 && normalized[3] == '_')
        {
            normalized = normalized[4..];
        }

        normalized = normalized.Replace('_', ' ');
        return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(normalized.ToLower(CultureInfo.CurrentCulture));
    }
}

internal sealed record NameEditLocation(int LineIndex, string Indent);
internal sealed record SkillLineLocation(int LineIndex, string Indent);
internal sealed record TraitBlockLocation(int StartLineIndex, int EndLineIndex, string Indent, string ItemIndent, bool UseQuotes);
internal sealed record BlockEditLocation(int StartLineIndex, int EndLineIndex, string Indent, string ItemIndent);
internal sealed record NationalityBlockLocation(int StartLineIndex, int EndLineIndex, string Indent, string ItemIndent);
internal sealed record AdvisorLineLocation(int LineIndex, string Indent);
internal sealed record PortraitEditLocation(
    int? LargeLineIndex,
    string LargeIndent,
    int? SmallLineIndex,
    string SmallIndent);
internal sealed record ProgramBlockLocation(int StartLineIndex, int EndLineIndex);
