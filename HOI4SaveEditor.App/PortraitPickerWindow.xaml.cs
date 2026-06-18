using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;

namespace HOI4SaveEditor.App;

public partial class PortraitPickerWindow : Window
{
    private readonly ICollectionView _portraitsView;

    public PortraitPickerWindow(string headerText, IEnumerable<PortraitGalleryItemViewModel> items, string? selectedPortraitKey)
    {
        InitializeComponent();
        HeaderText = headerText;
        PortraitItems = new ObservableCollection<PortraitGalleryItemViewModel>(items);
        RegionOptions = new ObservableCollection<PortraitRegionFilterOption>(BuildRegionOptions(PortraitItems));
        GenderOptions = new ObservableCollection<PortraitGenderFilterOption>(BuildGenderOptions(PortraitItems));
        _portraitsView = CollectionViewSource.GetDefaultView(PortraitItems);
        _portraitsView.Filter = FilterPortrait;
        SelectedPortrait = PortraitItems.FirstOrDefault(item => string.Equals(item.Key, selectedPortraitKey, StringComparison.OrdinalIgnoreCase));
        DataContext = this;
        RegionComboBox.SelectedItem = RegionOptions.FirstOrDefault(item => string.Equals(item.Key, SelectedPortrait?.RegionKey, StringComparison.OrdinalIgnoreCase))
            ?? RegionOptions.FirstOrDefault();
        GenderComboBox.SelectedItem = GenderOptions.FirstOrDefault(item => string.Equals(item.Key, SelectedPortrait?.GenderKey, StringComparison.OrdinalIgnoreCase))
            ?? GenderOptions.FirstOrDefault();
    }

    public string HeaderText { get; }

    public ObservableCollection<PortraitGalleryItemViewModel> PortraitItems { get; }

    public ObservableCollection<PortraitRegionFilterOption> RegionOptions { get; }

    public ObservableCollection<PortraitGenderFilterOption> GenderOptions { get; }

    public PortraitGalleryItemViewModel? SelectedPortrait { get; set; }

    public string? SelectedPortraitKey => SelectedPortrait?.Key;

    private bool FilterPortrait(object item)
    {
        if (item is not PortraitGalleryItemViewModel portrait)
        {
            return false;
        }

        var query = SearchTextBox.Text?.Trim();
        var selectedRegion = (RegionComboBox.SelectedItem as PortraitRegionFilterOption)?.Key;
        var selectedGender = (GenderComboBox.SelectedItem as PortraitGenderFilterOption)?.Key;
        var regionMatches = string.IsNullOrWhiteSpace(selectedRegion) ||
                            string.Equals(selectedRegion, portrait.RegionKey, StringComparison.OrdinalIgnoreCase);
        var genderMatches = string.IsNullOrWhiteSpace(selectedGender) ||
                            string.Equals(selectedGender, portrait.GenderKey, StringComparison.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(query))
        {
            return regionMatches && genderMatches;
        }

        return regionMatches &&
               genderMatches &&
               (portrait.DisplayName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                portrait.Key.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                portrait.RegionDisplayName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                portrait.GenderDisplayName.Contains(query, StringComparison.CurrentCultureIgnoreCase));
    }

    private void SearchTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => _portraitsView.Refresh();

    private void RegionSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => _portraitsView.Refresh();

    private void GenderSelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => _portraitsView.Refresh();

    private void PortraitsListDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (SelectedPortrait is null)
        {
            return;
        }

        DialogResult = true;
    }

    private void ConfirmClick(object sender, RoutedEventArgs e)
    {
        if (SelectedPortrait is null)
        {
            MessageBox.Show(this, "Сначала выберите портрет.", "Портрет не выбран", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        DialogResult = true;
    }

    private void CancelClick(object sender, RoutedEventArgs e) => DialogResult = false;

    private static IReadOnlyList<PortraitRegionFilterOption> BuildRegionOptions(IEnumerable<PortraitGalleryItemViewModel> items)
    {
        var options = items
            .Where(item => !string.IsNullOrWhiteSpace(item.RegionKey))
            .GroupBy(item => item.RegionKey, StringComparer.OrdinalIgnoreCase)
            .Select(group => new PortraitRegionFilterOption(group.Key!, group.First().RegionDisplayName))
            .OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        options.Insert(0, new PortraitRegionFilterOption(string.Empty, "Все регионы"));
        return options;
    }

    private static IReadOnlyList<PortraitGenderFilterOption> BuildGenderOptions(IEnumerable<PortraitGalleryItemViewModel> items)
    {
        var options = items
            .Where(item => !string.IsNullOrWhiteSpace(item.GenderKey))
            .GroupBy(item => item.GenderKey, StringComparer.OrdinalIgnoreCase)
            .Select(group => new PortraitGenderFilterOption(group.Key!, group.First().GenderDisplayName))
            .OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        options.Insert(0, new PortraitGenderFilterOption(string.Empty, "Любой пол"));
        return options;
    }
}

public sealed record PortraitRegionFilterOption(string Key, string DisplayName);

public sealed record PortraitGenderFilterOption(string Key, string DisplayName);
