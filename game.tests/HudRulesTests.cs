using System.Linq;
using Samjae.Core;
using Samjae.Core.Tests;
using Samjae.Game;
using Xunit;
using static Samjae.Game.Tests.Field;

namespace Samjae.Game.Tests;

/// <summary>What the command buttons offer and what the selection panel says.</summary>
public sealed class HudRulesTests
{
    private static CommandPanel PanelOf(Field field) => new(field.Session, field.Input, new Hotkeys(field.Session.Simulation.Content));

    private static PanelButton? Find<T>(Field field) where T : GameAction => PanelOf(field).Buttons().FirstOrDefault(button => button?.Action is T);

    private static InputNotice BlockedTrain(Field field, string type) =>
        PanelOf(field).Buttons().Single(button => button?.Action == new GameAction.Train(type))!.Blocked;

    [Fact]
    public void Nothing_selected_offers_nothing()
    {
        Assert.All(PanelOf(Standard()).Buttons(), Assert.Null);
        Assert.Null(SelectionInfo.Summarise(Standard().Session.Simulation, Standard().Input.Selection));
    }

    [Fact]
    public void Soldiers_get_orders_and_only_workers_get_buildings()
    {
        Field field = Standard();
        field.Select(Gunner);
        Assert.Equal(new[] { "M", "A", "P", "H" }, PanelOf(field).Buttons().Where(b => b != null).Select(b => b!.Key));
        field.Select(Gunner, Worker, Hall);
        Assert.Equal(new[] { "M", "A", "P", "H", "B", "R", "G" }, PanelOf(field).Buttons().Where(b => b != null).Select(b => b!.Key));
        Assert.Equal(75, PanelOf(field).Buttons()[5]!.Ore);
    }

    [Fact]
    public void A_hall_offers_training_research_and_rally()
    {
        Field field = Standard();
        field.Select(Hall);
        Assert.Equal(new[] { "U", "I", "O", "L", "S", "T", "Y" }, PanelOf(field).Buttons().Where(b => b != null).Select(b => b!.Key));
        Assert.Equal(InputNotice.NothingToCancel, Find<GameAction.CancelTrain>(field)!.Blocked);
    }

    [Fact]
    public void The_armed_mode_lights_its_button_and_offers_escape()
    {
        Field field = Standard();
        field.Select(Worker);
        Assert.Null(Find<GameAction.Escape>(field));
        field.Input.Perform(new GameAction.ArmBuild("granary"));
        PanelButton lit = Assert.Single(PanelOf(field).Buttons(), button => button is { Active: true })!;
        Assert.Equal(new GameAction.ArmBuild("granary"), lit.Action);
        Assert.NotNull(Find<GameAction.Escape>(field));
    }

    [Fact]
    public void Buttons_never_move_when_the_state_changes()
    {
        Field field = Standard();
        field.Select(Hall);
        GameAction?[] before = PanelOf(field).Buttons().Select(button => button?.Action).ToArray();
        field.Input.Perform(new GameAction.Train("gunner"));
        field.Input.Perform(new GameAction.Research("advanced_training"));
        field.Tick();
        Assert.Equal(before, PanelOf(field).Buttons().Select(button => button?.Action));
    }

    [Theory]
    [InlineData(49, InputNotice.NotEnoughResources)]
    [InlineData(50, InputNotice.None)]
    public void A_unit_is_dimmed_exactly_when_the_core_would_refuse_the_price(int ore, InputNotice expected)
    {
        var field = new Field(new[] { Building(Local, "hall", 4, 4), Unit(Enemy, "artisan", 28, 28) }, ore: ore);
        field.Select(1);
        Assert.Equal(expected, BlockedTrain(field, "gunner"));
        field.Input.Perform(new GameAction.Train("gunner"));
        field.Tick();
        Assert.Equal(expected == InputNotice.None, Assert.Single(field.LastResults).Accepted);
    }

    [Fact]
    public void A_full_queue_and_a_finished_tech_say_so()
    {
        Field field = Standard();
        field.Select(Hall);
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(InputNotice.None, BlockedTrain(field, "gunner"));
            field.Input.Perform(new GameAction.Train("gunner"));
            field.Tick();
        }

