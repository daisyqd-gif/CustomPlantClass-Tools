using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CustomPlantClassTemplateCreator.Services;

namespace CustomPlantClassTemplateCreator.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private readonly ProjectTemplateService? _templateService;
    private readonly AppSettingsService? _settingsService;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanExport))]
    private string _assetBundlePath = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanExport))]
    private string _projectName = string.Empty;

    [ObservableProperty]
    private string _targetDirectory = AppContext.BaseDirectory;

    private bool _isSettingsSidebarExpanded = true;

    public bool IsSettingsSidebarExpanded
    {
        get => _isSettingsSidebarExpanded;
        set
        {
            if (SetProperty(ref _isSettingsSidebarExpanded, value))
            {
                SaveSettings();
            }
        }
    }

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusIsNotError))]
    private bool _statusIsError;

    public bool StatusIsNotError => !StatusIsError;

    public bool CanExport => _templateService is not null
        && !string.IsNullOrWhiteSpace(AssetBundlePath)
        && !string.IsNullOrWhiteSpace(ProjectName);

    public MainViewModel()
    {
        try
        {
            _templateService = ProjectTemplateService.Load(AppContext.BaseDirectory);
            StatusMessage = $"Loaded template from {Path.GetFileName(_templateService.ArchivePath)}.";
        }
        catch (Exception exception) when (exception is IOException
            or InvalidDataException
            or UnauthorizedAccessException
            or InvalidOperationException)
        {
            SetError(exception.Message);
        }

        try
        {
            _settingsService = new AppSettingsService();
            var settings = _settingsService.Load();
            _assetBundlePath = settings.AssetBundlePath;
            _projectName = settings.ProjectName;
            _targetDirectory = settings.TargetDirectory;
            _isSettingsSidebarExpanded = settings.IsSettingsSidebarExpanded;
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidOperationException
            or ArgumentException)
        {
            SetError($"Unable to load cached settings: {exception.Message}");
        }
    }

    public async Task ExportProjectAsync(Func<string, bool, Task<bool>> showWarningAsync)
    {
        if (_templateService is null)
        {
            SetError("A valid template ZIP is required before exporting.");
            return;
        }

        if (string.IsNullOrWhiteSpace(ProjectName))
        {
            SetError("Enter a project name.");
            return;
        }

        if (ProjectName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || ProjectName is "." or ".."
            || Path.GetFileName(ProjectName) != ProjectName)
        {
            SetError("The project name must be a valid folder name.");
            return;
        }

        if (string.IsNullOrWhiteSpace(AssetBundlePath) || !File.Exists(AssetBundlePath))
        {
            SetError("Select an existing assetbundle file.");
            return;
        }

        if (string.IsNullOrWhiteSpace(TargetDirectory))
        {
            SetError("Choose a target folder.");
            return;
        }

        try
        {
            var fullTargetDirectory = Path.GetFullPath(TargetDirectory);
            var projectDirectory = Path.Combine(fullTargetDirectory, ProjectName);
            if (Directory.Exists(projectDirectory) || File.Exists(projectDirectory))
            {
                var message =
                    $"A project folder or file already exists at:{Environment.NewLine}{projectDirectory}{Environment.NewLine}{Environment.NewLine}" +
                    "Choose another project name or export folder. Existing files will not be overwritten.";
                await showWarningAsync(message, false);
                SetError("Export canceled because the project destination already exists.");
                return;
            }

            var solutions = ProjectTemplateService.FindSolutions(fullTargetDirectory);
            var existingProjects = await _templateService.FindProjectsNamedInSolutionsAsync(solutions, ProjectName);
            if (existingProjects.Count > 0)
            {
                var existingProjectList = string.Join(
                    Environment.NewLine,
                    existingProjects.Select(project =>
                        $"{Path.GetFileName(project.SolutionPath)}: {project.ProjectPath}"));
                var message =
                    $"A project named \"{ProjectName}\" already exists in the following solution(s):" +
                    $"{Environment.NewLine}{Environment.NewLine}{existingProjectList}" +
                    $"{Environment.NewLine}{Environment.NewLine}Continue exporting and add another project with this name?";
                if (!await showWarningAsync(message, true))
                {
                    StatusIsError = false;
                    StatusMessage = "Export canceled.";
                    return;
                }
            }

            var destination = await _templateService.ExportAsync(
                fullTargetDirectory,
                ProjectName,
                Path.GetFileName(AssetBundlePath),
                solutions);
            StatusIsError = false;
            StatusMessage = solutions.Count == 0
                ? $"Project exported to {destination}."
                : $"Project exported to {destination} and added to {string.Join(", ", solutions.Select(Path.GetFileName))}.";
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or ArgumentException
            or NotSupportedException
            or InvalidOperationException)
        {
            SetError(exception.Message);
        }
    }

    partial void OnAssetBundlePathChanged(string value)
    {
        SaveSettings();
    }

    partial void OnProjectNameChanged(string value)
    {
        SaveSettings();
    }

    partial void OnTargetDirectoryChanged(string value)
    {
        SaveSettings();
    }

    private void SaveSettings()
    {
        if (_settingsService is null)
        {
            return;
        }

        try
        {
            _settingsService.Save(new AppSettings
            {
                AssetBundlePath = AssetBundlePath,
                ProjectName = ProjectName,
                TargetDirectory = TargetDirectory,
                IsSettingsSidebarExpanded = IsSettingsSidebarExpanded
            });
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidOperationException
            or ArgumentException
            or NotSupportedException)
        {
            SetError($"Unable to cache application settings: {exception.Message}");
        }
    }

    private void SetError(string message)
    {
        StatusIsError = true;
        StatusMessage = message;
    }
}
