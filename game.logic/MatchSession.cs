using System;
using System.Collections.Generic;
using Samjae.Bots;
using Samjae.Core;

namespace Samjae.Game;

/// <summary>
/// Runs one match in real time: turns frame time into fixed ticks and feeds the local player's and the bots' commands
/// through the core's single entry point. Everything is recorded, so any match can be replayed.
/// </summary>
public sealed class MatchSession
{
    public const double TickSeconds = 1.0 / Simulation.TicksPerSecond;

    /// <summary>After a stall the match continues from here instead of racing to catch up.</summary>
    public const int MaxTicksPerAdvance = 5;

    /// <summary>Speed steps in percent.</summary>
    public static readonly IReadOnlyList<int> Speeds = new[] { 50, 100, 150, 200, 300, 400 };
    private const int NormalSpeed = 1;

    private readonly IReadOnlyList<IBot> _bots;
    private readonly ReplayRecorder _recorder;
    private readonly List<PlayerCommand> _pending = new();
    private double _accumulated;
    private int _speed = NormalSpeed;

    public MatchSession(Scenario scenario, GameContent content, int localPlayer, params IBot[] bots)
    {
        Simulation = scenario.Start(content);
        LocalPlayer = localPlayer;
        _bots = bots;
        _recorder = new ReplayRecorder(scenario, Simulation);
    }

    public Simulation Simulation { get; }
    public int LocalPlayer { get; }
    public bool Paused { get; set; }
    public int SpeedPercent => Speeds[_speed];

    /// <summary>Local commands waiting for the next tick.</summary>
    public IReadOnlyList<PlayerCommand> Pending => _pending;

    /// <summary>How far the current frame is between the last tick and the next, from 0 to 1. For drawing only.</summary>
    public float TickFraction => (float)Math.Clamp(_accumulated / TickSeconds, 0.0, 1.0);

    /// <summary>Raised before each tick, while the state still holds the positions to interpolate from.</summary>
    public event Action? BeforeTick;

    /// <summary>Raised after each tick, while that tick's core events are still available. Results are the local player's only.</summary>
    public event Action<IReadOnlyList<CommandResult>>? AfterTick;

    /// <summary>Queues a local command for the next tick. Commands given while paused wait for the match to resume.</summary>
    public void Issue(PlayerCommand command)
    {
        if (command.Player != LocalPlayer)
        {
            throw new ArgumentException($"Player {command.Player} is not the local player {LocalPlayer}.", nameof(command));
        }

        _pending.Add(command);
    }

    /// <summary>Moves the match speed by whole steps, stopping at either end. Speed changes how fast ticks come, never what they do.</summary>
    public void ChangeSpeed(int steps) => _speed = Math.Clamp(_speed + steps, 0, Speeds.Count - 1);

    /// <summary>Runs the ticks that are due after this much real time and returns how many ran.</summary>
    public int Advance(double seconds)
    {
        if (Paused || Simulation.World.MatchEnded)
        {
            return 0;
        }

        _accumulated += seconds * SpeedPercent / 100;
        int ticks = 0;
        while (_accumulated >= TickSeconds && ticks < MaxTicksPerAdvance && !Simulation.World.MatchEnded)
        {
            _accumulated -= TickSeconds;
            Step();
            ticks++;
        }

        if (_accumulated >= TickSeconds)
        {
            _accumulated = 0;
        }

        return ticks;
    }

    public Replay FinishReplay() => _recorder.Finish();

    private void Step()
    {
        BeforeTick?.Invoke();
        var commands = new List<PlayerCommand>(_pending);
        int local = commands.Count;
        _pending.Clear();
        foreach (IBot bot in _bots)
        {
            commands.AddRange(bot.Decide(Simulation));
        }

        IReadOnlyList<CommandResult> results = _recorder.Step(commands);
        if (AfterTick != null)
        {
            var own = new CommandResult[local];
            for (int i = 0; i < local; i++)
            {
                own[i] = results[i];
            }

            AfterTick(own);
        }
    }
}
