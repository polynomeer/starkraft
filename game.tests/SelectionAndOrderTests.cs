using System.Linq;
using Samjae.Core;
using Samjae.Core.Tests;
using Samjae.Game;
using Xunit;
using static Samjae.Game.Tests.Field;

namespace Samjae.Game.Tests;

public sealed class SelectionAndOrderTests
{
    [Fact]
    public void Clicking_selects_own_entities_and_empty_ground_clears()
    {
        Field field = Standard();
        field.LeftClick(field.On(Gunner));
        Assert.Equal(new[] { Gunner }, field.Input.Selection.Ids);
        field.LeftClick(At(5.9f, 4.1f)); // a corner of the hall, far from its centre
        Assert.Equal(new[] { Hall }, field.Input.Selection.Ids);
        field.LeftClick(field.On(EnemySeen));
        Assert.True(field.Input.Selection.IsEmpty);
        field.LeftClick(field.On(Gunner));
        field.LeftClick(At(20, 20));
        Assert.True(field.Input.Selection.IsEmpty);
    }

    [Fact]
    public void Shift_click_toggles_and_misses_change_nothing()
    {
        Field field = Standard();
        field.LeftClick(field.On(Gunner));
        field.LeftClick(field.On(Gunner2), Modifiers.Shift);
        Assert.Equal(new[] { Gunner, Gunner2 }, field.Input.Selection.Ids);
        field.LeftClick(field.On(Gunner), Modifiers.Shift);
        field.LeftClick(At(20, 20), Modifiers.Shift);
        Assert.Equal(new[] { Gunner2 }, field.Input.Selection.Ids);
    }

    [Fact]
    public void A_unit_beside_a_building_and_the_building_are_both_clickable()
    {
        var field = new Field(new[] { Building(Local, "hall", 4, 4), Unit(Local, "gunner", 6, 4) });
        field.LeftClick(At(5.8f, 4.5f)); // 0.7 tiles from the gunner, but on the hall
        Assert.Equal(new[] { 1 }, field.Input.Selection.Ids);
        field.LeftClick(field.On(2));
        Assert.Equal(new[] { 2 }, field.Input.Selection.Ids);
    }

    [Fact]
    public void A_flyer_over_a_building_is_clicked_before_the_building()
    {
        GameContent real = TestContent.Real;
        var content = new GameContent(
            real.Units.Select(unit => unit.Id == "gunner" ? unit with { Layer = MoveLayer.Air } : unit).ToArray(), real.Weapons, real.Buildings, real.Techs);
        var field = new Field(new[] { Building(Local, "hall", 4, 4), Unit(Local, "gunner", 4, 4) }, content);
        field.LeftClick(field.On(2));
        Assert.Equal(new[] { 2 }, field.Input.Selection.Ids);
        field.LeftClick(field.On(1));
        Assert.Equal(new[] { 1 }, field.Input.Selection.Ids);
    }

    [Fact]
    public void Clicking_a_drawn_body_counts_even_far_above_the_feet()
    {
        Field field = Standard();
        ScreenPoint feet = field.On(Gunner);
        var head = new ScreenPoint(feet.X, feet.Y - 58);
        field.LeftClick(head);
        Assert.True(field.Input.Selection.IsEmpty);
        field.BodyHeight = 60;
        field.LeftClick(head);
        Assert.Equal(new[] { Gunner }, field.Input.Selection.Ids);

        ScreenPoint enemy = field.On(EnemySeen);
        field.Input.RightPress(new ScreenPoint(enemy.X, enemy.Y - 58));
        Assert.Equal(EnemySeen, field.TheCommand<PlayerCommand.Attack>().Target);
    }

    [Fact]
    public void Of_overlapping_bodies_the_one_in_front_is_clicked()
    {
        var field = new Field(new[] { Unit(Local, "gunner", 11, 11), Unit(Local, "gunner", 10, 10), Building(Local, "hall", 11, 12), Unit(Enemy, "artisan", 28, 28) })
        {
            BodyHeight = 90,
        };
        ScreenPoint back = field.On(2);
        field.LeftClick(new ScreenPoint(back.X, back.Y - 2)); // the feet of the one behind, covered by the one in front
        Assert.Equal(new[] { 1 }, field.Input.Selection.Ids);
        field.LeftClick(new ScreenPoint(back.X, back.Y - 80)); // above the front one's head
        Assert.Equal(new[] { 2 }, field.Input.Selection.Ids);
    }

