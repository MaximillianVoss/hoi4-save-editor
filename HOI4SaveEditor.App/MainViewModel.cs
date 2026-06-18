using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using System.Windows.Media;
using HOI4SaveEditor.Core;

namespace HOI4SaveEditor.App;

internal sealed class MainViewModel : ObservableObject
{
    private static readonly IReadOnlyDictionary<string, string> CountryRenameLabelOverrides =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SOV"] = "СССР",
            ["USA"] = "США",
            ["ENG"] = "Великобритания",
            ["GER"] = "Германия",
            ["FRA"] = "Франция",
            ["ITA"] = "Италия",
            ["JAP"] = "Япония"
        };

    private readonly Hoi4SaveGameService _saveService = new();
    private readonly PortraitCatalogService _portraitCatalogService = new();
    private readonly TraitIconCatalogService _traitIconCatalogService = new();
    private readonly CountryLocalizationService _countryLocalizationService = new();
    private readonly SaveFileRenameService _saveFileRenameService = new();
    private readonly object _collectionSyncLock = new();

    private Hoi4SaveGame? _saveGame;
    private CountryViewModel? _selectedCountry;
    private OperativeItemViewModel? _selectedOperative;
    private ScientistItemViewModel? _selectedScientist;
    private ResearchProgramItemViewModel? _selectedResearchProgram;
    private TraitPresetItemViewModel? _selectedOperativePreset;
    private TraitPresetItemViewModel? _selectedScientistPreset;
    private CountryViewModel? _selectedOperativeNationalityCountry;
    private string? _savePath;
    private bool _isBusy;
    private string _statusText = "Откройте сейв `.hoi4`, затем выберите страну, оперативника, учёного, научный комплекс или слот разведки альянса.";
    private bool _portraitCatalogLoaded;
    private bool _traitIconsLoaded;
    private bool _countryNamesLoaded;
    private IReadOnlyDictionary<string, string> _countryNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<PortraitOption> _operativePortraitOptions = [];
    private IReadOnlyList<PortraitOption> _scientistPortraitOptions = [];
    private IReadOnlyList<PortraitGalleryItemViewModel> _operativePortraitGalleryItems = [];
    private IReadOnlyList<PortraitGalleryItemViewModel> _scientistPortraitGalleryItems = [];
    private string _selectedOperativeNameInput = string.Empty;
    private string _selectedOperativeSkillInput = string.Empty;
    private string _selectedOperativeManualNationalityTag = string.Empty;
    private string _selectedScientistNameInput = string.Empty;
    private string _saveRenameDirectory = string.Empty;
    private string _saveRenameSummary = "Выберите папку с сейвами и запустите пакетное переименование.";
    private double _busyProgressValue;
    private bool _isBusyProgressIndeterminate;
    private string _busyProgressText = "Ожидание.";

    public MainViewModel()
    {
        EnableCollectionSynchronization();

        DefaultSaveDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "Paradox Interactive",
            "Hearts of Iron IV",
            "save games");

        var suggestedGameDirectory = @"D:\SteamLibrary\steamapps\common\Hearts of Iron IV";
        DefaultGameDirectory = Directory.Exists(suggestedGameDirectory) ? suggestedGameDirectory : null;

        foreach (var preset in TraitPresetCatalog.OperativePresets)
        {
            OperativeTraitPresets.Add(new TraitPresetItemViewModel(preset));
        }

        foreach (var preset in TraitPresetCatalog.ScientistPresets)
        {
            ScientistTraitPresets.Add(new TraitPresetItemViewModel(preset));
        }

        SelectedOperativePreset = OperativeTraitPresets.FirstOrDefault();
        SelectedScientistPreset = ScientistTraitPresets.FirstOrDefault();
        _saveRenameDirectory = DefaultSaveDirectory;
    }

    private void EnableCollectionSynchronization()
    {
        BindingOperations.EnableCollectionSynchronization(Countries, _collectionSyncLock);
        BindingOperations.EnableCollectionSynchronization(Operatives, _collectionSyncLock);
        BindingOperations.EnableCollectionSynchronization(ActiveOperatives, _collectionSyncLock);
        BindingOperations.EnableCollectionSynchronization(RecruitableOperatives, _collectionSyncLock);
        BindingOperations.EnableCollectionSynchronization(Scientists, _collectionSyncLock);
        BindingOperations.EnableCollectionSynchronization(ActiveScientists, _collectionSyncLock);
        BindingOperations.EnableCollectionSynchronization(RecruitableScientists, _collectionSyncLock);
        BindingOperations.EnableCollectionSynchronization(ResearchPrograms, _collectionSyncLock);
        BindingOperations.EnableCollectionSynchronization(ResearchProgramSupportSlots, _collectionSyncLock);
        BindingOperations.EnableCollectionSynchronization(AllianceIntelligenceSlots, _collectionSyncLock);
        BindingOperations.EnableCollectionSynchronization(SaveFileRenameResults, _collectionSyncLock);
        BindingOperations.EnableCollectionSynchronization(OperativeTraitOptions, _collectionSyncLock);
        BindingOperations.EnableCollectionSynchronization(ScientistTraitOptions, _collectionSyncLock);
        BindingOperations.EnableCollectionSynchronization(OperativeTraitPresets, _collectionSyncLock);
        BindingOperations.EnableCollectionSynchronization(ScientistTraitPresets, _collectionSyncLock);
    }

    public ObservableCollection<CountryViewModel> Countries { get; } = [];

    public ObservableCollection<OperativeItemViewModel> Operatives { get; } = [];

    public ObservableCollection<OperativeItemViewModel> ActiveOperatives { get; } = [];

    public ObservableCollection<OperativeItemViewModel> RecruitableOperatives { get; } = [];

    public ObservableCollection<ScientistItemViewModel> Scientists { get; } = [];

    public ObservableCollection<ScientistItemViewModel> ActiveScientists { get; } = [];

    public ObservableCollection<ScientistItemViewModel> RecruitableScientists { get; } = [];

    public ObservableCollection<ResearchProgramItemViewModel> ResearchPrograms { get; } = [];

    public ObservableCollection<ResearchProgramSupportSlotViewModel> ResearchProgramSupportSlots { get; } = [];

    public ObservableCollection<AllianceIntelligenceSlotViewModel> AllianceIntelligenceSlots { get; } = [];

    public ObservableCollection<SaveFileRenameItem> SaveFileRenameResults { get; } = [];

    public ObservableCollection<TraitToggleViewModel> OperativeTraitOptions { get; } = [];

    public ObservableCollection<TraitToggleViewModel> ScientistTraitOptions { get; } = [];

    public ObservableCollection<TraitPresetItemViewModel> OperativeTraitPresets { get; } = [];

    public ObservableCollection<TraitPresetItemViewModel> ScientistTraitPresets { get; } = [];

    public string DefaultSaveDirectory { get; }

    public string? DefaultGameDirectory { get; }

    public string? SavePath
    {
        get => _savePath;
        private set
        {
            if (!SetProperty(ref _savePath, value))
            {
                return;
            }

            OnPropertyChanged(nameof(LoadedFileCaption));
            OnPropertyChanged(nameof(SuggestedSaveFileName));
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!SetProperty(ref _isBusy, value))
            {
                return;
            }

            RaiseGlobalState();
        }
    }

    public double BusyProgressValue
    {
        get => _busyProgressValue;
        private set => SetProperty(ref _busyProgressValue, value);
    }

    public bool IsBusyProgressIndeterminate
    {
        get => _isBusyProgressIndeterminate;
        private set => SetProperty(ref _isBusyProgressIndeterminate, value);
    }

    public string BusyProgressText
    {
        get => _busyProgressText;
        private set => SetProperty(ref _busyProgressText, value);
    }

    public string SaveRenameDirectory
    {
        get => _saveRenameDirectory;
        set
        {
            if (!SetProperty(ref _saveRenameDirectory, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanRenameSaveFiles));
        }
    }

    public string SaveRenameSummary
    {
        get => _saveRenameSummary;
        private set => SetProperty(ref _saveRenameSummary, value);
    }

    public bool ShowBusyProgress => IsBusy;

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public CountryViewModel? SelectedCountry
    {
        get => _selectedCountry;
        set
        {
            if (!SetProperty(ref _selectedCountry, value))
            {
                return;
            }

            RefreshCountrySelections();
        }
    }

    public OperativeItemViewModel? SelectedOperative
    {
        get => _selectedOperative;
        set
        {
            if (!SetProperty(ref _selectedOperative, value))
            {
                return;
            }

            RefreshOperativeTraits();
            RefreshSelectedOperativeNameInput();
            RefreshSelectedOperativeSkillInput();
            RefreshSelectedOperativeNationalitySelection();
            RaiseGlobalState();
        }
    }

    public ScientistItemViewModel? SelectedScientist
    {
        get => _selectedScientist;
        set
        {
            if (!SetProperty(ref _selectedScientist, value))
            {
                return;
            }

            RefreshScientistTraits();
            RefreshSelectedScientistNameInput();
            RaiseGlobalState();
        }
    }

    public ResearchProgramItemViewModel? SelectedResearchProgram
    {
        get => _selectedResearchProgram;
        set
        {
            if (!SetProperty(ref _selectedResearchProgram, value))
            {
                return;
            }

            RefreshResearchProgramSupportSlots();
            RaiseGlobalState();
        }
    }

    public TraitPresetItemViewModel? SelectedOperativePreset
    {
        get => _selectedOperativePreset;
        set
        {
            if (!SetProperty(ref _selectedOperativePreset, value))
            {
                return;
            }

            OnPropertyChanged(nameof(SelectedOperativePresetDescription));
            OnPropertyChanged(nameof(CanApplyOperativePreset));
        }
    }

    public TraitPresetItemViewModel? SelectedScientistPreset
    {
        get => _selectedScientistPreset;
        set
        {
            if (!SetProperty(ref _selectedScientistPreset, value))
            {
                return;
            }

            OnPropertyChanged(nameof(SelectedScientistPresetDescription));
            OnPropertyChanged(nameof(CanApplyScientistPreset));
        }
    }

    public CountryViewModel? SelectedOperativeNationalityCountry
    {
        get => _selectedOperativeNationalityCountry;
        set
        {
            if (!SetProperty(ref _selectedOperativeNationalityCountry, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanAddSelectedOperativeNationality));
            OnPropertyChanged(nameof(CanReplaceSelectedOperativeNationalities));
        }
    }

    public string LoadedFileCaption => string.IsNullOrWhiteSpace(SavePath) ? "Файл не открыт" : SavePath;

    public string SelectedCountryDisplayName => SelectedCountry?.DisplayName ?? "Страна не выбрана";

    public string SuggestedSaveFileName =>
        string.IsNullOrWhiteSpace(SavePath)
            ? "hoi4-save-edited.hoi4"
            : $"{Path.GetFileNameWithoutExtension(SavePath)}.edited.hoi4";

    public int DirtyEntityCount =>
        _saveGame is null
            ? 0
            : _saveGame.AllOperatives.Count(item => item.IsDirty) + _saveGame.AllScientists.Count(item => item.IsDirty);

    public int DirtyOperativeOrderCountryCount =>
        _saveGame?.Countries.Count(country => country.IsOperativeOrderDirty) ?? 0;

    public int DirtyProgramCountryCount =>
        _saveGame?.Countries.Count(country => country.AreResearchProgramsDirty) ?? 0;

    public int DirtyAllianceIntelligenceSlotCount =>
        _saveGame?.AllAllianceIntelligenceSlots.Count(slot => slot.IsDirty) ?? 0;

    public bool HasUnsavedChanges =>
        DirtyEntityCount > 0 ||
        DirtyOperativeOrderCountryCount > 0 ||
        DirtyProgramCountryCount > 0 ||
        DirtyAllianceIntelligenceSlotCount > 0;

    public string DirtySummary =>
        !HasUnsavedChanges
            ? "Изменений нет"
            : $"Персонажи: {DirtyEntityCount} · Порядок опер.: {DirtyOperativeOrderCountryCount} · Комплексы: {DirtyProgramCountryCount} · Разведка: {DirtyAllianceIntelligenceSlotCount}";

    public string SaveButtonText => "Сохранить как";

    public bool CanSave => _saveGame is not null && HasUnsavedChanges && !IsBusy;

    public bool CanResetAllChanges => _saveGame is not null && HasUnsavedChanges && !IsBusy;

    public bool CanRenameSaveFiles =>
        !IsBusy &&
        !string.IsNullOrWhiteSpace(SaveRenameDirectory) &&
        Directory.Exists(SaveRenameDirectory);

    public bool CanEditOperativeTraits => SelectedOperative is not null && !IsBusy;

    public bool CanEditOperativeNationalities => SelectedOperative?.CanEditNationalities == true && !IsBusy;

    public bool CanEditOperativeSkill => SelectedOperative?.CanEditSkill == true && !IsBusy;

    public bool CanEditScientistTraits => SelectedScientist is not null && !IsBusy;

    public bool CanAddSelectedOperativeNationality =>
        CanEditOperativeNationalities &&
        SelectedOperative is not null &&
        ResolveSelectedOperativeNationalityTag() is { } tag &&
        !SelectedOperative.HasNationality(tag);

    public bool CanReplaceSelectedOperativeNationalities =>
        CanEditOperativeNationalities &&
        SelectedOperative is not null &&
        ResolveSelectedOperativeNationalityTag() is { } tag &&
        (SelectedOperative.CurrentNationalities.Count != 1 ||
         !string.Equals(SelectedOperative.CurrentNationalities[0], tag, StringComparison.OrdinalIgnoreCase));

    public bool CanApplySelectedOperativeSkill =>
        CanEditOperativeSkill &&
        SelectedOperative is not null &&
        TryParseOperativeSkill(SelectedOperativeSkillInput, out var skill) &&
        skill != SelectedOperative.Skill;

    public bool CanApplyOperativeName =>
        SelectedOperative?.CanEditName == true &&
        !IsBusy &&
        !string.IsNullOrWhiteSpace(SelectedOperativeNameInput) &&
        !string.Equals(
            NormalizeNameInput(SelectedOperativeNameInput),
            NormalizeNameInput(SelectedOperative.NameForEditing),
            StringComparison.Ordinal);

    public bool CanApplyScientistName =>
        SelectedScientist?.CanEditName == true &&
        !IsBusy &&
        !string.IsNullOrWhiteSpace(SelectedScientistNameInput) &&
        !string.Equals(
            NormalizeNameInput(SelectedScientistNameInput),
            NormalizeNameInput(SelectedScientist.NameForEditing),
            StringComparison.Ordinal);

    public bool CanRussifyOperativeName => SelectedOperative?.CanEditName == true && !IsBusy;

    public bool CanRussifyScientistName => SelectedScientist?.CanEditName == true && !IsBusy;

    public bool CanApplyOperativePreset =>
        SelectedOperative is not null &&
        SelectedOperativePreset is not null &&
        !IsBusy;

    public bool CanApplyScientistPreset =>
        SelectedScientist is not null &&
        SelectedScientistPreset is not null &&
        !IsBusy;

    public bool CanOpenOperativePortraitGallery =>
        SelectedOperative?.CanChooseGenericPortrait == true &&
        _operativePortraitGalleryItems.Count > 0 &&
        !IsBusy;

    public bool CanOpenScientistPortraitGallery =>
        SelectedScientist?.CanChooseGenericPortrait == true &&
        _scientistPortraitGalleryItems.Count > 0 &&
        !IsBusy;

    public bool CanResetSelectedOperative => SelectedOperative?.IsDirty == true && !IsBusy;

    public bool CanResetOperativeOrder =>
        SelectedCountry?.Country.IsOperativeOrderDirty == true &&
        !IsBusy;

    public bool CanMoveOperativeUp =>
        SelectedCountry is not null &&
        SelectedOperative is not null &&
        ResolveSelectedOperativeList().IndexOf(SelectedOperative) > 0 &&
        !IsBusy;

    public bool CanMoveOperativeDown
    {
        get
        {
            if (SelectedCountry is null || SelectedOperative is null || IsBusy)
            {
                return false;
            }

            var list = ResolveSelectedOperativeList();
            var index = list.IndexOf(SelectedOperative);
            return index >= 0 && index < list.Count - 1;
        }
    }

    public bool CanResetSelectedScientist => SelectedScientist?.IsDirty == true && !IsBusy;

    public bool CanResetSelectedResearchProgram => SelectedResearchProgram?.Program.IsDirty == true && !IsBusy;

    public bool CanResetResearchPrograms =>
        SelectedCountry is not null &&
        SelectedCountry.Country.IsResearchProgramOrderDirty &&
        !IsBusy;

    public bool CanMoveResearchProgramUp =>
        SelectedCountry is not null &&
        SelectedResearchProgram is not null &&
        ResearchPrograms.IndexOf(SelectedResearchProgram) > 0 &&
        !IsBusy;

    public bool CanMoveResearchProgramDown =>
        SelectedCountry is not null &&
        SelectedResearchProgram is not null &&
        ResearchPrograms.IndexOf(SelectedResearchProgram) >= 0 &&
        ResearchPrograms.IndexOf(SelectedResearchProgram) < ResearchPrograms.Count - 1 &&
        !IsBusy;

    public string OperativeCountSummary => $"Оперативники: {ActiveOperatives.Count + RecruitableOperatives.Count}";

    public string ScientistCountSummary => $"Учёные: {Scientists.Count}";

    public string ResearchProgramCountSummary => $"Комплексы: {ResearchPrograms.Count}";

    public string AllianceIntelligenceCountSummary => $"Разведка: {AllianceIntelligenceSlots.Count}";

    public string SaveRenamePatternExample => "Пример: СССР.1937.Декабрь.11.Перед вторжением в Турцию.hoi4";

    public string ActiveOperativesTabTitle => $"Активные ({ActiveOperatives.Count})";

    public string RecruitableOperativesTabTitle => $"Вербуемые ({RecruitableOperatives.Count})";

    public string ActiveScientistsTabTitle => $"Активные ({ActiveScientists.Count})";

    public string RecruitableScientistsTabTitle => $"Пул найма ({RecruitableScientists.Count})";

    public string SelectedOperativeTitle => SelectedOperative?.DisplayName ?? "Оперативник не выбран";

    public string SelectedScientistTitle => SelectedScientist?.DisplayName ?? "Учёный не выбран";

    public string SelectedOperativePresetDescription =>
        SelectedOperativePreset is null
            ? "Выберите готовый набор для оперативника."
            : $"{SelectedOperativePreset.Description} Набор: {SelectedOperativePreset.Summary}.";

    public string SelectedScientistPresetDescription =>
        SelectedScientistPreset is null
            ? "Выберите готовый набор для учёного."
            : $"{SelectedScientistPreset.Description} Набор: {SelectedScientistPreset.Summary}.";

    public string SelectedResearchProgramTitle => SelectedResearchProgram?.DisplayName ?? "Комплекс не выбран";

    public string SelectedOperativeNameInput
    {
        get => _selectedOperativeNameInput;
        set
        {
            if (!SetProperty(ref _selectedOperativeNameInput, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanApplyOperativeName));
        }
    }

    public string SelectedOperativeSkillInput
    {
        get => _selectedOperativeSkillInput;
        set
        {
            if (!SetProperty(ref _selectedOperativeSkillInput, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanApplySelectedOperativeSkill));
        }
    }

    public string SelectedOperativeManualNationalityTag
    {
        get => _selectedOperativeManualNationalityTag;
        set
        {
            if (!SetProperty(ref _selectedOperativeManualNationalityTag, NormalizeCountryTagInput(value)))
            {
                return;
            }

            OnPropertyChanged(nameof(CanAddSelectedOperativeNationality));
            OnPropertyChanged(nameof(CanReplaceSelectedOperativeNationalities));
        }
    }

    public string SelectedScientistNameInput
    {
        get => _selectedScientistNameInput;
        set
        {
            if (!SetProperty(ref _selectedScientistNameInput, value))
            {
                return;
            }

            OnPropertyChanged(nameof(CanApplyScientistName));
        }
    }

    public string SelectedOperativeDetails =>
        SelectedOperative is null
            ? "Выберите оперативника в списке."
            : $"{SelectedOperative.SourceText} · {SelectedOperative.SkillText} · {SelectedOperative.StateText}";

    public string SelectedScientistDetails =>
        SelectedScientist is null
            ? "Выберите учёного в списке."
            : $"{SelectedScientist.SourceText} · {SelectedScientist.AssignmentText} · {SelectedScientist.StateText}";

    public string SelectedScientistRoleBadge =>
        SelectedScientist?.RoleBadge ?? "Учёный не выбран";

    public ImageSource? SelectedScientistRoleIcon =>
        SelectedScientist is null
            ? null
            : _traitIconCatalogService.GetIconForTrait(ScientistRoleCatalog.Describe(SelectedScientist.Scientist).IconTraitKey);

    public string SelectedScientistBonusSummary =>
        SelectedScientist is null
            ? "Выберите учёного, чтобы увидеть суммарные бонусы от выбранных черт."
            : ScientistBonusCatalog.BuildSummary(SelectedScientist.Scientist.CurrentTraits);

    public string SelectedResearchProgramDetails =>
        SelectedResearchProgram is null
            ? "Выберите научный комплекс в списке."
            : $"{SelectedResearchProgram.BuildingText} · {SelectedResearchProgram.ProjectText} · {SelectedResearchProgram.LeadScientistText}";

    public string SelectedResearchProgramLeadScientistText =>
        SelectedResearchProgram?.LeadScientistText ?? "Главный учёный не назначен";

    public ImageSource? SelectedResearchProgramLeadScientistPreview =>
        SelectedResearchProgram?.LeadScientistPortraitPreview;

    public string SelectedResearchProgramSupportSummary =>
        SelectedResearchProgram?.SupportScientistsText ?? "Вспомогательные учёные не назначены";

    public string SelectedOperativeRawName =>
        SelectedOperative is null
            ? "ID и имя в сейве появятся после выбора."
            : SelectedOperative.IsNameDirty
                ? $"ID агента: {SelectedOperative.Id} · было: {SelectedOperative.OriginalRawName} · сейчас: {SelectedOperative.RawName}"
                : $"ID агента: {SelectedOperative.Id} · name=\"{SelectedOperative.RawName}\"";

    public string SelectedScientistRawName =>
        SelectedScientist is null
            ? "Токен и имя в сейве появятся после выбора."
            : SelectedScientist.IsNameDirty
                ? $"Токен: {SelectedScientist.Token} · было: {SelectedScientist.OriginalRawName} · сейчас: {SelectedScientist.RawName}"
                : $"Токен: {SelectedScientist.Token} · name=\"{SelectedScientist.RawName}\"";

    public string SelectedOperativeNameHelp =>
        SelectedOperative is null
            ? "Сначала выберите оперативника."
            : "Можно вручную задать имя для `name=\"...\"` или нажать «Русифицировать» для автоперевода латиницы в кириллицу.";

    public string SelectedOperativeNationalityHelp =>
        SelectedOperative is null
            ? "Сначала выберите оперативника."
            : "Редактируется блок `nationalities={ ... }` внутри записи агента. Можно добавлять несколько гражданств или оставить только одно.";

    public IReadOnlyList<NationalityItemViewModel> SelectedOperativeNationalityItems =>
        SelectedOperative is null
            ? []
            : SelectedOperative.CurrentNationalities
                .Select(tag => new NationalityItemViewModel(tag, FormatCountryLabel(tag)))
                .ToArray();

    public string SelectedScientistNameHelp =>
        SelectedScientist is null
            ? "Сначала выберите учёного."
            : "Можно вручную задать имя для `name=\"...\"` или нажать «Русифицировать», чтобы получить русскую форму из латиницы.";

    public string SelectedResearchProgramRawName =>
        SelectedResearchProgram is null
            ? "Код проекта появится после выбора."
            : $"Провинция {SelectedResearchProgram.Program.ProvinceId} · id {SelectedResearchProgram.Program.Id}";

    public string SelectedOperativePortraitKey =>
        SelectedOperative?.CurrentPortraitKey ?? "Ключ портрета отсутствует";

    public string SelectedScientistPortraitKey =>
        SelectedScientist?.CurrentPortraitKey ?? "Ключ портрета отсутствует";

    public string SelectedOperativePortraitBadge =>
        SelectedOperative is null
            ? "Нет выбора"
            : SelectedOperative.IsUniquePortrait
                ? "Уникальный"
                : SelectedOperative.CanChooseGenericPortrait
                    ? "Generic"
                    : "Недоступно";

    public string SelectedScientistPortraitBadge =>
        SelectedScientist is null
            ? "Нет выбора"
            : SelectedScientist.IsUniquePortrait
                ? "Уникальный"
                : SelectedScientist.CanChooseGenericPortrait
                    ? "Generic"
                    : "Недоступно";

    public string SelectedOperativePortraitHelp =>
        SelectedOperative is null
            ? "Сначала выберите оперативника."
            : SelectedOperative.IsUniquePortrait
                ? "Уникальному персонажу смена портрета отключена."
                : "Нажмите на портрет, чтобы открыть галерею generic-портретов.";

    public string SelectedScientistPortraitHelp =>
        SelectedScientist is null
            ? "Сначала выберите учёного."
            : SelectedScientist.IsUniquePortrait
                ? "Уникальному персонажу смена портрета отключена."
                : "Нажмите на портрет, чтобы открыть галерею generic-портретов.";

    public string? SelectedOperativePortraitKeyValue => SelectedOperative?.CurrentPortraitKey;

    public string? SelectedScientistPortraitKeyValue => SelectedScientist?.CurrentPortraitKey;

    public ImageSource? SelectedOperativePortraitPreview =>
        _portraitCatalogService.GetPreview(SelectedOperative?.CurrentPortraitKey);

    public ImageSource? SelectedScientistPortraitPreview =>
        _portraitCatalogService.GetPreview(SelectedScientist?.CurrentPortraitKey);

    public async Task LoadSaveAsync(string path)
    {
        AppLogger.Info("Load save started", ("Path", path));
        IsBusy = true;
        IsBusyProgressIndeterminate = true;
        BusyProgressValue = 0;
        BusyProgressText = "Подготовка к загрузке...";
        StatusText = "Читаю сейв и собираю объектную модель...";

        try
        {
            var progress = new Progress<Hoi4LoadProgress>(UpdateLoadProgress);
            var saveTask = Task.Run(() => _saveService.Load(path, progress));
            var portraitTask = EnsurePortraitCatalogAsync();
            var traitIconTask = EnsureTraitIconsAsync();
            var countryNamesTask = EnsureCountryNamesAsync();

            await Task.WhenAll(saveTask, portraitTask, traitIconTask, countryNamesTask);

            _saveGame = saveTask.Result;
            SavePath = path;

            Countries.Clear();
            foreach (var country in _saveGame.Countries
                         .Where(country =>
                             country.Operatives.Count > 0 ||
                             country.Scientists.Count > 0 ||
                             country.ResearchPrograms.Count > 0 ||
                             country.AllianceIntelligenceSlots.Count > 0)
                         .OrderBy(item => item.Tag, StringComparer.Ordinal))
            {
                Countries.Add(new CountryViewModel(country, ResolveCountryName(country)));
            }

            SelectedCountry = Countries.FirstOrDefault(item => string.Equals(item.Tag, _saveGame.PlayerCountryTag, StringComparison.OrdinalIgnoreCase))
                ?? Countries.FirstOrDefault();

            BusyProgressValue = 100;
            BusyProgressText = "Загрузка завершена.";
            StatusText = Countries.Count == 0
                ? "В сейве не найдено стран с редактируемыми данными."
                : $"Загружено стран: {Countries.Count}. Оперативников: {_saveGame.AllOperatives.Count()}. Учёных: {_saveGame.AllScientists.Count()}. Слотов разведки: {_saveGame.AllAllianceIntelligenceSlots.Count()}.";
            RaiseGlobalState();
            AppLogger.Info(
                "Load save completed",
                ("Path", path),
                ("Countries", Countries.Count),
                ("Operatives", _saveGame.AllOperatives.Count()),
                ("Scientists", _saveGame.AllScientists.Count()),
                ("AllianceSlots", _saveGame.AllAllianceIntelligenceSlots.Count()));
        }
        catch (Exception exception)
        {
            AppLogger.Error(exception, "Load save failed", ("Path", path));
            throw;
        }
        finally
        {
            IsBusyProgressIndeterminate = false;
            IsBusy = false;
        }
    }

    public async Task SaveAsync(string outputPath)
    {
        if (_saveGame is null)
        {
            return;
        }

        AppLogger.Info("Save started", ("Path", outputPath));
        IsBusy = true;
        IsBusyProgressIndeterminate = true;
        BusyProgressValue = 0;
        BusyProgressText = "Сохраняю файл...";
        StatusText = "Сохраняю изменения в новый файл...";

        try
        {
            await Task.Run(() => _saveService.Save(_saveGame, outputPath));
            BusyProgressValue = 100;
            BusyProgressText = "Файл сохранён.";
            StatusText = $"Сохранено в `{outputPath}`. Перечитываю файл для синхронизации.";
            AppLogger.Info("Save completed", ("Path", outputPath));
            await LoadSaveAsync(outputPath);
        }
        catch (Exception exception)
        {
            AppLogger.Error(exception, "Save failed", ("Path", outputPath));
            throw;
        }
        finally
        {
            IsBusyProgressIndeterminate = false;
            IsBusy = false;
        }
    }

    public void SelectAllOperativeTraits()
    {
        if (SelectedOperative is null)
        {
            return;
        }

        SelectedOperative.SetTraits(TraitCatalogs.OperativeTraits.Select(item => item.Key));
        RefreshOperativeTraits();
        RaiseGlobalState();
    }

    public void ClearAllOperativeTraits()
    {
        if (SelectedOperative is null)
        {
            return;
        }

        SelectedOperative.SetTraits([]);
        RefreshOperativeTraits();
        RaiseGlobalState();
    }

    public void ApplySelectedOperativePreset()
    {
        if (SelectedOperative is null || SelectedOperativePreset is null)
        {
            return;
        }

        SelectedOperative.SetTraits(SelectedOperativePreset.TraitKeys);
        RefreshOperativeTraits();
        RaiseGlobalState();
    }

    public void ResetSelectedOperativeChanges()
    {
        if (SelectedOperative is null)
        {
            return;
        }

        SelectedOperative.ResetChanges();
        RefreshOperativeTraits();
        RefreshSelectedOperativeNameInput();
        RefreshSelectedOperativeSkillInput();
        RefreshSelectedOperativeNationalitySelection();
        RaiseGlobalState();
    }

    public void ApplySelectedOperativeSkill()
    {
        if (SelectedOperative is null ||
            !SelectedOperative.CanEditSkill ||
            !TryParseOperativeSkill(SelectedOperativeSkillInput, out var skill))
        {
            return;
        }

        SelectedOperative.SetSkill(skill);
        RefreshSelectedOperativeSkillInput();
        RaiseGlobalState();
    }

    public void MoveSelectedOperativeTrait(string key, int direction)
    {
        if (SelectedOperative is null)
        {
            return;
        }

        SelectedOperative.MoveTrait(key, direction);
        RaiseGlobalState();
    }

    public void MoveSelectedOperativeUp() => MoveSelectedOperative(-1);

    public void MoveSelectedOperativeDown() => MoveSelectedOperative(1);

    public void MoveOperativeTo(int operativeId, int targetIndex)
    {
        if (SelectedCountry is null)
        {
            return;
        }

        var sourceOperatives = SelectedCountry.Country.Operatives
            .Where(operative => operative.Id == operativeId)
            .Select(operative => operative.Source)
            .FirstOrDefault();

        var orderedSourceOperatives = SelectedCountry.Country.Operatives
            .Where(operative => operative.Source == sourceOperatives)
            .ToArray();

        var currentIndex = Array.FindIndex(orderedSourceOperatives, operative => operative.Id == operativeId);
        if (currentIndex < 0)
        {
            return;
        }

        var insertionIndex = Math.Clamp(targetIndex, 0, orderedSourceOperatives.Length);
        if (currentIndex < insertionIndex)
        {
            insertionIndex--;
        }

        var boundedIndex = Math.Clamp(insertionIndex, 0, orderedSourceOperatives.Length - 1);
        if (currentIndex == boundedIndex)
        {
            SelectedOperative = Operatives.FirstOrDefault(item => item.Id == operativeId);
            return;
        }

        SelectedCountry.Country.MoveOperative(sourceOperatives, currentIndex, boundedIndex);
        RefreshCountrySelections();
        SelectedOperative = Operatives.FirstOrDefault(item => item.Id == operativeId)
            ?? ActiveOperatives.FirstOrDefault()
            ?? RecruitableOperatives.FirstOrDefault();
        RaiseGlobalState();
    }

    public void ResetOperativeOrder()
    {
        if (SelectedCountry is null)
        {
            return;
        }

        var selectedOperativeId = SelectedOperative?.Id;
        SelectedCountry.Country.ResetOperativeOrder();
        RefreshCountrySelections();
        SelectedOperative = Operatives.FirstOrDefault(item => item.Id == selectedOperativeId)
            ?? ActiveOperatives.FirstOrDefault()
            ?? RecruitableOperatives.FirstOrDefault();
        RaiseGlobalState();
    }

    public void ApplySelectedOperativeName()
    {
        if (SelectedOperative is null || !SelectedOperative.CanEditName)
        {
            return;
        }

        var normalizedName = NormalizeNameInput(SelectedOperativeNameInput);
        if (string.IsNullOrWhiteSpace(normalizedName))
        {
            return;
        }

        SelectedOperative.SetRawName(normalizedName);
        RefreshCountrySelections();
        RaiseGlobalState();
    }

    public void RussifySelectedOperativeName()
    {
        if (SelectedOperative is null || !SelectedOperative.CanEditName)
        {
            return;
        }

        var sourceName = string.IsNullOrWhiteSpace(SelectedOperativeNameInput)
            ? SelectedOperative.NameForEditing
            : SelectedOperativeNameInput;
        var localizedName = RussianNameLocalizer.Russify(sourceName);
        if (string.IsNullOrWhiteSpace(localizedName))
        {
            return;
        }

        SelectedOperativeNameInput = localizedName;
        SelectedOperative.SetRawName(localizedName);
        RefreshCountrySelections();
        RaiseGlobalState();
    }

    public void AddSelectedOperativeNationality()
    {
        if (SelectedOperative is null || ResolveSelectedOperativeNationalityTag() is not { } tag)
        {
            return;
        }

        SelectedOperative.AddNationality(tag);
        SelectedOperativeManualNationalityTag = string.Empty;
        RaiseGlobalState();
    }

    public void ReplaceSelectedOperativeNationalities()
    {
        if (SelectedOperative is null || ResolveSelectedOperativeNationalityTag() is not { } tag)
        {
            return;
        }

        SelectedOperative.SetNationalities([tag]);
        SelectedOperativeManualNationalityTag = string.Empty;
        RaiseGlobalState();
    }

    public void RemoveSelectedOperativeNationality(string? tag)
    {
        if (SelectedOperative is null || string.IsNullOrWhiteSpace(tag))
        {
            return;
        }

        SelectedOperative.RemoveNationality(tag);
        RefreshSelectedOperativeNationalitySelection();
        RaiseGlobalState();
    }

    public void SelectAllScientistTraits()
    {
        if (SelectedScientist is null)
        {
            return;
        }

        SelectedScientist.SetTraits(TraitCatalogs.ScientistTraits.Select(item => item.Key));
        RefreshScientistTraits();
        RaiseGlobalState();
    }

    public void ClearAllScientistTraits()
    {
        if (SelectedScientist is null)
        {
            return;
        }

        SelectedScientist.SetTraits([]);
        RefreshScientistTraits();
        RaiseGlobalState();
    }

    public void ApplySelectedScientistPreset()
    {
        if (SelectedScientist is null || SelectedScientistPreset is null)
        {
            return;
        }

        SelectedScientist.SetTraits(SelectedScientistPreset.TraitKeys);
        RefreshScientistTraits();
        RaiseGlobalState();
    }

    public void ResetSelectedScientistChanges()
    {
        if (SelectedScientist is null)
        {
            return;
        }

        SelectedScientist.ResetChanges();
        RefreshScientistTraits();
        RefreshSelectedScientistNameInput();
        RaiseGlobalState();
    }

    public void MoveSelectedScientistTrait(string key, int direction)
    {
        if (SelectedScientist is null)
        {
            return;
        }

        SelectedScientist.MoveTrait(key, direction);
        RaiseGlobalState();
    }

    public void ApplySelectedScientistName()
    {
        if (SelectedScientist is null || !SelectedScientist.CanEditName)
        {
            return;
        }

        var normalizedName = NormalizeNameInput(SelectedScientistNameInput);
        if (string.IsNullOrWhiteSpace(normalizedName))
        {
            return;
        }

        SelectedScientist.SetRawName(normalizedName);
        RefreshCountrySelections();
        RaiseGlobalState();
    }

    public void RussifySelectedScientistName()
    {
        if (SelectedScientist is null || !SelectedScientist.CanEditName)
        {
            return;
        }

        var sourceName = string.IsNullOrWhiteSpace(SelectedScientistNameInput)
            ? SelectedScientist.NameForEditing
            : SelectedScientistNameInput;
        var localizedName = RussianNameLocalizer.Russify(sourceName);
        if (string.IsNullOrWhiteSpace(localizedName))
        {
            return;
        }

        SelectedScientistNameInput = localizedName;
        SelectedScientist.SetRawName(localizedName);
        RefreshCountrySelections();
        RaiseGlobalState();
    }

    public void ResetSelectedResearchProgramChanges()
    {
        if (SelectedResearchProgram is null)
        {
            return;
        }

        var programId = SelectedResearchProgram.Program.Id;
        SelectedResearchProgram.Program.ResetChanges();
        RefreshCountrySelections();
        SelectedResearchProgram = ResearchPrograms.FirstOrDefault(item => item.Program.Id == programId)
            ?? ResearchPrograms.FirstOrDefault();
        RaiseGlobalState();
    }

    public IReadOnlyList<ScientistPickerItemViewModel> GetSupportScientistCandidates(int slotIndex)
    {
        if (_saveGame is null || SelectedCountry is null || SelectedResearchProgram is null)
        {
            return [];
        }

        var selectedProgram = SelectedResearchProgram.Program;
        var currentScientistId = selectedProgram.GetSupportScientistId(slotIndex);
        var excludedScientistIds = selectedProgram.SupportScientistCharacterIds
            .Where(id => id != currentScientistId)
            .ToHashSet();

        if (selectedProgram.ScientistCharacterId is int leadScientistId)
        {
            excludedScientistIds.Add(leadScientistId);
        }

        var factionMembers = _saveGame.GetFactionMembers(SelectedCountry.Tag).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return _saveGame.ScientistDirectory.Values
            .Where(scientist => !excludedScientistIds.Contains(scientist.CharacterId))
            .Select(scientist => new ScientistPickerItemViewModel(
                scientist.CharacterId,
                scientist.DisplayName,
                scientist.Token,
                FormatCountryLabel(scientist.CountryTag),
                BuildScientistSourceText(scientist.CountryTag, factionMembers),
                ScientistRoleCatalog.Describe(scientist).BadgeText,
                factionMembers.Contains(scientist.CountryTag),
                _portraitCatalogService.GetPreview(scientist.PortraitKey)))
            .OrderByDescending(item => item.IsFactionMember)
            .ThenBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    public int? GetSelectedSupportScientistId(int slotIndex) =>
        SelectedResearchProgram?.Program.GetSupportScientistId(slotIndex);

    public bool PreferFactionScientistsOnly() =>
        SelectedCountry is not null &&
        _saveGame?.GetFactionId(SelectedCountry.Tag) is not null;

    public void ApplySupportScientist(int slotIndex, int scientistId)
    {
        if (SelectedResearchProgram is null)
        {
            return;
        }

        var programId = SelectedResearchProgram.Program.Id;
        SelectedResearchProgram.Program.SetSupportScientist(slotIndex, scientistId);
        RefreshCountrySelections();
        SelectedResearchProgram = ResearchPrograms.FirstOrDefault(item => item.Program.Id == programId)
            ?? ResearchPrograms.FirstOrDefault();
        RaiseGlobalState();
    }

    public void ClearSupportScientist(int slotIndex)
    {
        if (SelectedResearchProgram is null)
        {
            return;
        }

        var programId = SelectedResearchProgram.Program.Id;
        SelectedResearchProgram.Program.SetSupportScientist(slotIndex, null);
        RefreshCountrySelections();
        SelectedResearchProgram = ResearchPrograms.FirstOrDefault(item => item.Program.Id == programId)
            ?? ResearchPrograms.FirstOrDefault();
        RaiseGlobalState();
    }

    public IReadOnlyList<IntelligenceAdvisorPickerItemViewModel> GetAllianceIntelligenceAdvisorCandidates(int slotIndex)
    {
        if (_saveGame is null || SelectedCountry is null)
        {
            return [];
        }

        var factionMembers = _saveGame.GetFactionMembers(SelectedCountry.Tag).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return _saveGame.IntelligenceAdvisors
            .Select(advisor => new IntelligenceAdvisorPickerItemViewModel(
                advisor.AdvisorKey,
                advisor.DisplayName,
                advisor.Token,
                advisor.AdvisorKey,
                AdvisorTraitCatalog.GetPrimaryClassDisplayName(advisor),
                AdvisorTraitCatalog.GetClassDisplayNames(advisor),
                FormatCountryLabel(advisor.CountryTag),
                BuildAllianceAdvisorSourceText(advisor.CountryTag, factionMembers),
                factionMembers.Contains(advisor.CountryTag),
                _portraitCatalogService.GetPreview(advisor.PortraitKey)))
            .OrderByDescending(item => item.IsFactionMember)
            .ThenBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(item => item.AdvisorKey, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public string? GetSelectedAllianceIntelligenceAdvisorKey(int slotIndex) =>
        ResolveAllianceIntelligenceSlot(slotIndex)?.CurrentAdvisorKey;

    public bool PreferFactionIntelligenceAdvisorsOnly() =>
        SelectedCountry is not null &&
        _saveGame?.GetFactionId(SelectedCountry.Tag) is not null;

    public void ApplyAllianceIntelligenceAdvisor(int slotIndex, string advisorKey)
    {
        var slot = ResolveAllianceIntelligenceSlot(slotIndex);
        if (slot is null)
        {
            return;
        }

        slot.SetAdvisorKey(advisorKey);
        RefreshCountrySelections();
        RaiseGlobalState();
    }

    public void ClearAllianceIntelligenceAdvisor(int slotIndex)
    {
        var slot = ResolveAllianceIntelligenceSlot(slotIndex);
        if (slot is null)
        {
            return;
        }

        slot.SetAdvisorKey(null);
        RefreshCountrySelections();
        RaiseGlobalState();
    }

    public void ResetAllianceIntelligenceSlot(int slotIndex)
    {
        var slot = ResolveAllianceIntelligenceSlot(slotIndex);
        if (slot is null)
        {
            return;
        }

        slot.ResetChanges();
        RefreshCountrySelections();
        RaiseGlobalState();
    }

    public void MoveResearchProgramUp() => MoveResearchProgram(-1);

    public void MoveResearchProgramDown() => MoveResearchProgram(1);

    public void MoveResearchProgramTo(int programId, int targetIndex)
    {
        if (SelectedCountry is null)
        {
            return;
        }

        var currentIndex = SelectedCountry.Country.ResearchPrograms
            .Select((program, index) => new { program.Id, Index = index })
            .FirstOrDefault(item => item.Id == programId)?.Index ?? -1;
        if (currentIndex < 0)
        {
            return;
        }

        var insertionIndex = Math.Clamp(targetIndex, 0, SelectedCountry.Country.ResearchPrograms.Count);
        if (currentIndex < insertionIndex)
        {
            insertionIndex--;
        }

        var boundedIndex = Math.Clamp(insertionIndex, 0, SelectedCountry.Country.ResearchPrograms.Count - 1);

        if (currentIndex == boundedIndex)
        {
            SelectedResearchProgram = ResearchPrograms.FirstOrDefault(item => item.Program.Id == programId);
            return;
        }

        SelectedCountry.Country.MoveResearchProgram(currentIndex, boundedIndex);
        RefreshCountrySelections();
        SelectedResearchProgram = ResearchPrograms.FirstOrDefault(item => item.Program.Id == programId);
        RaiseGlobalState();
    }

    public void ResetResearchProgramOrder()
    {
        if (SelectedCountry is null)
        {
            return;
        }

        var selectedProgramId = SelectedResearchProgram?.Program.Id;
        SelectedCountry.Country.ResetResearchProgramsOrder();
        RefreshCountrySelections();
        SelectedResearchProgram = ResearchPrograms.FirstOrDefault(item => item.Program.Id == selectedProgramId)
            ?? ResearchPrograms.FirstOrDefault();
        RaiseGlobalState();
    }

    public void ResetAllChanges()
    {
        if (_saveGame is null)
        {
            return;
        }

        var selectedCountryTag = SelectedCountry?.Tag;
        var selectedOperativeId = SelectedOperative?.Id;
        var selectedScientistToken = SelectedScientist?.Token;
        var selectedProgramId = SelectedResearchProgram?.Program.Id;

        _saveGame.ResetAllChanges();

        SelectedCountry = Countries.FirstOrDefault(item => item.Tag == selectedCountryTag) ?? Countries.FirstOrDefault();
        RefreshCountrySelections();

        SelectedOperative = Operatives.FirstOrDefault(item => item.Id == selectedOperativeId)
            ?? ActiveOperatives.FirstOrDefault()
            ?? RecruitableOperatives.FirstOrDefault();
        SelectedScientist = Scientists.FirstOrDefault(item => item.Token == selectedScientistToken)
            ?? ActiveScientists.FirstOrDefault()
            ?? RecruitableScientists.FirstOrDefault();
        SelectedResearchProgram = ResearchPrograms.FirstOrDefault(item => item.Program.Id == selectedProgramId)
            ?? ResearchPrograms.FirstOrDefault();

        StatusText = "Все несохранённые изменения откатены.";
        RaiseGlobalState();
    }

    public IReadOnlyList<PortraitGalleryItemViewModel> GetOperativePortraitGalleryItems() => _operativePortraitGalleryItems;

    public IReadOnlyList<PortraitGalleryItemViewModel> GetScientistPortraitGalleryItems() => _scientistPortraitGalleryItems;

    public void ApplyOperativePortrait(string portraitKey)
    {
        if (SelectedOperative is null || !CanOpenOperativePortraitGallery)
        {
            return;
        }

        SelectedOperative.SetPortraitKey(portraitKey);
        RaiseGlobalState();
    }

    public void ApplyScientistPortrait(string portraitKey)
    {
        if (SelectedScientist is null || !CanOpenScientistPortraitGallery)
        {
            return;
        }

        SelectedScientist.SetPortraitKey(portraitKey);
        RaiseGlobalState();
    }

    public async Task PreviewSaveFileRenamesInDirectoryAsync()
    {
        if (!CanRenameSaveFiles)
        {
            throw new InvalidOperationException("Выберите существующую папку с сейвами.");
        }

        AppLogger.Info("Batch rename preview started", ("Directory", SaveRenameDirectory));
        IsBusy = true;
        IsBusyProgressIndeterminate = false;
        BusyProgressValue = 0;
        BusyProgressText = "Подготовка предпросмотра переименования...";
        StatusText = BusyProgressText;

        try
        {
            await EnsureCountryNamesAsync();
            var progress = new Progress<SaveFileRenameProgress>(report =>
            {
                BusyProgressValue = Math.Clamp(report.Percent, 0, 100);
                BusyProgressText = report.Message;
                StatusText = report.Message;
            });

            var result = await Task.Run(() =>
                _saveFileRenameService.PreviewFolder(
                    SaveRenameDirectory,
                    ResolveCountryRenameLabel,
                    progress));

            ApplySaveFileRenameResult(result);
            AppLogger.Info(
                "Batch rename preview completed",
                ("Directory", SaveRenameDirectory),
                ("Items", result.Items.Count),
                ("Summary", result.Summary));
        }
        catch (Exception exception)
        {
            AppLogger.Error(exception, "Batch rename preview failed", ("Directory", SaveRenameDirectory));
            throw;
        }
        finally
        {
            IsBusyProgressIndeterminate = false;
            IsBusy = false;
        }
    }

    public async Task RenameSaveFilesInDirectoryAsync()
    {
        if (!CanRenameSaveFiles)
        {
            throw new InvalidOperationException("Выберите существующую папку с сейвами.");
        }

        AppLogger.Info("Batch rename started", ("Directory", SaveRenameDirectory));
        IsBusy = true;
        IsBusyProgressIndeterminate = false;
        BusyProgressValue = 0;
        BusyProgressText = "Подготовка пакетного переименования...";
        StatusText = BusyProgressText;

        try
        {
            await EnsureCountryNamesAsync();
            var progress = new Progress<SaveFileRenameProgress>(report =>
            {
                BusyProgressValue = Math.Clamp(report.Percent, 0, 100);
                BusyProgressText = report.Message;
                StatusText = report.Message;
            });

            var result = await Task.Run(() =>
                _saveFileRenameService.RenameFolder(
                    SaveRenameDirectory,
                    ResolveCountryRenameLabel,
                    progress));

            ApplySaveFileRenameResult(result);
            AppLogger.Info(
                "Batch rename completed",
                ("Directory", SaveRenameDirectory),
                ("Items", result.Items.Count),
                ("Summary", result.Summary));
        }
        catch (Exception exception)
        {
            AppLogger.Error(exception, "Batch rename failed", ("Directory", SaveRenameDirectory));
            throw;
        }
        finally
        {
            IsBusyProgressIndeterminate = false;
            IsBusy = false;
        }
    }

    private void ApplySaveFileRenameResult(SaveFileRenameBatchResult result)
    {
        SaveFileRenameResults.Clear();
        foreach (var item in result.Items)
        {
            SaveFileRenameResults.Add(item);
        }

        SaveRenameSummary = result.Summary;
        StatusText = result.Summary;
        BusyProgressValue = 100;
        BusyProgressText = result.Summary;
    }

    private async Task EnsurePortraitCatalogAsync()
    {
        if (_portraitCatalogLoaded || string.IsNullOrWhiteSpace(DefaultGameDirectory))
        {
            return;
        }

        try
        {
            _ = await Task.Run(() => _portraitCatalogService.LoadPortraits(DefaultGameDirectory));
            _operativePortraitOptions = _portraitCatalogService.GetOperativePortraits();
            _scientistPortraitOptions = _portraitCatalogService.GetScientistPortraits();
            _operativePortraitGalleryItems = _operativePortraitOptions
                .Select(option => new PortraitGalleryItemViewModel(option, _portraitCatalogService.GetPreview(option.Key)))
                .ToArray();
            _scientistPortraitGalleryItems = _scientistPortraitOptions
                .Select(option => new PortraitGalleryItemViewModel(option, _portraitCatalogService.GetPreview(option.Key)))
                .ToArray();
            _portraitCatalogLoaded = true;
            RaiseGlobalState();
        }
        catch (Exception exception)
        {
            _portraitCatalogLoaded = true;
            AppLogger.Error(exception, "Portrait catalog load failed", ("GameDirectory", DefaultGameDirectory));
        }
    }

    private async Task EnsureTraitIconsAsync()
    {
        if (_traitIconsLoaded || string.IsNullOrWhiteSpace(DefaultGameDirectory))
        {
            return;
        }

        try
        {
            await Task.Run(() => _traitIconCatalogService.LoadIcons(DefaultGameDirectory));
            _traitIconsLoaded = true;
        }
        catch (Exception exception)
        {
            _traitIconsLoaded = true;
            AppLogger.Error(exception, "Trait icon catalog load failed", ("GameDirectory", DefaultGameDirectory));
        }
    }

    private async Task EnsureCountryNamesAsync()
    {
        if (_countryNamesLoaded || string.IsNullOrWhiteSpace(DefaultGameDirectory))
        {
            return;
        }

        try
        {
            _countryNames = await Task.Run(() => _countryLocalizationService.LoadRussianCountryNames(DefaultGameDirectory));
            _countryNamesLoaded = true;
            RaiseGlobalState();
        }
        catch (Exception exception)
        {
            _countryNamesLoaded = true;
            AppLogger.Error(exception, "Country localization load failed", ("GameDirectory", DefaultGameDirectory));
        }
    }

    private string? ResolveCountryName(CountrySave country)
    {
        _ = _countryNames;
        return _countryLocalizationService.ResolveCountryName(country);
    }

    private ScientistReference? ResolveScientistReference(int? scientistId)
    {
        if (_saveGame is null || scientistId is null)
        {
            return null;
        }

        return _saveGame.ScientistDirectory.TryGetValue(scientistId.Value, out var scientist)
            ? scientist
            : null;
    }

    private IntelligenceAdvisorReference? ResolveIntelligenceAdvisorReference(string? advisorKey)
    {
        if (_saveGame is null || string.IsNullOrWhiteSpace(advisorKey))
        {
            return null;
        }

        return _saveGame.IntelligenceAdvisors.FirstOrDefault(
            advisor => string.Equals(advisor.AdvisorKey, advisorKey, StringComparison.OrdinalIgnoreCase));
    }

    private AllianceIntelligenceSlotSave? ResolveAllianceIntelligenceSlot(int slotIndex) =>
        SelectedCountry?.Country.AllianceIntelligenceSlots.FirstOrDefault(slot => slot.SlotIndex == slotIndex);

    private string FormatCountryLabel(string countryTag)
    {
        if (string.IsNullOrWhiteSpace(countryTag))
        {
            return "Страна не определена";
        }

        var country = _saveGame?.Countries.FirstOrDefault(item => string.Equals(item.Tag, countryTag, StringComparison.OrdinalIgnoreCase));
        var localizedName = country is null
            ? _countryNames.TryGetValue(countryTag, out var fallbackName) ? fallbackName : null
            : ResolveCountryName(country);

        return string.IsNullOrWhiteSpace(localizedName)
            ? countryTag
            : $"{countryTag} · {localizedName}";
    }

    private string BuildScientistSourceText(string countryTag, ISet<string> factionMembers)
    {
        if (SelectedCountry is null)
        {
            return "Учёный из сейва";
        }

        if (string.Equals(countryTag, SelectedCountry.Tag, StringComparison.OrdinalIgnoreCase))
        {
            return "Своя страна";
        }

        return factionMembers.Contains(countryTag)
            ? "Союзник по фракции"
            : "Другая страна";
    }

    private string BuildAllianceAdvisorSourceText(string countryTag, ISet<string> factionMembers)
    {
        if (SelectedCountry is null)
        {
            return "Советник из сейва";
        }

        if (string.Equals(countryTag, SelectedCountry.Tag, StringComparison.OrdinalIgnoreCase))
        {
            return "Своя страна";
        }

        return factionMembers.Contains(countryTag)
            ? "Союзник по фракции"
            : "Другая страна";
    }

    private string ResolveCountryRenameLabel(string? countryTag)
    {
        if (string.IsNullOrWhiteSpace(countryTag))
        {
            return "Неизвестная страна";
        }

        if (CountryRenameLabelOverrides.TryGetValue(countryTag, out var overrideLabel))
        {
            return overrideLabel;
        }

        if (_countryNames.TryGetValue(countryTag, out var localized) && !string.IsNullOrWhiteSpace(localized))
        {
            return localized;
        }

        var loadedCountry = _saveGame?.Countries.FirstOrDefault(item => string.Equals(item.Tag, countryTag, StringComparison.OrdinalIgnoreCase));
        var resolvedName = loadedCountry is null ? null : ResolveCountryName(loadedCountry);
        return string.IsNullOrWhiteSpace(resolvedName) ? countryTag : resolvedName;
    }

    private void RefreshCountrySelections()
    {
        var operativeId = SelectedOperative?.Id;
        var scientistToken = SelectedScientist?.Token;
        var programId = SelectedResearchProgram?.Program.Id;

        Operatives.Clear();
        ActiveOperatives.Clear();
        RecruitableOperatives.Clear();
        Scientists.Clear();
        ActiveScientists.Clear();
        RecruitableScientists.Clear();
        ResearchPrograms.Clear();
        AllianceIntelligenceSlots.Clear();

        if (SelectedCountry is null)
        {
            SelectedOperative = null;
            SelectedScientist = null;
            SelectedResearchProgram = null;
            RaiseGlobalState();
            return;
        }

        foreach (var operative in SelectedCountry.Country.Operatives)
        {
            var item = new OperativeItemViewModel(
                operative,
                _portraitCatalogService.IsGenericPortraitKey,
                _portraitCatalogService.GetPreview,
                _traitIconCatalogService.GetIconForTrait,
                FormatCountryLabel);
            Operatives.Add(item);

            if (operative.Source == OperativeRosterSource.ActiveAgency)
            {
                ActiveOperatives.Add(item);
            }
            else
            {
                RecruitableOperatives.Add(item);
            }
        }

        foreach (var scientist in SelectedCountry.Country.Scientists.OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase))
        {
            var item = new ScientistItemViewModel(
                scientist,
                _portraitCatalogService.IsGenericPortraitKey,
                _portraitCatalogService.GetPreview,
                _traitIconCatalogService.GetIconForTrait);
            Scientists.Add(item);

            if (scientist.Source.HasFlag(ScientistRosterSource.ActiveRoster))
            {
                ActiveScientists.Add(item);
            }

            if (scientist.Source.HasFlag(ScientistRosterSource.RecruitmentPool))
            {
                RecruitableScientists.Add(item);
            }
        }

        for (var index = 0; index < SelectedCountry.Country.ResearchPrograms.Count; index++)
        {
            var program = SelectedCountry.Country.ResearchPrograms[index];
            var leadScientist = ResolveScientistReference(program.ScientistCharacterId);
            var supportScientists = program.SupportScientistCharacterIds
                .Select(id => ResolveScientistReference(id))
                .Where(item => item is not null)
                .Cast<ScientistReference>()
                .ToArray();
            ResearchPrograms.Add(new ResearchProgramItemViewModel(
                program,
                index + 1,
                leadScientist?.DisplayName,
                leadScientist is null ? null : ScientistRoleCatalog.Describe(leadScientist).BadgeText,
                supportScientists.Select(item => item.DisplayName).ToArray(),
                _portraitCatalogService.GetPreview(leadScientist?.PortraitKey)));
        }

        var factionMembers = _saveGame?.GetFactionMembers(SelectedCountry.Tag).ToHashSet(StringComparer.OrdinalIgnoreCase)
            ?? [];

        foreach (var slot in SelectedCountry.Country.AllianceIntelligenceSlots.OrderBy(item => item.SlotIndex))
        {
            var advisor = ResolveIntelligenceAdvisorReference(slot.CurrentAdvisorKey);
            AllianceIntelligenceSlots.Add(new AllianceIntelligenceSlotViewModel(
                slot.SlotIndex,
                slot.SlotName,
                slot.SummaryText,
                advisor?.DisplayName ?? "Не назначен",
                advisor?.AdvisorKey ?? slot.CurrentAdvisorKey ?? "advisor не указан",
                advisor is null ? "Без класса" : AdvisorTraitCatalog.GetPrimaryClassDisplayName(advisor),
                advisor is null ? "Выберите руководителя разведки." : FormatCountryLabel(advisor.CountryTag),
                advisor is null ? "Слот свободен" : BuildAllianceAdvisorSourceText(advisor.CountryTag, factionMembers),
                advisor is null ? false : factionMembers.Contains(advisor.CountryTag),
                slot.IsDirty,
                _portraitCatalogService.GetPreview(advisor?.PortraitKey)));
        }

        SelectedOperative = Operatives.FirstOrDefault(item => item.Id == operativeId)
            ?? ActiveOperatives.FirstOrDefault()
            ?? RecruitableOperatives.FirstOrDefault();
        SelectedScientist = Scientists.FirstOrDefault(item => item.Token == scientistToken)
            ?? ActiveScientists.FirstOrDefault()
            ?? RecruitableScientists.FirstOrDefault();
        SelectedResearchProgram = ResearchPrograms.FirstOrDefault(item => item.Program.Id == programId)
            ?? ResearchPrograms.FirstOrDefault();
        RaiseGlobalState();
    }

    private void RefreshResearchProgramSupportSlots()
    {
        ResearchProgramSupportSlots.Clear();

        if (SelectedResearchProgram is null)
        {
            return;
        }

        for (var slotIndex = 0; slotIndex < 3; slotIndex++)
        {
            var scientistId = SelectedResearchProgram.Program.GetSupportScientistId(slotIndex);
            var scientist = ResolveScientistReference(scientistId);
            ResearchProgramSupportSlots.Add(new ResearchProgramSupportSlotViewModel(
                slotIndex,
                $"Помощник {slotIndex + 1}",
                scientistId,
                scientist?.DisplayName ?? "Не назначен",
                scientist is null ? "Свободный слот" : ScientistRoleCatalog.Describe(scientist).BadgeText,
                scientist is null ? "Выберите учёного через поиск." : FormatCountryLabel(scientist.CountryTag),
                _portraitCatalogService.GetPreview(scientist?.PortraitKey)));
        }
    }

    private void RefreshOperativeTraits()
    {
        OperativeTraitOptions.Clear();

        if (SelectedOperative is null)
        {
            return;
        }

        foreach (var definition in TraitCatalogs.OperativeTraits)
        {
            OperativeTraitOptions.Add(new TraitToggleViewModel(
                definition,
                SelectedOperative.HasTrait(definition.Key),
                isChecked =>
                {
                    SelectedOperative.SetTrait(definition.Key, isChecked);
                    RaiseGlobalState();
                },
                _traitIconCatalogService.GetIconForTrait(definition.Key)));
        }
    }

    private void RefreshScientistTraits()
    {
        ScientistTraitOptions.Clear();

        if (SelectedScientist is null)
        {
            return;
        }

        foreach (var definition in TraitCatalogs.ScientistTraits)
        {
            ScientistTraitOptions.Add(new TraitToggleViewModel(
                definition,
                SelectedScientist.HasTrait(definition.Key),
                isChecked =>
                {
                    SelectedScientist.SetTrait(definition.Key, isChecked);
                    RaiseGlobalState();
                },
                _traitIconCatalogService.GetIconForTrait(definition.Key)));
        }
    }

    private void RefreshSelectedOperativeNameInput()
    {
        var nextValue = SelectedOperative?.NameForEditing ?? string.Empty;
        if (!string.Equals(_selectedOperativeNameInput, nextValue, StringComparison.Ordinal))
        {
            _selectedOperativeNameInput = nextValue;
            OnPropertyChanged(nameof(SelectedOperativeNameInput));
            OnPropertyChanged(nameof(CanApplyOperativeName));
        }
    }

    private void RefreshSelectedOperativeSkillInput()
    {
        var nextValue = SelectedOperative?.Skill.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        if (!string.Equals(_selectedOperativeSkillInput, nextValue, StringComparison.Ordinal))
        {
            _selectedOperativeSkillInput = nextValue;
            OnPropertyChanged(nameof(SelectedOperativeSkillInput));
            OnPropertyChanged(nameof(CanApplySelectedOperativeSkill));
        }
    }

    private void RefreshSelectedOperativeNationalitySelection()
    {
        CountryViewModel? next = null;

        if (SelectedOperative is not null)
        {
            next = SelectedOperative.CurrentNationalities
                .Select(tag => Countries.FirstOrDefault(country => string.Equals(country.Tag, tag, StringComparison.OrdinalIgnoreCase)))
                .FirstOrDefault(country => country is not null)
                ?? Countries.FirstOrDefault(country => string.Equals(country.Tag, SelectedCountry?.Tag, StringComparison.OrdinalIgnoreCase))
                ?? Countries.FirstOrDefault();
        }

        if (!ReferenceEquals(_selectedOperativeNationalityCountry, next))
        {
            _selectedOperativeNationalityCountry = next;
            OnPropertyChanged(nameof(SelectedOperativeNationalityCountry));
        }

        if (_selectedOperativeManualNationalityTag.Length > 0)
        {
            _selectedOperativeManualNationalityTag = string.Empty;
            OnPropertyChanged(nameof(SelectedOperativeManualNationalityTag));
            OnPropertyChanged(nameof(CanAddSelectedOperativeNationality));
            OnPropertyChanged(nameof(CanReplaceSelectedOperativeNationalities));
        }
    }

    private void RefreshSelectedScientistNameInput()
    {
        var nextValue = SelectedScientist?.NameForEditing ?? string.Empty;
        if (!string.Equals(_selectedScientistNameInput, nextValue, StringComparison.Ordinal))
        {
            _selectedScientistNameInput = nextValue;
            OnPropertyChanged(nameof(SelectedScientistNameInput));
            OnPropertyChanged(nameof(CanApplyScientistName));
        }
    }

    private static string NormalizeNameInput(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : string.Join(" ", value
                .Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));

    private static string NormalizeCountryTagInput(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var normalized = new string(value
            .Trim()
            .Trim('"')
            .ToUpperInvariant()
            .Where(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_')
            .ToArray());

        return normalized.Length > 8 ? normalized[..8] : normalized;
    }

    private static bool TryParseOperativeSkill(string? value, out int skill)
    {
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            skill = 0;
            return false;
        }

        skill = Math.Clamp(parsed, 1, 2);
        return true;
    }

    private string? ResolveSelectedOperativeNationalityTag()
    {
        var manualTag = NormalizeCountryTagInput(SelectedOperativeManualNationalityTag);
        if (!string.IsNullOrWhiteSpace(manualTag))
        {
            return manualTag;
        }

        return NormalizeCountryTagInput(SelectedOperativeNationalityCountry?.Tag);
    }

    private ObservableCollection<OperativeItemViewModel> ResolveSelectedOperativeList()
    {
        if (SelectedOperative?.Operative.Source == OperativeRosterSource.RecruitablePool)
        {
            return RecruitableOperatives;
        }

        return ActiveOperatives;
    }

    private void MoveSelectedOperative(int direction)
    {
        if (SelectedCountry is null || SelectedOperative is null)
        {
            return;
        }

        var list = ResolveSelectedOperativeList();
        var currentIndex = list.IndexOf(SelectedOperative);
        if (currentIndex < 0)
        {
            return;
        }

        var nextIndex = currentIndex + direction;
        if (nextIndex < 0 || nextIndex >= list.Count)
        {
            return;
        }

        var operativeId = SelectedOperative.Id;
        var source = SelectedOperative.Operative.Source;
        SelectedCountry.Country.MoveOperative(source, currentIndex, nextIndex);
        RefreshCountrySelections();
        SelectedOperative = Operatives.FirstOrDefault(item => item.Id == operativeId)
            ?? ActiveOperatives.FirstOrDefault()
            ?? RecruitableOperatives.FirstOrDefault();
        RaiseGlobalState();
    }

    private void MoveResearchProgram(int direction)
    {
        if (SelectedCountry is null || SelectedResearchProgram is null)
        {
            return;
        }

        var currentIndex = ResearchPrograms.IndexOf(SelectedResearchProgram);
        if (currentIndex < 0)
        {
            return;
        }

        var nextIndex = currentIndex + direction;
        if (nextIndex < 0 || nextIndex >= ResearchPrograms.Count)
        {
            return;
        }

        var programId = SelectedResearchProgram.Program.Id;
        SelectedCountry.Country.MoveResearchProgram(currentIndex, nextIndex);
        RefreshCountrySelections();
        SelectedResearchProgram = ResearchPrograms.FirstOrDefault(item => item.Program.Id == programId);
        RaiseGlobalState();
    }

    private void UpdateLoadProgress(Hoi4LoadProgress progress)
    {
        BusyProgressValue = Math.Clamp(progress.Percent, 0, 100);
        IsBusyProgressIndeterminate = progress.IsIndeterminate;
        BusyProgressText = progress.Message;
        StatusText = progress.Message;
    }

    private void RaiseGlobalState()
    {
        OnPropertyChanged(nameof(ShowBusyProgress));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(CanResetAllChanges));
        OnPropertyChanged(nameof(CanRenameSaveFiles));
        OnPropertyChanged(nameof(CanEditOperativeTraits));
        OnPropertyChanged(nameof(CanEditOperativeNationalities));
        OnPropertyChanged(nameof(CanEditOperativeSkill));
        OnPropertyChanged(nameof(CanEditScientistTraits));
        OnPropertyChanged(nameof(CanAddSelectedOperativeNationality));
        OnPropertyChanged(nameof(CanReplaceSelectedOperativeNationalities));
        OnPropertyChanged(nameof(CanApplySelectedOperativeSkill));
        OnPropertyChanged(nameof(CanApplyOperativeName));
        OnPropertyChanged(nameof(CanApplyScientistName));
        OnPropertyChanged(nameof(CanRussifyOperativeName));
        OnPropertyChanged(nameof(CanRussifyScientistName));
        OnPropertyChanged(nameof(CanApplyOperativePreset));
        OnPropertyChanged(nameof(CanApplyScientistPreset));
        OnPropertyChanged(nameof(CanOpenOperativePortraitGallery));
        OnPropertyChanged(nameof(CanOpenScientistPortraitGallery));
        OnPropertyChanged(nameof(CanResetSelectedOperative));
        OnPropertyChanged(nameof(CanResetOperativeOrder));
        OnPropertyChanged(nameof(CanMoveOperativeUp));
        OnPropertyChanged(nameof(CanMoveOperativeDown));
        OnPropertyChanged(nameof(CanResetSelectedScientist));
        OnPropertyChanged(nameof(CanResetSelectedResearchProgram));
        OnPropertyChanged(nameof(CanResetResearchPrograms));
        OnPropertyChanged(nameof(CanMoveResearchProgramUp));
        OnPropertyChanged(nameof(CanMoveResearchProgramDown));
        OnPropertyChanged(nameof(DirtyEntityCount));
        OnPropertyChanged(nameof(DirtyOperativeOrderCountryCount));
        OnPropertyChanged(nameof(DirtyProgramCountryCount));
        OnPropertyChanged(nameof(DirtyAllianceIntelligenceSlotCount));
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(DirtySummary));
        OnPropertyChanged(nameof(SaveButtonText));
        OnPropertyChanged(nameof(SelectedCountryDisplayName));
        OnPropertyChanged(nameof(OperativeCountSummary));
        OnPropertyChanged(nameof(ScientistCountSummary));
        OnPropertyChanged(nameof(ResearchProgramCountSummary));
        OnPropertyChanged(nameof(AllianceIntelligenceCountSummary));
        OnPropertyChanged(nameof(SaveRenamePatternExample));
        OnPropertyChanged(nameof(ActiveOperativesTabTitle));
        OnPropertyChanged(nameof(RecruitableOperativesTabTitle));
        OnPropertyChanged(nameof(ActiveScientistsTabTitle));
        OnPropertyChanged(nameof(RecruitableScientistsTabTitle));
        OnPropertyChanged(nameof(SelectedOperativeTitle));
        OnPropertyChanged(nameof(SelectedScientistTitle));
        OnPropertyChanged(nameof(SelectedOperativeNameHelp));
        OnPropertyChanged(nameof(SelectedOperativeNationalityHelp));
        OnPropertyChanged(nameof(SelectedOperativeNationalityItems));
        OnPropertyChanged(nameof(SelectedScientistNameHelp));
        OnPropertyChanged(nameof(SelectedOperativePresetDescription));
        OnPropertyChanged(nameof(SelectedScientistPresetDescription));
        OnPropertyChanged(nameof(SelectedResearchProgramTitle));
        OnPropertyChanged(nameof(SelectedOperativeDetails));
        OnPropertyChanged(nameof(SelectedScientistDetails));
        OnPropertyChanged(nameof(SelectedScientistRoleBadge));
        OnPropertyChanged(nameof(SelectedScientistRoleIcon));
        OnPropertyChanged(nameof(SelectedScientistBonusSummary));
        OnPropertyChanged(nameof(SelectedResearchProgramDetails));
        OnPropertyChanged(nameof(SelectedResearchProgramLeadScientistText));
        OnPropertyChanged(nameof(SelectedResearchProgramLeadScientistPreview));
        OnPropertyChanged(nameof(SelectedResearchProgramSupportSummary));
        OnPropertyChanged(nameof(SelectedOperativeRawName));
        OnPropertyChanged(nameof(SelectedScientistRawName));
        OnPropertyChanged(nameof(SelectedResearchProgramRawName));
        OnPropertyChanged(nameof(SelectedOperativePortraitKey));
        OnPropertyChanged(nameof(SelectedScientistPortraitKey));
        OnPropertyChanged(nameof(SelectedOperativePortraitBadge));
        OnPropertyChanged(nameof(SelectedScientistPortraitBadge));
        OnPropertyChanged(nameof(SelectedOperativePortraitHelp));
        OnPropertyChanged(nameof(SelectedScientistPortraitHelp));
        OnPropertyChanged(nameof(SelectedOperativePortraitKeyValue));
        OnPropertyChanged(nameof(SelectedScientistPortraitKeyValue));
        OnPropertyChanged(nameof(SelectedOperativePortraitPreview));
        OnPropertyChanged(nameof(SelectedScientistPortraitPreview));
    }
}

