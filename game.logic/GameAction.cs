using System.Collections.Generic;
using Samjae.Core;

namespace Samjae.Game;

/// <summary>
/// Something a hotkey or a HUD button asks for. Both go through <see cref="InputController.Perform"/>, so they cannot
/// behave differently.
/// </summary>
public abstract record GameAction
{
    public sealed record ArmMove : GameAction;
    public sealed record ArmAttack : GameAction;
    public sealed record ArmPatrol : GameAction;
    public sealed record ArmRally : GameAction;
    public sealed record ArmBuild(string TypeId) : GameAction;
    public sealed record Hold : GameAction;
    public sealed record Train(string TypeId) : GameAction;
    public sealed record Research(string TechId) : GameAction;
    public sealed record CancelBuild : GameAction;
    public sealed record CancelTrain : GameAction;
    public sealed record CancelResearch : GameAction;
    public sealed record TogglePause : GameAction;
    public sealed record Slower : GameAction;
    public sealed record Faster : GameAction;
    public sealed record Restart : GameAction;
    public sealed record ToggleHelp : GameAction;
    public sealed record Escape : GameAction;
}

/// <summary>Key names to actions, following docs/input-mapping-spec.md. Names are the engine's, such as "M" or "Escape".</summary>
public sealed class Hotkeys
{
    private static readonly string[] TrainKeys = { "U", "I", "O" };
    private static readonly (string Key, string Archetype)[] BuildKeys = { ("B", "producer"), ("R", "econDepot"), ("G", "gasDepot") };

    private readonly Dictionary<string, GameAction> _actions = new()
    {
        ["M"] = new GameAction.ArmMove(),
        ["A"] = new GameAction.ArmAttack(),
        ["P"] = new GameAction.ArmPatrol(),
        ["S"] = new GameAction.ArmRally(),
        ["H"] = new GameAction.Hold(),
        ["X"] = new GameAction.CancelBuild(),
        ["T"] = new GameAction.CancelTrain(),
        ["Y"] = new GameAction.CancelResearch(),
        ["Space"] = new GameAction.TogglePause(),
        ["BracketLeft"] = new GameAction.Slower(),
        ["BracketRight"] = new GameAction.Faster(),
        ["F5"] = new GameAction.Restart(),
        ["F1"] = new GameAction.ToggleHelp(),
        ["Escape"] = new GameAction.Escape(),
    };

    public Hotkeys(GameContent content)
    {
        foreach ((string key, string archetype) in BuildKeys)
        {
            foreach (BuildingDef building in content.Buildings)
            {
                if (building.Archetype == archetype && _actions.TryAdd(key, new GameAction.ArmBuild(building.Id)))
                {
                    break;
                }
            }
        }

        int next = 0;
        foreach (UnitDef unit in content.Units)
        {
            if (unit.IsTrainable && next < TrainKeys.Length)
            {
                _actions[TrainKeys[next++]] = new GameAction.Train(unit.Id);
            }
        }

        if (content.Techs.Count > 0)
        {
            _actions["L"] = new GameAction.Research(content.Techs[0].Id);
        }
    }

    public GameAction? ActionFor(string key) => _actions.GetValueOrDefault(key);

    /// <summary>The key to print on a button, or null if the action has none.</summary>
    public string? KeyFor(GameAction action)
    {
        foreach ((string key, GameAction bound) in _actions)
        {
            if (bound == action)
            {
                return key;
            }
        }

        return null;
    }
}
