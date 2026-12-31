using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The island for survival: blocks of one metre that can be dug up and put down. The same seed makes the same island on every headset,
/// so only what people changed has to be sent or saved. Everything in it is made with whole numbers, because fractions
/// can come out a tiny bit different on another kind of processor.
/// </summary>
public class BlockWorld : MonoBehaviour
{
    public const int Width = 48, Height = 24, Chunk = 8, Chunks = Width / Chunk;
    public const byte Air = 0, Grass = 1, Dirt = 2, Stone = 3, Log = 4, Leaves = 5, Planks = 6, Bricks = 7, Coal = 8, Iron = 9, Rock = 10, Torch = 11, Ember = 12, Spikes = 13, Apple = 14, Fire = 15;
    public const int Kinds = 16;
    public static readonly string[] Names = { "", "Grass", "Dirt", "Stone", "Logs", "Leaves", "Planks", "Bricks", "Coal", "Iron", "Bedrock", "Torches", "Ember", "Spikes", "Apples", "Campfire" };
    const int Middle = Width / 2;

    readonly byte[] cells = new byte[Width * Width * Height];
    /// <summary>What isn't how the seed made it.</summary>
    public Dictionary<ushort, byte> Edits { get; } = new Dictionary<ushort, byte>();
    readonly int[] tops = new int[Width * Width]; // the highest full block of each column
    readonly MeshFilter[] shown = new MeshFilter[Chunks * Chunks];
    readonly MeshCollider[] solid = new MeshCollider[Chunks * Chunks];
    readonly bool[] stale = new bool[Chunks * Chunks];
    readonly Dictionary<int, GameObject> props = new Dictionary<int, GameObject>();
    readonly Light[] lamps = new Light[6];
    readonly (float far, Vector3 at)[] nearest = new (float, Vector3)[6];
    float nextLamps;
    Material blocks, glow, fireGlow;
    Mesh torch, flame, spikes, logs, blaze;
    readonly List<Transform> flames = new List<Transform>();
    bool made;

    public int Seed { get; private set; }
    /// <summary>Where people wake up, next to the campfire.</summary>
    public Vector3 Home => transform.TransformPoint(new Vector3(Middle + 0.5f, homeHeight, Middle - 1.6f));
    public Vector3 FireAt => transform.TransformPoint(new Vector3(Middle + 0.5f, homeHeight + 0.4f, Middle + 0.5f));
    int homeHeight;

    public static bool Inside(int x, int y, int z) => x >= 0 && z >= 0 && y >= 0 && x < Width && z < Width && y < Height;
    public static ushort IndexOf(int x, int y, int z) => (ushort)(x + z * Width + y * Width * Width);
    public static Vector3Int CellOf(ushort index) => new Vector3Int(index % Width, index / (Width * Width), index / Width % Width);
    public byte At(int x, int y, int z) => Inside(x, y, z) ? cells[IndexOf(x, y, z)] : y < 0 ? Rock : Air;
    public byte At(Vector3Int c) => At(c.x, c.y, c.z);
    public Vector3Int CellAt(Vector3 world) => Vector3Int.FloorToInt(transform.InverseTransformPoint(world));
    public Vector3 CentreOf(Vector3Int c) => transform.TransformPoint(c + Vector3.one * 0.5f);
    /// <summary>Fills its whole place, so it can be stood on and nobody walks through it.</summary>
    public static bool IsFull(byte kind) => kind != Air && kind != Torch && kind != Spikes && kind != Fire && kind != Apple;
    public bool IsSolid(int x, int y, int z) => IsFull(At(x, y, z));

    /// <summary>The top of the ground below this height, in the island's own metres.</summary>
    public int GroundBelow(int x, int y, int z)
    {
        if (x < 0 || z < 0 || x >= Width || z >= Width) return 1;
        for (y = Mathf.Min(y, Height - 1); y >= 0; y--) if (IsSolid(x, y, z)) return y + 1;
        return 0;
    }

    public int TopOf(int x, int z) => x < 0 || z < 0 || x >= Width || z >= Width ? 0 : tops[x + z * Width] + 1;

    // ---------- Making it ----------

