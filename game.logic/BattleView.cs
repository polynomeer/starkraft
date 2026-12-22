using System;
using Samjae.Core;

namespace Samjae.Game;

public readonly record struct ScreenPoint(float X, float Y);

public readonly record struct WorldPoint(Fix X, Fix Y)
{
    private const float Limit = 16384f;

    /// <summary>The only place screen maths enters the rules' number type. Clamped so a far-off click cannot overflow.</summary>
    public static WorldPoint FromFloat(float x, float y) => new(ToFix(x), ToFix(y));

    private static Fix ToFix(float value) => Fix.FromRaw((int)MathF.Round(Math.Clamp(value, -Limit, Limit) * Fix.OneRaw));
}

/// <summary>What input needs from the camera. The isometric projection stays out of the input rules.</summary>
public interface IBattleView
{
    WorldPoint ToWorld(ScreenPoint screen);
    ScreenPoint ToScreen(Position world);

    /// <summary>Whether the entity's drawn body is under the point. Bodies stand taller than the tile they occupy.</summary>
    bool CoversBody(int entity, ScreenPoint at);
}
