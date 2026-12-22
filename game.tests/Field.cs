using System.Collections.Generic;
using System.Linq;
using Samjae.Core;
using Samjae.Core.Tests;
using Samjae.Game;
using Xunit;

namespace Samjae.Game.Tests;

/// <summary>
/// A small battlefield driven only through input, as the client drives it. The view is isometric, so tests that
/// confuse screen and world space fail.
/// </summary>
internal sealed class Field : IBattleView
{
    public const int Local = 1;
    public const int Enemy = 2;
    private const float HalfWidth = 64f;
    private const float HalfHeight = 32f;

    public Field(IReadOnlyList<ScenarioEntity> entities, GameContent? content = null, int ore = 1000)
    {
        var scenario = new Scenario(32, 32, 7, new (int, int)[0], new[] { (Local, ore, 0), (Enemy, ore, 0) }, entities);
        Session = new MatchSession(scenario, content ?? TestContent.Real, Local);
        Input = new InputController(Session, this);
        Session.AfterTick += results => LastResults = results;
        Tick();
    }

    public MatchSession Session { get; }
    public InputController Input { get; }
    public IReadOnlyList<CommandResult> LastResults { get; private set; } = new CommandResult[0];
    public World World => Session.Simulation.World;

    /// <summary>Commands recorded so far, which is what really reached the simulation.</summary>
    public List<PlayerCommand> Sent => Session.FinishReplay().Ticks.SelectMany(tick => tick.Commands).ToList();

    public static ScenarioEntity Unit(int faction, string type, int x, int y) =>
        new ScenarioEntity.Unit(faction, type, Fix.FromInt(x) + Fix.Half, Fix.FromInt(y) + Fix.Half);

    public static ScenarioEntity Building(int faction, string type, int x, int y) => new ScenarioEntity.Building(faction, type, x, y);

    public static ScenarioEntity Ore(int x, int y) =>
        new ScenarioEntity.Node(ResourceKind.Ore, Fix.FromInt(x) + Fix.Half, Fix.FromInt(y) + Fix.Half, 500, 5);

    /// <summary>Two gunners, a worker, a hall and an ore node; an enemy in sight and one in the fog.</summary>
    public static Field Standard() => new(new[]
    {
        Unit(Local, "gunner", 10, 10),
        Unit(Local, "gunner", 12, 10),
        Unit(Local, "artisan", 10, 14),
        Building(Local, "hall", 4, 4),
        Ore(14, 14),
        Unit(Enemy, "artisan", 15, 10),
        Unit(Enemy, "artisan", 28, 28),
    });

    public const int Gunner = 1;
    public const int Gunner2 = 2;
    public const int Worker = 3;
    public const int Hall = 4;
    public const int Node = 5;
    public const int EnemySeen = 6;
    public const int EnemyHidden = 7;

    public WorldPoint ToWorld(ScreenPoint screen)
    {
        float a = screen.X / HalfWidth;
        float b = screen.Y / HalfHeight;
        return WorldPoint.FromFloat((a + b) / 2f, (b - a) / 2f);
    }

    public ScreenPoint ToScreen(Position world) => At(world.X.Raw / (float)Fix.OneRaw, world.Y.Raw / (float)Fix.OneRaw);

    /// <summary>How tall bodies are drawn, in pixels. Zero by default, so only ground positions count.</summary>
    public float BodyHeight { get; set; }

    public bool CoversBody(int entity, ScreenPoint at)
    {
        ScreenPoint feet = On(entity);
        return BodyHeight > 0 && System.MathF.Abs(at.X - feet.X) <= 20 && at.Y <= feet.Y && at.Y >= feet.Y - BodyHeight;
    }

    public static ScreenPoint At(float x, float y) => new((x - y) * HalfWidth, (x + y) * HalfHeight);

    public ScreenPoint On(int entity) => ToScreen(World.Positions.Get(entity));

    public void Tick(int count = 1)
    {
        for (int i = 0; i < count; i++)
        {
            Assert.Equal(1, Session.Advance(MatchSession.TickSeconds));
        }
    }

    public void LeftClick(ScreenPoint at, Modifiers modifiers = Modifiers.None)
    {
        Input.LeftPress(at, modifiers);
        Input.LeftRelease(at, modifiers);
    }

    public void Drag(ScreenPoint from, ScreenPoint to, Modifiers modifiers = Modifiers.None)
    {
        Input.LeftPress(from, modifiers);
        Input.PointerMove(to);
        Input.LeftRelease(to, modifiers);
    }

    public void Select(params int[] ids)
    {
        Input.Selection.Replace(ids);
        Input.DrainFeedback();
    }

    /// <summary>Runs a tick and returns the one command it carried.</summary>
    public T TheCommand<T>() where T : PlayerCommand
    {
        int before = Sent.Count;
        Tick();
        List<PlayerCommand> fresh = Sent.Skip(before).ToList();
        Assert.True(LastResults.All(result => result.Accepted), string.Join(", ", LastResults));
        return Assert.IsType<T>(Assert.Single(fresh));
    }

    public void AssertNothingSent()
    {
        int before = Sent.Count;
        Tick();
        Assert.Equal(before, Sent.Count);
    }

    public InputFeedback LastFeedback() => Input.DrainFeedback()[^1];
}