    public void Setup(Material plain, Material glowing)
    {
        if (made) return;
        made = true;
        blocks = new Material(plain) { name = "Blocks" };
        blocks.SetTexture("_BaseMap", BlockPicture.Make());
        blocks.SetTextureScale("_BaseMap", Vector2.one);
        blocks.SetTextureOffset("_BaseMap", Vector2.zero);
        blocks.SetColor("_BaseColor", Color.white);
        blocks.SetFloat("_Smoothness", 0f);
        blocks.SetFloat("_Metallic", 0f);
        glow = glowing;
        fireGlow = new Material(glowing) { name = "Fire" };
        fireGlow.SetColor("_BaseColor", new Color(1f, 0.55f, 0.15f));
        fireGlow.SetColor("_EmissionColor", new Color(1f, 0.34f, 0.05f) * 2.2f);
        for (int i = 0; i < shown.Length; i++)
        {
            var piece = new GameObject($"Chunk {i}");
            piece.transform.SetParent(transform, false);
            shown[i] = piece.AddComponent<MeshFilter>();
            shown[i].sharedMesh = new Mesh { name = $"Chunk {i}", indexFormat = IndexFormat.UInt32 };
            shown[i].sharedMesh.MarkDynamic();
            var skin = piece.AddComponent<MeshRenderer>();
            skin.sharedMaterial = blocks;
            skin.shadowCastingMode = ShadowCastingMode.Off;
            skin.allowOcclusionWhenDynamic = false;
            solid[i] = piece.AddComponent<MeshCollider>();
        }
        // Nobody walks off the edge
        for (int i = 0; i < 4; i++)
        {
            var edge = new GameObject("Edge").AddComponent<BoxCollider>();
            edge.transform.SetParent(transform, false);
            edge.transform.localPosition = new Vector3(i == 0 ? -0.5f : i == 1 ? Width + 0.5f : Width / 2f, Height, i == 2 ? -0.5f : i == 3 ? Width + 0.5f : Width / 2f);
            edge.size = i < 2 ? new Vector3(1f, Height * 3f, Width + 2f) : new Vector3(Width + 2f, Height * 3f, 1f);
        }
        torch = BoxMesh(new[] { (new Vector3(-0.05f, 0f, -0.05f), new Vector3(0.05f, 0.5f, 0.05f), Tile.Bark) });
        flame = BoxMesh(new[] { (new Vector3(-0.065f, 0.48f, -0.065f), new Vector3(0.065f, 0.62f, 0.065f), Tile.Ember) });
        blaze = BoxMesh(new[] { (new Vector3(-0.2f, 0.14f, -0.2f), new Vector3(0.2f, 0.4f, 0.2f), Tile.Ember), (new Vector3(-0.13f, 0.4f, -0.13f), new Vector3(0.13f, 0.62f, 0.13f), Tile.Ember), (new Vector3(-0.06f, 0.62f, -0.06f), new Vector3(0.05f, 0.82f, 0.05f), Tile.Ember),
            (new Vector3(0.12f, 0.36f, -0.05f), new Vector3(0.21f, 0.54f, 0.05f), Tile.Ember), (new Vector3(-0.22f, 0.36f, 0.04f), new Vector3(-0.13f, 0.5f, 0.14f), Tile.Ember) });
        logs = BoxMesh(new[] { (new Vector3(-0.42f, 0f, -0.3f), new Vector3(0.42f, 0.16f, -0.12f), Tile.Bark), (new Vector3(-0.42f, 0f, 0.12f), new Vector3(0.42f, 0.16f, 0.3f), Tile.Bark),
            (new Vector3(-0.3f, 0.16f, -0.42f), new Vector3(-0.12f, 0.32f, 0.42f), Tile.Bark), (new Vector3(0.12f, 0.16f, -0.42f), new Vector3(0.3f, 0.32f, 0.42f), Tile.Bark) });
        var points = new List<(Vector3, Vector3, Tile)> { (new Vector3(-0.48f, 0f, -0.48f), new Vector3(0.48f, 0.08f, 0.48f), Tile.Planks) };
        for (int i = 0; i < 9; i++)
        {
            Vector3 at = new Vector3(i % 3 - 1, 0f, i / 3 - 1) * 0.3f;
            points.Add((at + new Vector3(-0.045f, 0.08f, -0.045f), at + new Vector3(0.045f, 0.34f, 0.045f), Tile.Metal));
            points.Add((at + new Vector3(-0.022f, 0.34f, -0.022f), at + new Vector3(0.022f, 0.46f, 0.022f), Tile.Metal));
        }
        spikes = BoxMesh(points);
        for (int i = 0; i < lamps.Length; i++)
        {
            lamps[i] = new GameObject("Fire Light").AddComponent<Light>();
            lamps[i].transform.SetParent(transform, false);
            lamps[i].type = LightType.Point;
            lamps[i].color = new Color(1f, 0.62f, 0.28f);
            lamps[i].range = 9f;
            lamps[i].shadows = LightShadows.None;
            lamps[i].enabled = false;
        }
    }

