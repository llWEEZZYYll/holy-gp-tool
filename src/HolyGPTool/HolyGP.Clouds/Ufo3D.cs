using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using CodeWalker.GameFiles;
using SharpDX;

namespace HolyGP.Clouds;

/// <summary>
/// 3D UFOs on a Northern Lights sky pack, built the way the block clouds are: one of the pack's sky
/// models (aurora3_bc) gets its geometry swapped for a saucer - dome, upper hull, rim band, underside
/// with a glowing core, and a cone-shaped tractor beam - and the pack's map file places a handful
/// of them over Los Santos. Every other sheet of the pack is hidden.
///
/// The saucer is skinned from the pack's "aurora" picture, which the pack plays as a 64-picture
/// flipbook (8 × 8, about 13 a second). Each picture (512 × 256 px) holds the same atlas, a step
/// further on: a top view (upper hull and dome) on the left, an underside view on the right and a
/// beam strip at the far right (www/ufos.js draws it, at the places given by the Atlas constants
/// below). So as the pack plays its flipbook the rim lights chase round, the light ring underneath
/// blinks, the core pulses and rings run down the beam. The sheet shader isn't lit, so all the
/// shading is painted into the atlas.
/// </summary>
internal static class Ufo3D
{
	public record Options(int Count = 6, double Size = 160.0, double Low = 450.0, double High = 800.0, int Seed = 5, double Spread = 3200.0, bool Beam = true, bool AllHours = true);

	// Where the parts sit in one 512 × 256 picture, in pixels (www/ufos.js uses the same numbers).
	private const double TopX = 124, TopY = 128, BottomX = 372, BottomY = 128, DiscR = 116;
	private const double BeamX = 496, BeamTop = 14, BeamBottom = 242;

	private static readonly uint KeepHidden = JenkHash.GenHash("aurora_left");

	private static string ModsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM", "FiveM.app", "mods");

	/// <summary>A pixel of picture 0 as the model's UV (the pack's UV animation moves it from there).</summary>
	private static (float U, float V) Uv(double px, double py) => ((float)(px / 512.0 * 0.125), (float)(-1.0 + py / 256.0 * 0.125));

	public static BlockClouds.Mesh Build(Options o)
	{
		double R = Math.Clamp(o.Size, 30.0, 400.0) / 2.0;
		const int N = 48;
		var verts = new List<(float X, float Y, float Z, int Nx, int Ny, int Nz, float U, float V)>();
		var index = new List<int>();

		// A surface of revolution through the profile points (r, z in units of R). `uv` gives each
		// point's picture position from its angle and its radius. `outward` decides which way the
		// triangles face; `both` adds the inside too (for the beam).
		void Revolve((double r, double z)[] profile, Func<double, double, (double px, double py)> uv, Func<Vector3, Vector3> outward, bool both = false)
		{
			int start = verts.Count;
			foreach (var (r, z) in profile)
			{
				for (int i = 0; i <= N; i++)
				{
					double a = i * Math.PI * 2 / N;
					double x = Math.Cos(a) * r * R, y = Math.Sin(a) * r * R;
					var (px, py) = uv(a, r);
					var (u, v) = Uv(px, py);
					Vector3 n = Vector3.Normalize(outward(new Vector3((float)x, (float)y, (float)(z * R))));
					verts.Add(((float)x, (float)y, (float)(z * R), (int)Math.Round(n.X), (int)Math.Round(n.Y), (int)Math.Round(n.Z), u, v));
				}
			}
			for (int k = 0; k + 1 < profile.Length; k++)
			{
				for (int i = 0; i < N; i++)
				{
					int a0 = start + k * (N + 1) + i, a1 = a0 + 1, b0 = a0 + (N + 1), b1 = b0 + 1;
					foreach (var (p, q, s) in new[] { (a0, b0, b1), (a0, b1, a1) })
					{
						var P = verts[p]; var Q = verts[q]; var S = verts[s];
						Vector3 vp = new(P.X, P.Y, P.Z), vq = new(Q.X, Q.Y, Q.Z), vs = new(S.X, S.Y, S.Z);
						Vector3 face = Vector3.Cross(vq - vp, vs - vp);
						if (face.LengthSquared() < 1e-6f) continue;           // the point at the middle of a disc
						bool flip = Vector3.Dot(face, outward((vp + vq + vs) / 3f)) < 0;
						if (flip) index.AddRange(new[] { p, s, q }); else index.AddRange(new[] { p, q, s });
						if (both) { if (flip) index.AddRange(new[] { p, q, s }); else index.AddRange(new[] { p, s, q }); }
					}
				}
			}
		}

		// Drawn in this order: from below (where people look from), the underside covers the top.
		(double, double) Top(double a, double r) => (TopX + Math.Cos(a) * r * DiscR, TopY + Math.Sin(a) * r * DiscR);
		(double, double) Bottom(double a, double r) => (BottomX + Math.Cos(a) * r * DiscR, BottomY + Math.Sin(a) * r * DiscR);
		Vector3 FromMiddle(Vector3 p) => p;
		Revolve(new[] { (0.0, 0.42), (0.10, 0.41), (0.18, 0.37), (0.24, 0.30), (0.28, 0.20), (0.30, 0.12) }, Top, FromMiddle);
		Revolve(new[] { (0.30, 0.12), (0.55, 0.09), (0.80, 0.05), (1.0, 0.0) }, Top, FromMiddle);
		// The rim band takes the outer ring of the top view, where the rim lights are painted.
		Revolve(new[] { (1.0, 0.0), (1.0, -0.035) }, (a, r) => (TopX + Math.Cos(a) * DiscR * 0.995, TopY + Math.Sin(a) * DiscR * 0.995), FromMiddle);
		Revolve(new[] { (1.0, -0.035), (0.80, -0.09), (0.55, -0.13), (0.35, -0.15), (0.20, -0.165), (0.0, -0.17) }, Bottom, FromMiddle);
		if (o.Beam)
		{
			Revolve(new[] { (0.28, -0.18), (0.85, -3.0) }, (a, r) => (BeamX, r < 0.5 ? BeamTop : BeamBottom), p => new Vector3(p.X, p.Y, 0), both: true);
		}
		if (verts.Count >= 65535)
		{
			throw new InvalidOperationException("The saucer came out with too many points for one model.");
		}
		return new BlockClouds.Mesh(verts, index, 1);
	}

