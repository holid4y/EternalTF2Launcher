using CommunityToolkit.Mvvm.Input;
using Eternal.Core.Engine;
using Eternal.Core.Logging;
using Eternal.Core.Mods;
using Eternal.Core.Profiles;

namespace Eternal.App.ViewModels;

public sealed partial class ConfigViewModel
{
    private void RefreshProfiles()
    {
        var selected = SelectedProfile?.Id;
        Profiles.Clear();
        foreach (var profile in _services.Profiles.All)
            Profiles.Add(profile);
        SelectedProfile = Profiles.FirstOrDefault(p => p.Id == selected) ?? _services.Profiles.FindMatch(_services.Game.Settings) ?? Profiles.FirstOrDefault();
        UpdateProfileMatch();
    }

    private void UpdateProfileMatch()
    {
        var match = _services.Profiles.FindMatch(_services.Game.Settings);
        ProfileMatch = match is null ? "Custom settings" : $"Matches {match.Name}";
    }

    [RelayCommand]
    private async Task ApplyProfileAsync()
    {
        if (SelectedProfile is not { } profile)
            return;
        var message = profile.Complete
            ? $"Replace your current settings, binds and launch options with \"{profile.Name}\"?"
            : $"Apply the {profile.Values.Count} settings in \"{profile.Name}\"? Everything else stays as it is.";
        if (!await _main.ConfirmAsync("Apply profile", message, "Apply"))
            return;

        Log.Info($"Applying profile {profile.Name}");
        ProfileStore.Apply(profile, _services.Game.Settings);
        if (profile.UserAutoexec is { } text && await ConfirmAutoexecAsync(text))
            _services.Game.SetPendingUserContent(text);
        var missing = profile.Mods is { } mods ? _services.Mods.ApplySelection(mods) : [];
        _main.Notify(missing.Count == 0
            ? $"Applied {profile.Name}."
            : $"Applied {profile.Name}. Not in your mod library, so left out: {string.Join(", ", missing)}.");
    }

    [RelayCommand]
    private async Task SaveAsProfileAsync()
    {
        var name = await _main.PromptAsync("Save profile", "Name this setup. It stores every setting, your binds and launch options.");
        if (string.IsNullOrEmpty(name))
            return;
        var includeMods = _services.Mods.Loaded && await _main.ConfirmAsync("Include mods?", "Also remember which mods are enabled and in what order?", "Include mods", "Settings only");
        var profile = ProfileStore.Capture(_services.Game.Settings, name, null, ReadUserAutoexec(), includeMods ? CurrentMods() : null);
        _services.Profiles.Save(profile);
        RefreshProfiles();
        SelectedProfile = Profiles.FirstOrDefault(p => p.Id == profile.Id);
    }

    [RelayCommand]
    private async Task UpdateProfileAsync()
    {
        if (SelectedProfile is not { BuiltIn: false } existing)
            return;
        if (!await _main.ConfirmAsync("Update profile", $"Overwrite \"{existing.Name}\" with your current setup?", "Overwrite"))
            return;
        var updated = ProfileStore.Capture(_services.Game.Settings, existing.Name, existing.Description, ReadUserAutoexec(), existing.Mods is null ? null : CurrentMods());
        updated.Id = existing.Id;
        _services.Profiles.Save(updated);
        RefreshProfiles();
    }

    [RelayCommand]
    private async Task RenameProfileAsync()
    {
        if (SelectedProfile is not { BuiltIn: false } profile)
            return;
        var name = await _main.PromptAsync("Rename profile", "New name:", profile.Name, "Rename");
        if (string.IsNullOrEmpty(name))
            return;
        profile.Name = name;
        _services.Profiles.Save(profile);
        RefreshProfiles();
    }

    [RelayCommand]
    private async Task DeleteProfileAsync()
    {
        if (SelectedProfile is not { BuiltIn: false } profile)
            return;
        if (!await _main.ConfirmAsync("Delete profile", $"Delete \"{profile.Name}\"?", "Delete", danger: true))
            return;
        _services.Profiles.Delete(profile.Id);
        RefreshProfiles();
    }

    [RelayCommand]
    private async Task CopySetupCodeAsync()
    {
        if (await NameSetupAsync() is not { } name)
            return;
        var profile = ProfileStore.Capture(_services.Game.Settings, name, null, await AutoexecToShareAsync(), _services.Mods.Loaded ? CurrentMods() : null);
        var code = ShareCode.Encode(profile);
        await Pickers.CopyAsync(code);
        var handMade = HandMadeMods().Count;
        _main.Notify(handMade == 0
            ? "Setup code copied. Importing it also downloads the GameBanana mods."
            : $"Setup code copied. {handMade} of your mods aren't from GameBanana, so they only come along in a bundle (Share, Save as a file).");
    }