internal sealed class CountryViewModel(CountrySave country, string? localizedName)
{
    public CountrySave Country { get; } = country;

    public string? LocalizedName { get; } = localizedName;

    public string Tag => Country.Tag;

    public string DisplayName =>
        string.IsNullOrWhiteSpace(LocalizedName)
            ? Country.Tag
            : $"{Country.Tag} · {LocalizedName}";

    public string Summary =>
        $"Опер.: {Country.Operatives.Count} · Учён.: {Country.Scientists.Count} · Компл.: {Country.ResearchPrograms.Count}";

    public override string ToString() => DisplayName;
}

internal abstract class TraitEditorItemViewModel : ObservableObject
{
    private readonly IReadOnlyList<TraitDefinition> _catalog;
    private readonly Func<string?, bool> _isGenericPortrait;
    private readonly Func<string?, ImageSource?> _getPortraitPreview;
    private readonly Func<string?, ImageSource?> _getTraitIcon;

    protected TraitEditorItemViewModel(
        TraitEditableEntity entity,
        IReadOnlyList<TraitDefinition> catalog,
        Func<string?, bool> isGenericPortrait,
        Func<string?, ImageSource?> getPortraitPreview,
        Func<string?, ImageSource?> getTraitIcon)
    {
        Entity = entity;
        _catalog = catalog;
        _isGenericPortrait = isGenericPortrait;
        _getPortraitPreview = getPortraitPreview;
        _getTraitIcon = getTraitIcon;
    }