	/// <summary>Where the saucers hover: round Los Santos, not too close together.</summary>
	public static List<(float X, float Y, float Z, float Yaw)> Places(Options o)
	{
		var rnd = new Random(o.Seed * 7919 + 11);
		var list = new List<(float X, float Y, float Z, float Yaw)>();
		double cx = -300, cy = -700, far = Math.Clamp(o.Spread, 1200.0, 6000.0), near = Math.Min(900.0, far * 0.4);
		double low = Math.Min(o.Low, o.High), high = Math.Max(o.Low, o.High);
		int count = Math.Clamp(o.Count, 1, 24);
		for (int tries = 0; list.Count < count && tries < 5000; tries++)
		{
			double a = rnd.NextDouble() * Math.PI * 2, d = near + Math.Sqrt(rnd.NextDouble()) * (far - near);
			double x = cx + Math.Cos(a) * d, y = cy + Math.Sin(a) * d;
			double gap = Math.Max(500.0, far / Math.Sqrt(count) * 0.9);
			if (list.Any(p => Math.Pow(p.X - x, 2) + Math.Pow(p.Y - y, 2) < gap * gap)) continue;
			list.Add(((float)x, (float)y, (float)(low + rnd.NextDouble() * (high - low)), (float)(rnd.NextDouble() * 360.0)));
		}
		return list;
	}

