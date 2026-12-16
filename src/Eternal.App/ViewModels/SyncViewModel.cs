using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eternal.App.Services;
using Eternal.Core;
using Eternal.Core.Logging;
using Eternal.Core.Servers;

namespace Eternal.App.ViewModels;

public enum SyncPhase { Idle, Checking, Offer, Installing }

// Eternal Sync: the window that offers a server's files and installs them, and the card in the server's details.
public sealed partial class SyncViewModel(AppServices services, MainViewModel main) : ObservableObject
{
    private const long SpareSpace = 512L * 1024 * 1024;
    private static readonly TimeSpan ListAge = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan CheckShownAfter = TimeSpan.FromMilliseconds(400);

    private enum Answer { Cancel, Install, Standard }

    private readonly Dictionary<Uri, (SyncList List, long At)> _lists = [];
    private SyncFolder? _folder;
    private CancellationTokenSource? _work;
    private CancellationTokenSource? _look;
    private Task _looking = Task.CompletedTask;
    private TaskCompletionSource<Answer>? _answer;
    private ServerRow? _card;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Checking), nameof(Offering), nameof(Installing), nameof(Busy), nameof(Minimized))]
    private SyncPhase _phase;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Minimized))]
    private bool _open;

    [ObservableProperty] private string _serverName = "";
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private string _source = "";
    [ObservableProperty] private string _downloadSize = "";
    [ObservableProperty] private string _diskSize = "";
    [ObservableProperty] private string? _problem;
    [ObservableProperty] private bool _remember;
    [ObservableProperty] private bool _joins;
    [ObservableProperty] private double _percent;
    [ObservableProperty] private string _percentText = "";
    [ObservableProperty] private string _progressText = "";
    [ObservableProperty] private string _speedText = "";

    [ObservableProperty] private string _cardText = "";
    [ObservableProperty] private bool _cardReady;
    [ObservableProperty] private bool _cardMissing;
    [ObservableProperty] private bool _cardInstalled;
    [ObservableProperty] private bool _cardRemembers;

    public Uri? CardAddress { get; private set; }

    public bool Checking => Phase == SyncPhase.Checking;
    public bool Offering => Phase == SyncPhase.Offer;
    public bool Installing => Phase == SyncPhase.Installing;
    public bool Busy => Phase != SyncPhase.Idle;
    public bool Minimized => Installing && !Open;

    private SyncFolder? Folder
    {
        get
        {
            if (services.TfPath is not { } tf || !Directory.Exists(tf))
                return null;
            return _folder?.ModDir == tf ? _folder : _folder = new SyncFolder(services.Paths.SyncFile, tf);
        }
    }

    public void Close()
    {
        _look?.Cancel();
        _work?.Cancel();
        _answer?.TrySetResult(Answer.Cancel);
    }

    // True when the player can join now.
    public Task<bool> PrepareAsync(ServerRow row) => RunAsync(row, joins: true, readAll: false);

    private async Task<bool> RunAsync(ServerRow row, bool joins, bool readAll)
    {
        if (row.SyncAddress is not { } address || Folder is not { } folder)
            return joins;
        if (Busy)
        {
            Open = true;
            return false;
        }
        if (joins && folder.ChoiceFor(address) == SyncChoice.Standard)
            return true;

        var work = _work = new CancellationTokenSource();
        ServerName = row.Name;
        Source = address.Host;
        Problem = null;
        Joins = joins;
        Percent = 0;
        Phase = SyncPhase.Checking;
        Message = "Checking this server's files…";
        ProgressText = "";
        _ = OpenLateAsync(work.Token);
        try
        {
            // The card's check reads the same files.
            _look?.Cancel();
            await _looking;
            var list = await ListAsync(address, fresh: true, work.Token);
            if (list.Name.Length > 0)
                ServerName = list.Name;
            var plan = await CheckAsync(folder, list, readAll, work.Token);
            if (plan.Ready)
            {
                if (!joins)
                    main.Notify(readAll ? $"All {Format.Plural(plan.Total, "file", "files")} match the server's." : "You already have everything this server needs.");
                if (!services.GameRunning)
                    await Task.Run(() => folder.Remove(address, keep: list), CancellationToken.None);
                return Joins;
            }

            var free = folder.FreeSpace();
            var fits = free >= plan.Size + SpareSpace;
            if (!fits || (joins && folder.ChoiceFor(address) != SyncChoice.Install))
            {
                switch (await AskAsync(plan, free, fits))
                {
                    case Answer.Cancel:
                        return false;
                    case Answer.Standard:
                        if (Remember)
                            folder.Remember(address, SyncChoice.Standard);
                        return Joins;
                }
                if (Remember)
                    folder.Remember(address, SyncChoice.Install);
            }

            var failed = await InstallAsync(folder, address, plan, work.Token);
            if (failed > 0)
                main.Notify($"{Format.Plural(failed, "file", "files")} couldn't be installed. The game downloads what's missing when you join.", isError: true);
            else if (!services.GameRunning)
                await Task.Run(() => folder.Remove(address, keep: list), CancellationToken.None);
            if (!Joins && failed == 0)
                main.Notify($"{ServerName} is ready. You can join whenever you want.");
            return Joins;
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested)
        {
            if (Installing)
                main.Notify("Installation stopped. The files that finished were kept.");
            return false;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Eternal Sync {address}: {e.Message}");
            main.Notify(joins
                ? "Eternal Sync isn't answering for this server, so the game will download the files itself."
                : "Eternal Sync isn't answering for this server. Try again in a few minutes.", isError: !joins);
            return joins;
        }
        finally
        {
            work.Dispose();
            _work = null;
            Open = false;
            Phase = SyncPhase.Idle;
            if (_card is { } card)
                _ = ShowAsync(card);
        }
    }

    // A check that finds nothing to do is over before a window would be readable.
    private async Task OpenLateAsync(CancellationToken cancellation)
    {
        try
        {
            await Task.Delay(CheckShownAfter, cancellation);
            if (Checking)
                Open = true;
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task<SyncList> ListAsync(Uri address, bool fresh, CancellationToken cancellation)
    {
        if (!fresh && _lists.TryGetValue(address, out var known) && Stopwatch.GetElapsedTime(known.At) < ListAge)
            return known.List;
        var list = await EternalSync.FetchAsync(Http.NoRedirects, address, cancellation);
        _lists[address] = (list, Stopwatch.GetTimestamp());
        return list;
    }

    private async Task<SyncPlan> CheckAsync(SyncFolder folder, SyncList list, bool readAll, CancellationToken cancellation)
    {
        var read = new Counter();
        var check = Task.Run(() => folder.CheckAsync(list, readAll, read, cancellation), cancellation);
        while (!check.IsCompleted)
        {
            Percent = 100.0 * read.Value / Math.Max(1, list.Size);
            ProgressText = $"{Format.Size(read.Value)} of {Format.Size(list.Size)} checked";
            await Task.WhenAny(check, Task.Delay(200, CancellationToken.None));
        }
        return await check;
    }

    private async Task<Answer> AskAsync(SyncPlan plan, long free, bool fits)
    {
        var update = plan.Missing.Count < plan.Total;
        Message = update
            ? $"This server is compatible with Eternal Sync. {Format.Plural(plan.Missing.Count, "file is", "files are")} new or changed since you last had them."
            : $"This server is compatible with Eternal Sync, which installs everything you need to play on it: {Format.Plural(plan.Total, "file", "files")} with its maps, models and sounds.";
        DownloadSize = Format.Size(plan.Bytes);
        DiskSize = $"{Format.Size(plan.Size)} ({Format.Size(free)} free)";
        Problem = fits ? null : $"Free up {Format.Size(plan.Size + SpareSpace - free)} on the game's drive to install them.";
        Percent = 0;
        Remember = false;
        _answer = new TaskCompletionSource<Answer>();
        Phase = SyncPhase.Offer;
        Open = true;
        try
        {
            return await _answer.Task;
        }
        finally
        {
            _answer = null;
        }
    }

    private async Task<int> InstallAsync(SyncFolder folder, Uri address, SyncPlan plan, CancellationToken cancellation)
    {
        var arrived = new Counter();
        var finished = new Counter();
        Message = "";
        Percent = 0;
        Phase = SyncPhase.Installing;
        Open = true;
        var install = Task.Run(() => folder.InstallAsync(Http.Downloads, address, plan, arrived, finished, cancellation), cancellation);
        var speed = new Speed();
        while (!install.IsCompleted)
        {
            var now = arrived.Value;
            var rate = speed.At(now);
            Percent = 100.0 * now / plan.Bytes;
            PercentText = $"{(int)Percent}%";
            ProgressText = $"{Format.Size(now)} of {Format.Size(plan.Bytes)} · {finished.Value:N0} of {Format.Plural(plan.Missing.Count, "file", "files")}";
            SpeedText = rate < 1 ? "" : $"{Format.Size((long)rate)}/s · {TimeLeft((plan.Bytes - now) / rate)}";
            await Task.WhenAny(install, Task.Delay(200, CancellationToken.None));
        }
        return await install;
    }

    internal static string TimeLeft(double seconds) => seconds switch
    {
        < 10 => "a few seconds left",
        < 60 => $"{(int)seconds} s left",
        < 3600 => $"{(int)Math.Ceiling(seconds / 60)} min left",
        _ => $"{(seconds / 3600).ToString("0.#", CultureInfo.InvariantCulture)} h left",
    };

    [RelayCommand]
    private void Install()
    {
        if (Problem is null)
            _answer?.TrySetResult(Answer.Install);
    }

    [RelayCommand]
    private void UseStandard() => _answer?.TrySetResult(Answer.Standard);

    // Escape and the button on the left: leave the offer, or stop the work.
    [RelayCommand]
    private void Cancel()
    {
        if (_answer is { } answer)
            answer.TrySetResult(Answer.Cancel);
        else
            _work?.Cancel();
    }

    [RelayCommand]
    private void Minimize() => Open = false;

    [RelayCommand]
    private void Restore() => Open = true;

    // The card of the selected server.
    public Task ShowAsync(ServerRow? row) => _looking = LookAsync(row);

    private async Task LookAsync(ServerRow? row)
    {
        _look?.Cancel();
        _card = row;
        CardAddress = row?.SyncAddress;
        CardReady = CardMissing = CardInstalled = CardRemembers = false;
        CardText = "Checking what you already have…";
        if (CardAddress is not { } address || Folder is not { } folder || Busy)
            return;
        CardRemembers = folder.ChoiceFor(address) != SyncChoice.Ask;
        CardInstalled = folder.HasInstalled(address);
        var look = _look = new CancellationTokenSource();
        try
        {
            var list = await ListAsync(address, fresh: false, look.Token);
            var plan = await Task.Run(() => folder.CheckAsync(list, false, null, look.Token), look.Token);
            if (look.IsCancellationRequested)
                return;
            CardReady = plan.Ready;
            CardMissing = !plan.Ready;
            CardText = plan.Ready
                ? $"Installed: {Format.Plural(plan.Total, "file", "files")}, {Format.Size(list.Size)}."
                : plan.Missing.Count == plan.Total
                    ? $"{Format.Plural(plan.Total, "file", "files")}, {Format.Size(plan.Bytes)} to download."
                    : $"{Format.Plural(plan.Missing.Count, "file", "files")} missing, {Format.Size(plan.Bytes)} to download.";
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            if (!look.IsCancellationRequested)
                CardText = "The server's file list isn't answering right now.";
        }
    }

    [RelayCommand]
    private async Task InstallOnlyAsync()
    {
        if (_card is { } row && await RunAsync(row, joins: false, readAll: false))
            await main.Servers.JoinPreparedAsync(row);
    }

    [RelayCommand]
    private async Task VerifyAsync()
    {
        if (_card is { } row && await RunAsync(row, joins: false, readAll: true))
            await main.Servers.JoinPreparedAsync(row);
    }

    [RelayCommand]
    private async Task RemoveAsync()
    {
        if (Busy || _card is not { SyncAddress: { } address } row || Folder is not { } folder)
            return;
        if (services.GameRunning)
        {
            main.Notify($"Close {services.GameInfo.ShortName} before removing a server's files.", isError: true);
            return;
        }
        if (!await main.ConfirmAsync("Remove this server's files?",
                $"Everything Eternal Sync installed for {row.Name} is deleted. Files you already had, and the ones other servers use, stay.",
                confirm: "Remove", danger: true))
            return;
        var freed = await Task.Run(() => folder.Remove(address));
        main.Notify($"Removed {Format.Size(freed)}.");
        await ShowAsync(row);
    }

    [RelayCommand]
    private void ForgetChoice()
    {
        if (_card?.SyncAddress is not { } address || Folder is not { } folder)
            return;
        folder.Remember(address, SyncChoice.Ask);
        CardRemembers = false;
    }

    private sealed class Counter : IProgress<long>, IProgress<int>
    {
        private long _value;
        public long Value => Interlocked.Read(ref _value);
        public void Report(long value) => Interlocked.Add(ref _value, value);
        public void Report(int value) => Interlocked.Add(ref _value, value);
    }

    // Average over the last five seconds.
    private sealed class Speed
    {
        private readonly Queue<(long At, long Bytes)> _samples = new();

        public double At(long bytes)
        {
            _samples.Enqueue((Stopwatch.GetTimestamp(), bytes));
            while (_samples.Count > 2 && Stopwatch.GetElapsedTime(_samples.Peek().At) > TimeSpan.FromSeconds(5))
                _samples.Dequeue();
            var (at, first) = _samples.Peek();
            var elapsed = Stopwatch.GetElapsedTime(at).TotalSeconds;
            return elapsed < 0.5 ? 0 : Math.Max(0, (bytes - first) / elapsed);
        }
    }
}