    protected TraitEditableEntity Entity { get; }

    public bool IsDirty => Entity.IsDirty;

    public bool IsNameDirty => Entity.IsNameDirty;

    public bool CanEditName => Entity.CanEditName;

    public string RawName => Entity.CurrentRawName;

    public string OriginalRawName => Entity.OriginalName;

    public string NameForEditing =>
        Entity.IsNameDirty || !SaveNameFormatter.LooksLikeSaveToken(Entity.CurrentRawName)
            ? Entity.CurrentRawName
            : SaveNameFormatter.ToDisplayName(Entity.CurrentRawName);

    public string? CurrentPortraitKey => Entity.CurrentPortraitKey;

    public ImageSource? PortraitPreview => _getPortraitPreview(Entity.CurrentPortraitKey);

    public bool IsUniquePortrait =>
        !string.IsNullOrWhiteSpace(Entity.OriginalPortraitKey) &&
        !_isGenericPortrait(Entity.OriginalPortraitKey);

    public bool CanChooseGenericPortrait => Entity.CanEditPortrait && !IsUniquePortrait;

    public string DirtyBadge => IsDirty ? "Есть правки" : "Без правок";

    public string TraitSummary =>
        FormatTraitSummary(GetOrderedTraitNames(), " · ");

    protected IReadOnlyList<string> GetOrderedTraitNames() =>
        Entity.CurrentTraits
            .Select(key => _catalog.FirstOrDefault(item => item.Key == key)?.DisplayName ?? key)
            .ToArray();

