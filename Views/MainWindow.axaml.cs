using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Platform.Storage;
using CustomPlantClassTemplateCreator.ViewModels;

namespace CustomPlantClassTemplateCreator.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => ApplySettingsSidebarState();
        DragDrop.SetAllowDrop(AssetBundleDropZone, true);
        DragDrop.AddDragOverHandler(AssetBundleDropZone, AssetBundle_DragOver);
        DragDrop.AddDropHandler(AssetBundleDropZone, AssetBundle_Drop);
    }

    private void ToggleSettingsSidebar_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.IsSettingsSidebarExpanded = !viewModel.IsSettingsSidebarExpanded;
            ApplySettingsSidebarState();
        }
    }

    private void ApplySettingsSidebarState()
    {
        var isExpanded = (DataContext as MainViewModel)?.IsSettingsSidebarExpanded ?? true;
        LayoutGrid.ColumnDefinitions[0].Width = new GridLength(isExpanded ? 270 : 54);
        SettingsTitle.IsVisible = isExpanded;
        SettingsContent.IsVisible = isExpanded;
        SettingsToggleButton.Content = isExpanded ? "<<" : ">>";
    }

    private void AssetBundle_DragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void AssetBundle_Drop(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        var file = files?.OfType<IStorageFile>().FirstOrDefault();
        if (file?.Path is { IsFile: true } path && DataContext is MainViewModel viewModel)
        {
            viewModel.AssetBundlePath = path.LocalPath;
        }

        e.Handled = true;
    }

    private async void ExportProject_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            await viewModel.ExportProjectAsync(ShowProjectNameWarningAsync);
        }
    }

    private async Task<bool> ShowProjectNameWarningAsync(string message, bool canContinue)
    {
        var dialog = new Window
        {
            Title = "Project name conflict",
            Width = 560,
            Height = 300,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brushes.White,
            RequestedThemeVariant = ThemeVariant.Light
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var closeButton = new Button
        {
            Content = canContinue ? "Cancel" : "OK",
            MinWidth = 88
        };
        closeButton.Click += (_, _) => dialog.Close(false);
        buttons.Children.Add(closeButton);

        if (canContinue)
        {
            var continueButton = new Button
            {
                Content = "Continue export",
                MinWidth = 120,
                Background = Avalonia.Media.Brushes.LightSkyBlue
            };
            continueButton.Click += (_, _) => dialog.Close(true);
            buttons.Children.Add(continueButton);
        }

        var messagePanel = new StackPanel { Spacing = 18 };
        messagePanel.Children.Add(new ScrollViewer
        {
            MaxHeight = 190,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            Content = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap
            }
        });
        messagePanel.Children.Add(buttons);
        dialog.Content = new Border
        {
            Padding = new Thickness(22),
            Background = Brushes.White,
            Child = messagePanel
        };

        return await dialog.ShowDialog<bool>(this);
    }

    private async void BrowseAssetBundle_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select assetbundle",
            AllowMultiple = false
        });

        if (files.Count > 0 && DataContext is MainViewModel viewModel)
        {
            viewModel.AssetBundlePath = files[0].Path.LocalPath;
        }
    }

    private async void BrowseTargetDirectory_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Select export target folder",
            AllowMultiple = false
        });

        if (folders.Count > 0 && DataContext is MainViewModel viewModel)
        {
            viewModel.TargetDirectory = folders[0].Path.LocalPath;
        }
    }
}