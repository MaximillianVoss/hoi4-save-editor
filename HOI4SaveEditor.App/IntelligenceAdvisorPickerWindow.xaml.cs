using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;

namespace HOI4SaveEditor.App;

public partial class IntelligenceAdvisorPickerWindow : Window
{
    private readonly ICollectionView _advisorsView;

    public IntelligenceAdvisorPickerWindow(
        string headerText,
        IEnumerable<IntelligenceAdvisorPickerItemViewModel> items,
        string? selectedAdvisorKey,
        bool onlyFactionMembers)
    {
        InitializeComponent();
        HeaderText = headerText;
        AdvisorItems = new ObservableCollection<IntelligenceAdvisorPickerItemViewModel>(items);
        ClassOptions = new ObservableCollection<string>(
            ["Все классы", .. AdvisorItems
                .SelectMany(item => item.ClassDisplayNames)
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(item => item, StringComparer.CurrentCultureIgnoreCase)]);
        SelectedClass = "Все классы";
        OnlyFactionMembers = onlyFactionMembers;
        _advisorsView = CollectionViewSource.GetDefaultView(AdvisorItems);
        _advisorsView.Filter = FilterAdvisor;
        SelectedAdvisor = AdvisorItems.FirstOrDefault(item =>
                              string.Equals(item.AdvisorKey, selectedAdvisorKey, StringComparison.OrdinalIgnoreCase))
            ?? AdvisorItems.FirstOrDefault();
        DataContext = this;
    }

    public string HeaderText { get; }

    public ObservableCollection<IntelligenceAdvisorPickerItemViewModel> AdvisorItems { get; }

    public ObservableCollection<string> ClassOptions { get; }

    public IntelligenceAdvisorPickerItemViewModel? SelectedAdvisor { get; set; }

    public string SelectedClass { get; set; }

    public bool OnlyFactionMembers { get; set; }

    public string? SelectedAdvisorKey => SelectedAdvisor?.AdvisorKey;

    private bool FilterAdvisor(object item)
    {
        if (item is not IntelligenceAdvisorPickerItemViewModel advisor)
        {
            return false;
        }

        if (OnlyFactionMembers && !advisor.IsFactionMember)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(SelectedClass) &&
            !string.Equals(SelectedClass, "Все классы", StringComparison.CurrentCultureIgnoreCase) &&
            !advisor.ClassDisplayNames.Any(className => string.Equals(className, SelectedClass, StringComparison.CurrentCultureIgnoreCase)))
        {
            return false;
        }

        var query = SearchTextBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        return advisor.DisplayName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
               advisor.Token.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               advisor.AdvisorKey.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               advisor.CountryText.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
               advisor.ClassSummary.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    private void SearchTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => _advisorsView.Refresh();

    private void ClassFilterChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => _advisorsView.Refresh();

    private void OnlyFactionChanged(object sender, RoutedEventArgs e) => _advisorsView.Refresh();

    private void AdvisorsListDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (SelectedAdvisor is null)
        {
            return;
        }

        DialogResult = true;
    }

    private void ConfirmClick(object sender, RoutedEventArgs e)
    {
        if (SelectedAdvisor is null)
        {
            MessageBox.Show(this, "Сначала выберите советника.", "Советник не выбран", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        DialogResult = true;
    }

    private void CancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}