    protected static string FormatTraitSummary(IReadOnlyList<string> traitNames, string separator) =>
        traitNames.Count == 0
            ? "Черты не выбраны"
            : string.Join(separator, traitNames);

    public IReadOnlyList<TraitBadgeViewModel> TraitBadges =>
        Entity.CurrentTraits
            .Select((key, index) =>
            {
                var definition = _catalog.FirstOrDefault(item => item.Key == key);
                var displayName = definition?.DisplayName ?? key;
                return new TraitBadgeViewModel(displayName, key, _getTraitIcon(key), index, Entity.CurrentTraits.Count);
            })
            .ToArray();

    public bool HasTrait(string key) => Entity.HasTrait(key);

    public void SetTrait(string key, bool value)
    {
        Entity.SetTrait(key, value);
        RaiseEditorState();
    }

    public void SetTraits(IEnumerable<string> keys)
    {
        Entity.SetTraits(keys);
        RaiseEditorState();
    }

    public void MoveTrait(string key, int direction)
    {
        Entity.MoveTrait(key, direction);
        RaiseEditorState();
    }

    public void SetPortraitKey(string? portraitKey)
    {
        Entity.SetPortraitKey(portraitKey);
        RaiseEditorState();
    }

    public void SetRawName(string rawName)
    {
        Entity.SetRawName(rawName);
        RaiseEditorState();
    }

