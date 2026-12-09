using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Temnorid.Craft.EditorTools
{
	/// <summary>
	/// The land and sky of Craft: tileable grass, dirt and sand textures painted from noise (so no image has to be downloaded), their URP Lit
	/// materials, and a procedural sky with a sun disc, haze toward the horizon and three-colour ambient light. Textures are made once and kept in
	/// <c>Assets/Textures</c>; delete one to paint it again.
	/// </summary>
	public static class CraftLand
	{
		const string TextureDir = "Assets/Textures";
		const string MaterialDir = "Assets/Materials";
		const int Size = 512;

		/// <summary>Sets the sky, the sun, the ambient light and the fog of the open scene. <paramref name="sun"/> is the scene's directional light.</summary>
		public static void ApplySky(Light sun, Camera camera)
		{
			var sky = LoadOrCreate(MaterialDir + "/Sky.mat", () => new Material(Shader.Find("Skybox/Procedural")));
			sky.SetFloat("_SunDisk", 2f);          // high quality sun disc
			sky.SetFloat("_SunSize", 0.045f);
			sky.SetFloat("_SunSizeConvergence", 6f);
			sky.SetFloat("_AtmosphereThickness", 0.85f);
			sky.SetColor("_SkyTint", new Color(0.46f, 0.56f, 0.72f));
			sky.SetColor("_GroundColor", new Color(0.42f, 0.44f, 0.38f));
			sky.SetFloat("_Exposure", 1.2f);
			EditorUtility.SetDirty(sky);

			sun.color = new Color(1f, 0.95f, 0.86f);
			sun.intensity = 1.35f;
			sun.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
			sun.shadows = LightShadows.Soft;
			sun.shadowStrength = 0.75f;

			RenderSettings.skybox = sky;
			RenderSettings.sun = sun;
			RenderSettings.ambientMode = AmbientMode.Trilight;
			RenderSettings.ambientSkyColor = new Color(0.58f, 0.68f, 0.82f);
			RenderSettings.ambientEquatorColor = new Color(0.58f, 0.6f, 0.56f);
			RenderSettings.ambientGroundColor = new Color(0.34f, 0.32f, 0.27f);
			// A light haze that hides the end of the land and blends it into the sky's horizon.
			RenderSettings.fog = true;
			RenderSettings.fogMode = FogMode.Linear;
			RenderSettings.fogColor = new Color(0.74f, 0.82f, 0.9f);
			RenderSettings.fogStartDistance = 140f;
			RenderSettings.fogEndDistance = 760f;

			camera.clearFlags = CameraClearFlags.Skybox;
			camera.farClipPlane = 900f;
		}

		public static Material Grass() => LandMaterial("Grass", () => Paint(new Color(0.31f, 0.5f, 0.24f), new Color(0.42f, 0.6f, 0.28f), new Color(0.22f, 0.38f, 0.17f), new Color(0.55f, 0.6f, 0.3f), 11, 0.55f, 0.03f));
		public static Material Dirt() => LandMaterial("Dirt", () => Paint(new Color(0.56f, 0.45f, 0.32f), new Color(0.66f, 0.55f, 0.4f), new Color(0.43f, 0.34f, 0.24f), new Color(0.72f, 0.68f, 0.6f), 23, 0.45f, 0.025f));
		public static Material Sand() => LandMaterial("Sand", () => Paint(new Color(0.78f, 0.7f, 0.55f), new Color(0.86f, 0.79f, 0.64f), new Color(0.66f, 0.58f, 0.44f), new Color(0.6f, 0.58f, 0.55f), 37, 0.35f, 0.018f));

		static Material LandMaterial(string name, System.Func<Texture2D> paint)
		{
			var texture = LandTexture(name, paint);
			var material = LoadOrCreate(MaterialDir + "/Land" + name + ".mat", () => new Material(Shader.Find("Universal Render Pipeline/Lit")));
			material.SetTexture("_BaseMap", texture);
			material.mainTexture = texture;
			material.SetColor("_BaseColor", Color.white);
			material.SetFloat("_Smoothness", 0.05f);
			material.SetFloat("_Metallic", 0f);
			EditorUtility.SetDirty(material);
			return material;
		}

		static Texture2D LandTexture(string name, System.Func<Texture2D> paint)
		{
			var path = TextureDir + "/" + name + ".png";
			if (!File.Exists(path))
			{
				Directory.CreateDirectory(TextureDir);
				var made = paint();
				File.WriteAllBytes(path, made.EncodeToPNG());
				Object.DestroyImmediate(made);
				AssetDatabase.ImportAsset(path);
			}
			var importer = (TextureImporter)AssetImporter.GetAtPath(path);
			if (importer.wrapMode != TextureWrapMode.Repeat || importer.anisoLevel != 8)
			{
				importer.wrapMode = TextureWrapMode.Repeat;
				importer.anisoLevel = 8;
				importer.mipmapEnabled = true;
				importer.SaveAndReimport();
			}
			return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
		}

		/// <summary>
		/// A tileable painted texture: large soft patches between <paramref name="dark"/> and <paramref name="light"/> around <paramref name="base"/>, finer mottling,
		/// and small speckles of <paramref name="fleck"/> (pebbles, dry blades) covering about <paramref name="fleckAmount"/> of the pixels.
		/// </summary>
		static Texture2D Paint(Color @base, Color light, Color dark, Color fleck, int seed, float contrast, float fleckAmount)
		{
			var texture = new Texture2D(Size, Size, TextureFormat.RGB24, true);
			var random = new System.Random(seed);
			var pixels = new Color[Size * Size];
			for (var y = 0; y < Size; y++)
				for (var x = 0; x < Size; x++)
				{
					var u = (float)x / Size;
					var v = (float)y / Size;
					var n = 0.55f * Noise(u, v, 4, seed) + 0.3f * Noise(u, v, 12, seed + 1) + 0.15f * Noise(u, v, 48, seed + 2);
					n = (n - 0.5f) * 2f * contrast;
					var colour = n >= 0f ? Color.Lerp(@base, light, n) : Color.Lerp(@base, dark, -n);
					var grain = (float)random.NextDouble() * 0.06f - 0.03f;
					colour = new Color(colour.r + grain, colour.g + grain, colour.b + grain);
					pixels[y * Size + x] = colour;
				}
			// Speckles: small blobs of 1 to 3 pixels, wrapped at the edges so the texture still tiles.
			var count = (int)(Size * Size * fleckAmount / 4f);
			for (var i = 0; i < count; i++)
			{
				var cx = random.Next(Size);
				var cy = random.Next(Size);
				var r = random.NextDouble() < 0.25 ? 2 : 1;
				var tint = Color.Lerp(fleck, pixels[cy * Size + cx], 0.45f + (float)random.NextDouble() * 0.4f);
				for (var dy = -r + 1; dy < r; dy++)
					for (var dx = -r + 1; dx < r; dx++)
						pixels[((cy + dy + Size) % Size) * Size + (cx + dx + Size) % Size] = tint;
			}
			texture.SetPixels(pixels);
			texture.Apply(true);
			return texture;
		}

		/// <summary>Smooth value noise in 0..1 that repeats every 1 in u and v, on a grid of <paramref name="cells"/> cells.</summary>
		static float Noise(float u, float v, int cells, int seed)
		{
			var x = u * cells;
			var y = v * cells;
			var x0 = Mathf.FloorToInt(x);
			var y0 = Mathf.FloorToInt(y);
			var fx = x - x0;
			var fy = y - y0;
			fx = fx * fx * (3f - 2f * fx);
			fy = fy * fy * (3f - 2f * fy);
			float Corner(int cx, int cy)
			{
				cx = ((cx % cells) + cells) % cells;
				cy = ((cy % cells) + cells) % cells;
				unchecked
				{
					var h = cx * 374761393 + cy * 668265263 + seed * 982451653;
					h = (h ^ (h >> 13)) * 1274126177;
					return ((h ^ (h >> 16)) & 0xffff) / 65535f;
				}
			}
			var a = Mathf.Lerp(Corner(x0, y0), Corner(x0 + 1, y0), fx);
			var b = Mathf.Lerp(Corner(x0, y0 + 1), Corner(x0 + 1, y0 + 1), fx);
			return Mathf.Lerp(a, b, fy);
		}

		static Material LoadOrCreate(string path, System.Func<Material> make)
		{
			var material = AssetDatabase.LoadAssetAtPath<Material>(path);
			if (material != null) return material;
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			material = make();
			AssetDatabase.CreateAsset(material, path);
			return material;
		}
	}
}