    [RelayCommand]
    private async Task SaveSetupFileAsync()
    {
        if (await NameSetupAsync() is not { } name)
            return;
        if (await Pickers.SaveFileAsync("Save setup", $"{name}.{ProfileBundle.Extension}", ProfileBundle.Extension) is not { } path)
            return;
        var profile = ProfileStore.Capture(_services.Game.Settings, name, null, await AutoexecToShareAsync(), _services.Mods.Loaded ? CurrentMods() : null);
        var mods = HandMadeMods();
        try
        {
            await Task.Run(() => ProfileBundle.Write(path, profile, mods));
            _main.Notify(mods.Count == 0
                ? $"Saved {Path.GetFileName(path)}."
                : $"Saved {Path.GetFileName(path)} with the files of {mods.Count} mod{(mods.Count == 1 ? "" : "s")} that aren't on GameBanana.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _main.AlertAsync("Couldn't save the setup", ex.Message);
        }
    }

    private Task<string?> NameSetupAsync() =>
        _main.PromptAsync("Share your setup", "Give it a name the other person will see. It carries your settings, binds and launch options.", "My setup", "Continue");

    // The player's own autoexec lines, only if they agree to hand them over: people keep passwords in there.
    private async Task<string?> AutoexecToShareAsync()
    {
        if (ReadUserAutoexec() is not { } text || string.IsNullOrWhiteSpace(text))
            return null;
        return await _main.ConfirmAsync("Share your autoexec lines?",
            "Your autoexec.cfg has lines you wrote yourself. Whoever gets this setup can read them, so leave them out if they hold a password (rcon_password, a server password) or anything else private.",
            "Share them", "Leave them out")
            ? text
            : null;
    }

    private Task<bool> ConfirmAutoexecAsync(string text) => _main.ConfirmAsync("Autoexec lines",
        $"This setup carries its own autoexec.cfg lines. {Short} runs them as console commands every time it starts, so only take them from someone you trust.\n\n"
        + Shown(text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList(), 12, "\n")
        + "\n\nReplace the lines you wrote with these?",
        "Replace mine", "Keep mine");

    // The first few entries of text that came from someone else, without the characters that could hide or reorder
    // what is shown.
    private static string Shown(IReadOnlyList<string> entries, int most, string separator)
    {
        static string Plain(string text)
        {
            var plain = new string(text.Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format).ToArray());
            return plain.Length > 100 ? plain[..100] + "…" : plain;
        }
        var shown = string.Join(separator, entries.Take(most).Select(Plain));
        return entries.Count > most ? $"{shown}{separator}… and {entries.Count - most} more" : shown;
    }

    [RelayCommand]
    private async Task PasteSetupCodeAsync()
    {
        var code = await _main.PromptAsync("Import a setup code", "Paste the code someone shared. It starts with " + ShareCode.Prefix, confirm: "Next");
        if (string.IsNullOrWhiteSpace(code))
            return;
        try
        {
            await ImportSetupAsync(ShareCode.Decode(code), [], null);
        }
        catch (InvalidDataException ex)
        {
            await _main.AlertAsync("That code can't be used", ex.Message);
        }
    }

    [RelayCommand]
    private async Task OpenSetupFileAsync()
    {
        var files = await Pickers.OpenFilesAsync("Import a setup", false, "Setups and profiles", "*." + ProfileBundle.Extension, "*.json");
        if (files.Count == 0)
            return;
        try
        {
            if (files[0].EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                await ImportSetupAsync(ProfileStore.Read(files[0]), [], null);
                return;
            }
            var contents = await Task.Run(() => ProfileBundle.Open(files[0], _services.Paths.ImportStagingDir));
            await ImportSetupAsync(contents.Import, contents.Mods, contents.Staging);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            await _main.AlertAsync("That file can't be used", ex.Message);
        }
    }

