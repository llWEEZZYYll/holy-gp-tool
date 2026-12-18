using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using CodeWalker.GameFiles;
using SharpDX;
using static HolyGP.Clouds.DragonScene;

namespace HolyGP.Clouds;

/// <summary>
/// "Red moon genjutsu": a dark red dream-world over Los Santos, built on a Northern Lights sky pack
/// the way the towers scene is (same two sky models, same placing; see <see cref="DragonScene"/>):
///  - a giant blood-red moon low in the sky, cracked, with a dark ring, a red glow round it and a
///    vortex of dark red cloud swirling round it;
///  - tall wooden crosses standing round the city, some leaning, with torn dark banners hanging
///    from their cross-bars;
///  - crows hanging still in the sky, as if time had stopped.
/// Everything is our own design (www/genjutsu.js paints the picture): no symbol, emblem or picture
/// is taken from any show, game or other pack.
///
/// The picture both models read is the pack's 64-picture flipbook; every picture is the same, so
/// nothing flickers. Places in one 512 × 256 picture, in pixels (genjutsu.js uses the same numbers):
///  moon 0,0 256×256 · wood 256,0 64×256 · banner 320,0 96×256 · crow (wings out) 416,0 96×64 ·
///  crow (wings up) 416,64 96×64 · glow 416,128 64×64 · cloud streak 416,192 96×64.
/// </summary>
internal static class GenjutsuScene
{
	public record Options(
		double X = -300.0, double Y = -700.0, double Height = 0.0,
		int Crosses = 0, double Tallest = 520.0, double Spread = 2000.0,
		double MoonSize = 1600.0, double MoonHeight = 4200.0, double MoonDistance = 10000.0, double MoonAngle = 70.0,
		bool Vortex = false, int Crows = 0, int Seed = 5, bool AllHours = true, double Glow = 2.5, bool Eye = true,
		bool Spin = true, bool Change = true, double Loop = 8.0);

	private static readonly RectangleF Moon = new(0, 0, 256, 256);
	private static readonly RectangleF Wood = new(256, 0, 64, 256);
	private static readonly RectangleF Banner = new(320, 0, 96, 256);
	private static readonly RectangleF CrowOut = new(416, 0, 96, 64);
	private static readonly RectangleF CrowUp = new(416, 64, 96, 64);
	private static readonly RectangleF Glow = new(416, 128, 64, 64);
	private static readonly RectangleF Streak = new(416, 192, 96, 64);
	// For the eye moon (built from shapes, so its edges stay sharp however big it is):
	// the iris colour (a smooth radial blend; the moon picture's place) and plain colour swatches.
	private static readonly RectangleF Iris = Moon;
	private static RectangleF Swatch(int i) => new(480 + i % 2 * 16, 128 + i / 2 * 16, 16, 16);
	private const int SBlack = 0, SRim = 1, SRing = 2;
	/// <summary>How many pictures the pack's flipbook has: one copy of the moving marks for each.</summary>
	public const int Frames = 64;
	/// <summary>Copy k's swatch: 8 × 16 at (256 + (k % 8) * 8, (k / 8) * 16); only picture k paints it.</summary>
	private static RectangleF FrameSwatch(int k) => new(256 + k % 8 * 8, k / 8 * 16, 8, 16);
	private static (double, double)[] Small(RectangleF r)
		=> new[] { (r.X + 3.0, r.Y + 10.0), (r.X + 5.0, r.Y + 10.0), (r.X + 5.0, r.Y + 6.0), (r.X + 3.0, r.Y + 6.0) };
	/// <summary>
	/// How far copy k is from the commas (0) to the pinwheel (1): commas for the first 24 pictures,
	/// changing over 8, pinwheel for 24, changing back over 8.
	/// </summary>
	public static float Morph(int k)
	{
		static float Ease(float x) { x = Math.Clamp(x, 0f, 1f); return x * x * (3 - 2 * x); }
		if (k < 24) return 0f;
		if (k < 32) return Ease((k - 23) / 8f);
		if (k < 56) return 1f;
		return 1f - Ease((k - 55) / 8f);
	}
	/// <summary>A tiny square in the middle of a swatch: the face takes that one colour.</summary>
	private static (double, double)[] Flat(RectangleF r)
		=> new[] { (r.X + 6.0, r.Y + 10.0), (r.X + 10.0, r.Y + 10.0), (r.X + 10.0, r.Y + 6.0), (r.X + 6.0, r.Y + 6.0) };