        Assert.Equal(InputNotice.QueueFull, BlockedTrain(field, "gunner"));
        field.Input.Perform(new GameAction.Research("advanced_training"));
        field.Tick(30);
        Assert.Equal(InputNotice.AlreadyResearched, Find<GameAction.Research>(field)!.Blocked);
    }

    [Fact]
    public void A_missing_requirement_is_named_before_the_price()
    {
        GameContent real = TestContent.Real;
        var content = new GameContent(
            real.Units.Select(u => u.Id == "brute" ? u with { RequiredResearchIds = new[] { "advanced_training" } } : u).ToArray(),
            real.Weapons, real.Buildings, real.Techs);
        var field = new Field(new[] { Building(Local, "hall", 4, 4), Unit(Enemy, "artisan", 28, 28) }, content, ore: 0);
        field.Select(1);
        Assert.Equal(InputNotice.MissingRequirement, BlockedTrain(field, "brute"));
    }

    [Fact]
    public void The_summary_adds_health_and_leads_with_a_unit()
    {
        var field = new Field(new[] { Building(Local, "hall", 4, 4), Unit(Local, "gunner", 10, 10), Unit(Enemy, "artisan", 28, 28) });
        field.World.Healths.Get(2).Hp = 20;
        field.Select(1, 2);
        SelectionSummary summary = SelectionInfo.Summarise(field.Session.Simulation, field.Input.Selection)!;
        Assert.Equal((2, "gunner", 2, 420, 445), (summary.Leader, summary.LeaderType, summary.Count, summary.Hp, summary.MaxHp));
    }

    [Fact]
    public void The_summary_shows_queue_progress_of_the_first_job_only()
    {
        Field field = Standard();
        field.Select(Hall);
        field.Input.Perform(new GameAction.Train("gunner")); // 1500 ms, 30 ticks
        field.Input.Perform(new GameAction.Train("brute"));
        field.Tick(15);
        SelectionSummary summary = SelectionInfo.Summarise(field.Session.Simulation, field.Input.Selection)!;
        Assert.Equal(Activity.Producing, summary.Activity);
        Assert.Equal(new[] { "gunner", "brute" }, summary.Queue.Select(entry => entry.Id));
        Assert.Equal(0.5f, summary.Queue[0].Progress, 2);
        Assert.Equal(0f, summary.Queue[1].Progress);
    }

    [Fact]
    public void Activity_follows_the_orders()
    {
        Field field = Standard();
        Activity Of(int id) => SelectionInfo.ActivityOf(field.World, id);
        Assert.Equal(Activity.Idle, Of(Worker));
        field.Select(Worker);
        field.Input.RightPress(field.On(Node));
        field.Tick();
        Assert.Equal(Activity.Gathering, Of(Worker));
        field.Input.Perform(new GameAction.Hold());
        field.Tick();
        Assert.Equal(Activity.Holding, Of(Worker));
        field.Input.RightPress(At(20, 20));
        field.Tick();
        Assert.Equal(Activity.Moving, Of(Worker));
    }

    [Fact]
    public void A_roster_click_keeps_one_and_drops_a_mode_it_cannot_serve()
    {
        Field field = Standard();
        field.Select(Gunner, Hall);
        field.Input.SelectOnly(Worker);
        Assert.Equal(new[] { Gunner, Hall }, field.Input.Selection.Ids);
        field.Input.Perform(new GameAction.ArmMove());
        field.Input.SelectOnly(Hall);
        Assert.Equal(new[] { Hall }, field.Input.Selection.Ids);
        Assert.Equal(ArmedMode.None, field.Input.Armed);
    }

    [Fact]
    public void The_menu_button_opens_pause_and_keeps_the_selection()
    {
        Field field = Standard();
        field.Select(Gunner);
        field.Input.OpenPauseOverlay();
        Assert.True(field.Input.PauseOverlayOpen);
        field.Input.Perform(new GameAction.Escape());
        Assert.Equal((false, 1), (field.Input.PauseOverlayOpen, field.Input.Selection.Ids.Count));
    }

    [Fact]
    public void Speed_changes_how_many_ticks_run_and_stops_at_both_ends()
    {
        Field field = Standard();
        field.Input.Perform(new GameAction.Faster());
        field.Input.Perform(new GameAction.Faster());
        Assert.Equal(200, field.Session.SpeedPercent);
        Assert.Equal(2, field.Session.Advance(MatchSession.TickSeconds));
        for (int i = 0; i < 20; i++)
        {
            field.Input.Perform(new GameAction.Slower());
        }

        Assert.Equal(MatchSession.Speeds[0], field.Session.SpeedPercent);
        for (int i = 0; i < 20; i++)
        {
            field.Input.Perform(new GameAction.Faster());
        }

        Assert.Equal(MatchSession.Speeds[^1], field.Session.SpeedPercent);
    }

    [Fact]
    public void Restart_is_asked_of_the_host_but_not_from_under_an_overlay()
    {
        Field field = Standard();
        int asked = 0;
        field.Input.RestartRequested += () => asked++;
        field.Input.Perform(new GameAction.Restart());
        field.Input.Perform(new GameAction.ToggleHelp());
        field.Input.Perform(new GameAction.Restart());
        Assert.Equal(1, asked);
    }
}