    public void ResetChanges()
    {
        Entity.ResetChanges();
        RaiseEditorState();
    }

    protected void RaiseEditorState()
    {
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(IsNameDirty));
        OnPropertyChanged(nameof(CanEditName));
        OnPropertyChanged(nameof(RawName));
        OnPropertyChanged(nameof(OriginalRawName));
        OnPropertyChanged(nameof(NameForEditing));
        OnPropertyChanged(nameof(CurrentPortraitKey));
        OnPropertyChanged(nameof(PortraitPreview));
        OnPropertyChanged(nameof(IsUniquePortrait));
        OnPropertyChanged(nameof(CanChooseGenericPortrait));
        OnPropertyChanged(nameof(DirtyBadge));
        OnPropertyChanged(nameof(TraitSummary));
        OnPropertyChanged(string.Empty);
    }
}

internal sealed class OperativeItemViewModel : TraitEditorItemViewModel
{
    private readonly Func<string, string> _formatCountryLabel;

    public OperativeItemViewModel(
        OperativeSave operative,
        Func<string?, bool> isGenericPortrait,
        Func<string?, ImageSource?> getPortraitPreview,
        Func<string?, ImageSource?> getTraitIcon,
        Func<string, string> formatCountryLabel)
        : base(operative, TraitCatalogs.OperativeTraits, isGenericPortrait, getPortraitPreview, getTraitIcon)
    {
        Operative = operative;
        _formatCountryLabel = formatCountryLabel;
    }