	/// <summary>Picture corners for a face: (u, v) pixels for its four corners in Quad's order.</summary>
	private static (double, double)[] Px(RectangleF r, double u0, double v0, double u1, double v1)
		=> new[] { (r.X + u0 * r.Width, r.Y + v1 * r.Height), (r.X + u1 * r.Width, r.Y + v1 * r.Height), (r.X + u1 * r.Width, r.Y + v0 * r.Height), (r.X + u0 * r.Width, r.Y + v0 * r.Height) };

	public record Cross(Vector3 Base, float Height, float Width, Vector3 Lean, float Turn, bool Banner);

	public static List<Cross> Crosses(Options o)
	{
		var rnd = new Random(o.Seed * 7121 + 11);
		int n = Math.Clamp(o.Crosses, 0, 30);
		float tall = (float)Math.Clamp(o.Tallest, 60.0, 1500.0), spread = (float)Math.Clamp(o.Spread, 400.0, 4000.0);
		var list = new List<Cross>();
		for (int i = 0; i < n; i++)
		{
			double a = i * Math.PI * 2 / n + (rnd.NextDouble() - 0.5) * 0.45;
			float r = spread * (float)(0.5 + rnd.NextDouble() * 0.7);
			float h = tall * (float)(0.45 + rnd.NextDouble() * 0.55);
			// Some stand straight, some lean a little, a few lean a lot.
			double lean = rnd.NextDouble() < 0.6 ? rnd.NextDouble() * 0.05 : 0.06 + rnd.NextDouble() * 0.16;
			double la = rnd.NextDouble() * Math.PI * 2;
			Vector3 up = Vector3.Normalize(new Vector3((float)(Math.Cos(la) * lean), (float)(Math.Sin(la) * lean), 1f));
			float turn = (float)(a + Math.PI / 2 + (rnd.NextDouble() - 0.5) * 0.9);
			list.Add(new Cross(new Vector3((float)Math.Cos(a) * r, (float)Math.Sin(a) * r, -40f), h + 40f, h * 0.035f, up, turn, rnd.NextDouble() < 0.85));
		}
		return list;
	}

	private static void BuildCross(Geo g, Cross c, Random rnd)
	{
		Vector3 up = c.Lean;
		Vector3 side = Vector3.Normalize(Vector3.Cross(new Vector3((float)Math.Cos(c.Turn), (float)Math.Sin(c.Turn), 0), up));
		side = Vector3.Normalize(Vector3.Cross(up, side));
		Vector3 top = c.Base + up * c.Height;
		float w = c.Width;
		// The post: wood grain runs along it.
		Bar(g, c.Base, top, w, n => Math.Abs(Vector3.Dot(n, up)) > 0.9f ? Px(Wood, 0.1, 0.02, 0.9, 0.12) : Px(Wood, 0, 0, 1, 1), up.Z > 0.99f ? Vector3.UnitX : Vector3.UnitZ);
		// The cross-bar, near the top, a little off-centre.
		float barAt = c.Height * (float)(0.78 + rnd.NextDouble() * 0.08);
		float half = c.Height * (float)(0.2 + rnd.NextDouble() * 0.08);
		float off = half * (float)((rnd.NextDouble() - 0.5) * 0.3);
		Vector3 mid = c.Base + up * barAt + side * off;
		Vector3 l = mid - side * half, r = mid + side * half;
		Bar(g, l, r, w * 0.8f, n => Px(Wood, 0.15, 0.3, 0.85, 0.7), up);
		if (!c.Banner) return;
		// A torn banner hanging from one side of the bar, in front of the post, swaying a little.
		Vector3 front = Vector3.Normalize(Vector3.Cross(side, up));
		bool left = rnd.NextDouble() < 0.5;
		float bw = half * (float)(0.75 + rnd.NextDouble() * 0.25);
		Vector3 b0 = left ? l + side * (half * 0.08f) : r - side * (half * 0.08f + bw);
		b0 += front * (w * 0.6f) - up * (w * 0.4f);
		float bh = c.Height * (float)(0.38 + rnd.NextDouble() * 0.2);
		const int rows = 5;
		float sway = bh * 0.06f * (float)(rnd.NextDouble() * 2 - 1);
		for (int i = 0; i < rows; i++)
		{
			float t0 = i / (float)rows, t1 = (i + 1) / (float)rows;
			Vector3 Down(float t) => -Vector3.UnitZ * (bh * t) + front * (sway * t * t) + side * (sway * 0.5f * t * t);
			Vector3 p0 = b0 + Down(t0), p1 = b0 + side * bw + Down(t0), p2 = b0 + side * bw + Down(t1), p3 = b0 + Down(t1);
			Quad(g, p3, p2, p1, p0, Px(Banner, 0, t0, 1, t1), true);
		}
	}