	public static object Make(string src, string dest, byte[] atlas, byte[] blank, Options o)
	{
		if (!File.Exists(src))
		{
			throw new FileNotFoundException("That RPF isn't there any more: " + src);
		}
		string text = Path.Combine(Path.GetTempPath(), "holygp-ufo3d-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".rpf");
		try
		{
			// The atlas on the main picture (the one aurora3_bc reads), nothing on the curtain ends.
			Ufos.Make(src, text, blank, atlas);
			BlockClouds.Mesh mesh = Build(o);
			BlockClouds.PutModel(text, mesh);
			int placed = Place(text, Places(o));
			// The pack's models only show from 8 pm to 6 am; this turns every hour on, and fits the
			// saucer model's box to the saucer.
			SkyTypes.Fix(text, o.AllHours, new Dictionary<uint, (Vector3, Vector3)>
			{
				[JenkHash.GenHash("aurora3_bc")] = (new Vector3(mesh.Verts.Min(v => v.X), mesh.Verts.Min(v => v.Y), mesh.Verts.Min(v => v.Z)), new Vector3(mesh.Verts.Max(v => v.X), mesh.Verts.Max(v => v.Y), mesh.Verts.Max(v => v.Z))),
			});
			List<string> problems = CloudRpf.Verify(text);
			if (problems != null && problems.Count > 0)
			{
				throw new InvalidDataException("The new RPF didn't come out sound (" + string.Join("; ", problems.Take(3)) + "), so it wasn't kept.");
			}
			Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dest)));
			if (File.Exists(dest))
			{
				Backups.Keep(dest);
			}
			File.Copy(text, dest, overwrite: true);
			return new
			{
				ok = true,
				rpf = dest,
				ufos = placed,
				triangles = mesh.Index.Count / 3
			};
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
		}
	}

	public static object Install(string src, string name, byte[] atlas, byte[] blank, Options o)
	{
		name = string.Concat(name.Trim().Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
		if (name.Length == 0)
		{
			name = "holy_ufos";
		}
		if (!Directory.Exists(ModsDir))
		{
			throw new DirectoryNotFoundException("FiveM's mods folder wasn't found. Start FiveM once, or use Save as… and copy the file yourself.");
		}
		return Make(src, Path.Combine(ModsDir, name + ".rpf"), atlas, blank, o);
	}

	/// <summary>
	/// Puts the saucers in the map file that places aurora3_bc, in place of everything it placed.
	/// Each other map file keeps one entity (an empty map file is left out of the pack's streaming),
	/// switched to a curtain end, whose picture is now empty, so nothing else shows in the sky.
	/// </summary>
	private static int Place(string rpfPath, List<(float X, float Y, float Z, float Yaw)> places)
	{
		uint model = JenkHash.GenHash("aurora3_bc");
		RpfFile rpf = CloudRpf.Scan(rpfPath);
		var maps = new List<(RpfFileEntry Entry, YmapFile Map)>();
		foreach (RpfFileEntry e in CloudRpf.Files(rpf).Where(e => e.NameLower.EndsWith(".ymap")).ToList())
		{
			var y = new YmapFile(e);
			y.Load(e.File.ExtractFile(e), e);
			if ((y.AllEntities?.Length ?? 0) > 0)
			{
				maps.Add((e, y));
			}
		}
		var target = maps.FirstOrDefault(m => m.Map.AllEntities.Any(x => x._CEntityDef.archetypeName.Hash == model));
		if (target.Map == null)
		{
			throw new InvalidDataException("That RPF's map files don't place aurora3_bc, so there's nowhere to put the UFOs.");
		}
		CEntityDef template = target.Map.AllEntities.First(x => x._CEntityDef.archetypeName.Hash == model)._CEntityDef;
		foreach (var (entry, map) in maps)
		{
			if (map == target.Map)
			{
				foreach (YmapEntityDef old in map.AllEntities.ToList())
				{
					map.RemoveEntity(old);
				}
				int n = 0;
				foreach (var p in places)
				{
					CEntityDef def = template;
					def.position = new Vector3(p.X, p.Y, p.Z);
					double half = p.Yaw * Math.PI / 360.0;
					def.rotation = new Vector4(0f, 0f, (float)Math.Sin(half), (float)Math.Cos(half));
					def.scaleXY = 1f;
					def.scaleZ = 1f;
					def.guid = (uint)(1220708000 + n);
					map.AddEntity(new YmapEntityDef(map, n, ref def));
					n++;
				}
			}
			else
			{
				YmapEntityDef keep = map.AllEntities.OrderByDescending(x => x.Position.X * x.Position.X + x.Position.Y * x.Position.Y).First();
				CEntityDef def = keep._CEntityDef;
				def.archetypeName = new MetaHash(KeepHidden);
				foreach (YmapEntityDef old in map.AllEntities.ToList())
				{
					map.RemoveEntity(old);
				}
				map.AddEntity(new YmapEntityDef(map, 0, ref def));
			}
			map.CalcExtents();
			map.CalcFlags();
			RpfFile.CreateFile(entry.Parent, entry.Name, map.Save());
		}
		return places.Count;
	}

	public static Options Read(JsonObject a)
	{
		return new Options((int)D("count", 6.0), D("size", 160.0), D("low", 450.0), D("high", 800.0), (int)D("seed", 5.0), D("spread", 3200.0), a["beam"]?.GetValue<bool>() ?? true, a["allHours"]?.GetValue<bool>() ?? true);
		double D(string k, double d)
		{
			return a[k]?.GetValue<double>() ?? d;
		}
	}
}