    [Fact]
    public void A_box_is_measured_on_screen_not_in_the_world()
    {
        Field field = Standard();
        ScreenPoint a = field.On(Gunner);
        ScreenPoint b = field.On(Gunner2);
        field.Drag(new ScreenPoint(a.X - 10, a.Y - 10), new ScreenPoint(b.X + 10, b.Y + 10));
        Assert.Equal(new[] { Gunner, Gunner2 }, field.Input.Selection.Ids);
    }

    [Fact]
    public void A_box_prefers_units_and_takes_buildings_only_alone()
    {
        Field field = Standard();
        field.Drag(new ScreenPoint(-5000, -5000), new ScreenPoint(5000, 5000));
        Assert.Equal(new[] { Gunner, Gunner2, Worker }, field.Input.Selection.Ids);
        ScreenPoint hall = field.On(Hall);
        field.Drag(new ScreenPoint(hall.X - 20, hall.Y - 20), new ScreenPoint(hall.X + 20, hall.Y + 20), Modifiers.Shift);
        Assert.Equal(new[] { Gunner, Gunner2, Worker, Hall }, field.Input.Selection.Ids);
        field.Drag(At(20, 20), At(24, 24));
        Assert.True(field.Input.Selection.IsEmpty);
    }

    [Theory]
    [InlineData(5f, false, false)]
    [InlineData(6f, true, false)]
    [InlineData(8f, true, true)]
    public void Small_drags_are_clicks_and_the_box_shows_from_eight_pixels(float pixels, bool isBox, bool isDrawn)
    {
        Field field = Standard();
        ScreenPoint start = field.On(Gunner);
        var end = new ScreenPoint(start.X + pixels, start.Y);
        var from = new ScreenPoint(start.X + 1, start.Y + 1); // the box misses the unit's centre, a click does not
        end = end with { X = end.X + 1, Y = end.Y + 1 };
        field.Input.LeftPress(from);
        field.Input.PointerMove(end);
        Assert.Equal(isDrawn, field.Input.VisibleDrag != null);
        field.Input.LeftRelease(end);
        Assert.Equal(isBox, field.Input.Selection.IsEmpty);
    }

    [Fact]
    public void Right_click_attacks_a_seen_enemy_but_walks_to_one_in_the_fog()
    {
        Field field = Standard();
        field.Select(Gunner);
        field.Input.RightPress(field.On(EnemySeen));
        Assert.Equal(EnemySeen, field.TheCommand<PlayerCommand.Attack>().Target);
        field.Input.DrainFeedback();
        field.Input.RightPress(field.On(EnemyHidden));
        Assert.Equal(FeedbackKind.MovePing, field.LastFeedback().Kind);
        field.TheCommand<PlayerCommand.Move>();
    }

    [Fact]
    public void Right_click_on_ore_sends_workers_to_mine_and_soldiers_along()
    {
        Field field = Standard();
        field.Select(Gunner, Worker);
        field.Input.RightPress(field.On(Node), Modifiers.Shift);
        field.Tick();
        PlayerCommand.Harvest harvest = Assert.IsType<PlayerCommand.Harvest>(field.Sent[0]);
        PlayerCommand.Move move = Assert.IsType<PlayerCommand.Move>(field.Sent[1]);
        Assert.Equal((Node, true, true), (harvest.Node, harvest.Queued, move.Queued));
        Assert.Equal(new[] { Worker }, harvest.Units);
        Assert.Equal(new[] { Gunner }, move.Units);
    }

    [Fact]
    public void Right_click_on_ore_without_workers_moves()
    {
        Field field = Standard();
        field.Select(Gunner);
        field.Input.RightPress(field.On(Node));
        field.TheCommand<PlayerCommand.Move>();
    }