    private async Task ImportSetupAsync(ProfileImport import, IReadOnlyList<BundledMod> bundled, string? staging)
    {
        try
        {
            var profile = import.Profile;
            if (profile.MadeFor != _services.GameInfo)
                profile.Mods = null;
            var wanted = profile.Mods is { } m
                ? m.Addons.Select(n => (Name: n, Kind: ModKind.Addon)).Concat(m.Particles.Select(n => (Name: n, Kind: ModKind.Particle))).ToList()
                : [];
            var plan = new List<SharedModPlan>();
            var have = 0;
            var missing = new List<string>();
            foreach (var (name, kind) in wanted)
            {
                var source = profile.Mods!.Sources?.GetValueOrDefault(name);
                if (_services.Mods.Has(name, kind, source))
                    have++;
                else if (bundled.FirstOrDefault(b => b.Name == name && b.Kind == kind) is { } packed)
                    plan.Add(new SharedModPlan(name, kind, null, packed));
                else if (source is not null)
                    plan.Add(new SharedModPlan(name, kind, source, null));
                else
                    missing.Add(name);
            }

            if (!await _main.ConfirmAsync($"Import \"{profile.Name}\"", Describe(import, have, plan, missing), "Import and apply"))
                return;
            profile.Game = _services.GameInfo == Eternal.Core.Games.GameCatalog.Tf2 ? null : _services.GameInfo.Id;

            _services.Profiles.Save(profile);
            RefreshProfiles();
            SelectedProfile = Profiles.FirstOrDefault(p => p.Id == profile.Id);
            ProfileStore.Apply(profile, _services.Game.Settings);
            if (profile.UserAutoexec is { } text && await ConfirmAutoexecAsync(text))
                _services.Game.SetPendingUserContent(text);

            var problems = await _main.Mods.InstallSharedAsync(plan, null, CancellationToken.None);
            var left = profile.Mods is { } mods ? _services.Mods.ApplySelection(mods) : [];
            if (problems.Count > 0)
                await _main.AlertAsync("Imported, with some mods left out", string.Join("\n", problems.Select(p => "• " + p)));
            _main.Notify(left.Count == 0
                ? $"{profile.Name} is in place. Press Play to try it."
                : $"{profile.Name} is in place, without {string.Join(", ", left)}.");
        }
        finally
        {
            if (staging is not null)
                ArchiveIngest.TryDelete(staging);
        }
    }

    private string Describe(ProfileImport import, int have, IReadOnlyList<SharedModPlan> plan, IReadOnlyList<string> missing)
    {
        var p = import.Profile;
        var lines = new List<string>();
        if (p.MadeFor != _services.GameInfo)
            lines.Add($"This setup was made for {p.MadeFor.Name}. Only the settings {_services.GameInfo.Name} also has are applied, and its mods are left out.");
        lines.Add($"Replaces your settings with its {p.Values.Count} settings" + (p.Binds is { Count: > 0 } b ? $", {b.Count} binds" : "") + (string.IsNullOrWhiteSpace(p.ExtraLaunchArgs) ? "." : " and its launch options."));
        if (!string.IsNullOrWhiteSpace(p.ExtraLaunchArgs))
            lines.Add($"Launch options: {Shown([p.ExtraLaunchArgs], 1, "")}");
        if (p.Binds is { Count: > 0 } binds)
            lines.Add($"Binds: {Shown(binds.Select(k => $"{k.Key} = {k.Command}").ToList(), 8, "; ")}");
        if (p.UserAutoexec is not null)
            lines.Add("It also carries autoexec.cfg lines. You're shown those next and can keep your own.");
        if (import.UnknownSettings > 0)
            lines.Add($"{import.UnknownSettings} setting(s) from another version are skipped.");
        if (p.Mods is not null)
        {
            var downloads = plan.Count(x => x.Source is not null);
            var packed = plan.Count(x => x.Bundled is not null);
            var parts = new List<string>();
            if (have > 0)
                parts.Add($"{have} already in your library");
            if (downloads > 0)
                parts.Add($"{downloads} to download from GameBanana");
            if (packed > 0)
                parts.Add($"{packed} packed in the file");
            lines.Add(parts.Count == 0 ? "Turns all your mods off." : $"Mods: {string.Join(", ", parts)}. Everything else gets switched off.");
            if (missing.Count > 0)
                lines.Add($"Not included, so left out: {string.Join(", ", missing.Take(6))}{(missing.Count > 6 ? $" and {missing.Count - 6} more" : "")}.");
        }
        return string.Join("\n\n", lines);
    }

    private List<BundledMod> HandMadeMods()
    {
        var sources = _services.Mods.EnabledSources();
        return _services.Mods.State.Order
            .Where(e => e.Enabled && !sources.ContainsKey(e.Name) && e.Name != Eternal.Core.Sounds.CustomSoundMod.Folder)
            .Select(e => new BundledMod(e.Name, e.Kind, Path.Combine(_services.Paths.EngineDataDir, "mods", e.Kind == ModKind.Particle ? "particles" : "addons", e.Name)))
            .Where(m => Directory.Exists(m.Folder))
            .ToList();
    }

    private ProfileMods CurrentMods()
    {
        var enabled = _services.Mods.State.Order.Where(e => e.Enabled && e.Name != Eternal.Core.Sounds.CustomSoundMod.Folder).ToList();
        var sources = _services.Mods.EnabledSources();
        return new ProfileMods
        {
            Addons = enabled.Where(e => e.Kind == ModKind.Addon).Select(e => e.Name).ToList(),
            Particles = enabled.Where(e => e.Kind == ModKind.Particle).Select(e => e.Name).ToList(),
            Sources = sources.Count > 0 ? sources : null,
        };
    }
}
