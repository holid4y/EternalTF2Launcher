using Eternal.App.ViewModels;
using Xunit;

namespace Eternal.Core.Tests;

public sealed class AppViewModelTests
{
    [Fact]
    public void Deleting_many_mods_names_the_first_five_and_counts_the_rest()
    {
        Assert.Equal("Delete 1 mod from your library: Skybox? The original files you imported are not touched.",
            ModSelectionViewModel.RemovalPrompt(["Skybox"]));
        Assert.Equal("Delete 7 mods from your library: A, B, C, D, E and 2 more? The original files you imported are not touched.",
            ModSelectionViewModel.RemovalPrompt(["A", "B", "C", "D", "E", "F", "G"]));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(-3, "0:00")]
    [InlineData(65.9, "1:05")]
    [InlineData(3600, "60:00")]
    public void Preview_clock(double seconds, string text) => Assert.Equal(text, AudioPreviewViewModel.Clock(seconds));
}
