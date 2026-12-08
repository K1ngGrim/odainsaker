namespace Odainsaker.scrips.world;

using Godot;

// Makes the blocks of a chunk from the seed: hills of grass, lakes and winding rivers with sand banks,
// and trees grouped into forests and meadows (round leaf trees, pines on higher ground).
// Everything only depends on the seed and the block position, so each chunk can be made on its own
// and a tree at a chunk border still fits together.
public class WorldGenerator
{
    // Average ground height in blocks (20 blocks = 10 m).
    public const int BaseHeight = 20;

    // Water fills every column up to this height (all air below y = WaterLevel becomes water).
    public const int WaterLevel = 16;

    // Rivers run where the river noise is close to 0. Below RiverWidth is water,
    // up to ValleyWidth the land sinks down to the bank.
    private const float RiverWidth = 0.035f;
    private const float ValleyWidth = 0.16f;

    // At most one tree per cell of 8 × 8 blocks, so trunks never stand inside each other.
    private const int TreeCell = 8;

    // How far a tree reaches from its trunk (in blocks): the generator looks this far into the neighbour chunks.
    private const int TreeReach = 5;

    private readonly int _seed;
    private readonly FastNoiseLite _hills;
    private readonly FastNoiseLite _rivers;
    private readonly FastNoiseLite _forests;

    public WorldGenerator(int seed)
    {
        _seed = seed;
        _hills = new FastNoiseLite
        {
            Seed = seed,
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            Frequency = 0.01f,                              // one hill about every 100 blocks (50 m)
            FractalType = FastNoiseLite.FractalTypeEnum.Fbm,
            FractalOctaves = 3,                             // small bumps on the big hills
        };
        _rivers = new FastNoiseLite
        {
            Seed = seed + 1,
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            Frequency = 0.005f,                             // long rivers
            FractalType = FastNoiseLite.FractalTypeEnum.Fbm,
            FractalOctaves = 2,                             // with small bends
        };
        _forests = new FastNoiseLite
        {
            Seed = seed + 2,
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            Frequency = 0.015f,                             // forests and meadows of about 30 m
        };
    }

    // Number of solid blocks in the column x/z (in blocks): the top block is at y = height - 1.
    public int SurfaceHeight(int x, int z)
    {
        float land = BaseHeight + _hills.GetNoise2D(x, z) * 10f; // 10..30 blocks = 5..15 m

        float river = Mathf.Abs(_rivers.GetNoise2D(x, z)); // 0 in the middle of a river
        if (river < RiverWidth)
        {
            // River bed: 1 to 3 blocks of water, deepest in the middle.
            return WaterLevel - 1 - (int)(2f * (1f - river / RiverWidth));
        }
        if (river < RiverWidth * 1.5f)
            return WaterLevel; // a narrow sand bank, level with the water

        if (river < ValleyWidth)
        {
            // Beside the river the land goes down to one block above the water in a soft valley.
            float bank = Mathf.Min(land, WaterLevel + 1);
            land = Mathf.Lerp(bank, land, Mathf.SmoothStep(RiverWidth * 1.5f, ValleyWidth, river));
        }
        return (int)land;
    }

    // Makes all blocks of one chunk.
    public Chunk Generate(Vector2I coord)
    {
        var chunk = new Chunk(coord);
        int startX = coord.X * Chunk.Size;
        int startZ = coord.Y * Chunk.Size;

        for (int x = 0; x < Chunk.Size; x++)
        {
            for (int z = 0; z < Chunk.Size; z++)
            {
                int height = SurfaceHeight(startX + x, startZ + z);
                int top = Mathf.Max(height, WaterLevel); // ground, or water up to the water level
                for (int y = 0; y < top; y++)
                    chunk.Set(x, y, z, ColumnBlock(height, y));
            }
        }

        PlaceTrees(chunk);
        return chunk;
    }

    // Block at height y of a column whose ground is "height" blocks high:
    // grass on top and 3 dirt below (sand instead at the water), then stone; water above low ground.
    private static BlockType ColumnBlock(int height, int y)
    {
        if (y >= height)
            return y < WaterLevel ? BlockType.Water : BlockType.Air;

        bool shore = height <= WaterLevel; // under water or level with it
        if (y >= height - 4)
        {
            if (shore)
                return BlockType.Sand;
            return y == height - 1 ? BlockType.Grass : BlockType.Dirt;
        }
        return BlockType.Stone;
    }

    // Goes through every tree cell near this chunk and builds the part of its tree that lies in the chunk.
    private void PlaceTrees(Chunk chunk)
    {
        int startX = chunk.Coord.X * Chunk.Size;
        int startZ = chunk.Coord.Y * Chunk.Size;
        int firstCellX = Mathf.FloorToInt((startX - TreeReach) / (float)TreeCell);
        int lastCellX = Mathf.FloorToInt((startX + Chunk.Size + TreeReach) / (float)TreeCell);
        int firstCellZ = Mathf.FloorToInt((startZ - TreeReach) / (float)TreeCell);
        int lastCellZ = Mathf.FloorToInt((startZ + Chunk.Size + TreeReach) / (float)TreeCell);

        for (int cellX = firstCellX; cellX <= lastCellX; cellX++)
            for (int cellZ = firstCellZ; cellZ <= lastCellZ; cellZ++)
                TreeInCell(chunk, cellX, cellZ);
    }

