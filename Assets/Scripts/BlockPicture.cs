using UnityEngine;

/// <summary>
/// The picture on every block, painted by the game itself so that it takes no room in the download.
/// Sixteen kinds next to each other, each in eight shades from dark to bright.
/// </summary>
public static class BlockPicture
{
    const int Size = 32, Across = 16, Shades = 8;

    static float ShadeOf(int row) => 0.1f + 0.9f * row / (Shades - 1);

    /// <summary>Where that kind is in the picture. A little inside the edge, so that its neighbour never shows.</summary>
    public static Rect Place(BlockWorld.Tile tile, float light)
    {
        int row = Mathf.Clamp(Mathf.RoundToInt((light - 0.1f) / 0.9f * (Shades - 1)), 0, Shades - 1);
        const float inset = 1f / Size;
        return new Rect(((int)tile + inset) / Across, (row + inset) / Shades, (1f - 2f * inset) / Across, (1f - 2f * inset) / Shades);
    }

    static float Rough(int x, int y, int salt)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + salt * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 1023) / 1023f;
        }
    }

    static float Cloud(float x, float y, int salt) => Mathf.PerlinNoise(x * 0.17f + salt * 7.3f, y * 0.17f + salt * 3.1f);

    static Color Paint(BlockWorld.Tile tile, int x, int y)
    {
        int salt = (int)tile;
        float rough = Rough(x, y, salt), cloud = Cloud(x, y, salt), fine = Rough(x / 2, y / 2, salt + 50);
        Color dirt = Color.Lerp(new Color(0.20f, 0.13f, 0.08f), new Color(0.34f, 0.23f, 0.15f), cloud * 0.7f + rough * 0.3f);
        Color grass = Color.Lerp(new Color(0.13f, 0.21f, 0.08f), new Color(0.31f, 0.40f, 0.16f), cloud * 0.5f + rough * 0.5f);
        Color stone = Color.Lerp(new Color(0.26f, 0.27f, 0.29f), new Color(0.46f, 0.47f, 0.49f), cloud * 0.8f + fine * 0.2f);
        if (Mathf.Abs(cloud - 0.5f) < 0.018f) stone *= 0.6f; // cracks
        switch (tile)
        {
            case BlockWorld.Tile.GrassTop: return grass;
            case BlockWorld.Tile.GrassSide: return y > Size - 6 - (int)(Rough(x, 0, 3) * 7f) ? grass : dirt;
            case BlockWorld.Tile.Dirt: return fine > 0.93f ? stone : dirt;
            case BlockWorld.Tile.Stone: return stone;
            case BlockWorld.Tile.Bark:
            {
                float grain = Mathf.PerlinNoise(x * 0.55f, y * 0.07f);
                return Color.Lerp(new Color(0.11f, 0.08f, 0.06f), new Color(0.31f, 0.24f, 0.18f), grain * 0.8f + rough * 0.2f);
            }
            case BlockWorld.Tile.LogTop:
            {
                float far = new Vector2(x - 15.5f, y - 15.5f).magnitude + cloud * 3f;
                return far > 14f ? new Color(0.17f, 0.12f, 0.09f) : Color.Lerp(new Color(0.42f, 0.31f, 0.19f), new Color(0.58f, 0.45f, 0.29f), 0.5f + 0.5f * Mathf.Sin(far * 1.9f));
            }
            case BlockWorld.Tile.Leaves: return Color.Lerp(new Color(0.04f, 0.09f, 0.04f), new Color(0.20f, 0.30f, 0.11f), fine * 0.6f + rough * 0.4f);
            case BlockWorld.Tile.Planks:
            {
                int board = y / 8;
                bool gap = y % 8 == 0 || x == (board * 11 + 5) % Size;
                float grain = Mathf.PerlinNoise(x * 0.09f + board * 5f, y * 0.6f);
                return gap ? new Color(0.15f, 0.10f, 0.06f) : Color.Lerp(new Color(0.38f, 0.27f, 0.16f), new Color(0.56f, 0.42f, 0.26f), grain * 0.85f + rough * 0.15f);
            }
            case BlockWorld.Tile.Bricks:
            {
                int row = y / 8;
                bool gap = y % 8 < 1 || (x + row % 2 * 8) % 16 < 1;
                return gap ? new Color(0.15f, 0.15f, 0.15f) : stone * (0.85f + 0.3f * Rough((x + row % 2 * 8) / 16, row, 9));
            }
            case BlockWorld.Tile.Coal: return Cloud(x * 1.6f, y * 1.6f, 21) > 0.6f ? new Color(0.05f, 0.05f, 0.06f) * (0.7f + rough) : stone;
            case BlockWorld.Tile.Iron: return Cloud(x * 1.6f, y * 1.6f, 22) > 0.6f ? Color.Lerp(new Color(0.55f, 0.36f, 0.25f), new Color(0.80f, 0.60f, 0.46f), rough) : stone;
            case BlockWorld.Tile.Ember: return Cloud(x * 1.5f, y * 1.5f, 23) > 0.52f ? Color.Lerp(new Color(0.80f, 0.14f, 0.05f), new Color(1f, 0.52f, 0.12f), rough) : new Color(0.17f, 0.10f, 0.10f) * (0.7f + 0.6f * rough);
            case BlockWorld.Tile.Metal: return Color.Lerp(new Color(0.50f, 0.52f, 0.55f), new Color(0.74f, 0.76f, 0.79f), Mathf.PerlinNoise(x * 0.5f, y * 0.06f));
            case BlockWorld.Tile.Hide: return Color.Lerp(new Color(0.055f, 0.05f, 0.06f), new Color(0.17f, 0.15f, 0.17f), Mathf.PerlinNoise(x * 0.35f, y * 0.1f) * 0.7f + rough * 0.3f);
            case BlockWorld.Tile.Bone: return Color.Lerp(new Color(0.52f, 0.47f, 0.37f), new Color(0.80f, 0.75f, 0.63f), cloud * 0.6f + rough * 0.4f);
            default: return stone * (0.35f + 0.25f * fine);
        }
    }

    public static Texture2D Make()
    {
        var picture = new Texture2D(Size * Across, Size * Shades, TextureFormat.RGBA32, 4, false) { name = "Block Picture", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, anisoLevel = 2 };
        var pixels = new Color32[Size * Across * Size * Shades];
        for (int t = 0; t < Across; t++)
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    Color paint = Paint((BlockWorld.Tile)t, x, y);
                    for (int s = 0; s < Shades; s++)
                    {
                        Color shaded = paint * ShadeOf(s);
                        shaded.a = 1f;
                        pixels[t * Size + x + (s * Size + y) * Size * Across] = shaded;
                    }
                }
        picture.SetPixels32(pixels);
        picture.Apply(true, true);
        return picture;
    }
}
