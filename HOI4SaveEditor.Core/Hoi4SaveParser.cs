using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HOI4SaveEditor.Core;

internal sealed partial class Hoi4SaveParser
{
    private static readonly Regex CountryTagRegex = new(@"^([A-Z0-9]{3})=\{$", RegexOptions.Compiled);
    private static readonly Regex FactionIdRegex = new(@"id=\{\s*id=(\d+)\s+type=88\s*\}", RegexOptions.Compiled);
    private static readonly Regex OperativeIdRegex = new(@"id=\{\s*id=(\d+)\s+type=4713\s*\}", RegexOptions.Compiled);
    private static readonly Regex CharacterIdRegex = new(@"id=\{\s*id=(\d+)\s+type=73\s*\}", RegexOptions.Compiled);
    private static readonly Regex CharacterRefRegex = new(@"character=\{\s*id=(\d+)\s+type=73\s*\}", RegexOptions.Compiled);
    private static readonly Regex OperativeCharacterRefRegex = new(@"operative=\{\s*id=(\d+)\s+type=4713\s*\}", RegexOptions.Compiled);
    private static readonly Regex ProgramIdRegex = new(@"id=\{\s*id=(\d+)\s+type=83\s*\}", RegexOptions.Compiled);
    private static readonly Regex PlayerCountryRegex = new(@"^player=""?([A-Z0-9]{3})""?$", RegexOptions.Compiled);
    private static readonly Regex OperativeTraitRegex = new(@"operative_[a-z0-9_]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex ScientistTraitRegex = new(@"""?(scientist_trait_[a-z0-9_]+)""?", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex SpecializationRegex = new(@"^(specialization_[a-z0-9_]+)=\{$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex ScientistRefRegex = new(@"scientist=\{\s*id=(\d+)\s+type=73\s*\}", RegexOptions.Compiled);

    static Hoi4SaveParser()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public Hoi4SaveGame Load(string path, IProgress<Hoi4LoadProgress>? progress = null)
    {
        progress?.Report(new Hoi4LoadProgress(2, "Определяю кодировку файла...", true));
        var encoding = DetectEncoding(path);
        progress?.Report(new Hoi4LoadProgress(8, "Читаю сейв в память...", true));
        var lines = File.ReadAllLines(path, encoding);
        var playerCountryTag = ParsePlayerCountryTag(lines);
        progress?.Report(new Hoi4LoadProgress(18, "Разбираю блок character_manager..."));
        var characterData = ParseCharacterData(lines, progress);
        progress?.Report(new Hoi4LoadProgress(56, "Разбираю слоты разведки альянса..."));
        var allianceIntelligenceSlots = ParseAllianceIntelligenceSlots(lines, progress);
        progress?.Report(new Hoi4LoadProgress(62, "Разбираю страны, оперативников, учёных и комплексы..."));
        var countries = ParseCountries(lines, characterData, allianceIntelligenceSlots, progress);
        progress?.Report(new Hoi4LoadProgress(96, "Разбираю состав фракций..."));
        var factionIdsByCountry = ParseFactions(lines, progress);
        var scientistDirectory = characterData.Scientists.ToDictionary(
            pair => pair.Key,
            pair => new ScientistReference(
                pair.Value.CharacterId,
                pair.Value.Token,
                pair.Value.RawName,
                pair.Value.CountryTag,
                pair.Value.Specializations,
                pair.Value.Traits.ToHashSet(StringComparer.Ordinal),
                pair.Value.PortraitKey));
        var intelligenceAdvisors = characterData.IntelligenceAdvisors.Values
            .Select(advisor => new IntelligenceAdvisorReference(
                advisor.CharacterId,
                advisor.AdvisorKey,
                advisor.Token,
                advisor.RawName,
                advisor.CountryTag,
                advisor.PortraitKey,
                advisor.AdvisorSlotKey,
                advisor.TraitKeys))
            .OrderBy(advisor => advisor.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        progress?.Report(new Hoi4LoadProgress(100, "Сейв загружен."));
        return new Hoi4SaveGame(path, lines, encoding, countries, playerCountryTag, scientistDirectory, intelligenceAdvisors, factionIdsByCountry);
    }

    private static string? ParsePlayerCountryTag(IEnumerable<string> lines)
    {
        var depth = 0;
        var inPlayerCountries = false;
        var playerCountriesDepth = -1;

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (PlayerCountryRegex.Match(trimmed) is { Success: true } match)
            {
                return match.Groups[1].Value;
            }

            var openCount = CountBraces(line, '{');
            var closeCount = CountBraces(line, '}');
            var nextDepth = depth + openCount - closeCount;

            if (!inPlayerCountries && depth == 0 && trimmed.Equals("player_countries={", StringComparison.Ordinal))
            {
                inPlayerCountries = true;
                playerCountriesDepth = nextDepth;
            }
            else if (inPlayerCountries &&
                     depth == playerCountriesDepth &&
                     CountryTagRegex.Match(trimmed) is { Success: true } playerCountryMatch)
            {
                return playerCountryMatch.Groups[1].Value;
            }

            if (inPlayerCountries && nextDepth < playerCountriesDepth)
            {
                inPlayerCountries = false;
                playerCountriesDepth = -1;
            }

            depth = nextDepth;
        }

        return null;
    }

    private static IReadOnlyDictionary<string, int> ParseFactions(string[] lines, IProgress<Hoi4LoadProgress>? progress)
    {
        var countryFactions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var depth = 0;
        FactionParseContext? currentFaction = null;
        var factionDepth = -1;
        var inMembers = false;
        var membersDepth = -1;

        for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            ReportLoopProgress(progress, 98, 100, lineIndex, lines.Length, "Разбираю состав фракций...");
            var line = lines[lineIndex];
            var trimmed = line.Trim();
            var openCount = CountBraces(line, '{');
            var closeCount = CountBraces(line, '}');
            var nextDepth = depth + openCount - closeCount;

            if (currentFaction is null && depth == 0 && trimmed.Equals("faction={", StringComparison.Ordinal))
            {
                currentFaction = new FactionParseContext();
                factionDepth = nextDepth;
            }

            if (currentFaction is not null)
            {
                if (currentFaction.Id == 0 &&
                    FactionIdRegex.Match(trimmed) is { Success: true } factionIdMatch)
                {
                    currentFaction.Id = int.Parse(factionIdMatch.Groups[1].Value, CultureInfo.InvariantCulture);
                }

                if (!inMembers && trimmed.Equals("members={", StringComparison.Ordinal))
                {
                    inMembers = true;
                    membersDepth = nextDepth;
                }
                else if (inMembers && trimmed.StartsWith('"'))
                {
                    var member = trimmed.Trim().Trim('"');
                    if (!string.IsNullOrWhiteSpace(member))
                    {
                        currentFaction.Members.Add(member);
                    }
                }
            }

            if (inMembers && nextDepth < membersDepth)
            {
                inMembers = false;
                membersDepth = -1;
            }

            if (currentFaction is not null && nextDepth < factionDepth)
            {
                if (currentFaction.Id > 0)
                {
                    foreach (var member in currentFaction.Members)
                    {
                        countryFactions[member] = currentFaction.Id;
                    }
                }

                currentFaction = null;
                factionDepth = -1;
                inMembers = false;
                membersDepth = -1;
            }

            depth = nextDepth;
        }

        return countryFactions;
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<AllianceIntelligenceSlotSave>> ParseAllianceIntelligenceSlots(
        string[] lines,
        IProgress<Hoi4LoadProgress>? progress)
    {
        var slotsByOwner = new Dictionary<string, List<AllianceIntelligenceSlotSave>>(StringComparer.OrdinalIgnoreCase);
        var depth = 0;
        var inFaction = false;
        var factionDepth = -1;
        var inUpgrades = false;
        var upgradesDepth = -1;
        var inSlots = false;
        var slotsDepth = -1;
        AllianceSlotParseContext? currentSlot = null;
        var slotDepth = -1;
        var slotIndex = 0;

        for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            ReportLoopProgress(progress, 56, 61, lineIndex, lines.Length, "Разбираю слоты разведки альянса...");
            var line = lines[lineIndex];
            var trimmed = line.Trim();
            var openCount = CountBraces(line, '{');
            var closeCount = CountBraces(line, '}');
            var nextDepth = depth + openCount - closeCount;

            if (!inFaction && depth == 0 && trimmed.Equals("faction={", StringComparison.Ordinal))
            {
                inFaction = true;
                factionDepth = nextDepth;
            }

            if (inFaction && !inUpgrades && depth == factionDepth && trimmed.Equals("upgrades={", StringComparison.Ordinal))
            {
                inUpgrades = true;
                upgradesDepth = nextDepth;
            }

            if (inUpgrades)
            {
                if (!inSlots && depth == upgradesDepth && trimmed.Equals("slots={", StringComparison.Ordinal))
                {
                    inSlots = true;
                    slotsDepth = nextDepth;
                }

                if (inSlots && currentSlot is null && depth == slotsDepth && trimmed.Equals("{", StringComparison.Ordinal))
                {
                    currentSlot = new AllianceSlotParseContext(lineIndex, GetLeadingWhitespace(line));
                    slotDepth = nextDepth;
                }

                if (currentSlot is not null)
                {
                    ParseAllianceIntelligenceSlotLine(currentSlot, lineIndex, line, trimmed, depth, nextDepth, slotDepth);
                }

                if (currentSlot is not null && nextDepth < slotDepth)
                {
                    currentSlot.EndLineIndex = lineIndex;
                    var slot = currentSlot.ToSlot(slotIndex);
                    if (slot is not null)
                    {
                        if (!slotsByOwner.TryGetValue(slot.OwnerTag, out var countrySlots))
                        {
                            countrySlots = [];
                            slotsByOwner[slot.OwnerTag] = countrySlots;
                        }

                        countrySlots.Add(slot);
                        slotIndex++;
                    }

                    currentSlot = null;
                    slotDepth = -1;
                }

                if (inSlots && nextDepth < slotsDepth)
                {
                    inSlots = false;
                    slotsDepth = -1;
                }

                if (nextDepth < upgradesDepth)
                {
                    inUpgrades = false;
                    upgradesDepth = -1;
                    inSlots = false;
                    slotsDepth = -1;
                    currentSlot = null;
                    slotDepth = -1;
                }
            }

            if (inFaction && nextDepth < factionDepth)
            {
                inFaction = false;
                factionDepth = -1;
                inUpgrades = false;
                upgradesDepth = -1;
                inSlots = false;
                slotsDepth = -1;
                currentSlot = null;
                slotDepth = -1;
            }

            depth = nextDepth;
        }

        return slotsByOwner.ToDictionary(
            pair => pair.Key,
            pair => (IReadOnlyList<AllianceIntelligenceSlotSave>)pair.Value
                .OrderBy(slot => slot.SlotIndex)
                .ToArray(),
            StringComparer.OrdinalIgnoreCase);
    }

    private static CharacterParseResult ParseCharacterData(string[] lines, IProgress<Hoi4LoadProgress>? progress)
    {
        var scientists = new Dictionary<int, ScientistCharacterData>();
        var operativeCharacters = new Dictionary<int, OperativeCharacterData>();
        var intelligenceAdvisors = new Dictionary<string, IntelligenceAdvisorCharacterData>(StringComparer.OrdinalIgnoreCase);

        var depth = 0;
        CharacterParseContext? currentCharacter = null;
        var characterDepth = -1;
        var inScientist = false;
        var scientistDepth = -1;
        var inTraits = false;
        var traitsDepth = -1;
        var inSkills = false;
        var skillsDepth = -1;
        var inPortraits = false;
        var portraitsDepth = -1;
        var currentPortraitScope = PortraitScope.None;
        var portraitScopeDepth = -1;
        var inAdvisors = false;
        var advisorsDepth = -1;
        AdvisorParseContext? currentAdvisor = null;
        var advisorDepth = -1;
        var inAdvisorTraits = false;
        var advisorTraitsDepth = -1;
        string? currentSpecialization = null;
        var specializationDepth = -1;

        for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            ReportLoopProgress(progress, 18, 56, lineIndex, lines.Length, "Читаю character_manager...");
            var line = lines[lineIndex];
            var trimmed = line.Trim();
            var openCount = CountBraces(line, '{');
            var closeCount = CountBraces(line, '}');
            var nextDepth = depth + openCount - closeCount;

            if (currentCharacter is null && trimmed.Equals("character={", StringComparison.Ordinal))
            {
                currentCharacter = new CharacterParseContext();
                characterDepth = nextDepth;
            }

            if (currentCharacter is not null)
            {
                ParseCharacterLine(
                    currentCharacter,
                    lineIndex,
                    line,
                    trimmed,
                    nextDepth,
                    ref inScientist,
                    ref scientistDepth,
                    ref inTraits,
                    ref traitsDepth,
                    ref inSkills,
                    ref skillsDepth,
                    ref inPortraits,
                    ref portraitsDepth,
                    ref currentPortraitScope,
                    ref portraitScopeDepth,
                    ref inAdvisors,
                    ref advisorsDepth,
                    ref currentAdvisor,
                    ref advisorDepth,
                    ref inAdvisorTraits,
                    ref advisorTraitsDepth,
                    ref currentSpecialization,
                    ref specializationDepth);
            }

            if (currentCharacter is not null && nextDepth < characterDepth)
            {
                if (currentCharacter.HasScientistBlock && currentCharacter.CharacterId > 0)
                {
                    scientists[currentCharacter.CharacterId] = currentCharacter.ToScientistCharacterData();
                }

                if (currentCharacter.HasOperativeRef && currentCharacter.OperativeId > 0)
                {
                    operativeCharacters[currentCharacter.OperativeId] = currentCharacter.ToOperativeCharacterData();
                }

                var advisor = currentCharacter.ToIntelligenceAdvisorCharacterData();
                if (advisor is not null &&
                    !string.IsNullOrWhiteSpace(advisor.AdvisorKey) &&
                    !intelligenceAdvisors.ContainsKey(advisor.AdvisorKey))
                {
                    intelligenceAdvisors[advisor.AdvisorKey] = advisor;
                }

                currentCharacter = null;
                characterDepth = -1;
                inScientist = false;
                scientistDepth = -1;
                inTraits = false;
                traitsDepth = -1;
                inSkills = false;
                skillsDepth = -1;
                inPortraits = false;
                portraitsDepth = -1;
                currentPortraitScope = PortraitScope.None;
                portraitScopeDepth = -1;
                inAdvisors = false;
                advisorsDepth = -1;
                currentAdvisor = null;
                advisorDepth = -1;
                inAdvisorTraits = false;
                advisorTraitsDepth = -1;
                currentSpecialization = null;
                specializationDepth = -1;
            }

            depth = nextDepth;
        }

        return new CharacterParseResult(scientists, operativeCharacters, intelligenceAdvisors);
    }

