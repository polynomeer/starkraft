using System.Collections.Generic;
using Godot;

namespace Samjae.Client;

/// <summary>One sprite with the image kept in memory, so clicks can test its transparent pixels.</summary>
public sealed record Sprite(Texture2D Texture, Image Image)
{
    public bool IsOpaque(int x, int y) =>
        x >= 0 && y >= 0 && x < Image.GetWidth() && y < Image.GetHeight() && Image.GetPixel(x, y).A > 0.3f;
}

/// <summary>Loads sprites from the Kotlin client's resources until the art moves here, and paints placeholder terrain.</summary>
public sealed class Art
{
    private const string SpriteRoot = "../sim/src/main/resources/assets/sprites/sampajeon/";
    private const int DirtColumn = 4;
    private const int RockColumn = 5;

    private readonly Dictionary<string, Sprite> _sprites = new();

    /// <summary>The sprite named after a unit or building type.</summary>
    public Sprite Sprite(string typeId)
    {
        if (!_sprites.TryGetValue(typeId, out Sprite? sprite))
        {
            string path = ProjectSettings.GlobalizePath("res://" + SpriteRoot + typeId + ".png");
            Image image = Image.LoadFromFile(path) ?? throw new System.IO.FileNotFoundException("Missing sprite.", path);
            var readable = (Image)image.Duplicate();
            image.GenerateMipmaps();
            sprite = new Sprite(ImageTexture.CreateFromImage(image), readable);
            _sprites[typeId] = sprite;
        }

        return sprite;
    }

    public static Vector2I TerrainTile(int x, int y, bool blocked, FastNoiseLite noise) =>
        new(blocked ? RockColumn : noise.GetNoise2D(x, y) > 0.28f ? DirtColumn : (x * 7 + y * 13) % 4, 0);

    /// <summary>Atlas with grass variants in columns 0-3, dirt in 4 and rock in 5.</summary>
    public static TileSet BuildTileSet()
    {
        const int columns = RockColumn + 1;
        var atlas = Image.CreateEmpty(Iso.TileWidth * columns, Iso.TileHeight, false, Image.Format.Rgba8);
        var noise = new FastNoiseLite { Frequency = 0.09f, Seed = 11 };
        for (int column = 0; column < columns; column++)
        {
            PaintDiamond(atlas, column, noise);
        }

        var source = new TileSetAtlasSource
        {
            Texture = ImageTexture.CreateFromImage(atlas),
            TextureRegionSize = new Vector2I(Iso.TileWidth, Iso.TileHeight),
        };
        for (int column = 0; column < columns; column++)
        {
            source.CreateTile(new Vector2I(column, 0));
        }

        var tileSet = new TileSet
        {
            TileShape = TileSet.TileShapeEnum.Isometric,
            TileLayout = TileSet.TileLayoutEnum.DiamondDown,
            TileSize = new Vector2I(Iso.TileWidth, Iso.TileHeight),
        };
        tileSet.AddSource(source, 0);
        return tileSet;
    }

    private static void PaintDiamond(Image atlas, int column, FastNoiseLite noise)
    {
        Color baseColor = column switch
        {
            DirtColumn => new Color("7a6a48"),
            RockColumn => new Color("56544c"),
            _ => new Color("5f6d38").Lerp(new Color("6f7a3e"), column / 3f),
        };
        for (int y = 0; y < Iso.TileHeight; y++)
        {
            for (int x = 0; x < Iso.TileWidth; x++)
            {
                float dx = Mathf.Abs(x + 0.5f - Iso.TileWidth / 2f) / (Iso.TileWidth / 2f);
                float dy = Mathf.Abs(y + 0.5f - Iso.TileHeight / 2f) / (Iso.TileHeight / 2f);
                if (dx + dy <= 1.02f)
                {
                    float shade = noise.GetNoise2D(x + column * 37, y * 2) * 0.13f;
                    atlas.SetPixel(column * Iso.TileWidth + x, y, baseColor.Lightened(shade).Darkened(-Mathf.Min(shade, 0f)));
                }
            }
        }
    }
}