    [Fact]
    public void Ctrl_right_click_on_ground_attack_moves_and_nothing_selected_does_nothing()
    {
        Field field = Standard();
        field.Input.RightPress(At(18, 20));
        field.AssertNothingSent();
        field.Select(Gunner);
        field.Input.RightPress(At(18, 20), Modifiers.Ctrl);
        field.TheCommand<PlayerCommand.AttackMove>();
    }

    [Fact]
    public void Workers_right_clicking_an_own_site_build_it_and_X_cancels_it()
    {
        var field = new Field(new[] { Unit(Local, "artisan", 10, 10), Unit(Local, "gunner", 10, 12), Unit(Enemy, "artisan", 28, 28) }, SlowHall());
        field.Select(1);
        field.Input.Perform(new GameAction.ArmBuild("hall"));
        field.LeftClick(At(14.5f, 10.5f));
        field.TheCommand<PlayerCommand.Build>();
        const int site = 4;
        Assert.True(field.World.ConstructionSites.Has(site));

        field.Input.RightPress(field.On(site));
        Assert.Equal(site, field.TheCommand<PlayerCommand.Construct>().Site);
        field.Tick(60);
        Assert.True(field.World.ConstructionSites.Get(site).RemainingTicks < 200);

        field.Select(site);
        field.Input.Perform(new GameAction.Train("gunner"));
        Assert.Equal(InputNotice.SelectProducer, field.LastFeedback().Notice);
        field.Input.Perform(new GameAction.CancelBuild());
        field.TheCommand<PlayerCommand.CancelBuild>();
        Assert.True(field.Input.Selection.IsEmpty);
    }

    [Fact]
    public void Production_and_research_keys_queue_and_cancel()
    {
        Field field = Standard();
        var keys = new Hotkeys(field.Session.Simulation.Content);
        void Press(string key) => field.Input.Perform(keys.ActionFor(key)!);
        field.Select(Gunner, Hall);
        Press("I");
        Assert.Equal(new PlayerCommand.Train(Local, Hall, "gunner"), field.TheCommand<PlayerCommand.Train>());
        Press("T");
        field.TheCommand<PlayerCommand.CancelTrain>();
        Press("L");
        field.TheCommand<PlayerCommand.Research>();
        Press("Y");
        field.TheCommand<PlayerCommand.CancelResearch>();
        Press("H");
        Assert.Equal(new[] { Gunner }, field.TheCommand<PlayerCommand.Hold>().Units);
    }

    [Fact]
    public void A_unit_with_no_producer_list_trains_anywhere_that_trains()
    {
        GameContent real = TestContent.Real;
        var content = new GameContent(
            real.Units.Select(unit => unit with { ProducerTypes = new string[0] }).ToArray(), real.Weapons, real.Buildings, real.Techs);
        var field = new Field(new[] { Building(Local, "granary", 10, 10), Building(Local, "hall", 4, 4), Unit(Enemy, "artisan", 28, 28) }, content);
        field.Select(1, 2);
        field.Input.Perform(new GameAction.Train("gunner"));
        Assert.Equal(2, field.TheCommand<PlayerCommand.Train>().Building);
    }

    [Fact]
    public void Every_documented_hotkey_is_bound_once_to_real_content()
    {
        var keys = new Hotkeys(TestContent.Real);
        Assert.Equal(new GameAction.ArmBuild("hall"), keys.ActionFor("B"));
        Assert.Equal(new GameAction.ArmBuild("granary"), keys.ActionFor("R"));
        Assert.Equal(new GameAction.ArmBuild("still"), keys.ActionFor("G"));
        Assert.Equal(new GameAction.Train("artisan"), keys.ActionFor("U"));
        Assert.Equal(new GameAction.Train("brute"), keys.ActionFor("O"));
        Assert.Equal(new GameAction.Research("advanced_training"), keys.ActionFor("L"));
        Assert.Null(keys.ActionFor("W"));
    }

    private static GameContent SlowHall()
    {
        GameContent real = TestContent.Real;
        return new GameContent(
            real.Units, real.Weapons, real.Buildings.Select(b => b.Id == "hall" ? b with { BuildTicks = 200 } : b).ToArray(), real.Techs);
    }
}
