using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace HOI4SaveEditor.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel = new();
    private Point _operativeDragStartPoint;
    private OperativeItemViewModel? _draggedOperative;
    private Point _researchProgramDragStartPoint;
    private ResearchProgramItemViewModel? _draggedResearchProgram;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;
    }

    private async void OpenSaveClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            CheckFileExists = true,
            Filter = "HOI4 Save (*.hoi4)|*.hoi4|All files (*.*)|*.*",
            InitialDirectory = Directory.Exists(_viewModel.DefaultSaveDirectory) ? _viewModel.DefaultSaveDirectory : null,
            Title = "Открыть сейв Hearts of Iron IV"
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            await _viewModel.LoadSaveAsync(dialog.FileName);
        }
        catch (Exception exception)
        {
            AppLogger.Error(exception, "Open save failed", ("Path", dialog.FileName));
            ShowOperationError("Ошибка чтения сейва", exception);
        }
    }

    private async void SaveAsClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_viewModel.SavePath))
        {
            return;
        }

        var dialog = new SaveFileDialog
        {
            AddExtension = true,
            DefaultExt = ".hoi4",
            FileName = _viewModel.SuggestedSaveFileName,
            Filter = "HOI4 Save (*.hoi4)|*.hoi4|All files (*.*)|*.*",
            InitialDirectory = Path.GetDirectoryName(_viewModel.SavePath)
        };

        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        if (string.Equals(dialog.FileName, _viewModel.SavePath, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(
                this,
                "Исходный сейв перезаписывать нельзя. Выберите новое имя файла.",
                "Новый файл обязателен",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        try
        {
            await _viewModel.SaveAsync(dialog.FileName);
        }
        catch (Exception exception)
        {
            AppLogger.Error(exception, "Save failed", ("Path", dialog.FileName));
            ShowOperationError("Ошибка сохранения", exception);
        }
    }

    private void ChooseSaveRenameDirectoryClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            InitialDirectory = Directory.Exists(_viewModel.SaveRenameDirectory)
                ? _viewModel.SaveRenameDirectory
                : Directory.Exists(_viewModel.DefaultSaveDirectory)
                    ? _viewModel.DefaultSaveDirectory
                    : null,
            Title = "Выбрать папку с сейвами Hearts of Iron IV"
        };

        if (dialog.ShowDialog(this) == true)
        {
            _viewModel.SaveRenameDirectory = dialog.FolderName;
        }
    }

    private async void RenameSaveFilesClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.RenameSaveFilesInDirectoryAsync();
        }
        catch (Exception exception)
        {
            AppLogger.Error(exception, "Batch rename failed", ("Directory", _viewModel.SaveRenameDirectory));
            ShowOperationError("Ошибка пакетного переименования", exception);
        }
    }

    private async void PreviewSaveFileRenamesClick(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel.PreviewSaveFileRenamesInDirectoryAsync();
        }
        catch (Exception exception)
        {
            AppLogger.Error(exception, "Batch rename preview failed", ("Directory", _viewModel.SaveRenameDirectory));
            ShowOperationError("Ошибка предпросмотра переименования", exception);
        }
    }

    private void ShowOperationError(string title, Exception exception)
    {
        var rootException = exception.GetBaseException();
        var message =
            "Операция не выполнена.\n\n" +
            $"Тип: {rootException.GetType().Name}\n" +
            $"Ошибка: {rootException.Message}\n\n" +
            $"Лог: {AppLogger.LogFilePath}";

        MessageBox.Show(this, message, title, MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private void TitleBarMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed ||
            FindAncestor<ButtonBase>(e.OriginalSource as DependencyObject) is not null ||
            FindAncestor<TextBoxBase>(e.OriginalSource as DependencyObject) is not null ||
            FindAncestor<ComboBox>(e.OriginalSource as DependencyObject) is not null)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            ToggleMaximizeRestore();
            return;
        }

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // DragMove may throw if the mouse state changes while WPF starts window dragging.
        }
    }

    private void MinimizeWindowClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaximizeRestoreWindowClick(object sender, RoutedEventArgs e) => ToggleMaximizeRestore();

    private void CloseWindowClick(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximizeRestore() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void SelectAllOperativeTraitsClick(object sender, RoutedEventArgs e) => _viewModel.SelectAllOperativeTraits();

    private void ClearAllOperativeTraitsClick(object sender, RoutedEventArgs e) => _viewModel.ClearAllOperativeTraits();

    private void ApplyOperativePresetClick(object sender, RoutedEventArgs e) => _viewModel.ApplySelectedOperativePreset();

    private void ResetSelectedOperativeClick(object sender, RoutedEventArgs e) => _viewModel.ResetSelectedOperativeChanges();

    private void MoveOperativeUpClick(object sender, RoutedEventArgs e) => _viewModel.MoveSelectedOperativeUp();

    private void MoveOperativeDownClick(object sender, RoutedEventArgs e) => _viewModel.MoveSelectedOperativeDown();

    private void ResetOperativeOrderClick(object sender, RoutedEventArgs e) => _viewModel.ResetOperativeOrder();

    private void OperativesPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _operativeDragStartPoint = e.GetPosition(this);
        _draggedOperative = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext as OperativeItemViewModel;
    }

    private void OperativesPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _draggedOperative is null || sender is not ListBox listBox)
        {
            return;
        }

        var currentPosition = e.GetPosition(this);
        if (Math.Abs(currentPosition.X - _operativeDragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(currentPosition.Y - _operativeDragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        DragDrop.DoDragDrop(listBox, _draggedOperative, DragDropEffects.Move);
    }

    private void OperativesDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(OperativeItemViewModel)) ||
            e.Data.GetData(typeof(OperativeItemViewModel)) is not OperativeItemViewModel draggedOperative ||
            sender is not ListBox listBox ||
            !listBox.Items.Contains(draggedOperative))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        e.Effects = DragDropEffects.Move;
        e.Handled = true;
    }

    private void OperativesDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(OperativeItemViewModel)) ||
            e.Data.GetData(typeof(OperativeItemViewModel)) is not OperativeItemViewModel draggedOperative ||
            sender is not ListBox listBox ||
            !listBox.Items.Contains(draggedOperative))
        {
            return;
        }

        var targetIndex = ResolveOperativeDropIndex(listBox, e.GetPosition(listBox));
        _viewModel.MoveOperativeTo(draggedOperative.Id, targetIndex);

        _draggedOperative = null;
        e.Handled = true;
    }

    private void MoveOperativeTraitLeftClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string traitKey })
        {
            _viewModel.MoveSelectedOperativeTrait(traitKey, -1);
        }
    }

    private void MoveOperativeTraitRightClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string traitKey })
        {
            _viewModel.MoveSelectedOperativeTrait(traitKey, 1);
        }
    }

    private void ApplyOperativeNameClick(object sender, RoutedEventArgs e) => _viewModel.ApplySelectedOperativeName();

    private void RussifyOperativeNameClick(object sender, RoutedEventArgs e) => _viewModel.RussifySelectedOperativeName();

    private void ApplyOperativeSkillClick(object sender, RoutedEventArgs e) => _viewModel.ApplySelectedOperativeSkill();

    private void AddOperativeNationalityClick(object sender, RoutedEventArgs e) => _viewModel.AddSelectedOperativeNationality();

    private void ReplaceOperativeNationalitiesClick(object sender, RoutedEventArgs e) => _viewModel.ReplaceSelectedOperativeNationalities();

    private void RemoveOperativeNationalityClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string countryTag })
        {
            _viewModel.RemoveSelectedOperativeNationality(countryTag);
        }
    }

    private void SelectAllScientistTraitsClick(object sender, RoutedEventArgs e) => _viewModel.SelectAllScientistTraits();

    private void ClearAllScientistTraitsClick(object sender, RoutedEventArgs e) => _viewModel.ClearAllScientistTraits();

    private void ApplyScientistPresetClick(object sender, RoutedEventArgs e) => _viewModel.ApplySelectedScientistPreset();

    private void ResetSelectedScientistClick(object sender, RoutedEventArgs e) => _viewModel.ResetSelectedScientistChanges();

    private void MoveScientistTraitLeftClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string traitKey })
        {
            _viewModel.MoveSelectedScientistTrait(traitKey, -1);
        }
    }

    private void MoveScientistTraitRightClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string traitKey })
        {
            _viewModel.MoveSelectedScientistTrait(traitKey, 1);
        }
    }

    private void ApplyScientistNameClick(object sender, RoutedEventArgs e) => _viewModel.ApplySelectedScientistName();

    private void RussifyScientistNameClick(object sender, RoutedEventArgs e) => _viewModel.RussifySelectedScientistName();

    private void MoveResearchProgramUpClick(object sender, RoutedEventArgs e) => _viewModel.MoveResearchProgramUp();

    private void MoveResearchProgramDownClick(object sender, RoutedEventArgs e) => _viewModel.MoveResearchProgramDown();

    private void ResetSelectedResearchProgramClick(object sender, RoutedEventArgs e) => _viewModel.ResetSelectedResearchProgramChanges();

    private void ResetResearchProgramsClick(object sender, RoutedEventArgs e) => _viewModel.ResetResearchProgramOrder();

    private void ResetAllClick(object sender, RoutedEventArgs e) => _viewModel.ResetAllChanges();

    private void PickOperativePortraitClick(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.CanOpenOperativePortraitGallery)
        {
            return;
        }

        var dialog = new PortraitPickerWindow(
            "Портрет оперативника",
            _viewModel.GetOperativePortraitGalleryItems(),
            _viewModel.SelectedOperativePortraitKeyValue)
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.SelectedPortraitKey))
        {
            _viewModel.ApplyOperativePortrait(dialog.SelectedPortraitKey);
        }
    }

    private void PickScientistPortraitClick(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.CanOpenScientistPortraitGallery)
        {
            return;
        }

        var dialog = new PortraitPickerWindow(
            "Портрет учёного",
            _viewModel.GetScientistPortraitGalleryItems(),
            _viewModel.SelectedScientistPortraitKeyValue)
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.SelectedPortraitKey))
        {
            _viewModel.ApplyScientistPortrait(dialog.SelectedPortraitKey);
        }
    }

    private void PickSupportScientistClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: int slotIndex })
        {
            return;
        }

        var dialog = new ScientistPickerWindow(
            $"Вспомогательный учёный для слота {slotIndex + 1}",
            _viewModel.GetSupportScientistCandidates(slotIndex),
            _viewModel.GetSelectedSupportScientistId(slotIndex),
            _viewModel.PreferFactionScientistsOnly())
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true && dialog.SelectedScientistId is int scientistId)
        {
            _viewModel.ApplySupportScientist(slotIndex, scientistId);
        }
    }

    private void ClearSupportScientistClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: int slotIndex })
        {
            return;
        }

        _viewModel.ClearSupportScientist(slotIndex);
    }

    private void PickAllianceAdvisorClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: int slotIndex })
        {
            return;
        }

        var dialog = new IntelligenceAdvisorPickerWindow(
            $"Советник разведки для слота {slotIndex + 1}",
            _viewModel.GetAllianceIntelligenceAdvisorCandidates(slotIndex),
            _viewModel.GetSelectedAllianceIntelligenceAdvisorKey(slotIndex),
            _viewModel.PreferFactionIntelligenceAdvisorsOnly())
        {
            Owner = this
        };

        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.SelectedAdvisorKey))
        {
            _viewModel.ApplyAllianceIntelligenceAdvisor(slotIndex, dialog.SelectedAdvisorKey);
        }
    }

    private void ClearAllianceAdvisorClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: int slotIndex })
        {
            return;
        }

        _viewModel.ClearAllianceIntelligenceAdvisor(slotIndex);
    }

    private void ResetAllianceAdvisorClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: int slotIndex })
        {
            return;
        }

        _viewModel.ResetAllianceIntelligenceSlot(slotIndex);
    }

    private void ListBoxPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not ListBox listBox)
        {
            return;
        }

        var scrollViewer = FindVisualChild<ScrollViewer>(listBox);
        if (scrollViewer is null)
        {
            return;
        }

        var steps = Math.Max(1, Math.Abs(e.Delta) / Mouse.MouseWheelDeltaForOneLine);
        for (var index = 0; index < steps; index++)
        {
            if (e.Delta < 0)
            {
                scrollViewer.LineDown();
            }
            else
            {
                scrollViewer.LineUp();
            }
        }

        e.Handled = true;
    }

    private void ResearchProgramsPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _researchProgramDragStartPoint = e.GetPosition(this);
        _draggedResearchProgram = FindAncestor<ListBoxItem>(e.OriginalSource as DependencyObject)?.DataContext as ResearchProgramItemViewModel;
    }

    private void ResearchProgramsPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _draggedResearchProgram is null || sender is not ListBox listBox)
        {
            return;
        }

        var currentPosition = e.GetPosition(this);
        if (Math.Abs(currentPosition.X - _researchProgramDragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(currentPosition.Y - _researchProgramDragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        DragDrop.DoDragDrop(listBox, _draggedResearchProgram, DragDropEffects.Move);
    }

    private void ResearchProgramsDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(ResearchProgramItemViewModel))
            ? DragDropEffects.Move
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void ResearchProgramsDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(ResearchProgramItemViewModel)) ||
            e.Data.GetData(typeof(ResearchProgramItemViewModel)) is not ResearchProgramItemViewModel draggedProgram ||
            sender is not ListBox listBox)
        {
            return;
        }

        var targetIndex = ResolveResearchProgramDropIndex(listBox, e.GetPosition(listBox));
        _viewModel.MoveResearchProgramTo(draggedProgram.Program.Id, targetIndex);

        _draggedResearchProgram = null;
        e.Handled = true;
    }

    private static int ResolveResearchProgramDropIndex(ListBox listBox, Point position)
    {
        var targetContainer = FindAncestor<ListBoxItem>(listBox.InputHitTest(position) as DependencyObject);
        if (targetContainer?.DataContext is not ResearchProgramItemViewModel targetProgram)
        {
            return listBox.Items.Count;
        }

        var targetIndex = listBox.Items.IndexOf(targetProgram);
        var targetPosition = position.Y - targetContainer.TranslatePoint(new Point(0, 0), listBox).Y;
        if (targetPosition > targetContainer.ActualHeight / 2d)
        {
            targetIndex++;
        }

        return Math.Clamp(targetIndex, 0, listBox.Items.Count);
    }

    private static int ResolveOperativeDropIndex(ListBox listBox, Point position)
    {
        var targetContainer = FindAncestor<ListBoxItem>(listBox.InputHitTest(position) as DependencyObject);
        if (targetContainer?.DataContext is not OperativeItemViewModel targetOperative)
        {
            return listBox.Items.Count;
        }

        var targetIndex = listBox.Items.IndexOf(targetOperative);
        var targetPosition = position.Y - targetContainer.TranslatePoint(new Point(0, 0), listBox).Y;
        if (targetPosition > targetContainer.ActualHeight / 2d)
        {
            targetIndex++;
        }

        return Math.Clamp(targetIndex, 0, listBox.Items.Count);
    }

    private static T? FindVisualChild<T>(DependencyObject root) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match)
            {
                return match;
            }

            var nested = FindVisualChild<T>(child);
            if (nested is not null)
            {
                return nested;
            }
        }

        return null;
    }

    private static T? FindAncestor<T>(DependencyObject? current) where T : DependencyObject
    {
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }
}
