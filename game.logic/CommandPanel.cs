using System.Collections.Generic;
using Samjae.Core;

namespace Samjae.Game;

/// <summary>
/// One command button. <see cref="Blocked"/> says why it would fail now; the button is dimmed but still performs its
/// action, so a click and the hotkey always end the same way.
/// </summary>
public sealed record PanelButton(GameAction Action, string? Key, InputNotice Blocked, bool Active, int Ore = 0, int Gas = 0);

/// <summary>Which commands to offer for the selection. Slots are fixed, so a button never moves while the state changes.</summary>
public sealed class CommandPanel
{
    public const int Columns = 4;
    public const int Slots = 12;
    private const int BuildRow = 4;
    private const int ResearchRow = 4;
    private const int RallySlot = 7;
    private const int CancelRow = 8;
    private const int EscapeSlot = 11;

    private readonly MatchSession _session;
    private readonly InputController _input;
    private readonly Hotkeys _hotkeys;
    private readonly GameContent _content;
    private readonly World _world;

    public CommandPanel(MatchSession session, InputController input, Hotkeys hotkeys)
    {
        _session = session;
        _input = input;
        _hotkeys = hotkeys;
        _content = session.Simulation.Content;
        _world = session.Simulation.World;
    }

    /// <summary>Always <see cref="Slots"/> entries; null is an empty slot. Units win over buildings in a mixed selection.</summary>
    public PanelButton?[] Buttons()
    {
        var slots = new PanelButton?[Slots];
        if (_input.Selection.Units().Count > 0)
        {
            FillUnitOrders(slots);
        }
        else if (!_input.Selection.IsEmpty)
        {
            FillBuildingOrders(slots);
        }

        if (_input.Armed != ArmedMode.None)
        {
            slots[EscapeSlot] = Plain(new GameAction.Escape());
        }

        return slots;
    }

    private void FillUnitOrders(PanelButton?[] slots)
    {
        slots[0] = Plain(new GameAction.ArmMove(), _input.Armed == ArmedMode.Move);
        slots[1] = Plain(new GameAction.ArmAttack(), _input.Armed == ArmedMode.Attack);
        slots[2] = Plain(new GameAction.ArmPatrol(), _input.Armed == ArmedMode.Patrol);
        slots[3] = Plain(new GameAction.Hold());
        if (_input.Selection.Workers().Count == 0)
        {
            return;
        }

        for (int i = 0; i < _content.Buildings.Count && i < Columns; i++)
        {
            BuildingDef def = _content.Buildings[i];
            InputNotice blocked = Check(def.RequiredBuildingTypes, def.RequiredResearchIds, def.OreCost, def.GasCost);
            slots[BuildRow + i] = Make(new GameAction.ArmBuild(def.Id), blocked, _input.BuildTypeId == def.Id, def.OreCost, def.GasCost);
        }
    }

    private void FillBuildingOrders(PanelButton?[] slots)
    {
        Selection selection = _input.Selection;
        if (selection.FirstBuilding((id, _) => _world.ConstructionSites.Has(id)) != null)
        {
            slots[CancelRow] = Plain(new GameAction.CancelBuild());
        }

        int slot = 0;
        foreach (UnitDef unit in _content.Units)
        {
            if (slot < Columns && unit.IsTrainable && selection.TrainerOf(unit.Id) is int trainer)
            {
                slots[slot++] = Make(new GameAction.Train(unit.Id), CheckTrain(trainer, unit), false, unit.OreCost, unit.GasCost);
                slots[CancelRow + 1] = CancelButton(new GameAction.CancelTrain(), selection.FirstBuilding((id, _) => QueueLength(id) > 0));
            }
        }

        slot = ResearchRow;
        foreach (TechDef tech in _content.Techs)
        {
            if (slot < RallySlot && selection.ResearcherOf(tech.Id) is int researcher)
            {
                slots[slot++] = Make(new GameAction.Research(tech.Id), CheckResearch(researcher, tech), false, tech.OreCost, tech.GasCost);
                slots[CancelRow + 2] = CancelButton(new GameAction.CancelResearch(), selection.FirstBuilding((id, _) => _world.ResearchQueues.Has(id)));
            }
        }

        if (selection.FirstBuilding((_, def) => def.SupportsRally) != null)
        {
            slots[RallySlot] = Plain(new GameAction.ArmRally(), _input.Armed == ArmedMode.Rally);
        }
    }

    private InputNotice CheckTrain(int trainer, UnitDef unit)
    {
        int limit = _content.BuildingOrNull(_world.Tags.Get(trainer).TypeId)!.ProductionQueueLimit;
        InputNotice requirement = Check(unit.RequiredBuildingTypes, unit.RequiredResearchIds, 0, 0);
        return requirement != InputNotice.None ? requirement
            : QueueLength(trainer) >= limit ? InputNotice.QueueFull
            : CheckCost(unit.OreCost, unit.GasCost);
    }

    private InputNotice CheckResearch(int researcher, TechDef tech)
    {
        if (_world.HasTech(_session.LocalPlayer, tech.Id))
        {
            return InputNotice.AlreadyResearched;
        }

        InputNotice requirement = Check(tech.RequiredBuildingTypes, tech.RequiredResearchIds, 0, 0);
        int limit = _content.BuildingOrNull(_world.Tags.Get(researcher).TypeId)!.ProductionQueueLimit;
        int queued = _world.ResearchQueues.TryGet(researcher, out List<ResearchJob> queue) ? queue.Count : 0;
        return requirement != InputNotice.None ? requirement
            : queued >= limit ? InputNotice.QueueFull
            : CheckCost(tech.OreCost, tech.GasCost);
    }

    private InputNotice Check(IReadOnlyList<string> buildings, IReadOnlyList<string> research, int ore, int gas)
    {
        bool met = Requirements.HasBuildings(_world, _session.LocalPlayer, buildings)
            && Requirements.HasResearch(_world, _session.LocalPlayer, research);
        return met ? CheckCost(ore, gas) : InputNotice.MissingRequirement;
    }

    private InputNotice CheckCost(int ore, int gas)
    {
        ResourceStockpile stock = _world.Stockpile(_session.LocalPlayer);
        return stock.Ore >= ore && stock.Gas >= gas ? InputNotice.None : InputNotice.NotEnoughResources;
    }

    private int QueueLength(int building) => _world.ProductionQueues.TryGet(building, out List<ProductionJob> queue) ? queue.Count : 0;

    private PanelButton Plain(GameAction action, bool active = false) => Make(action, InputNotice.None, active, 0, 0);

    private PanelButton CancelButton(GameAction action, int? target) =>
        Make(action, target == null ? InputNotice.NothingToCancel : InputNotice.None, false, 0, 0);

    private PanelButton Make(GameAction action, InputNotice blocked, bool active, int ore, int gas) =>
        new(action, _hotkeys.KeyFor(action), blocked, active, ore, gas);
}
