using Kiwi.Core.Models;
using Microsoft.Data.Sqlite;

namespace Kiwi.Storage.Tests;

public sealed class SettingsAndFileTests : TempDatabase
{
    private static readonly Game Game = new(@"C:\Jogos\Ação\jogo.exe", "Ação");

    [Fact]
    public void Settings_are_saved_and_found_ignoring_case()
    {
        var chosen = new GameSettings(DetectionRule.Include, 143.9, OnlineEnabled: true);
        var other = new Game(@"C:\JOGOS\AÇÃO\JOGO.EXE", "other");
        using (var database = Open())
        {
            Assert.Equal(GameSettings.Default, database.Get(Game));
            database.Save(Game, GameSettings.Default with { Rule = DetectionRule.Ignore });
            database.Save(other, chosen);
            Assert.Equal(chosen, database.Get(Game));
        }

        Assert.Equal(chosen, Open().Get(Game));
    }

    [Fact]
    public void Saved_games_are_listed_by_name()
    {
        var zelda = new Game(@"C:\a.exe", "Zelda");
        var ascii = new Game(@"C:\b.exe", "abzu");
        using (var database = Open())
        {
            Assert.Empty(database.GetAll());
            database.Save(zelda, GameSettings.Default);
            database.Save(ascii, GameSettings.Default with { TargetFps = 90 });
        }

        var games = Open().GetAll();
        Assert.Equal(["abzu", "Zelda"], games.Select(saved => saved.Game.Name));
        Assert.Equal(90, games[0].Settings.TargetFps);
    }

    [Fact]
    public void The_default_target_is_kept_and_only_changes_games_not_saved()
    {
        using (var database = Open())
        {
            database.Save(Game, GameSettings.Default);
            database.DefaultTargetFps = 120;
        }

        var reopened = Open();
        Assert.Equal(120, reopened.DefaultTargetFps);
        Assert.Equal(60, reopened.Get(Game).TargetFps);
        Assert.Equal(GameSettings.Default with { TargetFps = 120 }, reopened.Get(new Game(@"C:\new.exe", "new")));
    }

    [Fact]
    public void Reading_settings_does_not_allocate()
    {
        var database = Open();
        database.Save(Game, GameSettings.Default with { TargetFps = 30 });
        database.Get(Game);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) database.Get(Game);

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Creates_the_folder()
    {
        var path = Path.Combine(Path.GetDirectoryName(DatabasePath)!, "new", "kiwi.db");

        var database = Open(path);

        Assert.Null(database.SetAsidePath);
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void An_unreadable_file_is_set_aside_and_not_lost()
    {
        var garbage = new byte[10_000];
        new Random(1).NextBytes(garbage);
        File.WriteAllBytes(DatabasePath, garbage);

        var database = Open();

        Assert.NotNull(database.SetAsidePath);
        Assert.Equal(garbage, File.ReadAllBytes(database.SetAsidePath));
        database.Begin(Info());
        Assert.Single(database.GetPending());
    }

    [Fact]
    public void A_file_from_a_newer_version_is_left_alone()
    {
        Open().Dispose();
        using (var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version = 99";
            command.ExecuteNonQuery();
        }

        var before = File.ReadAllBytes(DatabasePath);

        Assert.Throws<InvalidOperationException>(() => Open());

        Assert.Equal(before, File.ReadAllBytes(DatabasePath));
    }

    [Fact]
    public void A_file_from_an_older_version_is_kept_and_marked_as_current()
    {
        var info = Info();
        var database = Open();
        database.Begin(info);
        database.Dispose();
        using var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        var current = command.ExecuteScalar();
        command.CommandText = "PRAGMA user_version = 1";
        command.ExecuteNonQuery();

        Assert.Equal(info, Assert.Single(Open().GetPending()));

        command.CommandText = "PRAGMA user_version";
        Assert.Equal(current, command.ExecuteScalar());
    }
}
