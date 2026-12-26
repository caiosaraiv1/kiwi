using Kiwi.App.Ui;
using Kiwi.Core.Models;

namespace Kiwi.App.Tests.Ui;

public class SettingsLogicTests
{
    [Fact]
    public void GamesAreSplitIntoSectionsAndIgnoredWins()
    {
        static SavedGame Saved(string name, DetectionRule rule = DetectionRule.Automatic) =>
            new(new Game($@"C:\Games\{name}.exe", name), GameSettings.Default with { Rule = rule });

        var sections = GameSections.From(
            [Saved("a"), Saved("online"), Saved("ignored", DetectionRule.Ignore), Saved("online ignored", DetectionRule.Ignore),
                Saved("included", DetectionRule.Include)],
            game => game.Name.StartsWith("online", StringComparison.Ordinal));

        Assert.Equal(["a", "included"], sections.Games.Select(saved => saved.Game.Name));
        Assert.Equal(["online"], sections.Online.Select(saved => saved.Game.Name));
        Assert.Equal(["ignored", "online ignored"], sections.Ignored.Select(saved => saved.Game.Name));
        Assert.False(sections.IsEmpty);
        Assert.True(GameSections.From([], _ => false).IsEmpty);
    }

    [Theory]
    [InlineData(60, 65, 55)]
    [InlineData(144, 145, 140)]
    [InlineData(20, 25, 20)]
    [InlineData(500, 500, 495)]
    public void StepsGoToMultiplesWithinTheLimits(int value, int up, int down)
    {
        Assert.Equal(up, FpsTarget.Up(value));
        Assert.Equal(down, FpsTarget.Down(value));
    }

    [Theory]
    [InlineData("144", 144)]
    [InlineData(" 90 FPS ", 90)]
    [InlineData("5", 20)]
    [InlineData("1000", 500)]
    [InlineData("99999999999", 500)]
    [InlineData("", null)]
    [InlineData("FPS", null)]
    [InlineData("-30", null)]
    [InlineData("59,9", null)]
    public void TypedTargetsAreReadWithinTheLimits(string text, int? expected) => Assert.Equal(expected, FpsTarget.Parse(text));
}
