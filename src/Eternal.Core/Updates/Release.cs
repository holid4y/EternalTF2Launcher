namespace Eternal.Core.Updates;

// How this copy was installed, which decides how it can update itself.
public enum InstallKind
{
    // Put in place by install.sh. An update runs the new package's install.sh.
    LinuxInstall,
    // An unpacked linux archive run from its own folder. An update copies the new files over it.
    LinuxLoose,
    // Installed by the Windows setup. An update runs the new setup silently.
    WindowsInstall,
    // The portable zip with portable.txt. An update unpacks over it.
    WindowsPortable,
    // An unpacked win-x64 zip run from its own folder. An update copies the new files over it.
    WindowsLoose,
    // A build run from somewhere that isn't a release (a source checkout). It only says an update exists.
    Unmanaged,
}

public sealed record ReleaseAsset(string Name, string Url, long Size, string? Sha256);

public sealed record Release(Version Version, string PageUrl, string Notes, IReadOnlyList<ReleaseAsset> Assets)
{
    public string VersionText => Version.ToString(3);

    // The file this install updates from, or null when there is none it can verify.
    public ReleaseAsset? AssetFor(InstallKind kind)
    {
        var name = kind switch
        {
            InstallKind.LinuxInstall or InstallKind.LinuxLoose => $"EternalLauncher-{VersionText}-linux-x64.tar.gz",
            InstallKind.WindowsInstall => $"EternalLauncher-{VersionText}-win-x64-setup.exe",
            InstallKind.WindowsPortable => $"EternalLauncher-{VersionText}-win-x64-portable.zip",
            InstallKind.WindowsLoose => $"EternalLauncher-{VersionText}-win-x64.zip",
            _ => null,
        };
        return name is null ? null : Assets.FirstOrDefault(a => a.Name == name && a.Sha256 is not null);
    }
}

public sealed class UpdateException(string message, Exception? inner = null) : Exception(message, inner);
