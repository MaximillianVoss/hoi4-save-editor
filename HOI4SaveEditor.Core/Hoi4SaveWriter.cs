using System.Collections.ObjectModel;

namespace HOI4SaveEditor.Core;

internal sealed class Hoi4SaveWriter
{
    public void Save(Hoi4SaveGame saveGame, string outputPath)
    {
        var replacements = BuildReplacements(saveGame);
        if (replacements.Count == 0)
        {
            throw new InvalidOperationException("Нет изменений для сохранения.");
        }

        var output = new List<string>(saveGame.Lines.Length + replacements.Count * 6);

        for (var lineIndex = 0; lineIndex < saveGame.Lines.Length; lineIndex++)
        {
            if (!replacements.TryGetValue(lineIndex, out var replacement))
            {
                output.Add(saveGame.Lines[lineIndex]);
                continue;
            }

            output.AddRange(replacement.Lines);
            lineIndex = replacement.EndLineIndex;
        }

        File.WriteAllText(outputPath, string.Join(Environment.NewLine, output), saveGame.Encoding);
    }

    private static IReadOnlyDictionary<int, LineReplacement> BuildReplacements(Hoi4SaveGame saveGame)
    {
        var replacements = new Dictionary<int, LineReplacement>();

        foreach (var operative in saveGame.AllOperatives.Where(item => item.AreTraitsDirty))
        {
            AddOperativeTraitReplacement(replacements, saveGame, operative);
        }

        foreach (var operative in saveGame.AllOperatives.Where(item => item.AreNationalitiesDirty))
        {
            AddOperativeNationalityReplacement(replacements, saveGame, operative);
        }

        foreach (var operative in saveGame.AllOperatives.Where(item => item.IsSkillDirty))
        {
            AddOperativeSkillReplacement(replacements, saveGame, operative);
        }

        foreach (var operative in saveGame.AllOperatives.Where(item => item.IsNameDirty))
        {
            AddNameReplacements(replacements, operative);
        }

        foreach (var scientist in saveGame.AllScientists.Where(item => item.AreTraitsDirty))
        {
            AddScientistTraitReplacement(replacements, saveGame, scientist);
        }

        foreach (var scientist in saveGame.AllScientists.Where(item => item.IsNameDirty))
        {
            AddNameReplacements(replacements, scientist);
        }

        foreach (var operative in saveGame.AllOperatives.Where(item => item.IsPortraitDirty && item.PortraitLocation is not null))
        {
            AddPortraitReplacements(replacements, operative);
        }

        foreach (var country in saveGame.Countries.Where(country => country.IsOperativeOrderDirty))
        {
            if (country.IsOperativeOrderDirtyFor(OperativeRosterSource.ActiveAgency))
            {
                AddOperativeOrderReplacement(replacements, saveGame, country, OperativeRosterSource.ActiveAgency);
            }

            if (country.IsOperativeOrderDirtyFor(OperativeRosterSource.RecruitablePool))
            {
                AddOperativeOrderReplacement(replacements, saveGame, country, OperativeRosterSource.RecruitablePool);
            }
        }

        foreach (var scientist in saveGame.AllScientists.Where(item => item.IsPortraitDirty && item.PortraitLocation is not null))
        {
            AddPortraitReplacements(replacements, scientist);
        }

        foreach (var country in saveGame.Countries.Where(item => item.AreResearchProgramsDirty))
        {
            if (country.IsResearchProgramOrderDirty)
            {
                AddProgramOrderReplacement(replacements, saveGame, country);
                continue;
            }

            foreach (var program in country.ResearchPrograms.Where(program => program.IsDirty && program.BlockLocation is not null))
            {
                AddProgramReplacement(replacements, saveGame, program);
            }
        }

        foreach (var slot in saveGame.AllAllianceIntelligenceSlots.Where(item => item.IsDirty))
        {
            AddAllianceIntelligenceSlotReplacement(replacements, saveGame, slot);
        }

        return new ReadOnlyDictionary<int, LineReplacement>(replacements);
    }