    private static IReadOnlyList<CountrySave> ParseCountries(
        string[] lines,
        CharacterParseResult characterData,
        IReadOnlyDictionary<string, IReadOnlyList<AllianceIntelligenceSlotSave>> allianceIntelligenceSlots,
        IProgress<Hoi4LoadProgress>? progress)
    {
        var countries = new List<CountrySave>();

        var depth = 0;
        var inCountries = false;
        var countriesDepth = -1;
        CountryParseContext? currentCountry = null;
        var countryDepth = -1;
        var inAgency = false;
        var agencyDepth = -1;
        var inRecruitableOperatives = false;
        var recruitableDepth = -1;
        OperativeParseContext? currentOperative = null;
        var operativeDepth = -1;
        var inOperativeTraits = false;
        var operativeTraitsDepth = -1;
        var inOperativeNationalities = false;
        var operativeNationalitiesDepth = -1;
        var inCharacters = false;
        var charactersDepth = -1;
        CharacterStatusContext? currentCharacterStatus = null;
        var characterStatusDepth = -1;
        var inRecruitScientists = false;
        var recruitScientistsDepth = -1;
        var inProgramStatus = false;
        var programStatusDepth = -1;
        var inPolitics = false;
        var politicsDepth = -1;
        ProgramParseContext? currentProgram = null;
        var programDepth = -1;

        for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            ReportLoopProgress(progress, 62, 96, lineIndex, lines.Length, "Разбираю страны...");
            var line = lines[lineIndex];
            var trimmed = line.Trim();
            var openCount = CountBraces(line, '{');
            var closeCount = CountBraces(line, '}');
            var nextDepth = depth + openCount - closeCount;

            if (!inCountries && depth == 0 && trimmed.StartsWith("countries={", StringComparison.Ordinal))
            {
                inCountries = true;
                countriesDepth = nextDepth;
            }

            if (inCountries &&
                currentCountry is null &&
                depth == countriesDepth &&
                CountryTagRegex.Match(trimmed) is { Success: true } tagMatch)
            {
                currentCountry = new CountryParseContext(tagMatch.Groups[1].Value);
                countryDepth = nextDepth;
            }

            if (currentCountry is not null)
            {
                ParseCountryLine(
                    currentCountry,
                    lineIndex,
                    line,
                    trimmed,
                    depth,
                    nextDepth,
                    ref inAgency,
                    ref agencyDepth,
                    ref inRecruitableOperatives,
                    ref recruitableDepth,
                    ref currentOperative,
                    ref operativeDepth,
                    ref inOperativeTraits,
                    ref operativeTraitsDepth,
                    ref inOperativeNationalities,
                    ref operativeNationalitiesDepth,
                    ref inCharacters,
                    ref charactersDepth,
                    ref currentCharacterStatus,
                    ref characterStatusDepth,
                    ref inRecruitScientists,
                    ref recruitScientistsDepth,
                    ref inProgramStatus,
                    ref programStatusDepth,
                    ref inPolitics,
                    ref politicsDepth,
                    ref currentProgram,
                    ref programDepth,
                    countryDepth);
            }

            if (currentCountry is not null && nextDepth < countryDepth)
            {
                var country = currentCountry.Build(characterData, allianceIntelligenceSlots);
                if (country is not null)
                {
                    countries.Add(country);
                }

                currentCountry = null;
                countryDepth = -1;
                inAgency = false;
                agencyDepth = -1;
                inRecruitableOperatives = false;
                recruitableDepth = -1;
                currentOperative = null;
                operativeDepth = -1;
                inOperativeTraits = false;
                operativeTraitsDepth = -1;
                inOperativeNationalities = false;
                operativeNationalitiesDepth = -1;
                inCharacters = false;
                charactersDepth = -1;
                currentCharacterStatus = null;
                characterStatusDepth = -1;
                inRecruitScientists = false;
                recruitScientistsDepth = -1;
                inProgramStatus = false;
                programStatusDepth = -1;
                inPolitics = false;
                politicsDepth = -1;
                currentProgram = null;
                programDepth = -1;
            }

            if (inCountries && nextDepth < countriesDepth)
            {
                inCountries = false;
                countriesDepth = -1;
            }

            depth = nextDepth;
        }

