using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CustomPlantClassTemplateCreator.Services;

public sealed record ExistingSolutionProject(string SolutionPath, string ProjectPath);

public sealed class ProjectTemplateService
{
    private readonly string _pluginSource;
    private readonly string _projectSource;
    private readonly IReadOnlyDictionary<string, byte[]> _propsFiles;

    private ProjectTemplateService(
        string archivePath,
        string pluginSource,
        string projectSource,
        IReadOnlyDictionary<string, byte[]> propsFiles)
    {
        ArchivePath = archivePath;
        _pluginSource = pluginSource;
        _projectSource = projectSource;
        _propsFiles = propsFiles;
    }

    public string ArchivePath { get; }

    public static IReadOnlyList<string> FindSolutions(string targetDirectory)
    {
        var fullTargetDirectory = Path.GetFullPath(targetDirectory);
        if (!Directory.Exists(fullTargetDirectory))
        {
            return Array.Empty<string>();
        }

        return Directory.EnumerateFiles(fullTargetDirectory, "*.sln", SearchOption.TopDirectoryOnly)
            .Concat(Directory.EnumerateFiles(fullTargetDirectory, "*.slnx", SearchOption.TopDirectoryOnly))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<IReadOnlyList<ExistingSolutionProject>> FindProjectsNamedInSolutionsAsync(
        IReadOnlyList<string> solutionPaths,
        string projectName)
    {
        var existingProjects = new List<ExistingSolutionProject>();
        foreach (var solutionPath in solutionPaths)
        {
            var result = await RunDotnetSlnCommandAsync("sln", solutionPath, "list");
            EnsureDotnetCommandSucceeded(result, solutionPath, "list");

            var projectPaths = result.StandardOutput
                .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
                .Select(line => line.Trim())
                .Where(IsProjectFile);
            foreach (var projectPath in projectPaths)
            {
                if (string.Equals(
                    Path.GetFileNameWithoutExtension(projectPath),
                    projectName,
                    StringComparison.OrdinalIgnoreCase))
                {
                    existingProjects.Add(new ExistingSolutionProject(solutionPath, projectPath));
                }
            }
        }

        return existingProjects;
    }

    public static ProjectTemplateService Load(string executableDirectory)
    {
        var archives = Directory.GetFiles(executableDirectory, "*.zip", SearchOption.TopDirectoryOnly);
        if (archives.Length == 0)
        {
            throw new InvalidOperationException(
                $"Place a ZIP containing aaa-template/Plugin.cs and aaa-template/template.csproj next to the executable ({executableDirectory}).");
        }

        if (archives.Length > 1)
        {
            throw new InvalidOperationException(
                $"Found multiple ZIP files next to the executable. Leave only the template ZIP in {executableDirectory}.");
        }

        using var archive = ZipFile.OpenRead(archives[0]);
        var pluginSource = ReadEntry(archive, "aaa-template/Plugin.cs");
        var projectSource = ReadEntry(archive, "aaa-template/template.csproj");
        var propsFiles = ReadPropsFiles(archive);

        return new ProjectTemplateService(archives[0], pluginSource, projectSource, propsFiles);
    }

    public async Task<string> ExportAsync(
        string targetDirectory,
        string projectName,
        string assetBundleFileName,
        IReadOnlyList<string> solutionPaths)
    {
        var fullTargetDirectory = Path.GetFullPath(targetDirectory);
        var projectDirectory = Path.Combine(fullTargetDirectory, projectName);
        if (Directory.Exists(projectDirectory) || File.Exists(projectDirectory))
        {
            throw new InvalidOperationException(
                $"The destination already exists: {projectDirectory}. Choose another project name or target folder.");
        }

        var pluginSource = _pluginSource
            .Replace("Template", projectName, StringComparison.Ordinal)
            .Replace("abname", assetBundleFileName, StringComparison.Ordinal);
        var projectSource = _projectSource
            .Replace("abname", assetBundleFileName, StringComparison.Ordinal);

        Directory.CreateDirectory(fullTargetDirectory);
        Directory.CreateDirectory(projectDirectory);
        File.WriteAllText(Path.Combine(projectDirectory, "Plugin.cs"), pluginSource, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(projectDirectory, $"{projectName}.csproj"), projectSource, new UTF8Encoding(false));

        foreach (var propsFile in _propsFiles)
        {
            File.WriteAllBytes(Path.Combine(fullTargetDirectory, propsFile.Key), propsFile.Value);
        }

        var projectPath = Path.Combine(projectDirectory, $"{projectName}.csproj");
        foreach (var solutionPath in solutionPaths)
        {
            var result = await RunDotnetSlnCommandAsync("sln", solutionPath, "add", projectPath);
            if (result.ExitCode != 0)
            {
                var details = string.IsNullOrWhiteSpace(result.StandardError)
                    ? result.StandardOutput.Trim()
                    : result.StandardError.Trim();
                throw new InvalidOperationException(
                    $"The project was exported to {projectDirectory}, but dotnet sln could not add it to {solutionPath}. {details}");
            }
        }

        return projectDirectory;
    }

    private static bool IsProjectFile(string path)
    {
        var extension = Path.GetExtension(path);
        return string.Equals(extension, ".csproj", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".fsproj", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".vbproj", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<DotnetCommandResult> RunDotnetSlnCommandAsync(params string[] arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "dotnet",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                throw new InvalidOperationException("The dotnet command could not be started.");
            }
        }
        catch (Win32Exception exception)
        {
            throw new InvalidOperationException(
                "The dotnet command could not be started. Ensure the .NET SDK is installed and available on PATH.",
                exception);
        }

        var standardOutput = process.StandardOutput.ReadToEndAsync();
        var standardError = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        return new DotnetCommandResult(
            process.ExitCode,
            await standardOutput,
            await standardError);
    }

    private static void EnsureDotnetCommandSucceeded(
        DotnetCommandResult result,
        string solutionPath,
        string operation)
    {
        if (result.ExitCode != 0)
        {
            var details = string.IsNullOrWhiteSpace(result.StandardError)
                ? result.StandardOutput.Trim()
                : result.StandardError.Trim();
            throw new InvalidOperationException(
                $"dotnet sln could not {operation} the project in {solutionPath}. {details}");
        }
    }

    private sealed record DotnetCommandResult(int ExitCode, string StandardOutput, string StandardError);

    private static string ReadEntry(ZipArchive archive, string expectedName)
    {
        var entries = archive.Entries
            .Where(entry => string.Equals(
                entry.FullName,
                expectedName,
                StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (entries.Length != 1)
        {
            throw new InvalidOperationException(
                $"The template ZIP must contain exactly one {expectedName} file.");
        }

        using var stream = entries[0].Open();
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static IReadOnlyDictionary<string, byte[]> ReadPropsFiles(ZipArchive archive)
    {
        var propsFiles = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in archive.Entries.Where(IsRootPropsFile))
        {
            var fileName = entry.FullName;
            if (fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                throw new InvalidOperationException($"The optional props filename is invalid: {fileName}");
            }

            if (propsFiles.ContainsKey(fileName))
            {
                throw new InvalidOperationException($"The template ZIP contains duplicate props files named {fileName}.");
            }

            using var source = entry.Open();
            using var destination = new MemoryStream();
            source.CopyTo(destination);
            propsFiles.Add(fileName, destination.ToArray());
        }

        return propsFiles;
    }

    private static bool IsRootPropsFile(ZipArchiveEntry entry)
    {
        return !entry.FullName.Contains('/')
            && !entry.FullName.Contains('\\')
            && string.Equals(Path.GetExtension(entry.FullName), ".props", StringComparison.OrdinalIgnoreCase);
    }
}
