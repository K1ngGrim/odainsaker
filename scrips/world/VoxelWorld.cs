namespace Odainsaker.scrips.world;

using System.Collections.Generic;
using Godot;

public partial class VoxelWorld : Node3D
{
	// Size of one block in metres (as in the Unity prototype).
	public const float BlockSize = 0.5f;

	// Same seed = same world.
	[Export] public int Seed = 1234;

	// Chunks per side (8 chunks = 64 m).
	[Export] public int WorldSize = 8;

	// The player: is put on the ground in the middle of the world.
	[Export] public Node3D Player;

	private WorldGenerator _generator;
	private readonly Dictionary<Vector2I, Chunk> _chunks = new();
	private StandardMaterial3D _material;
	private StandardMaterial3D _waterMaterial;

	// Called when the node enters the scene tree for the first time.
	public override void _Ready()
	{
		_generator = new WorldGenerator(Seed);
		_material = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true, // colour comes from the vertices
			VertexColorIsSrgb = true,      // the palette colours are sRGB
			Roughness = 0.9f,
		};
		_waterMaterial = new StandardMaterial3D
		{
			VertexColorUseAsAlbedo = true,
			VertexColorIsSrgb = true,
			AlbedoColor = new Color(1f, 1f, 1f, 0.7f),           // a bit see-through
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			CullMode = BaseMaterial3D.CullModeEnum.Disabled,     // also seen from below (under water)
			Roughness = 0.15f,                                   // shiny
		};

		// First all block data, then the meshes (the mesher looks into the neighbour chunks).
		for (int x = 0; x < WorldSize; x++)
			for (int z = 0; z < WorldSize; z++)
				_chunks[new Vector2I(x, z)] = _generator.Generate(new Vector2I(x, z));

		foreach (Chunk chunk in _chunks.Values)
			Show(ChunkMesher.Build(chunk, GetBlock));

		PlacePlayer();
	}

	// Block at a block position (in blocks, not metres). Outside the world is air, so the edge is a cliff.
	public BlockType GetBlock(int x, int y, int z)
	{
		if (y < 0 || y >= Chunk.Height)
			return BlockType.Air;

		var coord = new Vector2I(Mathf.FloorToInt(x / (float)Chunk.Size), Mathf.FloorToInt(z / (float)Chunk.Size));
		if (!_chunks.TryGetValue(coord, out Chunk chunk))
			return BlockType.Air;
		return chunk.Get(x - coord.X * Chunk.Size, y, z - coord.Y * Chunk.Size);
	}

	// Makes the node of one chunk: StaticBody3D (layer 1 "environment") with the land mesh and its collider,
	// and the water as its own mesh without a collider and without shadow.
	private void Show(ChunkMeshData data)
	{
		var body = new StaticBody3D
		{
			Name = $"Chunk_{data.Coord.X}_{data.Coord.Y}",
			Position = new Vector3(data.Coord.X, 0, data.Coord.Y) * Chunk.Size * BlockSize,
			CollisionLayer = 1,
			CollisionMask = 0,
		};

		body.AddChild(new MeshInstance3D { Mesh = MakeMesh(data.Land, _material) });
		body.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = data.CollisionFaces } });
		if (data.Water.Vertices.Length > 0)
		{
			body.AddChild(new MeshInstance3D
			{
				Name = "Water",
				Mesh = MakeMesh(data.Water, _waterMaterial),
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}
		AddChild(body);
	}

	// One ArrayMesh from the vertex arrays of a surface.
	private static ArrayMesh MakeMesh(MeshArrays surface, Material material)
	{
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = surface.Vertices;
		arrays[(int)Mesh.ArrayType.Normal] = surface.Normals;
		arrays[(int)Mesh.ArrayType.Color] = surface.Colors;
		arrays[(int)Mesh.ArrayType.Index] = surface.Indices;
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		mesh.SurfaceSetMaterial(0, material);
		return mesh;
	}
	
	private void PlacePlayer()
	{
		int middle = WorldSize * Chunk.Size / 2;
		int y = Chunk.Height - 1;
		while (y > 0 && GetBlock(middle, y, middle) == BlockType.Air)
			y--;
		Player.GlobalPosition = new Vector3(middle + 0.5f, y + 1, middle + 0.5f) * BlockSize + Vector3.Up * 2f;
	}
}