        return countries;
    }

    private static void ParseCharacterLine(
        CharacterParseContext context,
        int lineIndex,
        string line,
        string trimmed,
        int nextDepth,
        ref bool inScientist,
        ref int scientistDepth,
        ref bool inTraits,
        ref int traitsDepth,
        ref bool inSkills,
        ref int skillsDepth,
        ref bool inPortraits,
        ref int portraitsDepth,
        ref PortraitScope currentPortraitScope,
        ref int portraitScopeDepth,
        ref bool inAdvisors,
        ref int advisorsDepth,
        ref AdvisorParseContext? currentAdvisor,
        ref int advisorDepth,
        ref bool inAdvisorTraits,
        ref int advisorTraitsDepth,
        ref string? currentSpecialization,
        ref int specializationDepth)
    {
        if (CharacterIdRegex.Match(trimmed) is { Success: true } idMatch)
        {
            context.CharacterId = int.Parse(idMatch.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        if (trimmed.StartsWith("token=", StringComparison.Ordinal))
        {
            context.Token = ParseValue(trimmed);
        }

        if (trimmed.StartsWith("name=", StringComparison.Ordinal))
        {
            context.RawName = ParseValue(trimmed);
            context.NameLocation = new NameEditLocation(lineIndex, GetLeadingWhitespace(line));
        }

        if (trimmed.StartsWith("country=", StringComparison.Ordinal))
        {
            context.CountryTag = ParseValue(trimmed);
        }

        if (OperativeCharacterRefRegex.Match(trimmed) is { Success: true } operativeMatch)
        {
            context.HasOperativeRef = true;
            context.OperativeId = int.Parse(operativeMatch.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        if (!inPortraits && trimmed.Equals("portraits={", StringComparison.Ordinal))
        {
            inPortraits = true;
            portraitsDepth = nextDepth;
        }

        if (inPortraits)
        {
            if (currentPortraitScope == PortraitScope.None)
            {
                if (trimmed.Equals("operative={", StringComparison.Ordinal))
                {
                    currentPortraitScope = PortraitScope.Operative;
                    portraitScopeDepth = nextDepth;
                }
                else if (trimmed.Equals("scientist={", StringComparison.Ordinal))
                {
                    currentPortraitScope = PortraitScope.Scientist;
                    portraitScopeDepth = nextDepth;
                }
                else if (trimmed.Equals("army={", StringComparison.Ordinal))
                {
                    currentPortraitScope = PortraitScope.Army;
                    portraitScopeDepth = nextDepth;
                }
            }

            CapturePortraitLine(context, lineIndex, line, trimmed, currentPortraitScope);

            if (currentPortraitScope != PortraitScope.None && nextDepth < portraitScopeDepth)
            {
                currentPortraitScope = PortraitScope.None;
                portraitScopeDepth = -1;
            }

            if (nextDepth < portraitsDepth)
            {
                inPortraits = false;
                portraitsDepth = -1;
                currentPortraitScope = PortraitScope.None;
                portraitScopeDepth = -1;
            }
        }

        if (!inScientist && !inPortraits && trimmed.Equals("scientist={", StringComparison.Ordinal))
        {
            context.HasScientistBlock = true;
            context.ScientistBlockLocation = CreateBlockLocation(lineIndex, line, "scientist=");
            inScientist = true;
            scientistDepth = nextDepth;
        }

        if (!inScientist)
        {
            ParseCharacterAdvisorState(
                context,
                trimmed,
                nextDepth,
                ref inAdvisors,
                ref advisorsDepth,
                ref currentAdvisor,
                ref advisorDepth,
                ref inAdvisorTraits,
                ref advisorTraitsDepth);
            return;
        }

        ParseCharacterAdvisorState(
            context,
            trimmed,
            nextDepth,
            ref inAdvisors,
            ref advisorsDepth,
            ref currentAdvisor,
            ref advisorDepth,
            ref inAdvisorTraits,
            ref advisorTraitsDepth);

        if (trimmed.StartsWith("is_assigned=", StringComparison.Ordinal))
        {
            context.IsAssigned = ParseBoolean(trimmed);
        }

        if (trimmed.StartsWith("is_scientist_injured=", StringComparison.Ordinal))
        {
            context.IsInjured = ParseValue(trimmed) != "0";
        }

        if (!inTraits && trimmed.StartsWith("traits={", StringComparison.Ordinal))
        {
            context.TraitLocation = CreateTraitLocation(lineIndex, line, trimmed.StartsWith("traits={", StringComparison.Ordinal), useQuotes: true);
            AddScientistTraits(context.Traits, line);

            if (line.Contains('}'))
            {
                context.TraitLocation = context.TraitLocation with { EndLineIndex = lineIndex };
            }
            else
            {
                inTraits = true;
                traitsDepth = nextDepth;
            }
        }
        else if (inTraits)
        {
            AddScientistTraits(context.Traits, line);
            context.TraitLocation = UpdateTraitItemIndent(context.TraitLocation, line, trimmed, "scientist_trait_");
        }

        if (!inSkills && trimmed.Equals("skills={", StringComparison.Ordinal))
        {
            inSkills = true;
            skillsDepth = nextDepth;
        }
        else if (inSkills)
        {
            if (currentSpecialization is null &&
                SpecializationRegex.Match(trimmed) is { Success: true } specializationMatch)
            {
                currentSpecialization = specializationMatch.Groups[1].Value;
                specializationDepth = nextDepth;
            }
            else if (currentSpecialization is not null &&
                     trimmed.StartsWith("level=", StringComparison.Ordinal) &&
                     int.TryParse(ParseValue(trimmed), NumberStyles.Integer, CultureInfo.InvariantCulture, out var level))
            {
                context.Specializations[currentSpecialization] = level;
            }
        }

        if (inTraits && nextDepth < traitsDepth)
        {
            if (context.TraitLocation is not null)
            {
                context.TraitLocation = context.TraitLocation with { EndLineIndex = lineIndex };
            }

            inTraits = false;
            traitsDepth = -1;
        }

        if (currentSpecialization is not null && nextDepth < specializationDepth)
        {
            currentSpecialization = null;
            specializationDepth = -1;
        }

        if (inSkills && nextDepth < skillsDepth)
        {
            inSkills = false;
            skillsDepth = -1;
        }

        if (inScientist && nextDepth < scientistDepth)
        {
            if (context.ScientistBlockLocation is not null)
            {
                context.ScientistBlockLocation = context.ScientistBlockLocation with { EndLineIndex = lineIndex };
            }

            inScientist = false;
            scientistDepth = -1;
            inTraits = false;
            traitsDepth = -1;
            inSkills = false;
            skillsDepth = -1;
            currentSpecialization = null;
            specializationDepth = -1;
        }
    }

    private static void ParseCharacterAdvisorState(
        CharacterParseContext context,
        string trimmed,
        int nextDepth,
        ref bool inAdvisors,
        ref int advisorsDepth,
        ref AdvisorParseContext? currentAdvisor,
        ref int advisorDepth,
        ref bool inAdvisorTraits,
        ref int advisorTraitsDepth)
    {
        if (!inAdvisors && trimmed.Equals("advisors={", StringComparison.Ordinal))
        {
            inAdvisors = true;
            advisorsDepth = nextDepth;
        }

        if (inAdvisors && currentAdvisor is null && trimmed.Equals("advisor={", StringComparison.Ordinal))
        {
            currentAdvisor = new AdvisorParseContext();
            advisorDepth = nextDepth;
        }

        if (currentAdvisor is not null)
        {
            if (trimmed.StartsWith("slot=", StringComparison.Ordinal))
            {
                currentAdvisor.SlotKey = ParseValue(trimmed);
            }

            if (trimmed.StartsWith("template=", StringComparison.Ordinal))
            {
                currentAdvisor.Template = ParseValue(trimmed);
            }

            if (trimmed.StartsWith("idea_token=", StringComparison.Ordinal))
            {
                currentAdvisor.IdeaToken = ParseValue(trimmed);
            }

            if (!inAdvisorTraits && trimmed.StartsWith("traits={", StringComparison.Ordinal))
            {
                inAdvisorTraits = true;
                advisorTraitsDepth = nextDepth;
                CaptureAdvisorTraitLine(currentAdvisor, trimmed);
            }
            else if (inAdvisorTraits)
            {
                CaptureAdvisorTraitLine(currentAdvisor, trimmed);
            }
        }

        if (inAdvisorTraits && nextDepth < advisorTraitsDepth)
        {
            inAdvisorTraits = false;
            advisorTraitsDepth = -1;
        }

        if (currentAdvisor is not null && nextDepth < advisorDepth)
        {
            context.RegisterAdvisor(currentAdvisor);
            currentAdvisor = null;
            advisorDepth = -1;
            inAdvisorTraits = false;
            advisorTraitsDepth = -1;
        }

        if (inAdvisors && nextDepth < advisorsDepth)
        {
            inAdvisors = false;
            advisorsDepth = -1;
        }
    }

    private static void ParseCountryLine(
        CountryParseContext context,
        int lineIndex,
        string line,
        string trimmed,
        int depth,
        int nextDepth,
        ref bool inAgency,
        ref int agencyDepth,
        ref bool inRecruitableOperatives,
        ref int recruitableDepth,
        ref OperativeParseContext? currentOperative,
        ref int operativeDepth,
        ref bool inOperativeTraits,
        ref int operativeTraitsDepth,
        ref bool inOperativeNationalities,
        ref int operativeNationalitiesDepth,
        ref bool inCharacters,
        ref int charactersDepth,
        ref CharacterStatusContext? currentCharacterStatus,
        ref int characterStatusDepth,
        ref bool inRecruitScientists,
        ref int recruitScientistsDepth,
        ref bool inProgramStatus,
        ref int programStatusDepth,
        ref bool inPolitics,
        ref int politicsDepth,
        ref ProgramParseContext? currentProgram,
        ref int programDepth,
        int countryDepth)
    {
        if (depth == countryDepth && trimmed.StartsWith("cosmetic_tag=", StringComparison.Ordinal))
        {
            context.CosmeticTag = ParseValue(trimmed);
        }

        if (depth == countryDepth && trimmed.StartsWith("autonomy_state=", StringComparison.Ordinal) && !trimmed.EndsWith("={", StringComparison.Ordinal))
        {
            context.AutonomyState = ParseValue(trimmed);
        }

        if (depth == countryDepth && trimmed.StartsWith("overlord=", StringComparison.Ordinal))
        {
            context.OverlordTag = ParseValue(trimmed);
        }

        if (depth == countryDepth && trimmed.StartsWith("original_tag=", StringComparison.Ordinal))
        {
            context.OriginalTag = ParseValue(trimmed);
        }

        if (!inPolitics && depth == countryDepth && trimmed.Equals("politics={", StringComparison.Ordinal))
        {
            inPolitics = true;
            politicsDepth = nextDepth;
        }

        if (inPolitics && trimmed.StartsWith("ruling_party=", StringComparison.Ordinal))
        {
            context.RulingPartyKey = ParseValue(trimmed);
        }

        if (!inAgency && depth == countryDepth && trimmed.Equals("intelligence_agency={", StringComparison.Ordinal))
        {
            context.HasAgency = true;
            inAgency = true;
            agencyDepth = nextDepth;
        }

        if (inAgency && currentOperative is null)
        {
            if (depth == agencyDepth && trimmed.StartsWith("name=", StringComparison.Ordinal))
            {
                context.AgencyName = ParseValue(trimmed);
            }

            if (trimmed.StartsWith("recruitable_operatives={", StringComparison.Ordinal))
            {
                inRecruitableOperatives = true;
                recruitableDepth = nextDepth;
            }

            if (depth == agencyDepth && trimmed.Equals("operative={", StringComparison.Ordinal))
            {
                currentOperative = new OperativeParseContext(OperativeRosterSource.ActiveAgency);
                currentOperative.TraitContainerLocation = CreateBlockLocation(lineIndex, line, "operative=");
                operativeDepth = nextDepth;
                context.Operatives.Add(currentOperative);
            }

            if (inRecruitableOperatives && depth == recruitableDepth && trimmed.Equals("{", StringComparison.Ordinal))
            {
                currentOperative = new OperativeParseContext(OperativeRosterSource.RecruitablePool);
                currentOperative.TraitContainerLocation = CreateBlockLocation(lineIndex, line, "{");
                operativeDepth = nextDepth;
                context.Operatives.Add(currentOperative);
            }
        }

        if (currentOperative is not null)
        {
            ParseOperativeLine(
                currentOperative,
                lineIndex,
                line,
                trimmed,
                nextDepth,
                ref inOperativeTraits,
                ref operativeTraitsDepth,
                ref inOperativeNationalities,
                ref operativeNationalitiesDepth);
        }

        if (!inCharacters && depth == countryDepth && trimmed.Equals("characters={", StringComparison.Ordinal))
        {
            inCharacters = true;
            charactersDepth = nextDepth;
        }

        if (inCharacters && currentCharacterStatus is null && trimmed.Equals("character_status={", StringComparison.Ordinal))
        {
            currentCharacterStatus = new CharacterStatusContext();
            characterStatusDepth = nextDepth;
        }

        if (currentCharacterStatus is not null)
        {
            if (CharacterRefRegex.Match(trimmed) is { Success: true } characterIdMatch)
            {
                currentCharacterStatus.CharacterId = int.Parse(characterIdMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            }

            if (trimmed.StartsWith("scientist=", StringComparison.Ordinal))
            {
                currentCharacterStatus.IsScientist = ParseBoolean(trimmed);
            }
        }

        if (!inRecruitScientists && inCharacters && trimmed.Equals("recruit_scientist={", StringComparison.Ordinal))
        {
            inRecruitScientists = true;
            recruitScientistsDepth = nextDepth;
        }

        if (inRecruitScientists && ScientistRefRegex.Match(trimmed) is { Success: true } recruitScientistMatch)
        {
            context.RecruitScientistIds.Add(int.Parse(recruitScientistMatch.Groups[1].Value, CultureInfo.InvariantCulture));
        }

        if (!inProgramStatus && depth == countryDepth && trimmed.Equals("program_status={", StringComparison.Ordinal))
        {
            inProgramStatus = true;
            programStatusDepth = nextDepth;
        }

        if (currentProgram is null && inProgramStatus && trimmed.Equals("program={", StringComparison.Ordinal))
        {
            currentProgram = new ProgramParseContext(lineIndex);
            programDepth = nextDepth;
        }

        if (currentProgram is not null)
        {
            ParseProgramLine(currentProgram, trimmed, depth, nextDepth);
        }

        if (currentOperative is not null && nextDepth < operativeDepth)
        {
            if (currentOperative.TraitContainerLocation is not null)
            {
                currentOperative.TraitContainerLocation = currentOperative.TraitContainerLocation with { EndLineIndex = lineIndex };
            }

            currentOperative = null;
            operativeDepth = -1;
            inOperativeTraits = false;
            operativeTraitsDepth = -1;
            inOperativeNationalities = false;
            operativeNationalitiesDepth = -1;
        }

        if (inAgency && nextDepth < agencyDepth)
        {
            inAgency = false;
            agencyDepth = -1;
        }

        if (inRecruitableOperatives && nextDepth < recruitableDepth)
        {
            inRecruitableOperatives = false;
            recruitableDepth = -1;
        }

        if (currentCharacterStatus is not null && nextDepth < characterStatusDepth)
        {
            if (currentCharacterStatus.IsScientist && currentCharacterStatus.CharacterId > 0)
            {
                context.ActiveScientistIds.Add(currentCharacterStatus.CharacterId);
            }

            currentCharacterStatus = null;
            characterStatusDepth = -1;
        }

        if (inCharacters && nextDepth < charactersDepth)
        {
            inCharacters = false;
            charactersDepth = -1;
        }

        if (inRecruitScientists && nextDepth < recruitScientistsDepth)
        {
            inRecruitScientists = false;
            recruitScientistsDepth = -1;
        }

        if (inProgramStatus && nextDepth < programStatusDepth)
        {
            inProgramStatus = false;
            programStatusDepth = -1;
        }

        if (inPolitics && nextDepth < politicsDepth)
        {
            inPolitics = false;
            politicsDepth = -1;
        }

        if (currentProgram is not null && nextDepth < programDepth)
        {
            if (currentProgram.Id > 0)
            {
                currentProgram.EndLineIndex = lineIndex;
                context.Programs.Add(currentProgram.ToResearchProgram());
            }

            currentProgram = null;
            programDepth = -1;
        }
    }

    private static void ParseAllianceIntelligenceSlotLine(
        AllianceSlotParseContext context,
        int lineIndex,
        string line,
        string trimmed,
        int depth,
        int nextDepth,
        int slotDepth)
    {
        if (depth == slotDepth && trimmed.StartsWith("owner=", StringComparison.Ordinal))
        {
            context.OwnerTag = ParseValue(trimmed);
        }

        if (depth == slotDepth && trimmed.StartsWith("advisor=", StringComparison.Ordinal))
        {
            context.AdvisorKey = ParseValue(trimmed);
            context.AdvisorLocation = new AdvisorLineLocation(lineIndex, GetLeadingWhitespace(line));
        }

        context.HandleLine(trimmed, nextDepth);
    }

    private static void CaptureAdvisorTraitLine(AdvisorParseContext advisor, string trimmed)
    {
        var candidate = trimmed.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(candidate) ||
            candidate.Contains('=', StringComparison.Ordinal) ||
            candidate.Equals("{", StringComparison.Ordinal) ||
            candidate.Equals("}", StringComparison.Ordinal))
        {
            return;
        }

        if (!advisor.Traits.Any(item => string.Equals(item, candidate, StringComparison.Ordinal)))
        {
            advisor.Traits.Add(candidate);
        }
    }

    private static string BuildAllianceSlotSummary(IEnumerable<string> effectLines)
    {
        var formatted = effectLines
            .Select(FormatAllianceEffect)
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        return formatted.Length == 0
            ? "Выберите руководителя для этого слота."
            : string.Join(" · ", formatted);
    }

    private static string? FormatAllianceEffect(string line)
    {
        var separatorIndex = line.IndexOf('=');
        if (separatorIndex <= 0 || separatorIndex >= line.Length - 1)
        {
            return null;
        }

        var key = line[..separatorIndex].Trim();
        var rawValue = ParseValue(line);
        if (!double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var numericValue))
        {
            return SaveNameFormatter.ToDisplayName(key);
        }

        var percentValue = numericValue * 100d;
        var formattedValue = percentValue % 1d == 0d
            ? percentValue.ToString("0", CultureInfo.InvariantCulture)
            : percentValue.ToString("0.#", CultureInfo.InvariantCulture);

        return key switch
        {
            "decryption_power_factor" => $"Дешифровка +{formattedValue}%",
            "intelligence_agency_defense" => $"Защита агентства +{formattedValue}%",
            "intelligence_operation_speed" => $"Скорость операций +{formattedValue}%",
            "intel_network_gain_factor" => $"Рост сети +{formattedValue}%",
            "operative_slot" => $"Доп. слот агента +{formattedValue}%",
            _ => $"{SaveNameFormatter.ToDisplayName(key)} +{formattedValue}%"
        };
    }

    private static string? SanitizeHoiText(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return null;
        }

        var sanitized = rawText
            .Replace("\u0011H", string.Empty, StringComparison.Ordinal)
            .Replace("\u0011!", string.Empty, StringComparison.Ordinal)
            .Trim();

        sanitized = new string(sanitized.Where(ch => !char.IsControl(ch)).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(sanitized) ? null : sanitized;
    }

    private static void ParseOperativeLine(
        OperativeParseContext context,
        int lineIndex,
        string line,
        string trimmed,
        int nextDepth,
        ref bool inTraits,
        ref int traitsDepth,
        ref bool inNationalities,
        ref int nationalitiesDepth)
    {
        if (OperativeIdRegex.Match(trimmed) is { Success: true } idMatch)
        {
            context.Id = int.Parse(idMatch.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        if (trimmed.StartsWith("name=", StringComparison.Ordinal))
        {
            context.RawName = ParseValue(trimmed);
            context.NameLocation = new NameEditLocation(lineIndex, GetLeadingWhitespace(line));
        }

        if (trimmed.StartsWith("skill=", StringComparison.Ordinal) &&
            int.TryParse(ParseValue(trimmed), NumberStyles.Integer, CultureInfo.InvariantCulture, out var skill))
        {
            context.Skill = skill;
            context.SkillLocation = new SkillLineLocation(lineIndex, GetLeadingWhitespace(line));
        }

        if (trimmed.StartsWith("state=", StringComparison.Ordinal))
        {
            context.State = ParseValue(trimmed);
        }

        if (!inNationalities && trimmed.StartsWith("nationalities={", StringComparison.Ordinal))
        {
            context.NationalityLocation = CreateNationalityLocation(lineIndex, line);
            AddOperativeNationalities(context.Nationalities, line);

            if (line.Contains('}'))
            {
                context.NationalityLocation = context.NationalityLocation with { EndLineIndex = lineIndex };
            }
            else
            {
                inNationalities = true;
                nationalitiesDepth = nextDepth;
            }
        }
        else if (inNationalities)
        {
            AddOperativeNationalities(context.Nationalities, line);
            context.NationalityLocation = UpdateNationalityItemIndent(context.NationalityLocation, line, trimmed);
        }

        if (!inTraits && trimmed.StartsWith("traits={", StringComparison.Ordinal))
        {
            context.TraitLocation = CreateTraitLocation(lineIndex, line, trimmed.StartsWith("traits={", StringComparison.Ordinal), useQuotes: false);
            AddOperativeTraits(context.Traits, line);

            if (line.Contains('}'))
            {
                context.TraitLocation = context.TraitLocation with { EndLineIndex = lineIndex };
            }
            else
            {
                inTraits = true;
                traitsDepth = nextDepth;
            }
        }
        else if (inTraits)
        {
            AddOperativeTraits(context.Traits, line);
            context.TraitLocation = UpdateTraitItemIndent(context.TraitLocation, line, trimmed, "operative_");
        }

        if (inNationalities && nextDepth < nationalitiesDepth)
        {
            if (context.NationalityLocation is not null)
            {
                context.NationalityLocation = context.NationalityLocation with { EndLineIndex = lineIndex };
            }

            inNationalities = false;
            nationalitiesDepth = -1;
        }

        if (inTraits && nextDepth < traitsDepth)
        {
            if (context.TraitLocation is not null)
            {
                context.TraitLocation = context.TraitLocation with { EndLineIndex = lineIndex };
            }

            inTraits = false;
            traitsDepth = -1;
        }
    }

    private static void ParseProgramLine(ProgramParseContext context, string trimmed, int depth, int nextDepth)
    {
        if (ProgramIdRegex.Match(trimmed) is { Success: true } idMatch)
        {
            context.Id = int.Parse(idMatch.Groups[1].Value, CultureInfo.InvariantCulture);
        }

        if (trimmed.StartsWith("project=", StringComparison.Ordinal))
        {
            context.ProjectKey = ParseValue(trimmed);
        }

        if (trimmed.StartsWith("building=", StringComparison.Ordinal))
        {
            context.BuildingKey = ParseValue(trimmed);
        }

        if (trimmed.StartsWith("province=", StringComparison.Ordinal) &&
            int.TryParse(ParseValue(trimmed), NumberStyles.Integer, CultureInfo.InvariantCulture, out var provinceId))
        {
            context.ProvinceId = provinceId;
        }

        if (!context.InSupportiveScientists &&
            trimmed.Equals("supportive_scientist={", StringComparison.Ordinal))
        {
            context.InSupportiveScientists = true;
            context.SupportiveScientistsDepth = nextDepth;
            return;
        }

        if (context.InSupportiveScientists)
        {
            if (!context.InSupportiveScientistEntry &&
                depth == context.SupportiveScientistsDepth &&
                trimmed.Equals("{", StringComparison.Ordinal))
            {
                context.InSupportiveScientistEntry = true;
                context.SupportiveScientistEntryDepth = nextDepth;
            }
            else if (context.InSupportiveScientistEntry &&
                     ScientistRefRegex.Match(trimmed) is { Success: true } supportScientistMatch)
            {
                context.AddSupportScientist(int.Parse(supportScientistMatch.Groups[1].Value, CultureInfo.InvariantCulture));
            }

            if (context.InSupportiveScientistEntry && nextDepth < context.SupportiveScientistEntryDepth)
            {
                context.InSupportiveScientistEntry = false;
                context.SupportiveScientistEntryDepth = -1;
            }

            if (nextDepth < context.SupportiveScientistsDepth)
            {
                context.InSupportiveScientists = false;
                context.SupportiveScientistsDepth = -1;
            }

            return;
        }

        if (context.ScientistCharacterId is null &&
            ScientistRefRegex.Match(trimmed) is { Success: true } scientistMatch)
        {
            context.ScientistCharacterId = int.Parse(scientistMatch.Groups[1].Value, CultureInfo.InvariantCulture);
        }
    }

    private static void CapturePortraitLine(
        CharacterParseContext context,
        int lineIndex,
        string line,
        string trimmed,
        PortraitScope portraitScope)
    {
        if (portraitScope == PortraitScope.None)
        {
            return;
        }

        if (trimmed.StartsWith("large=", StringComparison.Ordinal))
        {
            var portraitKey = ParseValue(trimmed);
            context.SetPortraitKey(
                portraitScope,
                NormalizePortraitKey(portraitKey),
                lineIndex,
                line[..line.IndexOf("large=", StringComparison.Ordinal)],
                isSmall: false);
        }

        if (trimmed.StartsWith("small=", StringComparison.Ordinal))
        {
            var portraitKey = ParseValue(trimmed);
            context.SetPortraitKey(
                portraitScope,
                NormalizePortraitKey(portraitKey),
                lineIndex,
                line[..line.IndexOf("small=", StringComparison.Ordinal)],
                isSmall: true);
        }
    }

    private static void AddOperativeTraits(ICollection<string> target, string text)
    {
        foreach (Match match in OperativeTraitRegex.Matches(text))
        {
            if (!target.Contains(match.Value))
            {
                target.Add(match.Value);
            }
        }
    }

    private static void AddOperativeNationalities(ICollection<string> target, string text)
    {
        var normalizedText = text
            .Replace("nationalities={", " ", StringComparison.Ordinal)
            .Replace("{", " ", StringComparison.Ordinal)
            .Replace("}", " ", StringComparison.Ordinal);

        foreach (var part in normalizedText.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Contains('=', StringComparison.Ordinal))
            {
                continue;
            }

            var tag = part.Trim().Trim('"').ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(tag) && !target.Contains(tag))
            {
                target.Add(tag);
            }
        }
    }

    private static void AddScientistTraits(ICollection<string> target, string text)
    {
        foreach (Match match in ScientistTraitRegex.Matches(text))
        {
            var trait = match.Groups[1].Value;
            if (!target.Contains(trait))
            {
                target.Add(trait);
            }
        }
    }

    private static TraitBlockLocation CreateTraitLocation(int lineIndex, string line, bool _, bool useQuotes)
    {
        var indent = line[..line.IndexOf("traits=", StringComparison.Ordinal)];
        return new TraitBlockLocation(lineIndex, lineIndex, indent, indent + "\t", useQuotes);
    }

    private static NationalityBlockLocation CreateNationalityLocation(int lineIndex, string line)
    {
        var indent = line[..line.IndexOf("nationalities=", StringComparison.Ordinal)];
        return new NationalityBlockLocation(lineIndex, lineIndex, indent, indent + "\t");
    }

    private static BlockEditLocation CreateBlockLocation(int lineIndex, string line, string marker)
    {
        var indent = line[..line.IndexOf(marker, StringComparison.Ordinal)];
        return new BlockEditLocation(lineIndex, lineIndex, indent, indent + "\t");
    }

    private static TraitBlockLocation? UpdateTraitItemIndent(TraitBlockLocation? location, string line, string trimmed, string prefix)
    {
        if (location is null ||
            string.IsNullOrWhiteSpace(trimmed) ||
            trimmed.Equals("}", StringComparison.Ordinal) ||
            !trimmed.Contains(prefix, StringComparison.Ordinal))
        {
            return location;
        }

        var indent = GetLeadingWhitespace(line);
        if (!string.IsNullOrWhiteSpace(indent))
        {
            return location with { ItemIndent = indent };
        }

        return location;
    }

    private static NationalityBlockLocation? UpdateNationalityItemIndent(NationalityBlockLocation? location, string line, string trimmed)
    {
        if (location is null ||
            string.IsNullOrWhiteSpace(trimmed) ||
            trimmed.Equals("}", StringComparison.Ordinal))
        {
            return location;
        }

        var indent = GetLeadingWhitespace(line);
        if (!string.IsNullOrWhiteSpace(indent))
        {
            return location with { ItemIndent = indent };
        }

        return location;
    }

    private static bool ParseBoolean(string line) =>
        string.Equals(ParseValue(line), "yes", StringComparison.OrdinalIgnoreCase);

    private static string NormalizePortraitKey(string portraitKey) =>
        portraitKey.EndsWith("_small", StringComparison.OrdinalIgnoreCase)
            ? portraitKey[..^6]
            : portraitKey;

    private static string ParseValue(string line)
    {
        var separatorIndex = line.IndexOf('=');
        if (separatorIndex < 0 || separatorIndex == line.Length - 1)
        {
            return string.Empty;
        }

        var rawValue = line[(separatorIndex + 1)..].Trim();
        if (rawValue.Length > 0 && rawValue[0] == '"')
        {
            var lastQuoteIndex = rawValue.LastIndexOf('"');
            if (lastQuoteIndex > 0)
            {
                return rawValue[1..lastQuoteIndex];
            }
        }

        var firstSeparator = rawValue.IndexOfAny([' ', '\t', '}']);
        return firstSeparator >= 0 ? rawValue[..firstSeparator] : rawValue;
    }

    private static string GetLeadingWhitespace(string line)
    {
        var index = 0;
        while (index < line.Length && char.IsWhiteSpace(line[index]))
        {
            index++;
        }

        return line[..index];
    }

    private static int CountBraces(string line, char brace) => line.Count(ch => ch == brace);

    private static void ReportLoopProgress(
        IProgress<Hoi4LoadProgress>? progress,
        int phaseStart,
        int phaseEnd,
        int lineIndex,
        int totalLines,
        string message)
    {
        if (progress is null || totalLines <= 0 || lineIndex % 6000 != 0)
        {
            return;
        }

        var percent = phaseStart + (int)Math.Round((double)lineIndex / totalLines * (phaseEnd - phaseStart));
        progress.Report(new Hoi4LoadProgress(percent, message));
    }

    private static Encoding DetectEncoding(string path)
    {
        var bytes = File.ReadAllBytes(path);

        if (bytes.Length >= 3 &&
            bytes[0] == 0xEF &&
            bytes[1] == 0xBB &&
            bytes[2] == 0xBF)
        {
            return new UTF8Encoding(true);
        }

        if (bytes.Length >= 2 &&
            bytes[0] == 0xFF &&
            bytes[1] == 0xFE)
        {
            return Encoding.Unicode;
        }

        if (bytes.Length >= 2 &&
            bytes[0] == 0xFE &&
            bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode;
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

    private sealed class CharacterParseContext
    {
        public int CharacterId { get; set; }

        public int OperativeId { get; set; }

        public string Token { get; set; } = string.Empty;

        public string RawName { get; set; } = string.Empty;

        public NameEditLocation? NameLocation { get; set; }

        public string CountryTag { get; set; } = string.Empty;

        public bool HasScientistBlock { get; set; }

        public bool HasOperativeRef { get; set; }

        public bool IsAssigned { get; set; }

        public bool IsInjured { get; set; }

        public List<string> Traits { get; } = [];

        public Dictionary<string, int> Specializations { get; } = new(StringComparer.Ordinal);

        public TraitBlockLocation? TraitLocation { get; set; }

        public BlockEditLocation? ScientistBlockLocation { get; set; }

        public string? OperativePortraitKey { get; set; }

        public PortraitEditLocation? OperativePortraitLocation { get; set; }

        public string? ScientistPortraitKey { get; set; }

        public PortraitEditLocation? ScientistPortraitLocation { get; set; }

        public string? ArmyPortraitKey { get; set; }

        public PortraitEditLocation? ArmyPortraitLocation { get; set; }

        public string? AdvisorTemplate { get; private set; }

        public string? AdvisorIdeaToken { get; private set; }

        public string? AdvisorSlotKey { get; private set; }

        public List<string> AdvisorTraits { get; } = [];

        public ScientistCharacterData ToScientistCharacterData() =>
            new(
                CharacterId,
                Token,
                RawName,
                NameLocation,
                CountryTag,
                IsAssigned,
                IsInjured,
                new Dictionary<string, int>(Specializations, StringComparer.Ordinal),
                Traits.ToArray(),
                TraitLocation,
                ScientistBlockLocation,
                ScientistPortraitKey ?? ArmyPortraitKey,
                ScientistPortraitLocation ?? ArmyPortraitLocation);

        public OperativeCharacterData ToOperativeCharacterData() =>
            new(RawName, NameLocation, OperativePortraitKey, OperativePortraitLocation);

        public IntelligenceAdvisorCharacterData? ToIntelligenceAdvisorCharacterData()
        {
            if (string.IsNullOrWhiteSpace(AdvisorSlotKey))
            {
                return null;
            }

            var advisorKey = !string.IsNullOrWhiteSpace(AdvisorTemplate)
                ? AdvisorTemplate
                : !string.IsNullOrWhiteSpace(AdvisorIdeaToken)
                    ? AdvisorIdeaToken
                    : Token;

            if (string.IsNullOrWhiteSpace(advisorKey))
            {
                return null;
            }

            return new IntelligenceAdvisorCharacterData(
                CharacterId,
                advisorKey,
                Token,
                RawName,
                CountryTag,
                ArmyPortraitKey ?? AdvisorIdeaToken ?? ScientistPortraitKey ?? OperativePortraitKey,
                AdvisorSlotKey,
                AdvisorTraits.ToArray());
        }

        public void SetPortraitKey(PortraitScope scope, string portraitKey, int lineIndex, string indent, bool isSmall)
        {
            switch (scope)
            {
                case PortraitScope.Operative:
                    OperativePortraitKey = ChoosePortraitKey(OperativePortraitKey, portraitKey, isSmall);
                    OperativePortraitLocation = UpdatePortraitLocation(OperativePortraitLocation, lineIndex, indent, isSmall);
                    break;
                case PortraitScope.Scientist:
                    ScientistPortraitKey = ChoosePortraitKey(ScientistPortraitKey, portraitKey, isSmall);
                    ScientistPortraitLocation = UpdatePortraitLocation(ScientistPortraitLocation, lineIndex, indent, isSmall);
                    break;
                case PortraitScope.Army:
                    ArmyPortraitKey = ChoosePortraitKey(ArmyPortraitKey, portraitKey, isSmall);
                    ArmyPortraitLocation = UpdatePortraitLocation(ArmyPortraitLocation, lineIndex, indent, isSmall);
                    break;
            }
        }

        public void RegisterAdvisor(AdvisorParseContext advisor)
        {
            if (!string.Equals(advisor.SlotKey, "political_advisor", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(AdvisorSlotKey))
            {
                return;
            }

            AdvisorSlotKey = advisor.SlotKey;
            if (!string.IsNullOrWhiteSpace(advisor.Template))
            {
                AdvisorTemplate = advisor.Template;
            }

            if (!string.IsNullOrWhiteSpace(advisor.IdeaToken))
            {
                AdvisorIdeaToken = advisor.IdeaToken;
            }

            AdvisorTraits.Clear();
            AdvisorTraits.AddRange(advisor.Traits);
        }

        private static string ChoosePortraitKey(string? existingPortraitKey, string portraitKey, bool isSmall)
        {
            if (!isSmall || string.IsNullOrWhiteSpace(existingPortraitKey))
            {
                return portraitKey;
            }

            return existingPortraitKey;
        }

        private static PortraitEditLocation UpdatePortraitLocation(
            PortraitEditLocation? location,
            int lineIndex,
            string indent,
            bool isSmall)
        {
            var current = location ?? new PortraitEditLocation(null, "\t", null, "\t");
            return isSmall
                ? current with { SmallLineIndex = lineIndex, SmallIndent = indent }
                : current with { LargeLineIndex = lineIndex, LargeIndent = indent };
        }
    }

    private sealed class CountryParseContext
    {
        public CountryParseContext(string tag)
        {
            Tag = tag;
        }

        public string Tag { get; }

        public string AgencyName { get; set; } = "Без названия";

        public string? RulingPartyKey { get; set; }

        public string? CosmeticTag { get; set; }

        public string? AutonomyState { get; set; }

        public string? OverlordTag { get; set; }

        public string? OriginalTag { get; set; }

        public bool HasAgency { get; set; }

        public List<OperativeParseContext> Operatives { get; } = [];

        public HashSet<int> ActiveScientistIds { get; } = [];

        public HashSet<int> RecruitScientistIds { get; } = [];

        public List<ResearchProgramSave> Programs { get; } = [];

        public CountrySave? Build(
            CharacterParseResult characterData,
            IReadOnlyDictionary<string, IReadOnlyList<AllianceIntelligenceSlotSave>> allianceIntelligenceSlots)
        {
            var countrySlots = allianceIntelligenceSlots.TryGetValue(Tag, out var slots)
                ? slots
                : Array.Empty<AllianceIntelligenceSlotSave>();

            var scientistIds = new HashSet<int>(ActiveScientistIds);
            scientistIds.UnionWith(RecruitScientistIds);
            foreach (var programScientistId in Programs.Select(program => program.ScientistCharacterId).OfType<int>())
            {
                scientistIds.Add(programScientistId);
            }

            var scientists = scientistIds
                .Select(id => BuildScientist(id, characterData.Scientists))
                .Where(scientist => scientist is not null)
                .Cast<ScientistSave>()
                .OrderBy(scientist => scientist.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();

            var operatives = Operatives
                .Where(operative => operative.Id > 0)
                .Select(operative => operative.ToOperative(characterData.OperativeCharacters))
                .ToArray();

            if (operatives.Length == 0 && scientists.Length == 0 && Programs.Count == 0 && countrySlots.Count == 0)
            {
                return null;
            }

            return new CountrySave(
                Tag,
                AgencyName,
                operatives,
                scientists,
                Programs.ToArray(),
                countrySlots,
                RulingPartyKey,
                CosmeticTag,
                AutonomyState,
                OverlordTag,
                OriginalTag);
        }

        private ScientistSave? BuildScientist(int id, IReadOnlyDictionary<int, ScientistCharacterData> scientistCharacters)
        {
            if (!scientistCharacters.TryGetValue(id, out var data))
            {
                return null;
            }

            var source = ScientistRosterSource.None;
            if (ActiveScientistIds.Contains(id))
            {
                source |= ScientistRosterSource.ActiveRoster;
            }

            if (RecruitScientistIds.Contains(id))
            {
                source |= ScientistRosterSource.RecruitmentPool;
            }

            var assignments = Programs
                .Where(program => program.ScientistCharacterId == id || program.SupportScientistCharacterIds.Contains(id))
                .ToArray();

            return new ScientistSave(
                data.CharacterId,
                data.Token,
                string.IsNullOrWhiteSpace(data.RawName) ? data.Token : data.RawName,
                data.NameLocation is null ? [] : [data.NameLocation],
                string.IsNullOrWhiteSpace(data.CountryTag) ? Tag : data.CountryTag,
                source,
                data.IsAssigned,
                data.IsInjured,
                data.Specializations,
                assignments,
                data.Traits,
                data.TraitLocation,
                data.ScientistBlockLocation,
                data.PortraitKey,
                data.PortraitLocation);
        }
    }

    private sealed class OperativeParseContext
    {
        public OperativeParseContext(OperativeRosterSource source)
        {
            Source = source;
        }

        public int Id { get; set; }

        public string RawName { get; set; } = string.Empty;

        public NameEditLocation? NameLocation { get; set; }

        public int Skill { get; set; }

        public SkillLineLocation? SkillLocation { get; set; }

        public string State { get; set; } = string.Empty;

        public OperativeRosterSource Source { get; }

        public List<string> Traits { get; } = [];

        public TraitBlockLocation? TraitLocation { get; set; }

        public BlockEditLocation? TraitContainerLocation { get; set; }

        public List<string> Nationalities { get; } = [];

        public NationalityBlockLocation? NationalityLocation { get; set; }

        public OperativeSave ToOperative(IReadOnlyDictionary<int, OperativeCharacterData> operativeCharacters)
        {
            operativeCharacters.TryGetValue(Id, out var characterData);
            var resolvedName = string.IsNullOrWhiteSpace(RawName) ? characterData?.RawName ?? string.Empty : RawName;
            var nameLocations = new List<NameEditLocation>();
            if (NameLocation is not null)
            {
                nameLocations.Add(NameLocation);
            }

            if (characterData?.NameLocation is not null &&
                nameLocations.All(location => location.LineIndex != characterData.NameLocation.LineIndex))
            {
                nameLocations.Add(characterData.NameLocation);
            }

            return new OperativeSave(
                Id,
                resolvedName,
                nameLocations,
                Skill,
                SkillLocation,
                State,
                Source,
                Traits,
                TraitLocation,
                TraitContainerLocation,
                Nationalities,
                NationalityLocation,
                characterData?.PortraitKey,
                characterData?.PortraitLocation);
        }
    }

    private sealed class CharacterStatusContext
    {
        public int CharacterId { get; set; }

        public bool IsScientist { get; set; }
    }

    private sealed class ProgramParseContext
    {
        public ProgramParseContext(int startLineIndex)
        {
            StartLineIndex = startLineIndex;
        }

        public int Id { get; set; }

        public string ProjectKey { get; set; } = string.Empty;

        public string BuildingKey { get; set; } = string.Empty;

        public int ProvinceId { get; set; }

        public int? ScientistCharacterId { get; set; }

        public List<int> SupportScientistIds { get; } = [];

        public bool InSupportiveScientists { get; set; }

        public int SupportiveScientistsDepth { get; set; } = -1;

        public bool InSupportiveScientistEntry { get; set; }

        public int SupportiveScientistEntryDepth { get; set; } = -1;

        public int StartLineIndex { get; }

        public int EndLineIndex { get; set; }

        public void AddSupportScientist(int scientistId)
        {
            if (!SupportScientistIds.Contains(scientistId))
            {
                SupportScientistIds.Add(scientistId);
            }
        }

        public ResearchProgramSave ToResearchProgram() =>
            new(Id, ProjectKey, BuildingKey, ProvinceId, ScientistCharacterId, SupportScientistIds, new ProgramBlockLocation(StartLineIndex, EndLineIndex));
    }

    private sealed class FactionParseContext
    {
        public int Id { get; set; }

        public HashSet<string> Members { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed record CharacterParseResult(
        IReadOnlyDictionary<int, ScientistCharacterData> Scientists,
        IReadOnlyDictionary<int, OperativeCharacterData> OperativeCharacters,
        IReadOnlyDictionary<string, IntelligenceAdvisorCharacterData> IntelligenceAdvisors);

    private sealed class AdvisorParseContext
    {
        public string? SlotKey { get; set; }

        public string? Template { get; set; }

        public string? IdeaToken { get; set; }

        public List<string> Traits { get; } = [];
    }

    private sealed class AllianceSlotParseContext
    {
        private readonly List<string> _modifierEffects = [];
        private readonly List<string> _spymasterEffects = [];
        private bool _inModifier;
        private int _modifierDepth = -1;
        private bool _inSpymaster;
        private int _spymasterDepth = -1;

        public AllianceSlotParseContext(int startLineIndex, string indent)
        {
            StartLineIndex = startLineIndex;
            Indent = indent;
        }

        public int StartLineIndex { get; }

        public int EndLineIndex { get; set; }

        public string Indent { get; }

        public string? OwnerTag { get; set; }

        public string? AdvisorKey { get; set; }

        public AdvisorLineLocation? AdvisorLocation { get; set; }

        public string? ModifierName { get; set; }

        public string? SpymasterName { get; set; }

        public void HandleLine(string trimmed, int nextDepth)
        {
            if (!_inModifier && trimmed.Equals("modifier={", StringComparison.Ordinal))
            {
                _inModifier = true;
                _modifierDepth = nextDepth;
                return;
            }

            if (!_inSpymaster && trimmed.Equals("spymaster={", StringComparison.Ordinal))
            {
                _inSpymaster = true;
                _spymasterDepth = nextDepth;
                return;
            }

            if (_inModifier)
            {
                CaptureSectionLine(trimmed, _modifierEffects, value => ModifierName = value);
                if (nextDepth < _modifierDepth)
                {
                    _inModifier = false;
                    _modifierDepth = -1;
                }
            }

            if (_inSpymaster)
            {
                CaptureSectionLine(trimmed, _spymasterEffects, value => SpymasterName = value);
                if (nextDepth < _spymasterDepth)
                {
                    _inSpymaster = false;
                    _spymasterDepth = -1;
                }
            }
        }

        public AllianceIntelligenceSlotSave? ToSlot(int slotIndex)
        {
            if (string.IsNullOrWhiteSpace(OwnerTag))
            {
                return null;
            }

            var slotName = SanitizeHoiText(SpymasterName) ?? SanitizeHoiText(ModifierName) ?? $"Слот {slotIndex + 1}";
            var summary = BuildAllianceSlotSummary(_spymasterEffects.Count > 0 ? _spymasterEffects : _modifierEffects);
            return new AllianceIntelligenceSlotSave(
                slotIndex,
                OwnerTag,
                slotName,
                summary,
                AdvisorKey,
                AdvisorLocation,
                new BlockEditLocation(StartLineIndex, EndLineIndex, Indent, Indent + "\t"));
        }

        private static void CaptureSectionLine(string trimmed, ICollection<string> target, Action<string> setName)
        {
            if (trimmed.StartsWith("name=", StringComparison.Ordinal))
            {
                setName(ParseValue(trimmed));
                return;
            }

            if (string.IsNullOrWhiteSpace(trimmed) ||
                trimmed.Equals("{", StringComparison.Ordinal) ||
                trimmed.Equals("}", StringComparison.Ordinal) ||
                !trimmed.Contains('=', StringComparison.Ordinal))
            {
                return;
            }

            target.Add(trimmed);
        }
    }

    private sealed record OperativeCharacterData(
        string RawName,
        NameEditLocation? NameLocation,
        string? PortraitKey,
        PortraitEditLocation? PortraitLocation);

    private enum PortraitScope
    {
        None,
        Operative,
        Scientist,
        Army
    }

    private sealed record ScientistCharacterData(
        int CharacterId,
        string Token,
        string RawName,
        NameEditLocation? NameLocation,
        string CountryTag,
        bool IsAssigned,
        bool IsInjured,
        IReadOnlyDictionary<string, int> Specializations,
        IReadOnlyList<string> Traits,
        TraitBlockLocation? TraitLocation,
        BlockEditLocation? ScientistBlockLocation,
        string? PortraitKey,
        PortraitEditLocation? PortraitLocation);

    private sealed record IntelligenceAdvisorCharacterData(
        int CharacterId,
        string AdvisorKey,
        string Token,
        string RawName,
        string CountryTag,
        string? PortraitKey,
        string AdvisorSlotKey,
        IReadOnlyList<string> TraitKeys);
}