    public OperativeSave Operative { get; }

    public int Id => Operative.Id;

    public string DisplayName => Operative.DisplayName;

    public string SkillText => $"Навык {Operative.Skill}";

    public int Skill => Operative.Skill;

    public int OriginalSkill => Operative.OriginalSkill;

    public bool CanEditSkill => Operative.CanEditSkill;

    public string SourceText => Operative.Source == OperativeRosterSource.RecruitablePool ? "Вербуемый агент" : "Активный агент";

    public IReadOnlyList<string> CurrentNationalities => Operative.CurrentNationalities;

    public IReadOnlyList<NationalityItemViewModel> NationalityItems =>
        Operative.CurrentNationalities
            .Select(tag => new NationalityItemViewModel(tag, _formatCountryLabel(tag)))
            .ToArray();

    public bool CanEditNationalities => Operative.CanEditNationalities;

    public bool HasNationality(string? tag) => Operative.HasNationality(tag);

    public void SetSkill(int skill)
    {
        Operative.SetSkill(skill);
        RaiseEditorState();
    }

    public void AddNationality(string? tag)
    {
        Operative.AddNationality(tag);
        RaiseEditorState();
    }

    public void RemoveNationality(string? tag)
    {
        Operative.RemoveNationality(tag);
        RaiseEditorState();
    }

