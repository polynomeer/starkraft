using Samjae.Core;

namespace Samjae.Game;

/// <summary>Finds what is under a click. Enemies in the fog are never found, or a click would reveal them.</summary>
public sealed class Picker
{
    /// <summary>How far from a unit's centre a click still counts, in tiles.</summary>
    public static readonly Fix Reach = Fix.FromRatio(4, 5);

    private readonly Simulation _simulation;
    private readonly World _world;
    private readonly int _player;
    private readonly IBattleView? _view;

    /// <summary>Without a view, only positions on the ground count.</summary>
    public Picker(Simulation simulation, int player, IBattleView? view = null)
    {
        _view = view;
        _simulation = simulation;
        _world = simulation.World;
        _player = player;
    }

    /// <summary>
    /// The unit or building at the point, or null. The front-most unit drawn under the pointer wins, then a unit whose
    /// circle holds the point, then a building by footprint or drawing, then the nearest unit in reach. A minimap click
    /// has no screen point, so drawings do not count.
    /// </summary>
    public int? EntityAt(WorldPoint at, ScreenPoint? screen = null, bool ownOnly = false)
    {
        int? best = null;
        (int Tier, long Distance) bestRank = default;
        foreach (int id in _world.Tags)
        {
            if (!_world.IsAttackable(id) || !(IsOwn(id) || (!ownOnly && IsVisible(id))) || RankOf(id, at, screen) is not (int, long) rank)
            {
                continue;
            }

            if (best == null || rank.CompareTo(bestRank) < 0)
            {
                (best, bestRank) = (id, rank);
            }
        }

        return best;
    }

    public int? ResourceNodeAt(WorldPoint at)
    {
        int? best = null;
        long bestDistance = 0;
        foreach (int id in _world.ResourceNodes)
        {
            long distance = DistanceSquared(id, at);
            if (distance <= Squared(Reach) && _world.ResourceNodes.Get(id).Remaining > 0 && (best == null || distance < bestDistance))
            {
                (best, bestDistance) = (id, distance);
            }
        }

        return best;
    }

    public bool IsOwn(int id) => _world.Tags.TryGet(id, out UnitTag tag) && tag.Faction == _player;

    /// <summary>A building shows as soon as any tile of it is in sight.</summary>
    public bool IsVisible(int id)
    {
        if (!_world.Footprints.TryGet(id, out BuildingFootprint footprint))
        {
            Position position = _world.Positions.Get(id);
            return _simulation.Vision.IsVisible(_player, position.X.FloorToInt(), position.Y.FloorToInt());
        }

        for (int y = footprint.TileY; y < footprint.TileY + footprint.Height; y++)
        {
            for (int x = footprint.TileX; x < footprint.TileX + footprint.Width; x++)
            {
                if (_simulation.Vision.IsVisible(_player, x, y))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private (int Tier, long Distance)? RankOf(int id, WorldPoint at, ScreenPoint? screen)
    {
        bool drawnHere = screen is ScreenPoint point && _view != null && _view.CoversBody(id, point);
        long distance = DistanceSquared(id, at);
        if (_world.Footprints.TryGet(id, out BuildingFootprint footprint))
        {
            int x = at.X.FloorToInt() - footprint.TileX;
            int y = at.Y.FloorToInt() - footprint.TileY;
            return drawnHere || (x >= 0 && x < footprint.Width && y >= 0 && y < footprint.Height) ? (2, distance) : null;
        }

        if (drawnHere)
        {
            Position feet = _world.Positions.Get(id);
            return (0, -((long)feet.X.Raw + feet.Y.Raw));
        }

        if (distance <= Squared(_simulation.Content.RadiusOf(_world.Tags.Get(id).TypeId)))
        {
            return (1, distance);
        }

        return distance <= Squared(Reach) ? (3, distance) : null;
    }

    private long DistanceSquared(int id, WorldPoint at)
    {
        Position position = _world.Positions.Get(id);
        return Fix.LengthSquaredRaw(position.X - at.X, position.Y - at.Y);
    }

    private static long Squared(Fix value) => (long)value.Raw * value.Raw;
}
