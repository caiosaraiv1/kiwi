using Kiwi.Core.Models;

namespace Kiwi.Core.Tests;

public class GameTests
{
    [Fact]
    public void Same_path_is_the_same_game_whatever_the_case_and_name()
    {
        var game = new Game(@"C:\Games\Game.exe", "Game");
        var other = new Game(@"c:\games\GAME.EXE", "Other name");

        Assert.Equal(game, other);
        Assert.True(game == other);
        Assert.Equal(game.GetHashCode(), other.GetHashCode());
    }

    [Fact]
    public void Different_paths_are_different_games()
    {
        var game = new Game(@"C:\Games\Game.exe", "Game");

        Assert.NotEqual(game, new Game(@"C:\Other\Game.exe", "Game"));
        Assert.False(game.Equals(null));
    }
}
