using Godot;

namespace Odainsaker.scrips.world;

public class Chunk(Vector2I coord)
{
    public const int Size = 16;
    public const int Height = 128;

    public Vector2I Coord = coord;

    private readonly byte[] _blocks = new byte[Size * Size * Height];

    public static bool Contains(int x, int y, int z)
    {
        return x is >= 0 and < Size && z is >= 0 and < Size && y is >= 0 and < Height;
    }
    
    public BlockType Get(int x, int y, int z) => (BlockType)_blocks[Index(x, y, z)];

    public void Set(int x, int y, int z, BlockType block) => _blocks[Index(x, y, z)] = (byte)block;

    private static int Index(int x, int y, int z) => (y * Size + z) * Size + x;
}