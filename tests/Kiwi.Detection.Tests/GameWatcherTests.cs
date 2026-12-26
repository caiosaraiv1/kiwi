using Kiwi.Core.Contracts;
using Kiwi.Core.Models;

namespace Kiwi.Detection.Tests;

public sealed class GameWatcherTests
{
    private const string Rdr2 = @"C:\Steam\steamapps\common\Red Dead Redemption 2\RDR2.exe";
    private const string Ds4 = @"C:\Downloads\DS4Windows\DS4Windows.exe";
    private const string LeagueClient = @"C:\Riot Games\League of Legends\LeagueClientUx.exe";
    private const string League = @"C:\Riot Games\League of Legends\Game\League of Legends.exe";
    private const string Notepad = @"C:\Windows\notepad.exe";
    private const string Explorer = @"C:\Windows\explorer.exe";

    private readonly FakeSystem _system = new();
    private readonly FakeSettings _settings = new();
    private readonly FakeTime _time = new();
    private readonly HashSet<string> _windowsList = new(StringComparer.OrdinalIgnoreCase) { Ds4, LeagueClient, League };
    private readonly List<GameFolder> _folders =
    [
        new(@"C:\Steam\steamapps\common\", null),
        new(@"C:\Steam\steamapps\common\Red Dead Redemption 2\", "Red Dead Redemption 2"),
    ];

    private readonly GameWatcher _watcher;
    private int _loads;

    public GameWatcherTests() => _watcher = new GameWatcher(_system, Load, _settings, _time);

    private GameList Load()
    {
        _loads++;
        return new GameList(new HashSet<string>(_windowsList, _windowsList.Comparer), [.. _folders]);
    }

    private List<GameEvent> Scan()
    {
        var events = new List<GameEvent>();
        _watcher.Scan(events);
        return events;
    }

    private List<GameEvent> Focus(int process)
    {
        _system.Foreground = process;
        var events = new List<GameEvent>();
        _watcher.UpdateFocus(events);
        return events;
    }

    private static string[] Describe(IEnumerable<GameEvent> events) =>
    [
        .. events.Select(e => e switch
        {
            GameStarted => $"start {e.Game.ProcessId}",
            GameExited => $"exit {e.Game.ProcessId}",
            GameFocusChanged focus => $"{(focus.IsForeground ? "focus" : "blur")} {e.Game.ProcessId}",
            _ => "?",
        }),
    ];

    private static RunningGame Started(List<GameEvent> events) => Assert.Single(events.OfType<GameStarted>()).Game;

    [Fact]
    public void Reports_an_already_open_game_first_with_its_focus()
    {
        _system.Start(10, Rdr2);
        _system.Foreground = 10;

        var events = Scan();

        Assert.Equal(["start 10", "focus 10"], Describe(events));
        Assert.Equal(new RunningGame(new Game(Rdr2, "x"), 10, IsOnline: false), events[0].Game);
        Assert.Equal("Red Dead Redemption 2", events[0].Game.Game.Name);
        Assert.Empty(Scan());
    }

    [Fact]
    public void Reports_start_focus_changes_and_exit_in_order()
    {
        Assert.Empty(Scan());

        _system.Start(10, Rdr2);
        _system.Start(20, Notepad);
        Assert.Equal(["start 10", "blur 10"], Describe(Scan()));
        Assert.Equal(["focus 10"], Describe(Focus(10)));
        Assert.Empty(Focus(10));
        Assert.Equal(["blur 10"], Describe(Focus(20)));
        Assert.Equal(["focus 10"], Describe(Focus(10)));

        _system.Exit(10);
        Assert.Equal(["exit 10"], Describe(Scan()));
        Assert.Empty(Scan());
    }

    [Fact]
    public void Switching_games_reports_the_loss_before_the_gain()
    {
        _system.Start(10, Rdr2);
        _system.Start(11, League);
        Scan();
        Focus(10);

        Assert.Equal(["blur 10", "focus 11"], Describe(Focus(11)));
    }

    [Theory]
    [InlineData(Ds4)]
    [InlineData(LeagueClient)]
    [InlineData(@"C:\Steam\steamapps\common\Some Game\UnityCrashHandler64.exe")]
    [InlineData(@"C:\Steam\steamapps\common\wallpaper_engine\wallpaper64.exe")]
    public void A_known_non_game_is_not_a_game_even_when_a_list_says_so(string path)
    {
        _system.Start(10, path);

        Assert.Empty(Scan());
    }

    [Fact]
    public void Include_overrides_the_non_game_list()
    {
        _settings.SetRule(Ds4, DetectionRule.Include);
        _system.Start(10, Ds4);

        Assert.Equal(["start 10", "blur 10"], Describe(Scan()));
    }

    [Fact]
    public void Ignore_wins_over_the_automatic_layers()
    {
        _settings.SetRule(Rdr2, DetectionRule.Ignore);
        _system.Start(10, Rdr2);

        Assert.Empty(Scan());
    }

    [Fact]
    public void The_launcher_is_skipped_and_the_game_is_reported()
    {
        _system.Start(10, LeagueClient);
        _system.Start(11, League, parent: 10);

        var game = Started(Scan());

        Assert.Equal(11, game.ProcessId);
        Assert.True(game.IsOnline);
    }

    [Fact]
    public void An_automatic_match_needs_a_visible_window()
    {
        _system.Start(10, Rdr2, window: false);
        Assert.Empty(Scan());

        _system.ShowWindow(10);
        Assert.Equal(["start 10", "blur 10"], Describe(Scan()));
    }

    [Fact]
    public void Include_saved_for_a_running_app_reports_it_on_the_next_scan()
    {
        _system.Start(10, Notepad);
        Assert.Empty(Scan());

        _settings.SetRule(Notepad, DetectionRule.Include);

        Assert.Equal(["start 10", "blur 10"], Describe(Scan()));
    }

    [Fact]
    public void Include_needs_no_window_when_the_app_appears()
    {
        _settings.SetRule(Notepad, DetectionRule.Include);
        _system.Start(10, Notepad, window: false);

        Assert.Equal(["start 10", "blur 10"], Describe(Scan()));
    }

    [Fact]
    public void Ignoring_a_reported_game_ends_it_and_including_it_reports_it_again()
    {
        _system.Start(10, Rdr2);
        Scan();

        _settings.SetRule(Rdr2, DetectionRule.Ignore);
        Assert.Equal(["exit 10"], Describe(Scan()));

        _settings.SetRule(Rdr2, DetectionRule.Include);
        Assert.Equal(["start 10", "blur 10"], Describe(Scan()));
    }

    [Fact]
    public void Only_one_session_per_executable_and_a_restart_is_a_new_one()
    {
        _system.Start(9, Rdr2, window: false);
        _system.Start(10, Rdr2);
        Assert.Equal(["start 10", "blur 10"], Describe(Scan()));

        _system.Start(11, Rdr2);
        Assert.Empty(Scan());

        _system.Exit(10);
        Assert.Equal(["exit 10", "start 11", "blur 11"], Describe(Scan()));
    }

    [Fact]
    public void A_reused_process_id_does_not_keep_the_game_open()
    {
        _system.Start(10, Rdr2);
        Scan();

        _system.Exit(10);
        _system.Start(10, Notepad);

        Assert.Equal(["exit 10"], Describe(Scan()));
    }

    [Fact]
    public void A_reused_process_id_can_be_a_new_game()
    {
        _system.Start(10, Notepad);
        Scan();

        _system.Exit(10);
        _system.Start(10, Rdr2);

        Assert.Equal(["start 10", "blur 10"], Describe(Scan()));
    }

    [Fact]
    public void A_child_in_the_game_folder_keeps_the_game_in_the_foreground()
    {
        _system.Start(10, Rdr2);
        _system.Start(11, @"C:\Steam\steamapps\common\Red Dead Redemption 2\bin\render.exe", window: false, parent: 10);
        _system.Start(12, Notepad, parent: 10);
        Scan();

        Assert.Equal(["focus 10"], Describe(Focus(11)));
        Assert.Equal(["blur 10"], Describe(Focus(12)));
    }

    [Fact]
    public void The_path_of_a_known_process_is_read_only_once()
    {
        _system.Start(10, Notepad);
        _system.Start(11, Explorer, window: false);

        Scan();
        Scan();
        Scan();

        Assert.Equal([10, 11], _system.PathQueries.Order());
    }

    [Fact]
    public void The_lists_are_read_again_after_a_while()
    {
        _system.Start(10, Notepad);
        Assert.Empty(Scan());

        _windowsList.Add(Notepad);
        _time.Advance(TimeSpan.FromSeconds(29));
        Assert.Empty(Scan());

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(["start 10", "blur 10"], Describe(Scan()));
        Assert.Equal(2, _loads);
    }

    [Theory]
    [InlineData("Some Game", "Some Game")]
    [InlineData(null, "game")]
    [InlineData("Unreal Engine", "game")]
    public void Without_a_store_title_the_name_comes_from_the_file(string? product, string expected)
    {
        const string Path = @"C:\Steam\steamapps\common\Other\game.exe";
        if (product is not null)
        {
            _system.ProductNames[Path] = product;
        }

        _system.Start(10, Path);

        Assert.Equal(expected, Started(Scan()).Game.Name);
    }

    [Fact]
    public void The_java_of_minecraft_is_called_minecraft()
    {
        const string Java = @"C:\Users\a\AppData\Roaming\.minecraft\runtime\bin\javaw.exe";
        _windowsList.Add(Java);
        _system.ProductNames[Java] = "OpenJDK Platform binary";
        _system.Start(10, Java);

        Assert.Equal("Minecraft", Started(Scan()).Game.Name);
    }

    [Fact]
    public void The_foreground_app_is_whatever_is_in_front()
    {
        _system.ProductNames[Notepad] = "Bloco de Notas";
        _system.Start(10, Notepad);
        _system.Foreground = 10;

        var app = _watcher.GetForegroundApp();

        Assert.Equal(new Game(Notepad, "x"), app);
        Assert.Equal("Bloco de Notas", app!.Name);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(4000)]
    public void The_tray_menu_does_not_hide_the_app_that_was_in_front(int shellOrKiwi)
    {
        _system.Start(10, Notepad);
        _system.Start(20, Explorer);
        _system.Start(4000, @"C:\Kiwi\Kiwi.exe");
        Scan();
        Focus(10);
        Focus(shellOrKiwi);

        Assert.Equal(Notepad, _watcher.GetForegroundApp()?.ExecutablePath);
    }

    [Fact]
    public void No_foreground_window_gives_no_app() => Assert.Null(_watcher.GetForegroundApp());

    [Fact]
    public async Task Watching_reports_open_games_at_once_and_ends_when_cancelled()
    {
        _system.Start(10, Rdr2);
        using var cancellation = new CancellationTokenSource();
        var events = new List<GameEvent>();

        await foreach (var gameEvent in new GameDetector(_watcher).WatchAsync(cancellation.Token))
        {
            events.Add(gameEvent);
            if (events.Count == 2)
            {
                await cancellation.CancelAsync();
            }
        }

        Assert.Equal(["start 10", "blur 10"], Describe(events));
    }
}