    private static IEnumerable<string> BuildTraitBlock(
        TraitBlockLocation location,
        IEnumerable<string> traits)
    {
        var orderedTraits = traits
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .ToArray();

        if (orderedTraits.Length == 0)
        {
            return Array.Empty<string>();
        }

        var lines = new List<string>(orderedTraits.Length + 2)
        {
            $"{location.Indent}traits={{"
        };

        foreach (var trait in orderedTraits)
        {
            lines.Add(location.UseQuotes
                ? $"{location.ItemIndent}\"{trait}\""
                : $"{location.ItemIndent}{trait}");
        }

        lines.Add($"{location.Indent}}}");
        return lines;
    }

    private static void AddOperativeTraitReplacement(
        IDictionary<int, LineReplacement> replacements,
        Hoi4SaveGame saveGame,
        OperativeSave operative)
    {
        if (operative.TraitLocation is not null)
        {
            var location = operative.TraitLocation;
            replacements[location.StartLineIndex] = new LineReplacement(
                location.EndLineIndex,
                BuildTraitBlock(location, operative.CurrentTraits));
            return;
        }

        if (operative.TraitContainerLocation is null)
        {
            return;
        }

        var insertionLines = BuildInsertedOperativeTraitBlock(saveGame, operative);
        if (insertionLines.Count == 0)
        {
            return;
        }

        var insertLineIndex = ResolveOperativeTraitInsertLineIndex(saveGame.Lines, operative.TraitContainerLocation);
        AddInsertedLinesAtIndex(replacements, saveGame.Lines, insertLineIndex, insertionLines);
    }