	public static List<(Vector3 C, float Span, bool Up)> Crows(Options o, Vector3 moon)
	{
		var rnd = new Random(o.Seed * 433 + 29);
		int n = Math.Clamp(o.Crows, 0, 80);
		float spread = (float)Math.Clamp(o.Spread, 400.0, 4000.0);
		var list = new List<(Vector3, float, bool)>();
		for (int i = 0; i < n; i++)
		{
			Vector3 c;
			float span;
			if (i % 3 == 0)
			{
				// A third of them in front of the moon, between it and the city.
				float t = (float)(0.25 + rnd.NextDouble() * 0.5);
				c = moon * t + new Vector3((float)(rnd.NextDouble() - 0.5), (float)(rnd.NextDouble() - 0.5), (float)(rnd.NextDouble() - 0.5)) * (float)o.MoonSize * 1.6f * t;
				span = c.Length() * (float)(0.03 + rnd.NextDouble() * 0.03);
			}
			else
			{
				double a = rnd.NextDouble() * Math.PI * 2;
				float r = spread * (float)(0.1 + rnd.NextDouble() * 1.1);
				c = new Vector3((float)Math.Cos(a) * r, (float)Math.Sin(a) * r, (float)(250 + rnd.NextDouble() * 700));
				span = (float)(45 + rnd.NextDouble() * 60);
			}
			list.Add((c, span, rnd.NextDouble() < 0.4));
		}
		return list;
	}

	private static void BuildCrow(Geo g, Vector3 c, float span, bool up, Random rnd)
	{
		// A flat silhouette turned to face the middle of the city, tipped back so it shows from below.
		Vector3 toMid = new Vector3(-c.X, -c.Y, 0);
		if (toMid.LengthSquared() < 1) toMid = Vector3.UnitY;
		toMid.Normalize();
		float yaw = (float)((rnd.NextDouble() - 0.5) * 0.8), roll = (float)((rnd.NextDouble() - 0.5) * 0.7);
		toMid = Vector3.Transform(toMid, Quaternion.RotationAxis(Vector3.UnitZ, yaw));
		Vector3 right = Vector3.Normalize(Vector3.Cross(toMid, Vector3.UnitZ));
		Vector3 upv = Vector3.Normalize(Vector3.Cross(right, toMid) + toMid * 0.9f);
		right = Vector3.Transform(right, Quaternion.RotationAxis(toMid, roll));
		upv = Vector3.Transform(upv, Quaternion.RotationAxis(toMid, roll));
		Vector3 u = right * (span / 2), v = upv * (span / 3);
		RectangleF pic = up ? CrowUp : CrowOut;
		if (rnd.NextDouble() < 0.5) u = -u;   // half fly the other way
		Quad(g, c - u - v, c + u - v, c + u + v, c - u + v, Px(pic, 0, 0, 1, 1), true);
	}

	public static Vector3 MoonAt(Options o)
	{
		double a = o.MoonAngle * Math.PI / 180.0;
		float d = (float)Math.Clamp(o.MoonDistance, 2000.0, 16000.0);
		return new Vector3((float)Math.Cos(a) * d, (float)Math.Sin(a) * d, (float)Math.Clamp(o.MoonHeight, 300.0, 9000.0));
	}

