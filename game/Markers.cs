using System.Collections.Generic;
using Godot;
using Samjae.Core;
using Samjae.Game;

namespace Samjae.Client;

/// <summary>Selection rings on the ground and the fading pings that answer a command.</summary>
public partial class GroundMarkers : Node2D
{
    private const float PingSeconds = 0.6f;

    private readonly List<(Vector2 At, Color Color, float Left)> _pings = new();
    private WorldView _view = null!;
    private Selection _selection = null!;
    private World _world = null!;

    public void Build(WorldView view, Selection selection, World world)
    {
        _view = view;
        _selection = selection;
        _world = world;
        ZIndex = -1;
    }

    public void Ping(Vector2 canvas, FeedbackKind kind)
    {
        Color color = kind switch
        {
            FeedbackKind.Rejected => new Color("b9b4a8"),
            FeedbackKind.AttackPing => new Color("e2604a"),
            FeedbackKind.BuildPing or FeedbackKind.RallyPing => new Color("e8c860"),
            _ => new Color("7fd08a"),
        };
        _pings.Add((canvas, color, PingSeconds));
    }

    public override void _Process(double delta)
    {
        for (int i = _pings.Count - 1; i >= 0; i--)
        {
            _pings[i] = _pings[i] with { Left = _pings[i].Left - (float)delta };
            if (_pings[i].Left <= 0f)
            {
                _pings.RemoveAt(i);
            }
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (int id in _selection.Ids)
        {
            if (_view.NodeOf(id) is EntityNode node)
            {
                float radius = _world.Footprints.TryGet(id, out BuildingFootprint print) ? (print.Width + print.Height) * 34f : 24f;
                DrawRing(node.Position, radius, new Color("e8c860"));
            }
        }

        foreach ((Vector2 at, Color color, float left) in _pings)
        {
            float fraction = left / PingSeconds;
            DrawRing(at, 12f + 26f * fraction, color with { A = fraction });
        }
    }

    private void DrawRing(Vector2 centre, float radius, Color color)
    {
        DrawSetTransform(centre, 0f, new Vector2(1f, 0.5f));
        DrawArc(Vector2.Zero, radius, 0f, Mathf.Tau, 32, color, 2.5f);
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }
}

/// <summary>Health bars over anything hurt or selected.</summary>
public partial class HealthBars : Node2D
{
    private WorldView _view = null!;
    private Selection _selection = null!;
    private World _world = null!;

    public void Build(WorldView view, Selection selection, World world)
    {
        _view = view;
        _selection = selection;
        _world = world;
        ZIndex = 1;
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        foreach (int id in _world.Healths)
        {
            Health health = _world.Healths.Get(id);
            bool shown = health.Hp < health.MaxHp || _selection.Contains(id);
            if (!shown || _world.ResourceNodes.Has(id) || _view.NodeOf(id) is not { Visible: true } node)
            {
                continue;
            }

            float width = node.IsBuilding ? 90f : 34f;
            var corner = node.Position + new Vector2(-width / 2f, node.IsBuilding ? -120f : -70f);
            float fraction = Mathf.Clamp(health.Hp / (float)health.MaxHp, 0f, 1f);
            DrawRect(new Rect2(corner, new Vector2(width, 5f)), new Color(0f, 0f, 0f, 0.6f));
            DrawRect(new Rect2(corner, new Vector2(width * fraction, 5f)), fraction > 0.35f ? new Color("7fd08a") : new Color("e2604a"));
        }
    }
}
