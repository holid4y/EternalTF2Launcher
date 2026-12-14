using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eternal.Core;
using Eternal.Core.Logging;
using Eternal.Core.Servers;

namespace Eternal.App.ViewModels;

// Servers tagged "eternalpack" publish their files (ServerContent): the launcher gets them
// before the game connects, so it loads straight in instead of downloading on the loading screen.
public sealed partial class ServersViewModel
{
    private CancellationTokenSource? _content;

    [ObservableProperty] private string? _contentText;

    public bool DownloadingContent => _content is not null;

    // False when the player stopped the download: then nothing joins.
    private async Task<bool> PrepareContentAsync(ServerRow row)
    {
        if (_services.TfPath is not { } tf || !Directory.Exists(tf))
            return true;
        if (_content is not null)
            return false;
        var cts = _content = new CancellationTokenSource();
        OnPropertyChanged(nameof(DownloadingContent));
        try
        {
            ContentText = "Checking the server's files…";
            var files = await ServerContent.FetchAsync(Http.Client, cts.Token);
            var plan = await Task.Run(() => ServerContent.Plan(files, tf), cts.Token);
            ContentText = null;
            if (plan.Ready)
                return true;
            if (!await _main.ConfirmAsync("Get the server's files first?",
                    $"{row.Name} uses {Format.Plural(plan.Missing.Count, "file", "files")} you don't have yet ({Format.Size(plan.Bytes)}). "
                    + "With them the game loads straight in, now and on every map change.",
                    confirm: "Download", cancel: "Join now"))
                return true;

            var counter = new Counter();
            var download = Task.Run(() => ServerContent.DownloadAsync(Http.Downloads, plan, tf, counter, cts.Token), cts.Token);
            while (!download.IsCompleted)
            {
                var done = Interlocked.Read(ref counter.Bytes);
                ContentText = $"Downloading the server's files: {Format.Size(done)} of {Format.Size(plan.Bytes)} ({done * 100 / Math.Max(1, plan.Bytes)}%)";
                await Task.WhenAny(download, Task.Delay(250, CancellationToken.None));
            }
            var failed = await download;
            if (failed > 0)
                _main.Notify($"{Format.Plural(failed, "file", "files")} didn't download. The game gets them when you join.", isError: true);
            return true;
        }
        catch (OperationCanceledException)
        {
            _main.Notify("Stopped downloading the server's files. What finished is kept.");
            return false;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or IOException or UnauthorizedAccessException)
        {
            // No list right now: the game still downloads what it needs on its own.
            Log.Warn($"Server content list: {e.Message}");
            return true;
        }
        finally
        {
            ContentText = null;
            _content = null;
            cts.Dispose();
            OnPropertyChanged(nameof(DownloadingContent));
        }
    }

    [RelayCommand]
    private void CancelContent() => _content?.Cancel();

    private sealed class Counter : IProgress<long>
    {
        public long Bytes;

        public void Report(long value) => Interlocked.Add(ref Bytes, value);
    }
}
