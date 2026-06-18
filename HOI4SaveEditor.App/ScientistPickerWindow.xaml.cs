using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;

namespace HOI4SaveEditor.App;

public partial class ScientistPickerWindow : Window
{
    private readonly ICollectionView _scientistsView;

    public ScientistPickerWindow(
        string headerText,
        IEnumerable<ScientistPickerItemViewModel> items,
        int? selectedScientistId,
        bool onlyFactionMembers)
    {
        InitializeComponent();
        HeaderText = headerText;
        ScientistItems = new ObservableCollection<ScientistPickerItemViewModel>(items);
        OnlyFactionMembers = onlyFactionMembers;
        _scientistsView = CollectionViewSource.GetDefaultView(ScientistItems);
        _scientistsView.Filter = FilterScientist;
        SelectedScientist = ScientistItems.FirstOrDefault(item => item.CharacterId == selectedScientistId)
            ?? ScientistItems.FirstOrDefault();
        DataContext = this;
    }

    public string HeaderText { get; }

    public ObservableCollection<ScientistPickerItemViewModel> ScientistItems { get; }

    public ScientistPickerItemViewModel? SelectedScientist { get; set; }

    public bool OnlyFactionMembers { get; set; }

    public int? SelectedScientistId => SelectedScientist?.CharacterId;

    private bool FilterScientist(object item)
    {
        if (item is not ScientistPickerItemViewModel scientist)
        {
            return false;
        }

        if (OnlyFactionMembers && !scientist.IsFactionMember)
        {
            return false;
        }

        var query = SearchTextBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        return scientist.DisplayName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
               scientist.Token.Contains(query, StringComparison.OrdinalIgnoreCase) ||
               scientist.CountryText.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
               scientist.RoleBadge.Contains(query, StringComparison.CurrentCultureIgnoreCase);
    }

    private void SearchTextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => _scientistsView.Refresh();

    private void OnlyFactionChanged(object sender, RoutedEventArgs e) => _scientistsView.Refresh();

    private void ScientistsListDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (SelectedScientist is null)
        {
            return;
        }

        DialogResult = true;
    }

    private void ConfirmClick(object sender, RoutedEventArgs e)
    {
        if (SelectedScientist is null)
        {
            MessageBox.Show(this, "Сначала выберите учёного.", "Учёный не выбран", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        DialogResult = true;
    }

    private void CancelClick(object sender, RoutedEventArgs e) => DialogResult = false;
}