    /// <summary>A whole new island.</summary>
    public void Build(int seed)
    {
        Seed = seed;
        Edits.Clear();
        foreach (GameObject prop in props.Values) Destroy(prop);
        props.Clear();
        Generate();
        for (int i = 0; i < stale.Length; i++) stale[i] = true;
        for (int z = 0; z < Width; z++) for (int x = 0; x < Width; x++) FindTop(x, z);
        for (int i = 0; i < cells.Length; i++) if (cells[i] == Fire) Prop((ushort)i, Fire);
        Refresh(int.MaxValue);
    }

    /// <summary>A number from 0 to 1023 that is always the same for a place.</summary>
    static int Chance(int x, int y, int z, int salt)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177 + salt * 1103515245);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (int)(h & 1023);
        }
    }

    /// <summary>Soft hills: between corners that are a few blocks apart it goes over smoothly. From 0 to 1023.</summary>
    static int Hills(int x, int z, int size, int salt)
    {
        int cx = x / size, cz = z / size;
        int Soft(int part) { int t = part * 1024 / size; return t * t / 1024 * (3072 - 2 * t) / 1024; }
        int fx = Soft(x % size), fz = Soft(z % size);
        int a = Chance(cx, 0, cz, salt), b = Chance(cx + 1, 0, cz, salt), c = Chance(cx, 0, cz + 1, salt), d = Chance(cx + 1, 0, cz + 1, salt);
        int low = a + (b - a) * fx / 1024, high = c + (d - c) * fx / 1024;
        return low + (high - low) * fz / 1024;
    }

    static int Hollows(int x, int y, int z, int salt)
    {
        const int size = 6;
        int cy = y / size, fy = y % size * 1024 / size;
        int low = Hills(x, z, size, salt + cy * 31), high = Hills(x, z, size, salt + (cy + 1) * 31);
        return low + (high - low) * fy / 1024;
    }

    void Generate()
    {
        Array.Clear(cells, 0, cells.Length);
        int s = Seed;
        int Ground(int x, int z) => 6 + Hills(x, z, 12, s) * 6 / 1024 + Hills(x, z, 5, s + 7) * 3 / 1024;
        homeHeight = Mathf.Clamp(Ground(Middle, Middle), 8, 12) + 1;
        for (int z = 0; z < Width; z++)
            for (int x = 0; x < Width; x++)
            {
                int far = Mathf.Max(Mathf.Abs(x - Middle), Mathf.Abs(z - Middle));
                int top = Ground(x, z);
                if (far <= 3) top = homeHeight - 1; // flat round the fire
                else if (far <= 6) top = (top * (far - 3) + (homeHeight - 1) * (7 - far)) / 4;
                for (int y = 0; y <= top; y++)
                {
                    byte kind = y == 0 ? Rock : y == top ? Grass : y > top - 3 ? Dirt : Stone;
                    if (kind == Stone)
                    {
                        int luck = Chance(x / 2, y / 2, z / 2, s + 11), pick = Chance(x, y, z, s + 13);
                        if (luck < 70 && pick < 700) kind = Coal;
                        else if (luck > 960 && pick < 560 && y < 9) kind = Iron;
                        else if (luck > 480 && luck < 500 && pick < 520 && y < 4) kind = Ember;
                    }
                    if (y > 0 && y < top - 1 && far > 5 && Hollows(x, y, z, s + 17) > 690) kind = Air;
                    cells[IndexOf(x, y, z)] = kind;
                }
            }
        // Trees, never so close that their leaves meet
        for (int gz = 0; gz < Width / 6; gz++)
            for (int gx = 0; gx < Width / 6; gx++)
            {
                if (Chance(gx, 3, gz, s + 19) > 640) continue;
                int x = gx * 6 + 2 + Chance(gx, 1, gz, s + 23) % 3, z = gz * 6 + 2 + Chance(gx, 2, gz, s + 29) % 3;
                if (Mathf.Max(Mathf.Abs(x - Middle), Mathf.Abs(z - Middle)) < 6 || x < 2 || z < 2 || x > Width - 3 || z > Width - 3) continue;
                int foot = Height - 1;
                while (foot > 0 && cells[IndexOf(x, foot, z)] != Grass) foot--;
                if (foot == 0) continue;
                int tall = 4 + Chance(gx, 4, gz, s + 31) % 2, crown = foot + tall;
                if (crown + 2 >= Height) continue;
                bool dead = Chance(gx, 5, gz, s + 37) < 260;
                for (int y = foot + 1; y <= crown; y++) cells[IndexOf(x, y, z)] = Log;
                if (dead) continue; // a bare trunk
                for (int y = crown - 2; y <= crown + 1; y++)
                    for (int dz = -2; dz <= 2; dz++)
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int wide = y >= crown ? 1 : 2;
                            if (Mathf.Abs(dx) > wide || Mathf.Abs(dz) > wide || Mathf.Abs(dx) == wide && Mathf.Abs(dz) == wide && (y > crown || Chance(x + dx, y, z + dz, s + 41) < 600)) continue;
                            int at = IndexOf(x + dx, y, z + dz);
                            if (cells[at] == Air) cells[at] = Leaves;
                        }
            }
        cells[IndexOf(Middle, homeHeight, Middle)] = Fire;
    }

    // ---------- Changing it ----------

    public void Set(ushort index, byte kind)
    {
        if (index >= cells.Length || kind >= Kinds || cells[index] == kind) return;
        cells[index] = kind;
        Edits[index] = kind;
        Prop(index, kind);
        Vector3Int c = CellOf(index);
        FindTop(c.x, c.z);
        // A block next door can be in another chunk, and shade reaches one block further
        for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int x = c.x + dx, z = c.z + dz;
                if (x >= 0 && z >= 0 && x < Width && z < Width) stale[x / Chunk + z / Chunk * Chunks] = true;
            }
    }

    void FindTop(int x, int z)
    {
        int y = Height - 1;
        while (y >= 0 && !IsFull(cells[IndexOf(x, y, z)])) y--;
        tops[x + z * Width] = y;
    }

    void Prop(ushort index, byte kind)
    {
        if (props.TryGetValue(index, out GameObject old))
        {
            Destroy(old);
            props.Remove(index);
        }
        if (kind != Torch && kind != Spikes && kind != Fire) return;
        Vector3Int c = CellOf(index);
        var prop = new GameObject(Names[kind]);
        prop.transform.SetParent(transform, false);
        prop.transform.localPosition = new Vector3(c.x + 0.5f, c.y, c.z + 0.5f);
        Part(prop.transform, kind == Spikes ? spikes : kind == Fire ? logs : torch, blocks);
        if (kind != Spikes)
        {
            Transform fire = Part(prop.transform, kind == Fire ? blaze : flame, fireGlow);
            if (kind == Fire) flames.Add(fire);
        }
        props[index] = prop;
        nextLamps = 0f;
    }

    static Transform Part(Transform on, Mesh mesh, Material material)
    {
        var part = new GameObject("Part");
        part.transform.SetParent(on, false);
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        var skin = part.AddComponent<MeshRenderer>();
        skin.sharedMaterial = material;
        skin.shadowCastingMode = ShadowCastingMode.Off;
        skin.allowOcclusionWhenDynamic = false;
        return part.transform;
    }

    public void Refresh(int most)
    {
        for (int i = 0; i < stale.Length && most > 0; i++)
        {
            if (!stale[i]) continue;
            stale[i] = false;
            most--;
            Draw(i % Chunks, i / Chunks);
        }
    }

    void LateUpdate()
    {
        Refresh(2);
        if (Time.time > nextLamps) PlaceLamps();
        for (int i = flames.Count - 1; i >= 0; i--)
            if (flames[i] == null) flames.RemoveAt(i);
            else flames[i].localScale = new Vector3(1f + 0.12f * Mathf.Sin(Time.time * 9f), 0.86f + 0.3f * Mathf.PerlinNoise(Time.time * 5f, 0.5f), 1f + 0.12f * Mathf.Cos(Time.time * 7f)); // it flickers
        for (int i = 0; i < lamps.Length; i++) if (lamps[i].enabled) lamps[i].intensity = 5.5f + 1.2f * Mathf.PerlinNoise(Time.time * 6f, i * 9f);
    }

    /// <summary>A headset can only do a few lights, so the closest fires get them.</summary>
    void PlaceLamps()
    {
        nextLamps = Time.time + 0.4f;
        Camera view = Camera.main;
        if (view == null) return;
        Vector3 eyes = transform.InverseTransformPoint(view.transform.position);
        var best = nearest;
        for (int i = 0; i < best.Length; i++) best[i].far = float.MaxValue;
        foreach (var pair in props)
        {
            byte kind = cells[pair.Key];
            if (kind != Torch && kind != Fire) continue;
            Vector3 at = pair.Value.transform.localPosition + Vector3.up * 0.75f;
            float far = (at - eyes).sqrMagnitude;
            for (int i = 0; i < best.Length; i++)
            {
                if (far >= best[i].far) continue;
                for (int k = best.Length - 1; k > i; k--) best[k] = best[k - 1];
                best[i] = (far, at);
                break;
            }
        }
        for (int i = 0; i < lamps.Length; i++)
        {
            lamps[i].enabled = best[i].far < 900f;
            if (lamps[i].enabled) lamps[i].transform.localPosition = best[i].at;
        }
    }

    // ---------- Drawing it ----------

    static readonly List<Vector3> corners = new List<Vector3>(8000), normals = new List<Vector3>(8000);
    static readonly List<Vector2> spots = new List<Vector2>(8000);
    static readonly List<int> triangles = new List<int>(12000);
    static readonly Vector3Int[] Ways = { Vector3Int.up, Vector3Int.down, Vector3Int.right, Vector3Int.left, new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1) };
    static readonly float[] FaceLight = { 1f, 0.5f, 0.8f, 0.8f, 0.66f, 0.66f };

    void Draw(int cx, int cz)
    {
        corners.Clear(); normals.Clear(); spots.Clear(); triangles.Clear();
        for (int y = 0; y < Height; y++)
            for (int z = cz * Chunk; z < cz * Chunk + Chunk; z++)
                for (int x = cx * Chunk; x < cx * Chunk + Chunk; x++)
                {
                    byte kind = cells[IndexOf(x, y, z)];
                    if (!IsFull(kind)) continue;
                    for (int f = 0; f < 6; f++)
                    {
                        Vector3Int way = Ways[f];
                        int nx = x + way.x, ny = y + way.y, nz = z + way.z;
                        if (ny < 0 || IsSolid(nx, ny, nz)) continue;
                        Face(corners, normals, spots, triangles, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), Vector3.one * 0.5f, way, TileOf(kind, f), FaceLight[f] * Sky(nx, ny, nz));
                    }
                }
        int i = cx + cz * Chunks;
        Mesh mesh = shown[i].sharedMesh;
        mesh.Clear();
        mesh.SetVertices(corners);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, spots);
        mesh.SetTriangles(triangles, 0);
        solid[i].sharedMesh = null;
        if (triangles.Count > 0) solid[i].sharedMesh = mesh;
    }

    /// <summary>How much of the sky's light gets there: all of it, some next to an open place, and hardly any in a cave.</summary>
    float Sky(int x, int y, int z)
    {
        if (y >= TopOf(x, z)) return 1f;
        if (y >= TopOf(x + 1, z) || y >= TopOf(x - 1, z) || y >= TopOf(x, z + 1) || y >= TopOf(x, z - 1)) return 0.62f;
        return y >= TopOf(x + 2, z) || y >= TopOf(x - 2, z) || y >= TopOf(x, z + 2) || y >= TopOf(x, z - 2) ? 0.4f : 0.2f;
    }

    public enum Tile { GrassTop, GrassSide, Dirt, Stone, Bark, LogTop, Leaves, Planks, Bricks, Coal, Iron, Rock, Ember, Metal, Hide, Bone }

    static Tile TileOf(byte kind, int face) => kind switch
    {
        Grass => face == 0 ? Tile.GrassTop : face == 1 ? Tile.Dirt : Tile.GrassSide,
        Dirt => Tile.Dirt, Stone => Tile.Stone, Leaves => Tile.Leaves, Planks => Tile.Planks, Bricks => Tile.Bricks, Coal => Tile.Coal, Iron => Tile.Iron, Ember => Tile.Ember,
        Log => face < 2 ? Tile.LogTop : Tile.Bark,
        _ => Tile.Rock,
    };

    static void Face(List<Vector3> to, List<Vector3> facing, List<Vector2> uv, List<int> tris, Vector3 centre, Vector3 half, Vector3 way, Tile tile, float light)
    {
        Vector3 up = way.y == 0f ? Vector3.up : Vector3.forward, right = Vector3.Cross(way, up);
        Vector3 n = Vector3.Scale(way, half), u = Vector3.Scale(up, half), r = Vector3.Scale(right, half);
        int start = to.Count;
        to.Add(centre + n - u - r); to.Add(centre + n + u - r); to.Add(centre + n + u + r); to.Add(centre + n - u + r);
        for (int i = 0; i < 4; i++) facing.Add(way);
        Rect at = BlockPicture.Place(tile, light);
        uv.Add(new Vector2(at.xMin, at.yMin)); uv.Add(new Vector2(at.xMin, at.yMax)); uv.Add(new Vector2(at.xMax, at.yMax)); uv.Add(new Vector2(at.xMax, at.yMin));
        tris.Add(start); tris.Add(start + 1); tris.Add(start + 2); tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
    }

    /// <summary>Tools, creatures and torches are a few boxes each, with the same picture.</summary>
    public static Mesh BoxMesh(IEnumerable<(Vector3 low, Vector3 high, Tile tile)> boxes)
    {
        var to = new List<Vector3>();
        var facing = new List<Vector3>();
        var uv = new List<Vector2>();
        var tris = new List<int>();
        foreach (var (low, high, tile) in boxes)
            for (int f = 0; f < 6; f++) Face(to, facing, uv, tris, (low + high) / 2f, (high - low) / 2f, Ways[f], tile, FaceLight[f]);
        var mesh = new Mesh { name = "Boxes" };
        mesh.SetVertices(to);
        mesh.SetNormals(facing);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    static readonly Dictionary<byte, Mesh> small = new Dictionary<byte, Mesh>();

    /// <summary>What it looks like in a hand.</summary>
    public Mesh SmallOf(byte kind)
    {
        if (kind == Torch) return torch;
        if (kind == Spikes) return spikes;
        if (small.TryGetValue(kind, out Mesh mesh) && mesh != null) return mesh;
        Vector3 half = Vector3.one * (kind == Apple ? 0.32f : 0.5f);
        var to = new List<Vector3>();
        var facing = new List<Vector3>();
        var uv = new List<Vector2>();
        var tris = new List<int>();
        for (int f = 0; f < 6; f++) Face(to, facing, uv, tris, Vector3.zero, half, Ways[f], kind == Apple ? Tile.Ember : TileOf(kind, f), FaceLight[f]);
        mesh = new Mesh { name = Names[kind] };
        mesh.SetVertices(to);
        mesh.SetNormals(facing);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(tris, 0);
        return small[kind] = mesh;
    }

    public Material Blocks => blocks;
    public Material Glow => glow;

    // ---------- Pointing at it ----------

    /// <summary>The first block a straight line meets, and the empty place in front of it.</summary>
    public bool Point(Vector3 from, Vector3 way, float reach, out Vector3Int hit, out Vector3Int before)
    {
        Vector3 at = transform.InverseTransformPoint(from);
        Vector3 dir = transform.InverseTransformDirection(way).normalized;
        Vector3Int cell = Vector3Int.FloorToInt(at);
        hit = before = cell;
        Vector3Int step = Vector3Int.zero;
        Vector3 next = Vector3.zero, each = Vector3.zero;
        for (int i = 0; i < 3; i++)
        {
            step[i] = dir[i] > 0f ? 1 : -1;
            each[i] = Mathf.Abs(dir[i]) < 1e-5f ? 1e9f : Mathf.Abs(1f / dir[i]);
            next[i] = Mathf.Abs(dir[i]) < 1e-5f ? 1e9f : (dir[i] > 0f ? cell[i] + 1 - at[i] : at[i] - cell[i]) * each[i];
        }
        float gone = 0f;
        while (gone <= reach)
        {
            if (At(cell) != Air && Inside(cell.x, cell.y, cell.z))
            {
                hit = cell;
                return true;
            }
            before = cell;
            int axis = next.x < next.y ? next.x < next.z ? 0 : 2 : next.y < next.z ? 1 : 2;
            gone = next[axis];
            next[axis] += each[axis];
            cell[axis] += step[axis];
        }
        return false;
    }

    void OnDestroy()
    {
        foreach (MeshFilter piece in shown) if (piece != null) Destroy(piece.sharedMesh);
        foreach (Mesh mesh in small.Values) Destroy(mesh);
        small.Clear();
        if (blocks != null)
        {
            Destroy(blocks.GetTexture("_BaseMap"));
            Destroy(blocks);
            Destroy(fireGlow);
        }
    }
}
