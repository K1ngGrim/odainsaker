using System;
using System.Collections.Generic;
using Godot;

namespace Odainsaker.scrips.world;

// Vertex arrays of one mesh surface.
public record MeshArrays(Vector3[] Vertices, Vector3[] Normals, Color[] Colors, int[] Indices);

// What the mesher makes for one chunk: land and water as two surfaces, and the triangles of the land for the collider.
// Plain arrays, no Godot objects, so later the mesher can run on worker threads.
public record ChunkMeshData(Vector2I Coord, MeshArrays Land, MeshArrays Water, Vector3[] CollisionFaces);

// Turns the blocks of a chunk into vertex arrays. Only faces that can be seen are made:
// land next to air or water, water next to air. Each side gets its own shade, so the blocks stay readable.
public static class ChunkMesher
{
	// Up, down, +x, -x, +z, -z (same order as Corners and Shade).
	private static readonly Vector3I[] Directions =
	{
		Vector3I.Up, Vector3I.Down, Vector3I.Right, Vector3I.Left, Vector3I.Back, Vector3I.Forward,
	};

	// The four corners of each face, clockwise seen from outside (Godot's front faces are clockwise).
	private static readonly Vector3[][] Corners =
	{
		new Vector3[] { new(0, 1, 0), new(1, 1, 0), new(1, 1, 1), new(0, 1, 1) }, // up
		new Vector3[] { new(0, 0, 1), new(1, 0, 1), new(1, 0, 0), new(0, 0, 0) }, // down
		new Vector3[] { new(1, 0, 1), new(1, 1, 1), new(1, 1, 0), new(1, 0, 0) }, // +x
		new Vector3[] { new(0, 0, 0), new(0, 1, 0), new(0, 1, 1), new(0, 0, 1) }, // -x
		new Vector3[] { new(0, 0, 1), new(0, 1, 1), new(1, 1, 1), new(1, 0, 1) }, // +z
		new Vector3[] { new(1, 0, 0), new(1, 1, 0), new(0, 1, 0), new(0, 0, 0) }, // -z
	};

	// Brightness of each face, on top of the real light.
	private static readonly float[] Shade = { 1f, 0.7f, 0.88f, 0.88f, 0.94f, 0.94f };

	// The lists of one surface while it is built.
	private class Surface
	{
		public readonly List<Vector3> Vertices = new();
		public readonly List<Vector3> Normals = new();
		public readonly List<Color> Colors = new();
		public readonly List<int> Indices = new();

		public MeshArrays ToArrays() =>
			new(Vertices.ToArray(), Normals.ToArray(), Colors.ToArray(), Indices.ToArray());
	}

	// worldBlock answers for blocks outside this chunk (x/y/z in world blocks), so no faces are made
	// between two chunks.
	public static ChunkMeshData Build(Chunk chunk, Func<int, int, int, BlockType> worldBlock)
	{
		var land = new Surface();
		var water = new Surface();
		var collision = new List<Vector3>();
		int startX = chunk.Coord.X * Chunk.Size;
		int startZ = chunk.Coord.Y * Chunk.Size;

		for (int y = 0; y < Chunk.Height; y++)
		{
			for (int z = 0; z < Chunk.Size; z++)
			{
				for (int x = 0; x < Chunk.Size; x++)
				{
					BlockType block = chunk.Get(x, y, z);
					if (block == BlockType.Air)
						continue;
					bool isWater = block == BlockType.Water;

					for (int face = 0; face < 6; face++)
					{
						Vector3I d = Directions[face];
						int nx = x + d.X, ny = y + d.Y, nz = z + d.Z;
						BlockType neighbour = Chunk.Contains(nx, ny, nz)
							? chunk.Get(nx, ny, nz)
							: worldBlock(startX + nx, ny, startZ + nz);
						// Land is seen through air and water, water only from the air.
						bool hidden = isWater ? neighbour != BlockType.Air : Blocks.IsSolid(neighbour);
						if (hidden)
							continue;

						Color baseColour = face == 0 ? Blocks.TopColor(block) : Blocks.SideColor(block);
						float light = Shade[face];
						if (!isWater)
							light *= Variation(startX + x, y, startZ + z);
						var colour = new Color(baseColour.R * light, baseColour.G * light, baseColour.B * light);

						// Four corners in metres, inside the chunk.
						Surface surface = isWater ? water : land;
						int start = surface.Vertices.Count;
						foreach (Vector3 corner in Corners[face])
						{
							surface.Vertices.Add((new Vector3(x, y, z) + corner) * VoxelWorld.BlockSize);
							surface.Normals.Add(d);
							surface.Colors.Add(colour);
						}

						// Two triangles: 0-1-2 and 0-2-3.
						surface.Indices.Add(start); surface.Indices.Add(start + 1); surface.Indices.Add(start + 2);
						surface.Indices.Add(start); surface.Indices.Add(start + 2); surface.Indices.Add(start + 3);

						// Same two triangles as a plain list for the collider (water has none: the player walks through it).
						if (!isWater)
						{
							List<Vector3> v = surface.Vertices;
							collision.Add(v[start]); collision.Add(v[start + 1]); collision.Add(v[start + 2]);
							collision.Add(v[start]); collision.Add(v[start + 2]); collision.Add(v[start + 3]);
						}
					}
				}
			}
		}

		return new ChunkMeshData(chunk.Coord, land.ToArrays(), water.ToArrays(), collision.ToArray());
	}

	// A small brightness difference per block (0.95..1.05), so a meadow does not look like one plastic sheet.
	private static float Variation(int x, int y, int z)
	{
		uint h = (uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)z * 83492791u;
		h = (h ^ (h >> 13)) * 1274126177u;
		return 0.95f + (h >> 24) / 255f * 0.1f;
	}
}