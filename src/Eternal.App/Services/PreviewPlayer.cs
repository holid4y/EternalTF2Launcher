using Eternal.Core;
using Eternal.Core.Logging;
using Eternal.Core.Persistence;
using Eternal.Core.Sounds;
using SoundFlow.Abstracts;
using SoundFlow.Abstracts.Devices;
using SoundFlow.Components;
using SoundFlow.Enums;
using SoundFlow.Interfaces;
using SoundFlow.Metadata.Models;
using SoundFlow.Providers;
using SoundFlow.Structs;

namespace Eternal.App.Services;

// Plays one sound at a time: a GameBanana preview or a local file. The output device is only open while something
// plays.
public sealed class PreviewPlayer(DiskCache cache)
{
    private readonly object _gate = new();
    private AudioPlaybackDevice? _device;
    private SoundPlayer? _player;
    private ISoundDataProvider? _provider;
    private long _generation;
    private float _volume = 0.7f;
    private float _gain = 1f;
    private const int MaxDownloadBytes = 32 * 1024 * 1024;
    public const long CacheBudget = 128L * 1024 * 1024;

    public string? PlayingUrl { get; private set; }

    public bool IsLoading { get; private set; }

    public bool IsPaused { get; private set; }

    public void TrimCache() => cache.Trim();

    public TimeSpan Position
    {
        get
        {
            lock (_gate)
                return _player is { } player ? TimeSpan.FromSeconds(player.Time) : TimeSpan.Zero;
        }
    }

    public TimeSpan Duration
    {
        get
        {
            lock (_gate)
                return _player is { } player ? TimeSpan.FromSeconds(player.Duration) : TimeSpan.Zero;
        }
    }

    // From 0 to 1. Applies straight away to whatever is playing.
    public double Volume
    {
        get => _volume;
        set
        {
            lock (_gate)
            {
                _volume = (float)Math.Clamp(value, 0, 1);
                _player?.Volume = _volume * _gain;
            }
        }
    }

    public event Action? Changed;

    // Starts source, a URL or a file path, or stops it if it is already playing. gain: Applied on top of the
    // preview volume, so a sound can be heard as loud as it will be in game.
    public void Toggle(string source, double gain = 1)
    {
        long generation;
        lock (_gate)
        {
            var same = PlayingUrl == source;
            Release();
            if (same)
            {
                Changed?.Invoke();
                return;
            }
            PlayingUrl = source;
            IsLoading = true;
            _gain = (float)Math.Clamp(gain, 0, 8);
            generation = ++_generation;
        }
        Changed?.Invoke();
        _ = Task.Run(() => StartAsync(source, generation));
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (PlayingUrl is null)
                return;
            Release();
        }
        Changed?.Invoke();
    }

    public void Pause()
    {
        lock (_gate)
        {
            if (_player is not { } player || IsPaused)
                return;
            player.Pause();
            IsPaused = true;
        }
        Changed?.Invoke();
    }

    public void Resume()
    {
        lock (_gate)
        {
            if (_player is not { } player || !IsPaused)
                return;
            player.Play();
            IsPaused = false;
        }
        Changed?.Invoke();
    }

    public void Seek(TimeSpan position)
    {
        lock (_gate)
        {
            if (_player is not { } player || !player.DataProvider.CanSeek)
                return;
            player.Seek(TimeSpan.FromSeconds(Math.Clamp(position.TotalSeconds, 0, player.Duration)), SeekOrigin.Begin);
        }
        Changed?.Invoke();
    }

    // SoundFlow mixes in 32-bit float whatever the source is, so that is what the device is opened with.
    public static AudioFormat OutputFormat(int channels, int sampleRate) => new()
    {
        Format = SampleFormat.F32,
        Channels = channels > 0 ? channels : 2,
        SampleRate = sampleRate > 0 ? sampleRate : 44100,
    };

    private async Task<AssetDataProvider> OpenAsync(AudioEngine engine, string source)
    {
        if (!source.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return new AssetDataProvider(engine, source, new ReadOptions());
        if (cache.Find(source) is { } cached)
            return new AssetDataProvider(engine, cached, new ReadOptions());

        using var response = await Http.Client.GetAsync(source, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes = await Http.ReadCappedAsync(response.Content, MaxDownloadBytes, CancellationToken.None).ConfigureAwait(false);
        var provider = new AssetDataProvider(engine, bytes, new ReadOptions());
        try
        {
            await cache.StoreAsync(source, bytes).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Debug($"Preview not cached: {ex.Message}");
        }
        return provider;
    }

    private async Task StartAsync(string source, long generation)
    {
        ISoundDataProvider? provider = null;
        try
        {
            var engine = CustomSoundDecoder.Engine;
            // Decoded before the device opens: an error inside the audio callback can't be caught and ends the process.
            provider = await OpenAsync(engine, source).ConfigureAwait(false);
            var format = OutputFormat(provider.FormatInfo?.ChannelCount ?? 0, provider.SampleRate);
            lock (_gate)
            {
                if (generation != _generation || PlayingUrl != source)
                {
                    provider.Dispose();
                    return;
                }
                var device = _device = engine.InitializePlaybackDevice(null, format);
                var player = _player = new SoundPlayer(engine, format, provider);
                _provider = provider;
                player.PlaybackEnded += (_, _) => ThreadPool.QueueUserWorkItem(_ => Finished(generation));
                player.Volume = _volume * _gain;
                device.MasterMixer.AddComponent(player);
                device.Start();
                player.Play();
                IsLoading = false;
            }
            Changed?.Invoke();
        }
        catch (Exception ex)
        {
            Log.Warn($"Couldn't play the preview {source}", ex);
            provider?.Dispose();
            lock (_gate)
            {
                if (generation != _generation)
                    return;
                Release();
            }
            Changed?.Invoke();
        }
    }

    private void Finished(long generation)
    {
        lock (_gate)
        {
            if (generation != _generation)
                return;
            Release();
        }
        Changed?.Invoke();
    }

    // Runs under the gate. The device goes first, so its audio thread can't read what is being disposed.
    private void Release()
    {
        _generation++;
        var (device, player, provider) = (_device, _player, _provider);
        (_device, _player, _provider) = (null, null, null);
        PlayingUrl = null;
        IsLoading = false;
        IsPaused = false;
        Quietly(() => device?.Stop());
        Quietly(() => player?.Stop());
        Quietly(() => device?.Dispose());
        Quietly(() => player?.Dispose());
        Quietly(() => provider?.Dispose());
    }

    // A sound that ended on its own can already be torn down. The rest still has to be let go.
    private void Quietly(Action release)
    {
        try
        {
            release();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or SoundFlow.Exceptions.BackendException)
        {
            Log.Debug($"Stopping the preview: {ex.Message}");
        }
    }
}
