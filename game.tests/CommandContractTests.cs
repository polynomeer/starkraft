using System.Collections.Generic;
using System.Linq;
using Samjae.Core;
using Samjae.Game;
using Xunit;
using static Samjae.Game.Tests.Field;

namespace Samjae.Game.Tests;

/// <summary>COMMAND_CONTRACT.md: armed commands, confirm surfaces and the mixed input rules.</summary>
public sealed class CommandContractTests
{
    private static readonly Dictionary<ArmedMode, string> KeyOf = new()
    {
        [ArmedMode.Move] = "M",
        [ArmedMode.Attack] = "A",
        [ArmedMode.Patrol] = "P",
        [ArmedMode.Rally] = "S",
        [ArmedMode.Build] = "B",
    };

    public static TheoryData<ArmedMode> Modes => new() { ArmedMode.Move, ArmedMode.Attack, ArmedMode.Patrol, ArmedMode.Rally, ArmedMode.Build };

    public static TheoryData<ArmedMode, bool, bool> EveryPath
    {
        get
        {
            var data = new TheoryData<ArmedMode, bool, bool>();
            foreach (ArmedMode mode in KeyOf.Keys)
            {
                foreach (bool hotkey in new[] { true, false })
                {
                    data.Add(mode, hotkey, true);
                    data.Add(mode, hotkey, false);
                }
            }

            return data;
        }
    }

    private static GameAction Button(ArmedMode mode) => mode switch
    {
        ArmedMode.Move => new GameAction.ArmMove(),
        ArmedMode.Attack => new GameAction.ArmAttack(),
        ArmedMode.Patrol => new GameAction.ArmPatrol(),
        ArmedMode.Rally => new GameAction.ArmRally(),
        _ => new GameAction.ArmBuild("hall"),
    };

    private static void Arm(Field field, ArmedMode mode, bool hotkey = true)
    {
        field.Input.Perform(hotkey ? new Hotkeys(field.Session.Simulation.Content).ActionFor(KeyOf[mode])! : Button(mode));
        Assert.Equal(mode, field.Input.Armed);
    }

