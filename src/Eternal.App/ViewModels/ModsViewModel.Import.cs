using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Eternal.Core.Engine;
using Eternal.Core.Logging;
using Eternal.Core.Mods;

namespace Eternal.App.ViewModels;

public sealed partial class ModsViewModel
{
    [RelayCommand]
    private async Task ImportFilesAsync()
    {
        var files = await Pickers.OpenFilesAsync("Import mods", true, "Mods", "*.vpk", "*.zip", "*.rar", "*.7z");
        await ImportAsync(files);
    }

    [RelayCommand]
    private async Task ImportFolderAsync()
    {
        if (await Pickers.OpenFolderAsync("Import a mod folder") is { } folder)
            await ImportAsync([folder]);
    }

    public async Task ImportAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0 || !await BeginImportAsync())
            return;
        var imported = new List<string>();
        var problems = new List<string>();
        try
        {
            foreach (var path in paths)
            {
                var result = await ImportOneAsync(path, null, null, CancellationToken.None);
                imported.AddRange(result.Imported);
                problems.AddRange(result.Problems);
            }
        }
        finally
        {
            EndImport();
        }

        if (problems.Count > 0)
        {
            var head = imported.Count > 0 ? $"Imported {string.Join(", ", imported)}. These had problems:" : "Nothing was imported:";
            await _dialogs.AlertAsync("Import finished with problems", head + "\n\n" + string.Join("\n", problems.Select(p => "• " + p)));
        }
        else if (imported.Count > 0)
        {
            _main.Notify($"Imported {string.Join(", ", imported)}. {(imported.Count == 1 ? "It's" : "They're")} switched on, at the top of your list.");
        }
    }

    internal async Task<bool> BeginImportAsync()
    {
        if (Importing)
        {
            _main.Notify("Wait for the current import to finish.");
            return false;
        }
        if (!EngineReady)
        {
            await _dialogs.AlertAsync("Mod engine not ready", EngineMessage);
            return false;
        }
        Importing = true;
        ImportProgress = 0;
        ImportMessage = "Preparing…";
        return true;
    }

    internal void EndImport() => Importing = false;

    // Copies a mod found in tf/custom into the library. The caller then moves the original out of the game.
    internal async Task<ImportResult?> ImportFoundAsync(string path)
    {
        if (!await BeginImportAsync())
            return null;
        try
        {
            return await ImportOneAsync(path, null, null, CancellationToken.None);
        }
        finally
        {
            EndImport();
        }
    }

    internal async Task<ImportResult> ImportOneAsync(string path, string? source, string? modName, CancellationToken cancellation)
    {
        var name = Path.GetFileName(path);
        var progress = new Progress<ImportProgress>(p =>
        {
            ImportMessage = p.Message;
            ImportProgress = p.Fraction * 100;
        });
        try
        {
            using var plan = await _services.Mods.PrepareAsync(path, progress, cancellation);
            if (plan.Parts.Count == 0)
                return ImportResult.Failed(NothingToImport(name, plan.Inspection));

            IReadOnlyList<string>? parts = null;
            if (plan.Parts.Count > 1)
            {
                parts = await _main.ChoosePartsAsync(plan);
                if (parts is null)
                    return ImportResult.Canceled;
            }

            if (modName is not null && source is not null)
                modName = _services.Mods.FreeName(modName, source[..(source.LastIndexOf(':') + 1)]);
            var outcome = await _services.Mods.ImportAsync(plan, parts, progress, modName, cancellation);
            var names = outcome.Items.SelectMany(i => i.Mods).Select(m => m.Name).Distinct().ToList();
            if (source is not null && names.Count > 0)
                _services.Mods.SetSource(names, source);
            var problems = outcome.Failures.ToList();
            if (names.Count > 0 && plan.Inspection.Skipped.Count > 0)
                problems.Add($"Left out of {name}: {Preview(plan.Inspection.Skipped)}. The game has no file with those names, so there's nowhere to put them.");
            return new ImportResult(names, problems, false);
        }
        catch (Exception ex) when (ex is ArchiveException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Warn($"Import of {name} failed: {ex.Message}");
            return ImportResult.Failed($"{name}: {ex.Message}");
        }
    }

    internal async Task<ImportResult> InstallGameBananaFileAsync(Eternal.Core.GameBanana.Submission submission, Eternal.Core.GameBanana.SubmissionFile file,
        IProgress<double>? progress, CancellationToken cancellation)
    {
        var downloads = Path.Combine(_services.Paths.ImportStagingDir, "downloads");
        var folder = Path.Combine(downloads, file.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        try
        {
            var path = await Eternal.Core.GameBanana.GameBananaClient.Shared.DownloadAsync(file, downloads, progress, cancellation);
            return await ImportOneAsync(path, submission.SourcePrefix + file.Id, submission.Name, cancellation);
        }
        finally
        {
            ArchiveIngest.TryDelete(folder);
        }
    }

    // Installs every mod of plan with builds held back, so the game folder is rebuilt once at the end rather than
    // after each mod.
    internal async Task<IReadOnlyList<string>> InstallSharedAsync(IReadOnlyList<SharedModPlan> plan, IProgress<int>? done, CancellationToken cancellation)
    {
        if (plan.Count == 0)
            return [];
        if (!await BeginImportAsync())
            return ["The mod engine isn't ready, so no mods were added."];
        var problems = new List<string>();
        try
        {
            // The hold may resume off the UI thread once a running build ends. Imports update the page.
            await _services.Preload.WithLibraryHeldAsync(() => Dispatcher.UIThread.InvokeAsync(async () =>
            {
                for (var i = 0; i < plan.Count; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    var mod = plan[i];
                    try
                    {
                        var result = mod.Bundled is { } bundled
                            ? await ImportOneAsync(bundled.Folder, null, null, cancellation)
                            : await DownloadSharedAsync(mod, cancellation);
                        if (!result.WasCanceled && result.Imported.Count == 0)
                            problems.Add($"{mod.Name}: {result.Problems.FirstOrDefault() ?? "nothing in it could be installed"}");
                    }
                    catch (Eternal.Core.GameBanana.GameBananaException ex)
                    {
                        problems.Add($"{mod.Name}: {ex.Message}");
                    }
                    done?.Report(i + 1);
                }
            }));
        }
        finally
        {
            EndImport();
        }
        return problems;
    }

    private async Task<ImportResult> DownloadSharedAsync(SharedModPlan mod, CancellationToken cancellation)
    {
        var parts = mod.Source!.Split(':');
        var section = parts[0] == "gamebanana-sound" ? Eternal.Core.GameBanana.Section.Sounds : Eternal.Core.GameBanana.Section.Mods;
        var details = await Eternal.Core.GameBanana.GameBananaClient.Shared.DetailsAsync(section, long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture), cancellation);
        if (details.Summary.Adult && !_services.Launcher.Settings.GameBanana.ShowAdult)
            return ImportResult.Failed("GameBanana marks it 18+, and those are hidden in your GameBanana tab");
        var file = parts[2].Length == 0
            ? Eternal.Core.GameBanana.SubmissionFiles.Newest(details.Files)
            : details.Files.FirstOrDefault(f => f.Id == long.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture));
        if (file is null)
            return ImportResult.Failed(parts[2].Length == 0 ? "it has no file the launcher can install" : "that file is no longer on GameBanana");
        if (!file.CanInstall)
            return ImportResult.Failed($"GameBanana won't hand out {file.Name} right now");
        return await InstallGameBananaFileAsync(details.Summary, file, null, cancellation);
    }

    private static string NothingToImport(string name, Inspection inspection)
    {
        if (inspection.Skipped.Count > 0)
            return $"{name} has files like {Preview(inspection.Skipped)}, but nothing says where in the game they go.";
        if (inspection.Documents.Count > 0)
            return $"{name} only holds {Preview(inspection.Documents)}. There are no game files in it.";
        return $"{name} has no game files in it.";
    }

    private static string Preview(IReadOnlyList<string> paths) =>
        string.Join(", ", paths.Take(3).Select(Path.GetFileName)) + (paths.Count > 3 ? $" and {paths.Count - 3} more" : "");

    public IReadOnlySet<string> InstalledSources() =>
        _services.Mods.State.Order.Select(e => e.Source).OfType<string>().ToHashSet(StringComparer.Ordinal);

    public void MoveTo(ModRowViewModel row, int index) => _services.Mods.Move(row.Name, row.Item.Kind, index);

    private int IndexOf(ModRowViewModel row) => _services.Mods.State.Order.FindIndex(e => e.Name == row.Name && e.Kind == row.Item.Kind);
}
