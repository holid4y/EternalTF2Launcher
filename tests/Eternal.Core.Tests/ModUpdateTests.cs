using Eternal.Core.GameBanana;
using Eternal.Core.Mods;
using Xunit;

namespace Eternal.Core.Tests;

public sealed class ModUpdateTests
{
    private static readonly DateTimeOffset Day = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static SubmissionFile File(long id, DateTimeOffset added, FileScan scan = FileScan.Clean) =>
        new(id, $"f{id}.zip", 100, null, added, 0, null, scan);

    private static SubmissionDetails Page(long submission, params SubmissionFile[] files) =>
        new(new Submission(submission, Section.Mods, "Skybox", "a", null, "", Day, 0, 0, false, false, false), "", [], null, 0, null, files);

    private static ModEntry Entry(string name, string? source) => new() { Name = name, Source = source };

    [Theory]
    [InlineData("gamebanana:12:34", 12L, 34L, Section.Mods)]
    [InlineData("gamebanana-sound:5:6", 5L, 6L, Section.Sounds)]
    public void Sources_are_read(string source, long submission, long file, Section section) =>
        Assert.Equal((section, submission, file), ModUpdates.ParseSource(source));

    [Theory]
    [InlineData(null)]
    [InlineData("gamebanana:12:")]
    [InlineData("gamebanana:-1:3")]
    [InlineData("steam:12:34")]
    [InlineData("gamebanana:1:2:3")]
    public void Other_sources_are_not(string? source) => Assert.Null(ModUpdates.ParseSource(source));

    [Fact]
    public void A_file_added_well_after_the_installed_one_is_an_update()
    {
        var update = ModUpdates.Find(Entry("Skybox", "gamebanana:12:1"), Page(12, File(1, Day), File(2, Day.AddDays(3))));
        Assert.Equal((2L, "Skybox"), (update?.File.Id, update?.ModName));
    }

    [Fact]
    public void A_variant_uploaded_with_the_installed_file_is_not()
    {
        Assert.Null(ModUpdates.Find(Entry("Skybox", "gamebanana:12:1"), Page(12, File(1, Day), File(2, Day.AddMinutes(5)))));
        Assert.Null(ModUpdates.Find(Entry("Skybox", "gamebanana:12:2"), Page(12, File(1, Day), File(2, Day.AddDays(3)))));
    }

    [Fact]
    public void A_newer_file_still_being_scanned_waits()
    {
        Assert.Null(ModUpdates.Find(Entry("Skybox", "gamebanana:12:1"), Page(12, File(1, Day), File(2, Day.AddDays(3), FileScan.Pending))));
    }

    [Fact]
    public void An_installed_file_that_was_taken_down_is_replaced_by_the_newest()
    {
        Assert.Equal(9, ModUpdates.Find(Entry("Skybox", "gamebanana:12:1"), Page(12, File(9, Day)))?.File.Id);
    }

    [Fact]
    public async Task Each_submission_is_asked_once_and_a_failing_page_is_skipped()
    {
        var asked = new List<long>();
        var found = await ModUpdates.CheckAsync(
            [Entry("A", "gamebanana:12:1"), Entry("A part", "gamebanana:12:1"), Entry("Gone", "gamebanana:13:1"), Entry("Mine", null)],
            (_, id, _) =>
            {
                lock (asked)
                    asked.Add(id);
                return id == 13 ? throw new GameBananaException("gone") : Task.FromResult(Page(12, File(1, Day), File(2, Day.AddDays(2))));
            },
            CancellationToken.None);

        Assert.Equal([12L, 13L], asked.Order());
        Assert.Equal(["A", "A part"], found.Select(u => u.ModName));
    }
}