    [Theory]
    [MemberData(nameof(EveryPath))]
    public void Hotkey_or_button_then_either_mouse_button_sends_the_same_command(ArmedMode mode, bool hotkey, bool left)
    {
        Field field = Standard();
        field.Select(Gunner, Hall);
        Arm(field, mode, hotkey);
        ScreenPoint ground = At(18.25f, 20.75f);
        if (left)
        {
            field.LeftClick(ground);
        }
        else
        {
            field.Input.RightPress(ground);
        }

        Assert.Equal(ArmedMode.None, field.Input.Armed);
        Assert.Equal(new[] { Gunner, Hall }, field.Input.Selection.Ids);
        Fix x = Fix.FromRatio(73, 4);
        Fix y = Fix.FromRatio(83, 4);
        switch (mode)
        {
            case ArmedMode.Move:
                PlayerCommand.Move move = field.TheCommand<PlayerCommand.Move>();
                Assert.Equal((x, y, false), (move.X, move.Y, move.Queued));
                Assert.Equal(new[] { Gunner }, move.Units);
                break;
            case ArmedMode.Attack:
                PlayerCommand.AttackMove attack = field.TheCommand<PlayerCommand.AttackMove>();
                Assert.Equal((x, y, false), (attack.X, attack.Y, attack.Queued));
                break;
            case ArmedMode.Patrol:
                PlayerCommand.Patrol patrol = field.TheCommand<PlayerCommand.Patrol>();
                Assert.Equal((x, y, false), (patrol.X, patrol.Y, patrol.Queued));
                break;
            case ArmedMode.Rally:
                Assert.Equal(new PlayerCommand.Rally(Local, Hall, x, y), field.TheCommand<PlayerCommand.Rally>());
                break;
            default:
                Assert.Equal(new PlayerCommand.Build(Local, "hall", 18, 20), field.TheCommand<PlayerCommand.Build>());
                break;
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Escape_cancels_the_mode_and_keeps_the_selection(ArmedMode mode)
    {
        Field field = Standard();
        field.Select(Gunner, Hall);
        Arm(field, mode);
        field.Input.Perform(new GameAction.Escape());
        Assert.Equal(ArmedMode.None, field.Input.Armed);
        Assert.Null(field.Input.BuildTypeId);
        Assert.Equal(new[] { Gunner, Hall }, field.Input.Selection.Ids);
        field.LeftClick(field.On(Gunner2));
        Assert.Equal(new[] { Gunner2 }, field.Input.Selection.Ids);
        field.AssertNothingSent();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Dragging_while_armed_confirms_and_never_box_selects(ArmedMode mode)
    {
        Field field = Standard();
        field.Select(Hall, Worker);
        Arm(field, mode);
        field.Drag(At(18, 20), At(5, 5));
        Assert.Null(field.Input.VisibleDrag);
        Assert.Equal(new[] { Worker, Hall }, field.Input.Selection.Ids);
        int before = field.Sent.Count;
        field.Tick();
        Assert.Equal(before + 1, field.Sent.Count);
    }

    [Theory]
    [InlineData("M", InputNotice.SelectUnitsFirst)]
    [InlineData("A", InputNotice.SelectUnitsFirst)]
    [InlineData("P", InputNotice.SelectUnitsFirst)]
    [InlineData("B", InputNotice.SelectUnitsFirst)]
    [InlineData("H", InputNotice.SelectUnitsFirst)]
    [InlineData("S", InputNotice.SelectRallyBuilding)]
    [InlineData("U", InputNotice.SelectProducer)]
    [InlineData("L", InputNotice.SelectProducer)]
    [InlineData("X", InputNotice.NothingToCancel)]
    [InlineData("T", InputNotice.NothingToCancel)]
    [InlineData("Y", InputNotice.NothingToCancel)]
    public void Without_a_suitable_selection_the_action_is_refused_with_a_reason(string key, InputNotice expected)
    {
        Field field = Standard();
        field.Input.Perform(new Hotkeys(field.Session.Simulation.Content).ActionFor(key)!);
        Assert.Equal(ArmedMode.None, field.Input.Armed);
        Assert.Equal(expected, field.LastFeedback().Notice);
        field.AssertNothingSent();
    }

    [Fact]
    public void Armed_attack_on_an_enemy_attacks_it()
    {
        Field field = Standard();
        field.Select(Gunner);
        Arm(field, ArmedMode.Attack);
        field.LeftClick(field.On(EnemySeen));
        Assert.Equal(EnemySeen, field.TheCommand<PlayerCommand.Attack>().Target);
    }

    [Theory]
    [InlineData(Gunner2)]
    [InlineData(Hall)]
    public void Armed_attack_on_a_friend_is_refused_and_stays_armed(int friend)
    {
        Field field = Standard();
        field.Select(Gunner);
        Arm(field, ArmedMode.Attack);
        field.LeftClick(field.On(friend));
        Assert.Equal(InputNotice.InvalidAttackTarget, field.LastFeedback().Notice);
        Assert.Equal(ArmedMode.Attack, field.Input.Armed);
        Assert.Equal(new[] { Gunner }, field.Input.Selection.Ids);
        field.AssertNothingSent();
    }

    [Theory]
    [InlineData(ArmedMode.Move, EnemySeen)]
    [InlineData(ArmedMode.Move, Node)]
    [InlineData(ArmedMode.Patrol, EnemySeen)]
    [InlineData(ArmedMode.Patrol, Node)]
    [InlineData(ArmedMode.Attack, Node)]
    public void A_forced_command_ignores_what_is_under_the_pointer(ArmedMode mode, int under)
    {
        Field field = Standard();
        field.Select(Worker);
        Arm(field, mode);
        field.LeftClick(field.On(under));
        field.Tick();
        System.Type expected = mode switch
        {
            ArmedMode.Move => typeof(PlayerCommand.Move),
            ArmedMode.Patrol => typeof(PlayerCommand.Patrol),
            _ => typeof(PlayerCommand.AttackMove),
        };
        Assert.Equal(expected, Assert.Single(field.Sent).GetType());
    }

    [Fact]
    public void Invalid_placement_is_refused_and_stays_armed()
    {
        Field field = Standard();
        field.Select(Worker);
        Arm(field, ArmedMode.Build);
        field.LeftClick(field.On(Hall));
        Assert.Equal(InputNotice.InvalidBuildPlacement, field.LastFeedback().Notice);
        Assert.Equal((ArmedMode.Build, "hall"), (field.Input.Armed, field.Input.BuildTypeId));
        Assert.Equal(new[] { Worker }, field.Input.Selection.Ids);
        field.AssertNothingSent();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_confirm_outside_the_map_is_refused_and_stays_armed(ArmedMode mode)
    {
        Field field = Standard();
        field.Select(Gunner, Hall);
        Arm(field, mode);
        field.LeftClick(At(-3, 5));
        Assert.Equal(InputNotice.OutsideMap, field.LastFeedback().Notice);
        Assert.Equal(mode, field.Input.Armed);
        field.AssertNothingSent();
    }

    [Theory]
    [InlineData(ArmedMode.Move)]
    [InlineData(ArmedMode.Attack)]
    [InlineData(ArmedMode.Patrol)]
    public void Shift_queues_an_armed_command(ArmedMode mode)
    {
        Field field = Standard();
        field.Select(Gunner);
        Arm(field, mode);
        field.LeftClick(At(18, 20), Modifiers.Shift);
        Assert.True(field.LastFeedback().Queued);
        field.Tick();
        bool queued = Assert.Single(field.Sent) switch
        {
            PlayerCommand.Move c => c.Queued,
            PlayerCommand.AttackMove c => c.Queued,
            PlayerCommand.Patrol c => c.Queued,
            _ => false,
        };
        Assert.True(queued);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void The_minimap_confirms_everything_but_building(ArmedMode mode)
    {
        Field field = Standard();
        field.Select(Gunner, Hall);
        Arm(field, mode);
        field.Input.DrainFeedback();
        field.Input.MinimapLeft(WorldPoint.FromFloat(18, 20));
        InputFeedback feedback = field.LastFeedback();
        Assert.True(feedback.OnMinimap);
        Assert.NotEqual(FeedbackKind.CentreCamera, feedback.Kind);
        field.Tick();
        if (mode == ArmedMode.Build)
        {
            Assert.Equal(InputNotice.PlaceBuildInMainView, feedback.Notice);
            Assert.Equal(ArmedMode.Build, field.Input.Armed);
            Assert.Empty(field.Sent);
            return;
        }

        Assert.Equal(ArmedMode.None, field.Input.Armed);
        Assert.Single(field.Sent);
    }

    [Fact]
    public void Unarmed_minimap_left_moves_the_camera_and_right_commands()
    {
        Field field = Standard();
        field.Select(Gunner);
        field.Input.MinimapLeft(WorldPoint.FromFloat(20, 6));
        Assert.Equal(new InputFeedback(FeedbackKind.CentreCamera, At: WorldPoint.FromFloat(20, 6), OnMinimap: true), field.LastFeedback());
        field.AssertNothingSent();
        field.Input.MinimapRight(WorldPoint.FromFloat(20, 6), Modifiers.Ctrl | Modifiers.Shift);
        Assert.True(field.TheCommand<PlayerCommand.AttackMove>().Queued);
    }

    [Fact]
    public void Losing_every_selected_unit_ends_the_armed_mode()
    {
        Field field = Standard();
        field.Select(Gunner);
        Arm(field, ArmedMode.Move);
        field.World.Healths.Get(Gunner).Hp = 0;
        field.Tick();
        Assert.Equal(ArmedMode.None, field.Input.Armed);
        Assert.True(field.Input.Selection.IsEmpty);
    }

    [Fact]
    public void Losing_the_rallied_building_ends_rally_even_with_units_selected()
    {
        Field field = Standard();
        field.Select(Gunner, Hall);
        Arm(field, ArmedMode.Rally);
        field.World.Healths.Get(Hall).Hp = 0;
        field.Tick();
        Assert.Equal(ArmedMode.None, field.Input.Armed);
        Assert.Equal(new[] { Gunner }, field.Input.Selection.Ids);
    }

    [Fact]
    public void Escape_closes_help_then_disarms_then_deselects_then_opens_pause()
    {
        Field field = Standard();
        var escape = new GameAction.Escape();
        field.Select(Gunner);
        Arm(field, ArmedMode.Move);
        field.Input.Perform(new GameAction.ToggleHelp());
        Assert.True(field.Input.HelpOverlayOpen);
        field.Input.Perform(escape);
        Assert.Equal((false, ArmedMode.Move), (field.Input.HelpOverlayOpen, field.Input.Armed));
        field.Input.Perform(escape);
        Assert.Equal((ArmedMode.None, false), (field.Input.Armed, field.Input.Selection.IsEmpty));
        field.Input.Perform(escape);
        Assert.Equal((true, false), (field.Input.Selection.IsEmpty, field.Input.PauseOverlayOpen));
        field.Input.Perform(escape);
        Assert.True(field.Input.PauseOverlayOpen);
        field.Input.Perform(escape);
        Assert.False(field.Input.PauseOverlayOpen);
        Assert.False(field.Session.Paused);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_open_overlay_blocks_world_minimap_and_actions(bool help)
    {
        Field field = Standard();
        if (help)
        {
            field.Input.Perform(new GameAction.ToggleHelp());
        }
        else
        {
            field.Input.Perform(new GameAction.Escape());
        }

        field.Select(Gunner);
        field.LeftClick(field.On(Gunner2));
        field.Input.RightPress(At(18, 20));
        field.Input.MinimapLeft(WorldPoint.FromFloat(5, 5));
        field.Input.MinimapRight(WorldPoint.FromFloat(5, 5));
        field.Input.Perform(new GameAction.ArmMove());
        field.Input.Perform(new GameAction.Hold());
        field.Input.Perform(new GameAction.TogglePause());
        Assert.Empty(field.Input.DrainFeedback());
        Assert.Equal((ArmedMode.None, false), (field.Input.Armed, field.Session.Paused));
        Assert.Equal(new[] { Gunner }, field.Input.Selection.Ids);
        field.AssertNothingSent();

        field.Input.Perform(new GameAction.ToggleHelp());
        Assert.False(field.Input.HelpOverlayOpen);
        Assert.Equal(!help, field.Input.PauseOverlayOpen);
    }

    [Fact]
    public void Opening_an_overlay_drops_a_drag_in_progress()
    {
        Field field = Standard();
        field.Input.LeftPress(At(5, 5));
        field.Input.PointerMove(At(16, 16));
        field.Input.Perform(new GameAction.ToggleHelp());
        field.Input.LeftRelease(At(16, 16));
        Assert.True(field.Input.Selection.IsEmpty);
    }
}
