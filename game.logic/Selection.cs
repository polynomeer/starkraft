using System.Collections.Generic;
using Samjae.Core;

namespace Samjae.Game;

/// <summary>The local player's selected entities, always alive and in ascending id order.</summary>
public sealed class Selection
{
    private readonly Simulation _simulation;
    private readonly World _world;
    private readonly SortedSet<int> _ids = new();

    public Selection(Simulation simulation)
    {
        _simulation = simulation;
        _world = simulation.World;
    }

    public IReadOnlyCollection<int> Ids => _ids;
    public bool IsEmpty => _ids.Count == 0;

    public bool Contains(int id) => _ids.Contains(id);

    public void Clear() => _ids.Clear();

    public void Replace(IEnumerable<int> ids)
    {
        _ids.Clear();
        _ids.UnionWith(ids);
    }

    public void Add(IEnumerable<int> ids) => _ids.UnionWith(ids);

    public void Toggle(int id)
    {
        if (!_ids.Remove(id))
        {
            _ids.Add(id);
        }
    }

    public void DropDead() => _ids.RemoveWhere(id => !_world.IsAttackable(id));

    /// <summary>Selected units that can take orders, leaving out buildings.</summary>
    public List<int> Units() => Where(id => !_world.Footprints.Has(id));

    public List<int> Workers() => Where(IsWorker);

    public List<int> Where(System.Predicate<int> match)
    {
        var found = new List<int>();
        foreach (int id in _ids)
        {
            if (match(id))
            {
                found.Add(id);
            }
        }

        return found;
    }

    /// <summary>The first selected building whose definition passes the test, or null.</summary>
    public int? FirstBuilding(System.Func<int, BuildingDef, bool> match)
    {
        foreach (int id in _ids)
        {
            if (_world.Footprints.Has(id) && _simulation.Content.BuildingOrNull(_world.Tags.Get(id).TypeId) is BuildingDef def && match(id, def))
            {
                return id;
            }
        }

        return null;
    }

    public bool IsWorker(int id) =>
        !_world.Footprints.Has(id)
        && _simulation.Content.UnitOrNull(_world.Tags.Get(id).TypeId)?.Archetype == ConstructionSystem.WorkerArchetype;
}