	/// <summary>
	/// The eye moon, built from flat shapes in the moon's plane (each layer a few metres nearer the
	/// city than the one under it): a red iris, a dark rim, a thin dark ring with three comma-shaped
	/// marks on it, and a black pupil. Shapes, not a picture, so the edges stay clean.
	/// </summary>
	private static void BuildEye(Geo g, Vector3 m, Vector3 n, Vector3 right, Vector3 up, float R, bool spin, bool change)
	{
		const int seg = 120;
		int layer = 0;
		Vector3 At(float x, float y, int l) => m + right * x + up * y + n * (R * 0.004f * l);
		(double, double) IrisUv(float x, float y) => (Iris.X + Iris.Width / 2 + x / R * (Iris.Width / 2 - 2), Iris.Y + Iris.Height / 2 - y / R * (Iris.Height / 2 - 2));
		void Tri(int l, (float X, float Y) a, (float X, float Y) b, (float X, float Y) c, (double, double)[]? flat)
		{
			var uv = flat ?? new[] { IrisUv(a.X, a.Y), IrisUv(b.X, b.Y), IrisUv(c.X, c.Y), IrisUv(c.X, c.Y) };
			if (flat != null) uv = new[] { flat[0], flat[1], flat[2], flat[2] };
			Quad(g, At(a.X, a.Y, l), At(b.X, b.Y, l), At(c.X, c.Y, l), At(c.X, c.Y, l), uv, true);
		}
		(float, float) Pol(float r, float a) => (MathF.Cos(a) * r, MathF.Sin(a) * r);
		void Disc2((float X, float Y) c, float r, int l, (double, double)[]? flat)
		{
			for (int i = 0; i < seg; i++)
			{
				float a0 = i * MathF.PI * 2 / seg, a1 = (i + 1) * MathF.PI * 2 / seg;
				var p0 = Pol(r, a0); var p1 = Pol(r, a1);
				Tri(l, c, (c.X + p0.Item1, c.Y + p0.Item2), (c.X + p1.Item1, c.Y + p1.Item2), flat);
			}
		}
		void Ring(float r0, float r1, int l, (double, double)[] flat)
		{
			for (int i = 0; i < seg; i++)
			{
				float a0 = i * MathF.PI * 2 / seg, a1 = (i + 1) * MathF.PI * 2 / seg;
				var i0 = Pol(r0, a0); var i1 = Pol(r0, a1); var o0 = Pol(r1, a0); var o1 = Pol(r1, a1);
				Quad(g, At(i0.Item1, i0.Item2, l), At(i1.Item1, i1.Item2, l), At(o1.Item1, o1.Item2, l), At(o0.Item1, o0.Item2, l), flat, true);
			}
		}
		// One set of three marks. sh = 0: commas (a round head on the ring, a tail sweeping round
		// behind it); sh = 1: a pinwheel (three broad curved blades sweeping out from the pupil).
		// In between, the heads shrink into the middle and the tails stretch into blades.
		void Marks(float trk, float head, float turn, float sh, int hseg, int l, (double, double)[] paint)
		{
			for (int k = 0; k < 3; k++)
			{
				float a = MathF.PI / 2 + k * MathF.PI * 2 / 3 + turn;
				float hr = head * (1 - sh);
				if (hr > R * 0.004f)
				{
					var hc = Pol(trk + (R * 0.17f - trk) * sh, a);
					for (int i = 0; i < hseg; i++)
					{
						float a0 = i * MathF.PI * 2 / hseg, a1 = (i + 1) * MathF.PI * 2 / hseg;
						var p0 = Pol(hr, a0); var p1 = Pol(hr, a1);
						Tri(l, hc, (hc.Item1 + p0.Item1, hc.Item2 + p0.Item2), (hc.Item1 + p1.Item1, hc.Item2 + p1.Item2), paint);
					}
				}
				int steps = hseg == seg ? 22 : 16;
				(float X, float Y)? pl = null, pr = null;
				for (int i = 0; i <= steps; i++)
				{
					float t = i / (float)steps;
					// The comma's tail.
					float angT = a + t * 1.1f;
					float outT = trk + head * (1f - 0.2f * t * t);
					float inT = trk - head + head * 1.8f * MathF.Pow(t, 0.65f);
					// The pinwheel's blade: from the pupil out to near the rim, curving round.
					float mid = R * 0.17f + R * 0.72f * t;
					float hw = R * 0.16f * MathF.Pow(1 - t, 0.9f) + R * 0.1f * MathF.Sin(MathF.PI * t);
					float angB = a + 1.75f * MathF.Pow(t, 1.15f);
					float ang = angT + (angB - angT) * sh;
					float rOut = outT + (mid + hw - outT) * sh;
					float rIn = inT + (Math.Max(R * 0.1f, mid - hw) - inT) * sh;
					var o = Pol(rOut, ang); var n2 = Pol(rIn, ang);
					(float X, float Y) lp = (o.Item1, o.Item2);
					(float X, float Y) rp = (n2.Item1, n2.Item2);
					if (pl != null)
					{
						Quad(g, At(pr!.Value.X, pr.Value.Y, l), At(rp.X, rp.Y, l), At(lp.X, lp.Y, l), At(pl.Value.X, pl.Value.Y, l), paint, true);
					}
					pl = lp; pr = rp;
				}
			}
		}
		var black = Flat(Swatch(SBlack));
		// The iris: a smooth red blend.
		Disc2((0, 0), R, layer++, null);
		// The rim: a deeper red band and a thin black edge.
		Ring(R * 0.9f, R, layer++, Flat(Swatch(SRim)));
		Ring(R * 0.975f, R * 1.005f, layer++, black);
		// The ring the marks sit on.
		float track = R * 0.6f;
		Ring(track - R * 0.012f, track + R * 0.012f, layer++, Flat(Swatch(SRing)));
		// The marks. Still: three commas on the ring. Spinning / changing: 64 copies, copy k for
		// flipbook picture k (only its own swatch is painted in that picture), each turned a little
		// further round and, if it changes, part of the way between the commas and the pinwheel.
		bool moving = spin || change;
		int copies = moving ? Frames : 1;
		for (int k = 0; k < copies; k++)
		{
			float turn = spin ? -k * (MathF.PI * 4 / 3) / Frames : 0f;     // two thirds of a turn per loop, clockwise (the marks repeat every third)
			float sh = change ? Morph(k) : 0f;
			var paint = moving ? Small(FrameSwatch(k)) : black;
			Marks(track, R * 0.125f, turn, sh, moving ? 28 : seg, layer, paint);
		}
		layer++;
		// The pupil.
		Disc2((0, 0), R * 0.17f, layer++, black);
	}

