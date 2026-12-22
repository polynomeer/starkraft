using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Samjae.Bots;
using Samjae.Core;
using Samjae.Game;

namespace Samjae.Client;

/// <summary>The P0 baseline again: a 64x64 map, 20 buildings and unarmed units that keep walking, so none die mid-measure.</summary>
public static class BenchmarkMatch
{
    private const int MapSize = 64;
    private const int Buildings = 20;
    private const ulong Seed = 20261105;

    public static MatchSession Start(GameContent content, int units)
    {
        var random = new DeterministicRandom(Seed);
        var taken = new HashSet<(int, int)>();
        var entities = new List<ScenarioEntity>();
        for (int i = 0; i < Buildings; i++)
        {
            (int x, int y) = (4 + i % 5 * 12, 4 + i / 5 * 15);
            entities.Add(new ScenarioEntity.Building(1 + i % 2, content.Buildings[i % content.Buildings.Count].Id, x, y));
            taken.UnionWith(new[] { (x, y), (x + 1, y), (x, y + 1), (x + 1, y + 1) });
        }

        var blocked = new List<(int, int)>();
        while (blocked.Count < 200)
        {
            blocked.Add(FreeTile(random, taken));
        }

        for (int i = 0; i < units; i++)
        {
            (int x, int y) = FreeTile(random, taken);
            entities.Add(new ScenarioEntity.Unit(1 + i % 2, content.Units[i % content.Units.Count].Id, Fix.FromInt(x) + Fix.Half, Fix.FromInt(y) + Fix.Half));
        }

        var unarmed = new GameContent(content.Units.Select(unit => unit with { WeaponId = null }).ToArray(), content.Weapons, content.Buildings, content.Techs);
        var scenario = new Scenario(MapSize, MapSize, Seed, blocked, Array.Empty<(int, int, int)>(), entities);
        return new MatchSession(scenario, unarmed, 1, new Wanderer(1), new Wanderer(2));
    }

    private static (int, int) FreeTile(DeterministicRandom random, HashSet<(int, int)> taken)
    {
        while (true)
        {
            (int, int) tile = (random.NextInt(MapSize), random.NextInt(MapSize));
            if (taken.Add(tile))
            {
                return tile;
            }
        }
    }

    /// <summary>Sends four squads to random places every five seconds.</summary>
    private sealed class Wanderer : IBot
    {
        private const int Squads = 4;
        private DeterministicRandom _random;

        public Wanderer(int player)
        {
            Player = player;
            _random = new DeterministicRandom(Seed + (ulong)player);
        }

        public int Player { get; }

        public IReadOnlyList<PlayerCommand> Decide(Simulation simulation)
        {
            var commands = new List<PlayerCommand>();
            if (simulation.Tick % (Simulation.TicksPerSecond * 5) != 0)
            {
                return commands;
            }

            World world = simulation.World;
            var squads = Enumerable.Range(0, Squads).Select(_ => new List<int>()).ToArray();
            foreach (int id in world.Tags)
            {
                if (world.Tags.Get(id).Faction == Player && !world.Footprints.Has(id))
                {
                    squads[id / 2 % Squads].Add(id);
                }
            }

            foreach (List<int> squad in squads)
            {
                commands.Add(new PlayerCommand.Move(Player, squad, Fix.FromInt(_random.NextInt(MapSize)), Fix.FromInt(_random.NextInt(MapSize))));
            }

            return commands;
        }
    }
}

/// <summary>Measures frame and tick times for a while, writes a report and quits.</summary>
public sealed class Benchmark
{
    private const float WholeMapZoom = 0.17f;

    private readonly Main _main;
    private readonly Dictionary<string, string> _flags;
    private readonly double _seconds;
    private readonly bool _wholeMap;
    private readonly List<double> _frameMs = new();
    private readonly List<double> _tickMs = new();
    private double _elapsed;
    private long _lastFrame = Stopwatch.GetTimestamp();
    private long _tickStart;
    private long _visible;

    public Benchmark(Main main, Dictionary<string, string> flags)
    {
        _main = main;
        _flags = flags;
        _seconds = double.Parse(flags["bench"], CultureInfo.InvariantCulture);
        _wholeMap = flags.GetValueOrDefault("bench-cam") == "map";
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        if (_wholeMap)
        {
            main.Camera.Zoom = new Vector2(WholeMapZoom, WholeMapZoom);
            main.Camera.CentreOn(new Vector2(32f, 32f));
        }

        main.Session.BeforeTick += () => _tickStart = Stopwatch.GetTimestamp();
        main.Session.AfterTick += _ => _tickMs.Add(Stopwatch.GetElapsedTime(_tickStart).TotalMilliseconds);
    }

    public void BeginFrame()
    {
        long now = Stopwatch.GetTimestamp();
        _frameMs.Add(Stopwatch.GetElapsedTime(_lastFrame, now).TotalMilliseconds);
        _lastFrame = now;
    }

    /// <summary>Follows the local player's crowd, otherwise culling would leave an empty scene to measure.</summary>
    public void EndFrame(double delta)
    {
        if (!_wholeMap)
        {
            Vector2 sum = Vector2.Zero;
            int count = 0;
            World world = _main.Session.Simulation.World;
            foreach (int id in world.Orders)
            {
                if (world.Tags.Get(id).Faction == 1 && !world.Footprints.Has(id))
                {
                    sum += new Vector2(world.Positions.Get(id).X.Raw, world.Positions.Get(id).Y.Raw) / Fix.OneRaw;
                    count++;
                }
            }

            Vector2 here = _main.World.CanvasToWorld(_main.Camera.Position);
            _main.Camera.CentreOn(here.Lerp(sum / Math.Max(1, count), 0.1f));
        }

        _visible += _main.World.CountUnitsIn(_main.GetCanvasTransform().AffineInverse() * _main.GetViewportRect());
        _elapsed += delta;
        if (_elapsed >= _seconds)
        {
            Finish();
        }
    }

    private void Finish()
    {
        if (_flags.TryGetValue("shot", out string? shot))
        {
            _main.SaveScreenshot(shot);
        }

        double[] frames = _frameMs.Skip(_frameMs.Count / 10).Order().ToArray();
        double[] ticks = _tickMs.Order().ToArray();
        string json = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["renderer"] = RenderingServer.GetCurrentRenderingMethod(),
            ["adapter"] = RenderingServer.GetVideoAdapterName(),
            ["frames"] = frames.Length,
            ["avg_visible_units"] = _visible / Math.Max(1, _frameMs.Count),
            ["avg_fps"] = Math.Round(1000.0 / frames.Average(), 1),
            ["frame_p50_ms"] = Math.Round(Percentile(frames, 0.50), 2),
            ["frame_p99_ms"] = Math.Round(Percentile(frames, 0.99), 2),
            ["frame_max_ms"] = Math.Round(frames[^1], 2),
            ["tick_p50_ms"] = Math.Round(Percentile(ticks, 0.50), 2),
            ["tick_p99_ms"] = Math.Round(Percentile(ticks, 0.99), 2),
            ["ticks"] = _main.Session.Simulation.Tick,
        }, new JsonSerializerOptions { WriteIndented = true });
        GD.Print(json);
        if (_flags.TryGetValue("out", out string? path))
        {
            File.WriteAllText(path, json);
        }

        _main.GetTree().Quit();
    }

    private static double Percentile(double[] sorted, double fraction) => sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * fraction))];
}