    private static IEnumerable<string> BuildNationalityBlock(
        NationalityBlockLocation location,
        IEnumerable<string> nationalities)
    {
        var orderedNationalities = nationalities
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Select(tag => tag.Trim().Trim('"').ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (orderedNationalities.Length == 0)
        {
            return Array.Empty<string>();
        }

        var lines = new List<string>(orderedNationalities.Length + 2)
        {
            $"{location.Indent}nationalities={{"
        };

        foreach (var tag in orderedNationalities)
        {
            lines.Add($"{location.ItemIndent}{tag}");
        }

        lines.Add($"{location.Indent}}}");
        return lines;
    }

    private static void AddOperativeNationalityReplacement(
        IDictionary<int, LineReplacement> replacements,
        Hoi4SaveGame saveGame,
        OperativeSave operative)
    {
        if (operative.NationalityLocation is not null)
        {
            var location = operative.NationalityLocation;
            replacements[location.StartLineIndex] = new LineReplacement(
                location.EndLineIndex,
                BuildNationalityBlock(location, operative.CurrentNationalities));
            return;
        }

        if (operative.TraitContainerLocation is null)
        {
            return;
        }

        var insertionLines = BuildInsertedOperativeNationalityBlock(saveGame, operative);
        if (insertionLines.Count == 0)
        {
            return;
        }

        var insertLineIndex = ResolveOperativeNationalityInsertLineIndex(saveGame.Lines, operative.TraitContainerLocation);
        AddInsertedLinesAtIndex(replacements, saveGame.Lines, insertLineIndex, insertionLines);
    }

    private static void AddOperativeSkillReplacement(
        IDictionary<int, LineReplacement> replacements,
        Hoi4SaveGame saveGame,
        OperativeSave operative)
    {
        if (operative.SkillLocation is not null)
        {
            var location = operative.SkillLocation;
            replacements[location.LineIndex] = new LineReplacement(
                location.LineIndex,
                [$"{location.Indent}skill={operative.Skill}"]);
            return;
        }

        if (operative.TraitContainerLocation is null)
        {
            return;
        }

        var insertLineIndex = ResolveOperativeSkillInsertLineIndex(saveGame.Lines, operative.TraitContainerLocation);
        AddInsertedLinesAtIndex(
            replacements,
            saveGame.Lines,
            insertLineIndex,
            [$"{operative.TraitContainerLocation.ItemIndent}skill={operative.Skill}"]);
    }

    private static void AddScientistTraitReplacement(
        IDictionary<int, LineReplacement> replacements,
        Hoi4SaveGame saveGame,
        ScientistSave scientist)
    {
        if (scientist.TraitLocation is not null)
        {
            var location = scientist.TraitLocation;
            replacements[location.StartLineIndex] = new LineReplacement(
                location.EndLineIndex,
                BuildTraitBlock(location, scientist.CurrentTraits));
            return;
        }

        if (scientist.TraitContainerLocation is null)
        {
            return;
        }

        var insertionLines = BuildInsertedScientistTraitBlock(saveGame, scientist);
        if (insertionLines.Count == 0)
        {
            return;
        }

        var insertLineIndex = ResolveScientistTraitInsertLineIndex(saveGame.Lines, scientist.TraitContainerLocation);
        var replacementLines = new List<string>(insertionLines.Count + 1);
        replacementLines.AddRange(insertionLines);
        replacementLines.Add(saveGame.Lines[insertLineIndex]);
        replacements[insertLineIndex] = new LineReplacement(insertLineIndex, replacementLines);
    }

    private static IReadOnlyList<string> BuildInsertedScientistTraitBlock(Hoi4SaveGame saveGame, ScientistSave scientist)
    {
        var container = scientist.TraitContainerLocation;
        if (container is null)
        {
            return Array.Empty<string>();
        }

        var insertLineIndex = ResolveScientistTraitInsertLineIndex(saveGame.Lines, container);
        var traitLocation = new TraitBlockLocation(
            insertLineIndex,
            insertLineIndex,
            container.ItemIndent,
            container.ItemIndent + "\t",
            UseQuotes: true);

        return BuildTraitBlock(traitLocation, scientist.CurrentTraits).ToArray();
    }

    private static IReadOnlyList<string> BuildInsertedOperativeTraitBlock(Hoi4SaveGame saveGame, OperativeSave operative)
    {
        var container = operative.TraitContainerLocation;
        if (container is null)
        {
            return Array.Empty<string>();
        }

        var insertLineIndex = ResolveOperativeTraitInsertLineIndex(saveGame.Lines, container);
        var traitLocation = new TraitBlockLocation(
            insertLineIndex,
            insertLineIndex,
            container.ItemIndent,
            container.ItemIndent + "\t",
            UseQuotes: false);

        return BuildTraitBlock(traitLocation, operative.CurrentTraits).ToArray();
    }

    private static IReadOnlyList<string> BuildInsertedOperativeNationalityBlock(Hoi4SaveGame saveGame, OperativeSave operative)
    {
        var container = operative.TraitContainerLocation;
        if (container is null)
        {
            return Array.Empty<string>();
        }

        var insertLineIndex = ResolveOperativeNationalityInsertLineIndex(saveGame.Lines, container);
        var location = new NationalityBlockLocation(
            insertLineIndex,
            insertLineIndex,
            container.ItemIndent,
            container.ItemIndent + "\t");

        return BuildNationalityBlock(location, operative.CurrentNationalities).ToArray();
    }

    private static int ResolveScientistTraitInsertLineIndex(
        IReadOnlyList<string> lines,
        BlockEditLocation container)
    {
        for (var lineIndex = container.StartLineIndex + 1; lineIndex <= container.EndLineIndex; lineIndex++)
        {
            var trimmed = lines[lineIndex].Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                continue;
            }

            if (trimmed.Equals("skills={", StringComparison.Ordinal) ||
                trimmed.StartsWith("is_assigned=", StringComparison.Ordinal) ||
                trimmed.StartsWith("is_scientist_injured=", StringComparison.Ordinal) ||
                trimmed.Equals("}", StringComparison.Ordinal))
            {
                return lineIndex;
            }

            return lineIndex;
        }

        return container.EndLineIndex;
    }