	private static void BuildMoon(Geo solid, Geo glow, Options o)
	{
		Vector3 m = MoonAt(o);
		float R = (float)Math.Clamp(o.MoonSize, 200.0, 5000.0);
		// The moon faces the middle of the city.
		Vector3 n = Vector3.Normalize(-m + new Vector3(0, 0, 200));
		Vector3 right = Vector3.Normalize(Vector3.Cross(Vector3.UnitZ, n));
		Vector3 up = Vector3.Cross(n, right);
		void Disc(Geo g, Vector3 c, float r, (double, double)[] uv)
			=> Quad(g, c - right * r - up * r, c + right * r - up * r, c + right * r + up * r, c - right * r + up * r, uv, true);
		if (o.Vortex)
		{
			// The vortex: rings of dark red cloud round the moon, twisted into a swirl, just behind it.
			const int seg = 28;
			for (int ring = 0; ring < 3; ring++)
			{
				float r0 = R * (0.95f + ring * 0.5f), r1 = R * (1.65f + ring * 0.6f), twist = 0.55f + ring * 0.2f;
				float back = R * (0.05f + ring * 0.08f), spin = ring * 0.7f;
				for (int i = 0; i < seg; i++)
				{
					float a0 = spin + i * MathF.PI * 2 / seg, a1 = spin + (i + 1) * MathF.PI * 2 / seg;
					Vector3 P(float a, float r) => m - n * back + right * (MathF.Cos(a) * r) + up * (MathF.Sin(a) * r);
					Quad(solid, P(a0, r0), P(a1, r0), P(a1 + twist, r1), P(a0 + twist, r1), Px(Streak, (i % 3) / 3.0, 1, (i % 3 + 1) / 3.0, 0), true);
				}
			}
		}
		if (o.Eye)
		{
			BuildEye(solid, m, n, right, up, R, o.Spin, o.Change);
		}
		else
		{
			Disc(solid, m, R, Px(Moon, 0, 0, 1, 1));
		}
		// The red glow round it.
		Disc(glow, m + n * (R * 0.02f), R * 2.4f, Px(Glow, 0.02, 0.02, 0.98, 0.98));
	}

	public static (Geo Solid, Geo Glow) Build(Options o)
	{
		var solid = new Geo();
		var glow = new Geo();
		var rnd = new Random(o.Seed);
		BuildMoon(solid, glow, o);
		foreach (Cross c in Crosses(o)) BuildCross(solid, c, rnd);
		foreach (var (c, span, up) in Crows(o, MoonAt(o))) BuildCrow(solid, c, span, up, rnd);
		foreach (var (g, name) in new[] { (solid, "solid"), (glow, "glow") })
		{
			if (g.Verts.Count >= 65535)
				throw new InvalidOperationException($"The scene's {name} model came out with too many points ({g.Verts.Count}); use fewer crosses or crows.");
		}
		return (solid, glow);
	}