    public void SetNationalities(IEnumerable<string> tags)
    {
        Operative.SetNationalities(tags);
        RaiseEditorState();
    }

    public string StateText =>
        Operative.Source == OperativeRosterSource.RecruitablePool
            ? "Доступен для найма"
            : Operative.State switch
            {
                "available" => "Свободен",
                "captured" => "В плену",
                "on_operation" => "На операции",
                "on_mission" => "На задании",
                "" => "Состояние неизвестно",
                _ => Operative.State.Replace('_', ' ')
        };
}

public sealed class NationalityItemViewModel(string tag, string displayName)
{
    public string Tag { get; } = tag;

    public string DisplayName { get; } = displayName;
}

internal sealed class ScientistItemViewModel : TraitEditorItemViewModel
{
    private readonly Func<string?, ImageSource?> _getTraitIcon;

    public ScientistItemViewModel(
        ScientistSave scientist,
        Func<string?, bool> isGenericPortrait,
        Func<string?, ImageSource?> getPortraitPreview,
        Func<string?, ImageSource?> getTraitIcon)
        : base(scientist, TraitCatalogs.ScientistTraits, isGenericPortrait, getPortraitPreview, getTraitIcon)
    {
        Scientist = scientist;
        _getTraitIcon = getTraitIcon;
    }