    private static int ResolveOperativeTraitInsertLineIndex(
        IReadOnlyList<string> lines,
        BlockEditLocation container)
    {
        for (var lineIndex = container.StartLineIndex + 1; lineIndex <= container.EndLineIndex; lineIndex++)
        {
            var trimmed = lines[lineIndex].Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                continue;
            }

            if (trimmed.Equals("in_progress={", StringComparison.Ordinal) ||
                trimmed.StartsWith("legacy_id=", StringComparison.Ordinal) ||
                trimmed.StartsWith("nationalities={", StringComparison.Ordinal) ||
                trimmed.StartsWith("codename={", StringComparison.Ordinal) ||
                trimmed.StartsWith("mission={", StringComparison.Ordinal) ||
                trimmed.StartsWith("operation=", StringComparison.Ordinal) ||
                trimmed.StartsWith("state=", StringComparison.Ordinal) ||
                trimmed.Equals("}", StringComparison.Ordinal))
            {
                return lineIndex;
            }
        }

        return container.EndLineIndex;
    }

    private static int ResolveOperativeSkillInsertLineIndex(
        IReadOnlyList<string> lines,
        BlockEditLocation container)
    {
        for (var lineIndex = container.StartLineIndex + 1; lineIndex <= container.EndLineIndex; lineIndex++)
        {
            var trimmed = lines[lineIndex].Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                continue;
            }

            if (trimmed.StartsWith("skill=", StringComparison.Ordinal))
            {
                return lineIndex;
            }

            if (trimmed.StartsWith("experience=", StringComparison.Ordinal) ||
                trimmed.StartsWith("state=", StringComparison.Ordinal) ||
                trimmed.StartsWith("traits={", StringComparison.Ordinal) ||
                trimmed.StartsWith("in_progress={", StringComparison.Ordinal) ||
                trimmed.StartsWith("legacy_id=", StringComparison.Ordinal) ||
                trimmed.StartsWith("nationalities={", StringComparison.Ordinal) ||
                trimmed.StartsWith("codename={", StringComparison.Ordinal) ||
                trimmed.StartsWith("mission={", StringComparison.Ordinal) ||
                trimmed.StartsWith("operation=", StringComparison.Ordinal) ||
                trimmed.Equals("}", StringComparison.Ordinal))
            {
                return lineIndex;
            }
        }

        return container.EndLineIndex;
    }

    private static int ResolveOperativeNationalityInsertLineIndex(
        IReadOnlyList<string> lines,
        BlockEditLocation container)
    {
        for (var lineIndex = container.StartLineIndex + 1; lineIndex <= container.EndLineIndex; lineIndex++)
        {
            var trimmed = lines[lineIndex].Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                continue;
            }

            if (trimmed.StartsWith("codename={", StringComparison.Ordinal) ||
                trimmed.StartsWith("mission={", StringComparison.Ordinal) ||
                trimmed.StartsWith("operation=", StringComparison.Ordinal) ||
                trimmed.StartsWith("state=", StringComparison.Ordinal) ||
                trimmed.Equals("}", StringComparison.Ordinal))
            {
                return lineIndex;
            }
        }

        return container.EndLineIndex;
    }

    private static void AddInsertedLinesAtIndex(
        IDictionary<int, LineReplacement> replacements,
        IReadOnlyList<string> sourceLines,
        int insertLineIndex,
        IReadOnlyList<string> insertionLines)
    {
        if (insertionLines.Count == 0)
        {
            return;
        }

        if (replacements.TryGetValue(insertLineIndex, out var existing) &&
            existing.EndLineIndex == insertLineIndex &&
            existing.Lines.Length > 0)
        {
            var mergedLines = existing.Lines.Take(existing.Lines.Length - 1).ToList();
            mergedLines.AddRange(insertionLines);
            mergedLines.Add(existing.Lines[^1]);
            replacements[insertLineIndex] = new LineReplacement(insertLineIndex, mergedLines);
            return;
        }

        if (replacements.TryGetValue(insertLineIndex, out existing))
        {
            var mergedLines = insertionLines.ToList();
            mergedLines.AddRange(existing.Lines);
            replacements[insertLineIndex] = new LineReplacement(existing.EndLineIndex, mergedLines);
            return;
        }

        var replacementLines = new List<string>(insertionLines.Count + 1);
        replacementLines.AddRange(insertionLines);
        replacementLines.Add(sourceLines[insertLineIndex]);
        replacements[insertLineIndex] = new LineReplacement(insertLineIndex, replacementLines);
    }

    private static void AddPortraitReplacements(
        IDictionary<int, LineReplacement> replacements,
        TraitEditableEntity entity)
    {
        var location = entity.PortraitLocation;
        var portraitKey = entity.CurrentPortraitKey;
        if (location is null || string.IsNullOrWhiteSpace(portraitKey))
        {
            return;
        }

        if (location.LargeLineIndex is int largeLineIndex)
        {
            replacements[largeLineIndex] = new LineReplacement(
                largeLineIndex,
                [$"{location.LargeIndent}large=\"{portraitKey}\""]);
        }

        if (location.SmallLineIndex is int smallLineIndex)
        {
            var smallPortraitKey = portraitKey.EndsWith("_small", StringComparison.OrdinalIgnoreCase)
                ? portraitKey
                : $"{portraitKey}_small";

            replacements[smallLineIndex] = new LineReplacement(
                smallLineIndex,
                [$"{location.SmallIndent}small=\"{smallPortraitKey}\""]);
        }
    }

    private static void AddNameReplacements(
        IDictionary<int, LineReplacement> replacements,
        TraitEditableEntity entity)
    {
        if (!entity.CanEditName || string.IsNullOrWhiteSpace(entity.CurrentRawName))
        {
            return;
        }

        var escapedName = EscapeHoiString(entity.CurrentRawName);
        foreach (var location in entity.NameLocations)
        {
            replacements[location.LineIndex] = new LineReplacement(
                location.LineIndex,
                [$"{location.Indent}name=\"{escapedName}\""]);
        }
    }

    private static void AddProgramOrderReplacement(
        IDictionary<int, LineReplacement> replacements,
        Hoi4SaveGame saveGame,
        CountrySave country)
    {
        var orderedPrograms = country.ResearchPrograms
            .Where(program => program.BlockLocation is not null)
            .ToArray();

        if (orderedPrograms.Length <= 1)
        {
            return;
        }

        var firstLocation = orderedPrograms.MinBy(program => program.BlockLocation!.StartLineIndex)!.BlockLocation!;
        var lastLocation = orderedPrograms.MaxBy(program => program.BlockLocation!.EndLineIndex)!.BlockLocation!;
        var lines = new List<string>();

        foreach (var program in orderedPrograms)
        {
            lines.AddRange(BuildProgramBlock(saveGame, program));
        }

        replacements[firstLocation.StartLineIndex] = new LineReplacement(lastLocation.EndLineIndex, lines);
    }

    private static void AddOperativeOrderReplacement(
        IDictionary<int, LineReplacement> replacements,
        Hoi4SaveGame saveGame,
        CountrySave country,
        OperativeRosterSource source)
    {
        var orderedOperatives = country.Operatives
            .Where(operative => operative.Source == source)
            .ToArray();

        if (orderedOperatives.Length <= 1 ||
            orderedOperatives.Any(operative => operative.TraitContainerLocation is null))
        {
            return;
        }

        var firstLocation = orderedOperatives.MinBy(operative => operative.TraitContainerLocation!.StartLineIndex)!.TraitContainerLocation!;
        var lastLocation = orderedOperatives.MaxBy(operative => operative.TraitContainerLocation!.EndLineIndex)!.TraitContainerLocation!;
        var lines = new List<string>();

        foreach (var operative in orderedOperatives)
        {
            lines.AddRange(BuildOperativeBlock(saveGame, operative));
        }

        replacements[firstLocation.StartLineIndex] = new LineReplacement(lastLocation.EndLineIndex, lines);
    }

    private static IReadOnlyList<string> BuildOperativeBlock(Hoi4SaveGame saveGame, OperativeSave operative)
    {
        var location = operative.TraitContainerLocation;
        if (location is null)
        {
            return Array.Empty<string>();
        }

        var blockReplacements = new Dictionary<int, LineReplacement>();
        if (operative.AreTraitsDirty)
        {
            AddOperativeTraitReplacement(blockReplacements, saveGame, operative);
        }

        if (operative.AreNationalitiesDirty)
        {
            AddOperativeNationalityReplacement(blockReplacements, saveGame, operative);
        }

        if (operative.IsSkillDirty)
        {
            AddOperativeSkillReplacement(blockReplacements, saveGame, operative);
        }

        if (operative.IsNameDirty)
        {
            AddNameReplacements(blockReplacements, operative);
        }

        if (operative.IsPortraitDirty && operative.PortraitLocation is not null)
        {
            AddPortraitReplacements(blockReplacements, operative);
        }

        var lines = new List<string>();
        for (var lineIndex = location.StartLineIndex; lineIndex <= location.EndLineIndex; lineIndex++)
        {
            if (!blockReplacements.TryGetValue(lineIndex, out var replacement) ||
                replacement.EndLineIndex > location.EndLineIndex)
            {
                lines.Add(saveGame.Lines[lineIndex]);
                continue;
            }

            lines.AddRange(replacement.Lines);
            lineIndex = replacement.EndLineIndex;
        }

        return lines;
    }

    private static void AddProgramReplacement(
        IDictionary<int, LineReplacement> replacements,
        Hoi4SaveGame saveGame,
        ResearchProgramSave program)
    {
        var location = program.BlockLocation!;
        replacements[location.StartLineIndex] = new LineReplacement(location.EndLineIndex, BuildProgramBlock(saveGame, program));
    }

    private static IReadOnlyList<string> BuildProgramBlock(Hoi4SaveGame saveGame, ResearchProgramSave program)
    {
        var location = program.BlockLocation;
        if (location is null)
        {
            return Array.Empty<string>();
        }

        var lines = saveGame.Lines[location.StartLineIndex..(location.EndLineIndex + 1)].ToList();
        if (!program.IsDirty)
        {
            return lines;
        }

        ApplySupportScientistBlock(lines, program);
        return lines;
    }

    private static string EscapeHoiString(string value) =>
        value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal);

    private static void AddAllianceIntelligenceSlotReplacement(
        IDictionary<int, LineReplacement> replacements,
        Hoi4SaveGame saveGame,
        AllianceIntelligenceSlotSave slot)
    {
        var location = slot.BlockLocation;
        var lines = saveGame.Lines[location.StartLineIndex..(location.EndLineIndex + 1)].ToList();
        var advisorIndex = FindAdvisorLineIndex(lines);
        var advisorKey = slot.CurrentAdvisorKey;

        if (string.IsNullOrWhiteSpace(advisorKey))
        {
            if (advisorIndex >= 0)
            {
                lines.RemoveAt(advisorIndex);
            }
        }
        else
        {
            var advisorLine = $"{ResolveAdvisorIndent(slot)}advisor={advisorKey}";
            if (advisorIndex >= 0)
            {
                lines[advisorIndex] = advisorLine;
            }
            else
            {
                var insertIndex = ResolveAdvisorInsertIndex(lines);
                lines.Insert(insertIndex, advisorLine);
            }
        }

        replacements[location.StartLineIndex] = new LineReplacement(location.EndLineIndex, lines);
    }

    private static void ApplySupportScientistBlock(List<string> lines, ResearchProgramSave program)
    {
        var supportBlockRange = FindBlockRange(lines, "supportive_scientist={");
        var primaryScientistIndex = FindFirstExactLine(lines, "scientist={");
        var outerIndent = supportBlockRange.StartIndex >= 0
            ? GetLeadingWhitespace(lines[supportBlockRange.StartIndex])
            : primaryScientistIndex >= 0
                ? GetLeadingWhitespace(lines[primaryScientistIndex])
                : GetLeadingWhitespace(lines[0]) + "\t";

        if (supportBlockRange.StartIndex >= 0)
        {
            lines.RemoveRange(supportBlockRange.StartIndex, supportBlockRange.EndIndex - supportBlockRange.StartIndex + 1);
        }

        var supportLines = BuildSupportScientistBlock(outerIndent, program.SupportScientistCharacterIds);
        if (supportLines.Count == 0)
        {
            return;
        }

        var insertIndex = supportBlockRange.StartIndex >= 0
            ? supportBlockRange.StartIndex
            : primaryScientistIndex >= 0
                ? primaryScientistIndex
                : lines.Count - 1;

        lines.InsertRange(insertIndex, supportLines);
    }

    private static List<string> BuildSupportScientistBlock(string outerIndent, IReadOnlyList<int> scientistIds)
    {
        if (scientistIds.Count == 0)
        {
            return [];
        }

        var entryIndent = outerIndent + "\t";
        var bodyIndent = entryIndent + "\t";
        var detailIndent = bodyIndent + "\t";
        var lines = new List<string>(scientistIds.Count * 8 + 2)
        {
            $"{outerIndent}supportive_scientist={{"
        };

        foreach (var scientistId in scientistIds.Distinct().Take(3))
        {
            lines.Add($"{entryIndent}{{");
            lines.Add($"{bodyIndent}scientist={{ id={scientistId} type=73 }}");
            lines.Add($"{bodyIndent}delayed_unassigned_scientist={{");
            lines.Add($"{detailIndent}target=10");
            lines.Add($"{detailIndent}current=0");
            lines.Add($"{detailIndent}timed=no");
            lines.Add($"{bodyIndent}}}");
            lines.Add($"{entryIndent}}}");
        }

        lines.Add($"{outerIndent}}}");
        return lines;
    }

    private static int FindAdvisorLineIndex(IReadOnlyList<string> lines) =>
        lines
            .Select((line, index) => new { Line = line.Trim(), Index = index })
            .FirstOrDefault(item => item.Line.StartsWith("advisor=", StringComparison.Ordinal))?.Index ?? -1;

    private static int ResolveAdvisorInsertIndex(IReadOnlyList<string> lines)
    {
        for (var index = 1; index < lines.Count; index++)
        {
            var trimmed = lines[index].Trim();
            if (trimmed.StartsWith("spymaster_change_date=", StringComparison.Ordinal) ||
                trimmed.StartsWith("modifier={", StringComparison.Ordinal) ||
                trimmed.StartsWith("spymaster={", StringComparison.Ordinal) ||
                trimmed.Equals("}", StringComparison.Ordinal))
            {
                return index;
            }
        }

        return Math.Max(1, lines.Count - 1);
    }

    private static string ResolveAdvisorIndent(AllianceIntelligenceSlotSave slot)
    {
        if (slot.AdvisorLocation is not null && !string.IsNullOrWhiteSpace(slot.AdvisorLocation.Indent))
        {
            return slot.AdvisorLocation.Indent;
        }

        return slot.BlockLocation.ItemIndent;
    }

    private static (int StartIndex, int EndIndex) FindBlockRange(IReadOnlyList<string> lines, string header)
    {
        for (var index = 0; index < lines.Count; index++)
        {
            if (!string.Equals(lines[index].Trim(), header, StringComparison.Ordinal))
            {
                continue;
            }

            var depth = 0;
            for (var endIndex = index; endIndex < lines.Count; endIndex++)
            {
                depth += lines[endIndex].Count(ch => ch == '{');
                depth -= lines[endIndex].Count(ch => ch == '}');
                if (depth == 0)
                {
                    return (index, endIndex);
                }
            }
        }

        return (-1, -1);
    }

    private static int FindFirstExactLine(IReadOnlyList<string> lines, string expected) =>
        lines
            .Select((line, index) => new { line, index })
            .FirstOrDefault(item => string.Equals(item.line.Trim(), expected, StringComparison.Ordinal))?
            .index ?? -1;

    private static string GetLeadingWhitespace(string line)
    {
        var index = 0;
        while (index < line.Length && char.IsWhiteSpace(line[index]))
        {
            index++;
        }

        return line[..index];
    }

    private sealed class LineReplacement
    {
        public LineReplacement(int endLineIndex, IEnumerable<string> lines)
        {
            EndLineIndex = endLineIndex;
            Lines = lines.ToArray();
        }

        public int EndLineIndex { get; }

        public string[] Lines { get; }
    }
}
