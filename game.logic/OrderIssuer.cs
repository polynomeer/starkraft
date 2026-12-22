using System.Collections.Generic;
using Samjae.Core;

namespace Samjae.Game;

/// <summary>Turns a confirmed click or an immediate action into commands for the selection, and says how it went.</summary>
internal sealed class OrderIssuer
{
    private readonly MatchSession _session;
    private readonly World _world;
    private readonly Selection _selection;
    private readonly Picker _picker;
    private readonly int _player;

    public OrderIssuer(MatchSession session, Selection selection, Picker picker)
    {
        _session = session;
        _world = session.Simulation.World;
        _selection = selection;
        _picker = picker;
        _player = session.LocalPlayer;
    }

    /// <summary>Goes exactly there, whatever is under the pointer.</summary>
    public InputFeedback Move(WorldPoint at, bool queued)
    {
        _session.Issue(new PlayerCommand.Move(_player, _selection.Units(), at.X, at.Y, queued));
        return new InputFeedback(FeedbackKind.MovePing, Queued: queued);
    }

    public InputFeedback Patrol(WorldPoint at, bool queued)
    {
        _session.Issue(new PlayerCommand.Patrol(_player, _selection.Units(), at.X, at.Y, queued));
        return new InputFeedback(FeedbackKind.PatrolPing, Queued: queued);
    }

    /// <summary>Attacks the enemy under the pointer or attack-moves to the ground. A friendly entity is refused, never selected.</summary>
    public InputFeedback AttackOrAttackMove(WorldPoint at, ScreenPoint? screen, bool queued)
    {
        if (_picker.EntityAt(at, screen) is int target)
        {
            return _picker.IsOwn(target) ? Refused(InputNotice.InvalidAttackTarget) : Attack(target, queued);
        }

        return AttackMove(at, queued);
    }

    public InputFeedback Rally(int building, WorldPoint at)
    {
        _session.Issue(new PlayerCommand.Rally(_player, building, at.X, at.Y));
        return new InputFeedback(FeedbackKind.RallyPing);
    }

    public InputFeedback Build(string typeId, (int X, int Y) tile)
    {
        BuildingDef? def = _session.Simulation.Content.BuildingOrNull(typeId);
        if (def == null || !_session.Simulation.Buildings.CanPlace(tile.X, tile.Y, def.FootprintWidth, def.FootprintHeight, def.PlacementClearance))
        {
            return Refused(InputNotice.InvalidBuildPlacement);
        }

        _session.Issue(new PlayerCommand.Build(_player, typeId, tile.X, tile.Y));
        return new InputFeedback(FeedbackKind.BuildPing);
    }

    /// <summary>Right click with nothing armed: attack an enemy, work on a site or resource, otherwise move.</summary>
    public InputFeedback Context(WorldPoint at, ScreenPoint? screen, Modifiers modifiers)
    {
        bool queued = modifiers.HasFlag(Modifiers.Shift);
        int? target = _picker.EntityAt(at, screen);
        if (target is int enemy && !_picker.IsOwn(enemy))
        {
            return Attack(enemy, queued);
        }

        List<int> workers = _selection.Workers();
        if (workers.Count > 0 && target is int site && _world.ConstructionSites.Has(site))
        {
            _session.Issue(new PlayerCommand.Construct(_player, workers, site, queued));
            MoveOthers(at, queued);
            return new InputFeedback(FeedbackKind.BuildPing, Queued: queued);
        }

        if (workers.Count > 0 && _picker.ResourceNodeAt(at) is int node)
        {
            _session.Issue(new PlayerCommand.Harvest(_player, workers, node, queued));
            MoveOthers(at, queued);
            return new InputFeedback(FeedbackKind.HarvestPing, Queued: queued);
        }

        return modifiers.HasFlag(Modifiers.Ctrl) ? AttackMove(at, queued) : Move(at, queued);
    }

    /// <summary>Actions that take effect at once, with no confirming click.</summary>
    public InputFeedback Immediate(GameAction action) => action switch
    {
        GameAction.Hold => Hold(),
        GameAction.Train train => ToBuilding(
            _selection.FirstBuilding((id, def) => def.SupportsTraining && Produces(id, _session.Simulation.Content.UnitOrNull(train.TypeId)?.ProducerTypes)),
            InputNotice.SelectProducer, id => new PlayerCommand.Train(_player, id, train.TypeId)),
        GameAction.Research research => ToBuilding(
            _selection.FirstBuilding((id, def) => def.SupportsResearch && Produces(id, _session.Simulation.Content.TechOrNull(research.TechId)?.ProducerTypes)),
            InputNotice.SelectProducer, id => new PlayerCommand.Research(_player, id, research.TechId)),
        GameAction.CancelBuild => ToBuilding(
            _selection.FirstBuilding((id, _) => _world.ConstructionSites.Has(id)),
            InputNotice.NothingToCancel, id => new PlayerCommand.CancelBuild(_player, id)),
        GameAction.CancelTrain => ToBuilding(
            _selection.FirstBuilding((id, _) => _world.ProductionQueues.TryGet(id, out var queue) && queue.Count > 0),
            InputNotice.NothingToCancel, id => new PlayerCommand.CancelTrain(_player, id)),
        GameAction.CancelResearch => ToBuilding(
            _selection.FirstBuilding((id, _) => _world.ResearchQueues.TryGet(id, out var queue) && queue.Count > 0),
            InputNotice.NothingToCancel, id => new PlayerCommand.CancelResearch(_player, id)),
        _ => throw new System.ArgumentException($"Unhandled action {action.GetType().Name}.", nameof(action)),
    };

    private InputFeedback Hold()
    {
        List<int> units = _selection.Units();
        if (units.Count == 0)
        {
            return Refused(InputNotice.SelectUnitsFirst);
        }

        _session.Issue(new PlayerCommand.Hold(_player, units));
        return new InputFeedback(FeedbackKind.CommandIssued);
    }

    private InputFeedback Attack(int target, bool queued)
    {
        _session.Issue(new PlayerCommand.Attack(_player, _selection.Units(), target, queued));
        return new InputFeedback(FeedbackKind.AttackPing, Queued: queued);
    }

    private InputFeedback AttackMove(WorldPoint at, bool queued)
    {
        _session.Issue(new PlayerCommand.AttackMove(_player, _selection.Units(), at.X, at.Y, queued));
        return new InputFeedback(FeedbackKind.AttackPing, Queued: queued);
    }

    /// <summary>Soldiers selected together with workers walk along instead of ignoring the click.</summary>
    private void MoveOthers(WorldPoint at, bool queued)
    {
        List<int> others = _selection.Units();
        others.RemoveAll(_selection.IsWorker);
        if (others.Count > 0)
        {
            _session.Issue(new PlayerCommand.Move(_player, others, at.X, at.Y, queued));
        }
    }

    private InputFeedback ToBuilding(int? building, InputNotice missing, System.Func<int, PlayerCommand> command)
    {
        if (building is not int id)
        {
            return Refused(missing);
        }

        _session.Issue(command(id));
        return new InputFeedback(FeedbackKind.CommandIssued);
    }

    /// <summary>As in the core: a finished building, and an empty producer list means any of them will do.</summary>
    private bool Produces(int building, IReadOnlyList<string>? producerTypes)
    {
        if (producerTypes == null || _world.ConstructionSites.Has(building))
        {
            return false;
        }

        string type = _world.Tags.Get(building).TypeId;
        return producerTypes.Count == 0 || System.Linq.Enumerable.Contains(producerTypes, type);
    }

    private static InputFeedback Refused(InputNotice notice) => new(FeedbackKind.Rejected, notice);
}