    public ScientistSave Scientist { get; }

    public int CharacterId => Scientist.CharacterId;

    public string DisplayName => Scientist.DisplayName;

    public string Token => Scientist.Token;

    public string RoleBadge => ScientistRoleCatalog.Describe(Scientist).BadgeText;

    public ImageSource? RoleIcon => _getTraitIcon(ScientistRoleCatalog.Describe(Scientist).IconTraitKey);

    public string SourceText =>
        Scientist.Source switch
        {
            ScientistRosterSource.ActiveRoster | ScientistRosterSource.RecruitmentPool => "Активен и есть в пуле найма",
            ScientistRosterSource.ActiveRoster => "Активный учёный",
            ScientistRosterSource.RecruitmentPool => "Пул найма",
            _ => "Источник не определён"
        };

    public string AssignmentText =>
        Scientist.Assignments.Count == 0
            ? "Без назначений"
            : $"Назначений: {Scientist.Assignments.Count}";

    public string StateText
    {
        get
        {
            var parts = new List<string> { Scientist.IsAssigned ? "Назначен" : "Не назначен" };
            if (Scientist.IsInjured)
            {
                parts.Add("Ранен");
            }

            if (Scientist.Specializations.Count > 0)
            {
                var best = Scientist.Specializations
                    .OrderByDescending(item => item.Value)
                    .ThenBy(item => item.Key, StringComparer.Ordinal)
                    .First();
                parts.Add($"Лучшее направление: {FormatSpecialization(best.Key)} {best.Value.ToString(CultureInfo.InvariantCulture)}");
            }

            return string.Join(Environment.NewLine, parts);
        }
    }

    public string CompactTraitSummary
    {
        get
        {
            var traitNames = GetOrderedTraitNames();
            if (traitNames.Count == 0)
            {
                return "Черты не выбраны";
            }

            return string.Join(
                Environment.NewLine,
                traitNames
                    .Chunk(2)
                    .Select(chunk => string.Join(" · ", chunk)));
        }
    }

    private static string FormatSpecialization(string key) =>
        key.StartsWith("specialization_", StringComparison.Ordinal)
            ? key["specialization_".Length..].Replace('_', ' ')
            : key.Replace('_', ' ');
}

internal sealed class ResearchProgramItemViewModel
{
    public ResearchProgramItemViewModel(
        ResearchProgramSave program,
        int orderIndex,
        string? leadScientistName,
        string? leadScientistRoleBadge,
        IReadOnlyList<string> supportScientistNames,
        ImageSource? leadScientistPortraitPreview)
    {
        Program = program;
        OrderIndex = orderIndex;
        LeadScientistName = leadScientistName;
        LeadScientistRoleBadge = leadScientistRoleBadge;
        SupportScientistNames = supportScientistNames;
        LeadScientistPortraitPreview = leadScientistPortraitPreview;
    }

    public ResearchProgramSave Program { get; }

    public int OrderIndex { get; }

    public string? LeadScientistName { get; }

    public string? LeadScientistRoleBadge { get; }

    public IReadOnlyList<string> SupportScientistNames { get; }

    public ImageSource? LeadScientistPortraitPreview { get; }

    public string DisplayName => $"{OrderIndex}. {Program.BuildingDisplayName}";

    public string BuildingText => Program.BuildingDisplayName;

    public string ProjectText => string.IsNullOrWhiteSpace(Program.ProjectKey) ? "Проект не назначен" : Program.ProjectKey;

    public string LeadScientistText =>
        string.IsNullOrWhiteSpace(LeadScientistName)
            ? "Главный учёный не назначен"
            : string.IsNullOrWhiteSpace(LeadScientistRoleBadge)
                ? $"Главный учёный: {LeadScientistName}"
                : $"Главный учёный: {LeadScientistName} · {LeadScientistRoleBadge}";

    public string SupportScientistsText =>
        SupportScientistNames.Count == 0
            ? "Помощники не назначены"
            : $"Помощники: {string.Join(", ", SupportScientistNames)}";

    public string Summary => $"{ProjectText} · провинция {Program.ProvinceId}";
}

internal sealed class TraitPresetItemViewModel
{
    public TraitPresetItemViewModel(TraitPresetDefinition preset)
    {
        Name = preset.Name;
        Description = preset.Description;
        Summary = preset.Summary;
        TraitKeys = preset.TraitKeys.ToArray();
    }

    public string Name { get; }

    public string Description { get; }

    public string Summary { get; }

    public IReadOnlyList<string> TraitKeys { get; }

    public override string ToString() => Name;
}

internal sealed class TraitToggleViewModel : ObservableObject
{
    private readonly Action<bool> _onChanged;
    private bool _isChecked;

    public TraitToggleViewModel(TraitDefinition definition, bool isChecked, Action<bool> onChanged, ImageSource? iconPreview)
    {
        Definition = definition;
        _isChecked = isChecked;
        _onChanged = onChanged;
        IconPreview = iconPreview;
    }

    public TraitDefinition Definition { get; }

    public string Key => Definition.Key;

    public string DisplayName => Definition.DisplayName;

    public string Description => Definition.Description;

    public ImageSource? IconPreview { get; }

    public bool IsChecked
    {
        get => _isChecked;
        set
        {
            if (!SetProperty(ref _isChecked, value))
            {
                return;
            }

            _onChanged(value);
        }
    }
}

public sealed class TraitBadgeViewModel
{
    internal TraitBadgeViewModel(string displayName, string key, ImageSource? iconPreview, int index, int totalCount)
    {
        DisplayName = displayName;
        Key = key;
        IconPreview = iconPreview;
        CanMoveLeft = index > 0;
        CanMoveRight = index < totalCount - 1;
    }

    public string DisplayName { get; }

    public string Key { get; }

    public ImageSource? IconPreview { get; }

    public bool CanMoveLeft { get; }

    public bool CanMoveRight { get; }

    public string FallbackText =>
        DisplayName.Length switch
        {
            0 => "?",
            1 => DisplayName.ToUpperInvariant(),
            _ => DisplayName[..2].ToUpperInvariant()
        };
}

public sealed class PortraitGalleryItemViewModel
{
    internal PortraitGalleryItemViewModel(PortraitOption option, ImageSource? preview)
    {
        Key = option.Key;
        DisplayName = option.DisplayName;
        RegionKey = option.RegionKey;
        RegionDisplayName = option.RegionDisplayName;
        GenderKey = option.GenderKey;
        GenderDisplayName = option.GenderDisplayName;
        Preview = preview;
    }

    public string Key { get; }

    public string DisplayName { get; }

    public string? RegionKey { get; }

    public string RegionDisplayName { get; }

    public string? GenderKey { get; }

    public string GenderDisplayName { get; }

    public ImageSource? Preview { get; }
}

public sealed class ResearchProgramSupportSlotViewModel
{
    internal ResearchProgramSupportSlotViewModel(
        int slotIndex,
        string slotTitle,
        int? scientistId,
        string scientistName,
        string scientistRoleBadge,
        string countryText,
        ImageSource? portraitPreview)
    {
        SlotIndex = slotIndex;
        SlotTitle = slotTitle;
        ScientistId = scientistId;
        ScientistName = scientistName;
        ScientistRoleBadge = scientistRoleBadge;
        CountryText = countryText;
        PortraitPreview = portraitPreview;
    }

    public int SlotIndex { get; }

    public string SlotTitle { get; }

    public int? ScientistId { get; }

    public string ScientistName { get; }

    public string ScientistRoleBadge { get; }

    public string CountryText { get; }

    public bool CanClear => ScientistId is not null;

    public ImageSource? PortraitPreview { get; }
}

public sealed class AllianceIntelligenceSlotViewModel
{
    internal AllianceIntelligenceSlotViewModel(
        int slotIndex,
        string slotName,
        string summaryText,
        string advisorName,
        string advisorKey,
        string classText,
        string countryText,
        string sourceText,
        bool isFactionMember,
        bool isDirty,
        ImageSource? portraitPreview)
    {
        SlotIndex = slotIndex;
        SlotName = slotName;
        SummaryText = summaryText;
        AdvisorName = advisorName;
        AdvisorKey = advisorKey;
        ClassText = classText;
        CountryText = countryText;
        SourceText = sourceText;
        IsFactionMember = isFactionMember;
        IsDirty = isDirty;
        PortraitPreview = portraitPreview;
    }

    public int SlotIndex { get; }

    public string SlotTitle => $"Слот {SlotIndex + 1}";

    public string SlotName { get; }

    public string SummaryText { get; }

    public string AdvisorName { get; }

    public string AdvisorKey { get; }

    public string ClassText { get; }

    public string CountryText { get; }

    public string SourceText { get; }

    public bool IsFactionMember { get; }

    public bool IsDirty { get; }

    public bool CanClear => !string.Equals(AdvisorName, "Не назначен", StringComparison.Ordinal);

    public ImageSource? PortraitPreview { get; }
}

public sealed class ScientistPickerItemViewModel
{
    internal ScientistPickerItemViewModel(
        int characterId,
        string displayName,
        string token,
        string countryText,
        string sourceText,
        string roleBadge,
        bool isFactionMember,
        ImageSource? portraitPreview)
    {
        CharacterId = characterId;
        DisplayName = displayName;
        Token = token;
        CountryText = countryText;
        SourceText = sourceText;
        RoleBadge = roleBadge;
        IsFactionMember = isFactionMember;
        PortraitPreview = portraitPreview;
    }

    public int CharacterId { get; }

    public string DisplayName { get; }

    public string Token { get; }

    public string CountryText { get; }

    public string SourceText { get; }

    public string RoleBadge { get; }

    public bool IsFactionMember { get; }

    public ImageSource? PortraitPreview { get; }
}

public sealed class IntelligenceAdvisorPickerItemViewModel
{
    internal IntelligenceAdvisorPickerItemViewModel(
        string advisorKey,
        string displayName,
        string token,
        string rawKey,
        string primaryClassDisplayName,
        IReadOnlyList<string> classDisplayNames,
        string countryText,
        string sourceText,
        bool isFactionMember,
        ImageSource? portraitPreview)
    {
        AdvisorKey = advisorKey;
        DisplayName = displayName;
        Token = token;
        RawKey = rawKey;
        PrimaryClassDisplayName = primaryClassDisplayName;
        ClassDisplayNames = classDisplayNames;
        CountryText = countryText;
        SourceText = sourceText;
        IsFactionMember = isFactionMember;
        PortraitPreview = portraitPreview;
    }

    public string AdvisorKey { get; }

    public string DisplayName { get; }

    public string Token { get; }

    public string RawKey { get; }

    public string PrimaryClassDisplayName { get; }

    public IReadOnlyList<string> ClassDisplayNames { get; }

    public string ClassSummary => string.Join(" · ", ClassDisplayNames);

    public string CountryText { get; }

    public string SourceText { get; }

    public bool IsFactionMember { get; }

    public ImageSource? PortraitPreview { get; }
}
