namespace Eternal.App.ViewModels;

// Something on screen that stays while the player is looking at it or using it.
public interface IHoldable
{
    bool Held { set; }
}

// Runs out after length unless held, then calls done once, on the thread that created it.
public sealed class Countdown
{
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(250);
    private readonly CancellationTokenSource _stop = new();

    public Countdown(TimeSpan length, Action done) => _ = RunAsync(length, done);

    public bool Held { get; set; }

    public void Stop() => _stop.Cancel();

    private async Task RunAsync(TimeSpan left, Action done)
    {
        try
        {
            while (left > TimeSpan.Zero)
            {
                await Task.Delay(Step, _stop.Token);
                if (!Held)
                    left -= Step;
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
        done();
    }

    // Long enough to read the message: errors stay a little longer than news.
    public static TimeSpan ToRead(string message, bool isError) =>
        TimeSpan.FromSeconds(Math.Clamp(4 + message.Length / 18.0, 5, 12) + (isError ? 4 : 0));
}
