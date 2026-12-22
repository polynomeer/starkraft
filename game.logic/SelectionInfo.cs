using System.Collections.Generic;
using Samjae.Core;

namespace Samjae.Game;

public enum Activity : byte
{
    Idle = 0,
    Moving,
    Attacking,
    Patrolling,
    Holding,
    Casting,
    Gathering,
    Carrying,
    Building,
    UnderConstruction,
    Producing,
    Researching,
}

/// <summary>One line of a building's queue. Only the first of each kind makes progress.</summary>
public readonly record struct QueueEntry(string Id, bool IsResearch, float Progress);

/// <summary>What the selection panel shows. The leading entity is the first unit, or the first building if there are no units.</summary>
public sealed record SelectionSummary(
    int Leader,
    string LeaderType,
    int Count,
    int Hp,
    int MaxHp,
    Activity Activity,
    float ConstructionProgress,
    IReadOnlyList<QueueEntry> Queue);

public static class SelectionInfo
{
    /// <summary>Null when nothing is selected. Health adds up over the whole selection.</summary>
    public static SelectionSummary? Summarise(Simulation simulation, Selection selection)
    {
        if (selection.IsEmpty)
        {
            return null;
        }

        World world = simulation.World;
        List<int> units = selection.Units();
        int leader = 0;
        int hp = 0;
        int maxHp = 0;
        foreach (int id in selection.Ids)
        {
            leader = leader == 0 ? (units.Count > 0 ? units[0] : id) : leader;
            hp += world.Healths.Get(id).Hp;
            maxHp += world.Healths.Get(id).MaxHp;
        }

        float built = world.ConstructionSites.TryGet(leader, out ConstructionSite site) ? Done(site.RemainingTicks, site.TotalTicks) : 1f;
        return new SelectionSummary(
            leader, world.Tags.Get(leader).TypeId, selection.Ids.Count, hp, maxHp, ActivityOf(world, leader), built, QueueOf(simulation, leader));
    }

    public static Activity ActivityOf(World world, int id)
    {
        if (world.Footprints.Has(id))
        {
            return world.ConstructionSites.Has(id) ? Activity.UnderConstruction
                : world.ProductionQueues.TryGet(id, out var units) && units.Count > 0 ? Activity.Producing
                : world.ResearchQueues.TryGet(id, out var techs) && techs.Count > 0 ? Activity.Researching
                : Activity.Idle;
        }

        if (world.Harvesters.TryGet(id, out Harvester harvester))
        {
            return harvester.CargoAmount > 0 ? Activity.Carrying : Activity.Gathering;
        }

        if (!world.Orders.TryGet(id, out List<Order> orders) || orders.Count == 0)
        {
            return world.AutoAttackTargets.Has(id) ? Activity.Attacking : Activity.Idle;
        }

        return orders[0] switch
        {
            Order.Attack or Order.AttackMove => Activity.Attacking,
            Order.Patrol => Activity.Patrolling,
            Order.Hold => Activity.Holding,
            Order.Construct => Activity.Building,
            Order.Cast => Activity.Casting,
            _ => Activity.Moving,
        };
    }

    private static List<QueueEntry> QueueOf(Simulation simulation, int building)
    {
        var entries = new List<QueueEntry>();
        if (simulation.World.ProductionQueues.TryGet(building, out List<ProductionJob> units))
        {
            for (int i = 0; i < units.Count; i++)
            {
                int total = simulation.Content.UnitOrNull(units[i].TypeId)?.BuildTicks ?? 0;
                entries.Add(new QueueEntry(units[i].TypeId, false, i == 0 ? Done(units[i].RemainingTicks, total) : 0f));
            }
        }

        if (simulation.World.ResearchQueues.TryGet(building, out List<ResearchJob> techs))
        {
            for (int i = 0; i < techs.Count; i++)
            {
                int total = simulation.Content.TechOrNull(techs[i].TechId)?.BuildTicks ?? 0;
                entries.Add(new QueueEntry(techs[i].TechId, true, i == 0 ? Done(techs[i].RemainingTicks, total) : 0f));
            }
        }

        return entries;
    }

    private static float Done(int remaining, int total) => total <= 0 ? 1f : 1f - remaining / (float)total;
}