    // The tree of one cell, if it has one. Place, size and kind come from the seed and the cell.
    private void TreeInCell(Chunk chunk, int cellX, int cellZ)
    {
        // Trunk somewhere in the cell, at least one block away from its border.
        int x = cellX * TreeCell + 1 + (int)(Random01(cellX, cellZ, 1) * (TreeCell - 2));
        int z = cellZ * TreeCell + 1 + (int)(Random01(cellX, cellZ, 2) * (TreeCell - 2));

        // In a forest almost every cell has a tree, on a meadow hardly any.
        float chance = Mathf.Clamp(0.15f + _forests.GetNoise2D(x, z) * 1.5f, 0.03f, 0.9f);
        if (Random01(cellX, cellZ, 3) > chance)
            return;

        int ground = SurfaceHeight(x, z);
        if (ground <= WaterLevel)
            return; // no trees on sand or in water

        float size = Random01(cellX, cellZ, 4); // 0 = small, 1 = big
        bool pine = ground >= BaseHeight + 4 || Random01(cellX, cellZ, 5) < 0.15f;
        if (pine)
            Pine(chunk, x, ground, z, size);
        else
            LeafTree(chunk, x, ground, z, size);
    }

    // A round leaf tree: a short trunk and a big, slightly lumpy ball of leaves.
    private void LeafTree(Chunk chunk, int x, int ground, int z, float size)
    {
        int trunk = 8 + (int)(size * 3);    // 8..10 blocks = 4..5 m
        float radius = 3f + size * 1.5f;    // 3..4.5 blocks
        for (int y = ground; y < ground + trunk; y++)
            Put(chunk, x, y, z, BlockType.Wood);

        // Leaves: a ball around the top of the trunk, a bit flatter than wide.
        int middle = ground + trunk - 1;
        int r = Mathf.CeilToInt(radius);
        for (int dx = -r; dx <= r; dx++)
        {
            for (int dy = -r; dy <= r; dy++)
            {
                for (int dz = -r; dz <= r; dz++)
                {
                    float d = (dx * dx + dz * dz) / (radius * radius) + dy * dy / (radius * radius * 0.6f);
                    if (d > 1f)
                        continue;
                    // Some outer leaves are left out, so the ball looks lumpy.
                    if (d > 0.6f && Random01(x + dx, z + dz, 100 + middle + dy) < 0.35f)
                        continue;
                    Put(chunk, x + dx, middle + dy, z + dz, BlockType.Leaves);
                }
            }
        }
    }

    // A pine: a tall trunk and rings of needles that get smaller towards the top.
    private void Pine(Chunk chunk, int x, int ground, int z, float size)
    {
        int height = 11 + (int)(size * 6);  // 11..16 blocks = 5.5..8 m
        int needlesFrom = ground + 4;        // lowest needles 2 m up, so the player walks under them
        int tip = ground + height;
        for (int y = ground; y < tip - 1; y++)
            Put(chunk, x, y, z, BlockType.Wood);

        for (int y = needlesFrom; y <= tip; y++)
        {
            float up = (y - needlesFrom) / (float)(tip - needlesFrom); // 0 at the lowest ring, 1 at the tip
            float radius = Mathf.Lerp(3.2f, 0.5f, up);
            if ((tip - y) % 3 == 1)
                radius *= 0.6f; // every third ring is smaller: the layers of a pine
            int r = Mathf.CeilToInt(radius);
            for (int dx = -r; dx <= r; dx++)
                for (int dz = -r; dz <= r; dz++)
                    if (dx * dx + dz * dz <= radius * radius)
                        Put(chunk, x + dx, y, z + dz, BlockType.Needles);
        }
    }

    // Sets a block given in world blocks, if it lies in this chunk.
    // Leaves and needles only fill air, so they never cut a trunk or the ground.
    private static void Put(Chunk chunk, int x, int y, int z, BlockType block)
    {
        int localX = x - chunk.Coord.X * Chunk.Size;
        int localZ = z - chunk.Coord.Y * Chunk.Size;
        if (!Chunk.Contains(localX, y, localZ))
            return;
        if (block != BlockType.Wood && chunk.Get(localX, y, localZ) != BlockType.Air)
            return;
        chunk.Set(localX, y, localZ, block);
    }

    // A random number 0..1 that is always the same for the same seed and numbers (a hash, no state).
    private float Random01(int a, int b, int salt)
    {
        uint h = (uint)a * 374761393u + (uint)b * 668265263u + (uint)salt * 2246822519u + (uint)_seed * 3266489917u;
        h = (h ^ (h >> 15)) * 2246822519u;
        h = (h ^ (h >> 13)) * 3266489917u;
        h ^= h >> 16;
        return (h & 0xFFFFFF) / 16777216f;
    }
}