	public static object Preview(Options o)
	{
		var (solid, glow) = Build(o);
		object Pack(Geo g) => new
		{
			v = g.Verts.SelectMany(p => new[] { (float)Math.Round(p.X, 2), (float)Math.Round(p.Y, 2), (float)Math.Round(p.Z, 2), p.U, p.V, (float)Math.Round(p.Nz, 2) }).ToArray(),
			i = g.Index.ToArray()
		};
		return new { ok = true, solid = Pack(solid), glow = Pack(glow) };
	}

	public static object Make(string src, string dest, byte[] atlas, byte[] blank, Options o)
	{
		if (!File.Exists(src)) throw new FileNotFoundException("That RPF isn't there any more: " + src);
		string text = Path.Combine(Path.GetTempPath(), "holygp-genjutsu-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".rpf");
		try
		{
			Ufos.Make(src, text, blank, atlas);
			var (solid, glow) = Build(o);
			var shader = SolidShader(new DragonScene.Options(Glow: o.Glow));
			var b1 = PutModel(text, SolidModel, solid, shader);
			var b2 = PutModel(text, GlowModel, glow, null);
			Vector3 min = Vector3.Min(b1.Min, b2.Min), max = Vector3.Max(b1.Max, b2.Max);
			SkyTypes.Fix(text, o.AllHours, new Dictionary<uint, (Vector3, Vector3)>
			{
				[JenkHash.GenHash(SolidModel)] = (min, max),
				[JenkHash.GenHash(GlowModel)] = (min, max),
			});
			if (o.Eye && (o.Spin || o.Change))
			{
				SkyTypes.SetLoop(text, Math.Clamp(o.Loop, 2.0, 60.0));
			}
			Place(text, new Vector3((float)o.X, (float)o.Y, (float)o.Height), min, max);
			List<string> problems = CloudRpf.Verify(text);
			if (problems != null && problems.Count > 0)
				throw new InvalidDataException("The new RPF didn't come out sound (" + string.Join("; ", problems.Take(3)) + "), so it wasn't kept.");
			Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dest))!);
			if (File.Exists(dest)) Backups.Keep(dest);
			File.Copy(text, dest, overwrite: true);
			return new
			{
				ok = true,
				rpf = dest,
				crosses = Math.Clamp(o.Crosses, 0, 30),
				crows = Math.Clamp(o.Crows, 0, 80),
				triangles = (solid.Index.Count + glow.Index.Count) / 3,
				allHours = o.AllHours
			};
		}
		finally
		{
			try { File.Delete(text); } catch { }
		}
	}

	public static object Install(string src, string name, byte[] atlas, byte[] blank, Options o)
	{
		name = string.Concat(name.Trim().Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
		if (name.Length == 0) name = "holy_genjutsu";
		if (!Directory.Exists(ModsDir))
			throw new DirectoryNotFoundException("FiveM's mods folder wasn't found. Start FiveM once, or use Save as… and copy the file yourself.");
		return Make(src, Path.Combine(ModsDir, name + ".rpf"), atlas, blank, o);
	}

	public static Options Read(JsonObject a)
	{
		var d = new Options();
		return new Options(D("x", d.X), D("y", d.Y), D("height", d.Height), (int)D("crosses", d.Crosses), D("tallest", d.Tallest), D("spread", d.Spread),
			D("moonSize", d.MoonSize), D("moonHeight", d.MoonHeight), D("moonDistance", d.MoonDistance), D("moonAngle", d.MoonAngle),
			a["vortex"]?.GetValue<bool>() ?? d.Vortex, (int)D("crows", d.Crows), (int)D("seed", d.Seed), a["allHours"]?.GetValue<bool>() ?? d.AllHours, D("glow", d.Glow), a["eye"]?.GetValue<bool>() ?? d.Eye,
			a["spin"]?.GetValue<bool>() ?? d.Spin, a["change"]?.GetValue<bool>() ?? d.Change, D("loop", d.Loop));
		double D(string k, double def) => a[k]?.GetValue<double>() ?? def;
	}
}
