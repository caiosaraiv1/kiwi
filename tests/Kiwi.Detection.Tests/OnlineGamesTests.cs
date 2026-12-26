namespace Kiwi.Detection.Tests;

public sealed class OnlineGamesTests
{
    [Theory]
    [InlineData(@"C:\Program Files (x86)\Overwatch\_retail_\Overwatch.exe", true)]
    [InlineData(@"C:\Riot Games\League of Legends\Game\league of legends.exe", true)]
    [InlineData(@"C:\Roblox\Versions\v1\RobloxPlayerBeta.exe", true)]
    [InlineData(@"C:\FiveM\cache\subprocess\FiveM_b3095_GTAProcess.exe", true)]
    [InlineData(@"C:\Epic\TheFinals\Discovery\Binaries\Win64\Discovery.exe", true)]
    [InlineData(@"C:\Steam\steamapps\common\THE FINALS\Discovery\Binaries\Win64\Discovery.exe", true)]
    [InlineData(@"C:\Program Files\Something\Discovery.exe", false)]
    [InlineData(@"C:\Program Files\Something\client.exe", false)]
    [InlineData(@"C:\Users\a\AppData\Local\Tibia\packages\Tibia\bin\client.exe", true)]
    [InlineData(@"C:\Epic\ARKSurvivalEvolved\ShooterGame\Binaries\Win64\ShooterGame.exe", true)]
    [InlineData(@"C:\Games\Dark Park\ShooterGame.exe", false)]
    [InlineData(@"C:\Steam\steamapps\common\Red Dead Redemption 2\RDR2.exe", false)]
    [InlineData(@"C:\Java\bin\javaw.exe", false)]
    public void Knows_online_games_by_their_executable(string path, bool online) =>
        Assert.Equal(online, OnlineGames.Contains(path));
}
