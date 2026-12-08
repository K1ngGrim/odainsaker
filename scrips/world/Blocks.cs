using Godot;

namespace Odainsaker.scrips.world;

public enum BlockType : byte
{
    Air,
    Grass,
    Dirt,
    Stone,
    Sand,
    Water,
    Wood,
    Leaves,
    Needles,
}

public class Blocks
{
    private static readonly Color[] Top =
    [
        Colors.Transparent,
        new("#6FA34A"), // Grass
        new("#7A5A3A"), // Dirt
        new("#7D7A74"), // Stone
        new("#D9C58F"), // Sand
        new("#3A6FC4"), // Water
        new("#C68A45"), // Wood (light rings where it is cut)
        new("#6CBF3D"), // Leaves
        new("#2F6B3A"), // Needles
    ];

    private static readonly Color[] Side =
    [
        Colors.Transparent,
        new("#4F7F35"),
        new("#7A5A3A"),
        new("#7D7A74"),
        new("#D9C58F"),
        new("#3A6FC4"),
        new("#9A5F2C"),
        new("#6CBF3D"),
        new("#2F6B3A"),
    ];

    public static Color TopColor(BlockType block) => Top[(int)block];
    public static Color SideColor(BlockType block) => Side[(int)block];

    // Solid blocks hide the faces next to them and get a collider. Air and water do not.
    public static bool IsSolid(BlockType block) => block != BlockType.Air && block != BlockType.Water;
}