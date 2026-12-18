using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using SharpDX;

namespace HolyGP.Clouds;

/// <summary>
/// A dragon flying round giant black towers that stand round Los Santos, with glowing crystals
/// floating over them and in the sky (or, as an option, round a floating island of smaller
/// crystal-topped pillars), built on a Northern Lights sky pack the way the 3D UFOs are. The dragon and the scene are our own
/// design: a blocky, segmented dragon with bony wings, and square stone pillars each crowned with
/// a glowing crystal.
///
/// Two of the pack's sky models get new geometry and are placed at the same spot:
///  - "solid" (aurora3_bc_ref: a see-through, not added-on, sheet shader) holds the island, the
///    pillars, the crystal shells and cages and the dragon's body and wings. Its shader is given the
///    flipbook parameters the other sky models have, and a normal glow at night;
///  - "glow" (aurora3_bc: the pack's added-on light shader) holds what shines: the crystal cores and
///    their halos, the dragon's eyes, the glowing edges of its wings and the beams from the crystals.
///
/// Both read the pack's "aurora" picture, which the pack plays as a 64-picture flipbook (8 × 8
/// pictures of 512 × 256 px, one after the other, row by row). The skin (www/dragon.js paints it,
/// at the places given by the constants below) has the stone and the crystals on the left of each
/// picture and 64 small dragon skins on the right. The dragon is built 64 times, in 64 places round
/// its loop, each copy reading its own small skin; each picture of the flipbook paints only one of
/// those skins and leaves the other 63 empty, so as the flipbook plays the dragon flies round the
/// island, beating its wings and swinging its tail. Nothing moves the model itself: no script.
/// </summary>
internal static class DragonScene
{
	/// <summary>
	/// Island false (the default): giant towers standing on the ground round the city, <see cref="Spread"/>
	/// metres out, with crystals floating over them and more crystals floating in the sky
	/// (<see cref="Floating"/>). Island true: a floating island of smaller pillars <see cref="Height"/>
	/// metres up. Either way the scene's middle is at X, Y, Height.
	/// </summary>
	public record Options(
		double X = -300.0, double Y = -700.0, double Height = 0.0,
		double Length = 340.0, double Flight = 900.0, double Tallest = 1100.0,
		int Pillars = 12, int Seed = 3, double Loop = 10.0, bool Beams = true, bool AllHours = true,
		double Glow = 1.0, bool Island = false, double Spread = 2200.0, int Floating = 0, bool Dragon = false);

	public record struct Vert(float X, float Y, float Z, float Nx, float Ny, float Nz, float U, float V);

	public sealed class Geo
	{
		public readonly List<Vert> Verts = new();
		public readonly List<int> Index = new();
	}

	public const int Copies = 64;
	public const string SolidModel = "aurora3_bc_ref";
	public const string GlowModel = "aurora3_bc";

	// Where things sit in one 512 × 256 picture, in pixels (www/dragon.js uses the same numbers).
	private static readonly RectangleF Obsidian = new(0, 0, 128, 256);
	private static readonly RectangleF Halo = new(128, 0, 64, 64);
	private static readonly RectangleF RockTop = new(128, 64, 128, 64);
	private static readonly RectangleF RockSide = new(128, 128, 128, 64);
	private static readonly RectangleF RockBottom = new(128, 192, 128, 64);
	// 16 × 16 swatches in a 4 × 4 block at (192, 0).
	private const int SCore = 0, SShell = 1, SBar = 2, SBase = 3, SObsTop = 4, SCage = 5, SEdge = 6;
	// Each dragon skin: 32 × 32 at (256 + (k % 8) * 32, (k / 8) * 32), eight 8 × 16 swatches.
	private const int DTop = 0, DSide = 1, DBottom = 2, DSpine = 3, DWing = 4, DBone = 5, DEye = 6, DBeam = 7;

	private static readonly uint HiddenModel = JenkHash.GenHash("aurora_left");

	internal static string ModsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM", "FiveM.app", "mods");

	internal static (float U, float V) Uv(double px, double py) => ((float)(px / 512.0 * 0.125), (float)(-1.0 + py / 256.0 * 0.125));

	/// <summary>The four corners of a rectangle of the picture, a couple of pixels in from its edges.</summary>
	internal static (double, double)[] Corners(RectangleF r, double inset = 2)
		=> new[] { (r.Left + inset, r.Bottom - inset), (r.Right - inset, r.Bottom - inset), (r.Right - inset, r.Top + inset), (r.Left + inset, r.Top + inset) };

	private static RectangleF Swatch(int s) => new(192 + s % 4 * 16, s / 4 * 16, 16, 16);

	private static RectangleF DragonSwatch(int k, int s) => new(256 + k % 8 * 32 + s % 4 * 8, k / 8 * 32 + s / 4 * 16, 8, 16);

	/// <summary>A small square in the middle of a swatch: the face takes that one colour.</summary>
	private static (double, double)[] Dot(RectangleF r)
	{
		double cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2, dx = Math.Min(1.5, r.Width / 4), dy = Math.Min(3, r.Height / 4);
		return new[] { (cx - dx, cy + dy), (cx + dx, cy + dy), (cx + dx, cy - dy), (cx - dx, cy - dy) };
	}

	// ---------------------------------------------------------------- building blocks

	internal static void Quad(Geo g, Vector3 a, Vector3 b, Vector3 c, Vector3 d, (double, double)[] uv, bool twoSided = false)
	{
		Vector3 n = Vector3.Cross(b - a, d - a);
		if (n.LengthSquared() < 1e-8f) n = Vector3.Cross(c - b, a - b);
		n = n.LengthSquared() < 1e-8f ? Vector3.UnitZ : Vector3.Normalize(n);
		int s = g.Verts.Count;
		Vector3[] p = { a, b, c, d };
		for (int i = 0; i < 4; i++)
		{
			var (u, v) = Uv(uv[i].Item1, uv[i].Item2);
			g.Verts.Add(new Vert(p[i].X, p[i].Y, p[i].Z, n.X, n.Y, n.Z, u, v));
		}
		g.Index.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
		if (twoSided)
		{
			g.Index.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
		}
	}

	/// <summary>
	/// A box round <paramref name="c"/> with half-sizes along three axes; <paramref name="skin"/>
	/// gives each face its picture from the way it faces. Faces in <paramref name="skip"/> (by their
	/// outward direction: 0 +x, 1 -x, 2 +y, 3 -y, 4 +z, 5 -z) are left out.
	/// </summary>
	internal static void Box(Geo g, Vector3 c, Vector3 ax, Vector3 ay, Vector3 az, float hx, float hy, float hz, Func<Vector3, (double, double)[]> skin, int skip = 0)
	{
		Vector3 X = ax * hx, Y = ay * hy, Z = az * hz;
		// Each face: its outward direction, and two edge directions so the corners wind outward.
		var faces = new (Vector3 n, Vector3 u, Vector3 v)[] { (X, Y, Z), (-X, -Y, Z), (Y, -X, Z), (-Y, X, Z), (Z, X, Y), (-Z, X, -Y) };
		for (int f = 0; f < 6; f++)
		{
			if ((skip & 1 << f) != 0) continue;
			var (n, u, v) = faces[f];
			Vector3 o = c + n;
			Quad(g, o - u - v, o + u - v, o + u + v, o - u + v, skin(Vector3.Normalize(n)));
		}
	}

	/// <summary>A thin box from p0 to p1.</summary>
	internal static void Bar(Geo g, Vector3 p0, Vector3 p1, float thick, Func<Vector3, (double, double)[]> skin, Vector3? upHint = null)
	{
		Vector3 d = p1 - p0;
		float len = d.Length();
		if (len < 1e-3f) return;
		Vector3 ay = d / len;
		Vector3 up = upHint ?? Vector3.UnitZ;
		if (Math.Abs(Vector3.Dot(up, ay)) > 0.95f) up = Vector3.UnitX;
		Vector3 ax = Vector3.Normalize(Vector3.Cross(ay, up));
		Vector3 az = Vector3.Cross(ax, ay);
		Box(g, (p0 + p1) * 0.5f, ax, ay, az, thick / 2, len / 2, thick / 2, skin);
	}

	/// <summary>A strip of light from p0 to p1, as two crossed ribbons so it shows from every side.</summary>
	private static void Ribbon(Geo g, Vector3 p0, Vector3 p1, float width, (double, double)[] uv)
	{
		Vector3 d = p1 - p0;
		if (d.LengthSquared() < 1e-6f) return;
		d.Normalize();
		Vector3 a = Math.Abs(d.Z) > 0.9f ? Vector3.UnitX : Vector3.UnitZ;
		Vector3 s1 = Vector3.Normalize(Vector3.Cross(d, a)) * (width / 2);
		Vector3 s2 = Vector3.Normalize(Vector3.Cross(d, s1)) * (width / 2);
		Quad(g, p0 - s1, p1 - s1, p1 + s1, p0 + s1, uv, true);
		Quad(g, p0 - s2, p1 - s2, p1 + s2, p0 + s2, uv, true);
	}

	/// <summary>A glow: three crossed squares with the halo picture on them.</summary>
	private static void Halo3(Geo g, Vector3 c, float r)
	{
		var uv = Corners(Halo, 1);
		Vector3[] axes = { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ };
		for (int i = 0; i < 3; i++)
		{
			Vector3 u = axes[(i + 1) % 3] * r, v = axes[(i + 2) % 3] * r;
			Quad(g, c - u - v, c + u - v, c + u + v, c - u + v, uv, true);
		}
	}

	private static Vector3 Rot(Vector3 p, Vector3 axis, float a) => Vector3.Transform(p, Quaternion.RotationAxis(axis, a));

	// ---------------------------------------------------------------- the island and the pillars

	public record Pillar(Vector3 Base, float Width, float Height, bool Cage, float Lift)
	{
		public Vector3 Crystal => Base + new Vector3(0, 0, Height + Lift);
	}

	/// <summary>How far below the scene's middle the giant towers start, so they stand in the ground.</summary>
	private const float Buried = 150f;

	public static List<Pillar> Pillars(Options o)
	{
		var rnd = new Random(o.Seed * 7919 + 3);
		int n = Math.Clamp(o.Pillars, 3, 16);
		float tall = (float)Math.Clamp(o.Tallest, 80.0, 1800.0);
		float ring = (float)Math.Clamp(o.Flight * 0.42, 110.0, 400.0);
		var list = new List<Pillar>();
		int tallest = rnd.Next(n);
		if (!o.Island)
		{
			// Giant towers round the city, standing in the ground, each with a crystal floating over it.
			float spread = (float)Math.Clamp(o.Spread, 600.0, 4000.0);
			for (int i = 0; i < n; i++)
			{
				double a = i * Math.PI * 2 / n + (rnd.NextDouble() - 0.5) * 0.4;
				float r = spread * (float)(0.55 + rnd.NextDouble() * 0.6);
				float w = tall * (float)(0.075 + rnd.NextDouble() * 0.05);
				float h = (i == tallest ? tall : tall * (float)(0.5 + rnd.NextDouble() * 0.45)) + Buried;
				list.Add(new Pillar(new Vector3((float)Math.Cos(a) * r, (float)Math.Sin(a) * r, -Buried), w, h, rnd.NextDouble() < 0.2, w * 1.3f));
			}
			return list;
		}
		for (int i = 0; i < n; i++)
		{
			double a = i * Math.PI * 2 / n + (rnd.NextDouble() - 0.5) * 0.35;
			float r = ring * (float)(0.85 + rnd.NextDouble() * 0.3);
			float w = (float)(16 + rnd.NextDouble() * 14) * tall / 260f;
			float h = i == tallest ? tall : tall * (float)(0.42 + rnd.NextDouble() * 0.45);
			list.Add(new Pillar(new Vector3((float)Math.Cos(a) * r, (float)Math.Sin(a) * r, 0), w, h, rnd.NextDouble() < 0.3, w * 0.95f));
		}
		return list;
	}

	/// <summary>Crystals floating in the sky between the towers (centre and half-size).</summary>
	public static List<(Vector3 C, float S)> FloatingCrystals(Options o)
	{
		var list = new List<(Vector3, float)>();
		if (o.Island) return list;
		var rnd = new Random(o.Seed * 389 + 7);
		float tall = (float)Math.Clamp(o.Tallest, 80.0, 1800.0), spread = (float)Math.Clamp(o.Spread, 600.0, 4000.0);
		int n = Math.Clamp(o.Floating, 0, 30);
		for (int i = 0; i < n; i++)
		{
			double a = rnd.NextDouble() * Math.PI * 2;
			float r = spread * (float)(0.15 + rnd.NextDouble() * 0.95);
			list.Add((new Vector3((float)Math.Cos(a) * r, (float)Math.Sin(a) * r, tall * (float)(0.45 + rnd.NextDouble() * 0.6)), tall * (float)(0.022 + rnd.NextDouble() * 0.02)));
		}
		return list;
	}

	/// <summary>
	/// A crystal: a cube stood on a corner, its frame in neon light, a faint see-through shell, a
	/// bright core and a glow round it.
	/// </summary>
	private static void Crystal(Geo solid, Geo glow, Vector3 c, float s, float spin)
	{
		Quaternion q = Quaternion.RotationAxis(Vector3.UnitZ, 0.785f + spin) * Quaternion.RotationAxis(Vector3.UnitX, 0.6155f);
		Vector3 ex = Vector3.Transform(Vector3.UnitX, q), ey = Vector3.Transform(Vector3.UnitY, q), ez = Vector3.Transform(Vector3.UnitZ, q);
		var bar = Dot(Swatch(SBar));
		float t = s * 0.085f;
		for (int i = 0; i < 4; i++)
		{
			float sa = (i & 1) == 0 ? -1 : 1, sb = (i & 2) == 0 ? -1 : 1;
			Bar(glow, c + (ex * sa + ey * sb - ez) * s, c + (ex * sa + ey * sb + ez) * s, t, _ => bar);
			Bar(glow, c + (ex * sa - ey + ez * sb) * s, c + (ex * sa + ey + ez * sb) * s, t, _ => bar);
			Bar(glow, c + (-ex + ey * sa + ez * sb) * s, c + (ex + ey * sa + ez * sb) * s, t, _ => bar);
		}
		Box(solid, c, ex, ey, ez, s * 0.92f, s * 0.92f, s * 0.92f, _ => Dot(Swatch(SShell)));
		Quaternion q2 = Quaternion.RotationAxis(Vector3.UnitZ, 0.3f + spin) * Quaternion.RotationAxis(Vector3.UnitX, 0.6155f) * Quaternion.RotationAxis(Vector3.UnitY, 0.785f);
		Box(glow, c, Vector3.Transform(Vector3.UnitX, q2), Vector3.Transform(Vector3.UnitY, q2), Vector3.Transform(Vector3.UnitZ, q2), s * 0.55f, s * 0.55f, s * 0.55f, _ => Dot(Swatch(SCore)));
		Halo3(glow, c, s * 3.4f);
	}

	private static void Island(Geo g, Options o)
	{
		var rnd = new Random(o.Seed * 131 + 17);
		float ring = (float)Math.Clamp(o.Flight * 0.42, 110.0, 400.0);
		float R = ring * 1.35f, cell = Math.Max(22f, R / 9f);
		var top = Corners(RockTop, 3);
		var side = Corners(RockSide, 3);
		var bottom = Corners(RockBottom, 3);
		(double, double)[] Skin(Vector3 n) => n.Z > 0.5f ? top : n.Z < -0.5f ? bottom : side;
		int k = (int)Math.Ceiling(R / cell);
		for (int ix = -k; ix <= k; ix++)
		{
			for (int iy = -k; iy <= k; iy++)
			{
				float x = ix * cell, y = iy * cell;
				float d = (float)Math.Sqrt(x * x + y * y) / R;
				float edge = 1f + (float)(rnd.NextDouble() - 0.5) * 0.18f;
				if (d > edge) continue;
				float t = Math.Clamp(1f - d, 0f, 1f);
				float lift = (float)Math.Round(rnd.NextDouble() * 2) * cell * 0.12f;
				float depth = cell * 0.8f + R * 0.75f * (float)Math.Pow(t, 1.5) * (float)(0.6 + rnd.NextDouble() * 0.6);
				float z0 = -depth, z1 = lift;
				Box(g, new Vector3(x, y, (z0 + z1) / 2), Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, cell / 2, cell / 2, (z1 - z0) / 2, Skin);
			}
		}
		// Loose rocks floating round the island.
		for (int i = 0; i < 14; i++)
		{
			double a = rnd.NextDouble() * Math.PI * 2;
			float r = R * (float)(1.15 + rnd.NextDouble() * 0.9);
			float s = cell * (float)(0.35 + rnd.NextDouble() * 0.6);
			var c = new Vector3((float)Math.Cos(a) * r, (float)Math.Sin(a) * r, (float)((rnd.NextDouble() - 0.6) * R * 0.6));
			Vector3 ax = Rot(Vector3.UnitX, Vector3.UnitZ, (float)a), ay = Rot(Vector3.UnitY, Vector3.UnitZ, (float)a);
			Box(g, c, ax, ay, Vector3.UnitZ, s, s, s * 0.8f, Skin);
		}
	}

	private static void PillarSolid(Geo g, Pillar p, bool island)
	{
		float w = p.Width, hw = w / 2;
		int blocks = Math.Max(1, (int)Math.Round(p.Height / (w * 2)));
		float bh = p.Height / blocks;
		var face = Corners(Obsidian, 2);
		var cap = Dot(Swatch(SObsTop));
		for (int b = 0; b < blocks; b++)
		{
			bool last = b == blocks - 1;
			// Inside faces between blocks aren't seen: only the top block keeps its top, none keep the bottom.
			int skip = (1 << 5) | (last ? 0 : 1 << 4);
			Box(g, p.Base + new Vector3(0, 0, bh * (b + 0.5f)), Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, hw, hw, bh / 2, n => Math.Abs(n.Z) > 0.5f ? cap : face, skip);
		}
		Vector3 top = p.Base + new Vector3(0, 0, p.Height);
		if (island)
		{
			var stone = Dot(Swatch(SBase));
			Box(g, top + new Vector3(0, 0, w * 0.12f), Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, w * 0.32f, w * 0.32f, w * 0.12f, _ => stone, 1 << 5);
		}
		if (p.Cage)
		{
			// Bars round the top, like a cage over the crystal.
			var cage = Dot(Swatch(SCage));
			float r = w * 0.62f, h = w * 1.75f;
			for (int i = 0; i < 12; i++)
			{
				double a = i * Math.PI * 2 / 12;
				Vector3 b = top + new Vector3((float)Math.Cos(a) * r, (float)Math.Sin(a) * r, 0);
				Bar(g, b, b + new Vector3(0, 0, h), w * 0.045f, _ => cage);
				double a2 = (i + 1) * Math.PI * 2 / 12;
				Vector3 b2 = top + new Vector3((float)Math.Cos(a2) * r, (float)Math.Sin(a2) * r, 0);
				Bar(g, b + new Vector3(0, 0, h), b2 + new Vector3(0, 0, h), w * 0.045f, _ => cage);
				Bar(g, b + new Vector3(0, 0, h * 0.5f), b2 + new Vector3(0, 0, h * 0.5f), w * 0.03f, _ => cage);
			}
		}
	}

	private static void PillarGlow(Geo solid, Geo g, Pillar p, bool island)
	{
		float w = p.Width;
		Crystal(solid, g, p.Crystal, w * 0.36f, p.Base.X * 0.01f);
		if (!island) return;
		// A thin line of light along each corner of the pillar's top block.
		Vector3 top = p.Base + new Vector3(0, 0, p.Height);
		var edge = Dot(Swatch(SEdge));
		float hw = w / 2 + 0.2f;
		for (int i = 0; i < 4; i++)
		{
			Vector3 a = top + new Vector3(i < 2 ? -hw : hw, (i & 1) == 0 ? -hw : hw, 0);
			Vector3 b = top + new Vector3(i == 0 || i == 3 ? -hw : hw, i < 2 ? hw : -hw, 0);
			Ribbon(g, a, b, w * 0.05f, edge);
		}
	}

	// ---------------------------------------------------------------- the dragon

	/// <summary>Where the dragon is, and which way it faces, in place <paramref name="k"/> of its loop.</summary>
	public static (Vector3 Pos, Vector3 Fwd, Vector3 Right, Vector3 Up) Flight(Options o, int k)
	{
		double R = Math.Clamp(o.Flight, 150.0, 3000.0);
		float h = (float)Math.Clamp(o.Tallest, 80.0, 1800.0) * (o.Island ? 0.95f : 0.72f);
		Vector3 P(double t) => new((float)(Math.Cos(t) * R), (float)(Math.Sin(t) * R * 0.82), h + (float)(Math.Sin(2 * t + 0.6) * R * 0.14));
		double th = k * Math.PI * 2 / Copies;
		Vector3 pos = P(th);
		Vector3 fwd = Vector3.Normalize(P(th + 0.01) - P(th - 0.01));
		Vector3 right = Vector3.Normalize(Vector3.Cross(fwd, Vector3.UnitZ));
		Vector3 up = Vector3.Cross(right, fwd);
		// Lean into the turn (the island is on its left).
		float bank = -0.38f;
		right = Rot(right, fwd, bank);
		up = Rot(up, fwd, bank);
		return (pos, fwd, right, up);
	}

	private static void Dragon(Geo solid, Geo glow, Options o, int k, List<Vector3> crystals)
	{
		var (pos, F, Rt, Up) = Flight(o, k);
		float u = (float)Math.Clamp(o.Length, 40.0, 800.0) / 41f;
		Vector3 W(float x, float y, float z) => pos + Rt * (x * u) + F * (y * u) + Up * (z * u);
		Vector3 D(Vector3 local) => Vector3.Normalize(Rt * local.X + F * local.Y + Up * local.Z);

		var top = Dot(DragonSwatch(k, DTop));
		var side = Dot(DragonSwatch(k, DSide));
		var under = Dot(DragonSwatch(k, DBottom));
		var spine = Dot(DragonSwatch(k, DSpine));
		var wing = Dot(DragonSwatch(k, DWing));
		var bone = Dot(DragonSwatch(k, DBone));
		var eye = Dot(DragonSwatch(k, DEye));
		var beam = Dot(DragonSwatch(k, DBeam));
		(double, double)[] Body(Vector3 n) => n.Z > 0.55f ? top : n.Z < -0.55f ? under : side;

		void Seg(float x, float y, float z, float w, float l, float h) =>
			Box(solid, W(x, y, z), Rt, F, Up, w * u / 2, l * u / 2, h * u / 2, Body);
		void Plate(float x, float y, float z, float l, float h) =>
			Quad(solid, W(x, y - l / 2, z), W(x, y + l / 2, z), W(x, y + l * 0.15f, z + h), W(x, y - l / 2, z + h * 0.6f), spine, true);

		// Swimming motion: a wave runs down the neck and tail, one sweep every 16 pictures.
		double phase = k * Math.PI * 2 / 16;
		(float x, float z) Wave(float y)
		{
			float far = Math.Max(0f, Math.Abs(y) - 4.5f);
			float a = far * 0.13f * (y < 0 ? 1f : 0.45f);
			return ((float)(a * Math.Sin(far * 0.32 - phase)), (float)(a * 0.45 * Math.Sin(far * 0.32 - phase + 1.3)));
		}

		// Head: skull, snout, horns, eyes.
		var (hx, hz) = Wave(13.5f);
		Seg(hx, 13.5f, 0.4f + hz, 3.2f, 4f, 2.6f);
		Seg(hx, 16.6f, -0.1f + hz, 2.2f, 2.4f, 1.5f);
		Seg(hx, 16.2f, -1.15f + hz, 2.0f, 2.6f, 0.6f);
		foreach (float s in new[] { -1f, 1f })
		{
			Quad(solid, W(hx + s * 1.0f, 12.2f, 1.7f + hz), W(hx + s * 1.0f, 13.4f, 1.7f + hz), W(hx + s * 1.3f, 10.6f, 3.4f + hz), W(hx + s * 1.3f, 10.2f, 3.0f + hz), spine, true);
			Vector3 e = W(hx + s * 1.62f, 14.6f, 0.75f + hz);
			Quad(glow, e + (F * -0.55f + Up * -0.3f) * u, e + (F * 0.55f + Up * -0.3f) * u, e + (F * 0.55f + Up * 0.3f) * u, e + (F * -0.55f + Up * 0.3f) * u, eye, true);
		}
		// Neck.
		foreach (float y in new[] { 10.6f, 8.6f, 6.6f, 4.9f })
		{
			var (x, z) = Wave(y);
			Seg(x, y, z, 1.8f, 1.9f, 1.8f);
			Plate(x, y, z + 0.9f, 1.4f, 1.0f);
		}
		// Body.
		Seg(0, 0, 0, 5f, 8f, 3.6f);
		Plate(0, 2f, 1.8f, 2.6f, 1.3f);
		Plate(0, -1.2f, 1.8f, 2.6f, 1.3f);
		// Legs, tucked up under the body.
		foreach (var (lx, ly) in new[] { (-2.1f, 2.4f), (2.1f, 2.4f), (-2.1f, -2.8f), (2.1f, -2.8f) })
		{
			Seg(lx, ly - 0.6f, -2.3f, 0.9f, 2.2f, 1.1f);
		}
		// Tail: eleven segments, getting smaller.
		for (int i = 0; i < 11; i++)
		{
			float y = -5.0f - i * 1.9f, s = 1.9f - i * 0.1f;
			var (x, z) = Wave(y);
			Seg(x, y, z, s, s, s);
			Plate(x, y, z + s / 2, s * 0.75f, s * 0.55f);
		}

		// Wings: a beat every 8 pictures.
		double beat = k * Math.PI * 2 / 8;
		float flap = (float)(0.62 * Math.Sin(beat));
		foreach (float s in new[] { -1f, 1f })
		{
			var S = new Vector3(s * 2.4f, 2.4f, 1.3f);
			var arm = new Vector3(s * (float)Math.Cos(flap), 0.05f, (float)Math.Sin(flap));
			Vector3 E = S + arm * 9.5f;
			float f2 = flap * 1.5f;
			var fore = Vector3.Normalize(new Vector3(s * (float)Math.Cos(f2), -0.28f, (float)Math.Sin(f2)));
			Vector3 T = E + fore * 10.5f;
			Vector3 Sb = new(s * 2.4f, -3.8f, 1.0f);
			Vector3 Eb = E + new Vector3(0, -8.5f, -0.4f);
			Vector3 Tb = T + new Vector3(-s * 0.8f, -4.0f, -0.3f);
			Vector3 Mid = (E + T) / 2 + new Vector3(0, -7.0f, -0.4f);
			Vector3 L(Vector3 v) => W(v.X, v.Y, v.Z);
			// Membrane.
			Quad(solid, L(S), L(E), L(Eb), L(Sb), wing, true);
			Quad(solid, L(E), L(T), L(Tb), L(Mid), wing, true);
			Quad(solid, L(E), L(Mid), L(Eb), L(Eb), wing, true);
			// Bones.
			Bar(solid, L(S), L(E), 0.75f * u, _ => spine, Up);
			Bar(solid, L(E), L(T), 0.55f * u, _ => spine, Up);
			// Glowing edges and ribs.
			Ribbon(glow, L(S), L(E), 0.32f * u, bone);
			Ribbon(glow, L(E), L(T), 0.28f * u, bone);
			Ribbon(glow, L(E), L(Eb), 0.18f * u, bone);
			Ribbon(glow, L(E), L(Mid), 0.16f * u, bone);
			Ribbon(glow, L(T), L(Tb), 0.18f * u, bone);
		}

		// A beam from the nearest crystal to the dragon's chest.
		if (o.Beams && crystals.Count > 0)
		{
			Vector3 near = crystals.OrderBy(c => (c - pos).LengthSquared()).First();
			if ((near - pos).Length() < Math.Max(o.Flight * 1.1, 900.0))
			{
				Ribbon(glow, near, W(0, 2.5f, -0.6f), 0.6f * u, beam);
			}
		}
	}

	// ---------------------------------------------------------------- the whole scene

	public static (Geo Solid, Geo Glow) Build(Options o)
	{
		var solid = new Geo();
		var glow = new Geo();
		List<Pillar> pillars = Pillars(o);
		var floating = FloatingCrystals(o);
		if (o.Island)
		{
			Island(solid, o);
		}
		foreach (Pillar p in pillars)
		{
			PillarSolid(solid, p, o.Island);
			PillarGlow(solid, glow, p, o.Island);
		}
		var rnd = new Random(o.Seed);
		foreach (var (c, sz) in floating)
		{
			Crystal(solid, glow, c, sz, (float)(rnd.NextDouble() * Math.PI));
		}
		var crystals = pillars.Select(p => p.Crystal).Concat(floating.Select(f => f.C)).ToList();
		// The dragon (optional): it moves in steps, one place per flipbook picture.
		for (int k = 0; o.Dragon && k < Copies; k++)
		{
			Dragon(solid, glow, o, k, crystals);
		}
		foreach (var (g, name) in new[] { (solid, "solid"), (glow, "glow") })
		{
			if (g.Verts.Count >= 65535)
			{
				throw new InvalidOperationException($"The scene's {name} model came out with too many points ({g.Verts.Count}); use fewer pillars or a smaller island.");
			}
		}
		return (solid, glow);
	}

	/// <summary>The scene as plain numbers for the page's preview: per point x, y, z, u, v, normal z.</summary>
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
		if (!File.Exists(src))
		{
			throw new FileNotFoundException("That RPF isn't there any more: " + src);
		}
		string text = Path.Combine(Path.GetTempPath(), "holygp-dragon-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".rpf");
		try
		{
			// The skin on the main picture (the one both models read), nothing on the curtain ends.
			Ufos.Make(src, text, blank, atlas);
			var (solid, glow) = Build(o);
			var b1 = PutModel(text, SolidModel, solid, SolidShader(o));
			var b2 = PutModel(text, GlowModel, glow, null);
			Vector3 min = Vector3.Min(b1.Min, b2.Min), max = Vector3.Max(b1.Max, b2.Max);
			SkyTypes.Fix(text, o.AllHours, new Dictionary<uint, (Vector3, Vector3)>
			{
				[JenkHash.GenHash(SolidModel)] = (min, max),
				[JenkHash.GenHash(GlowModel)] = (min, max),
			});
			if (o.Dragon && Math.Abs(o.Loop - 4.9667) > 0.05)
			{
				SkyTypes.SetLoop(text, o.Loop);
			}
			Place(text, new Vector3((float)o.X, (float)o.Y, (float)o.Height), min, max);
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
				dragon = o.Dragon,
				pillars = Math.Clamp(o.Pillars, 3, 16),
				triangles = (solid.Index.Count + glow.Index.Count) / 3,
				allHours = o.AllHours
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
			name = "holy_dragon";
		}
		if (!Directory.Exists(ModsDir))
		{
			throw new DirectoryNotFoundException("FiveM's mods folder wasn't found. Start FiveM once, or use Save as… and copy the file yourself.");
		}
		return Make(src, Path.Combine(ModsDir, name + ".rpf"), atlas, blank, o);
	}

	/// <summary>
	/// The solid model's shader (emissivenight, see-through): given the flipbook parameters the
	/// pack's other sky models have, so it plays the flipbook too, and a normal glow at night.
	/// </summary>
	internal static Func<string, string> SolidShader(Options o) => xml =>
	{
		string glow = F(Math.Clamp(o.Glow, 0.05, 8.0));
		xml = Regex.Replace(xml, "<Item name=\"emissiveMultiplier\" type=\"Vector\" x=\"[^\"]*\"", "<Item name=\"emissiveMultiplier\" type=\"Vector\" x=\"" + glow + "\"");
		if (!xml.Contains("globalAnimUV0"))
		{
			xml = Regex.Replace(xml, "(<Item name=\"emissiveMultiplier\"[^>]*/>)", "$1\n     <Item name=\"globalAnimUV1\" type=\"Vector\" x=\"0\" y=\"1\" z=\"0\" w=\"0\" />\n     <Item name=\"globalAnimUV0\" type=\"Vector\" x=\"1\" y=\"0\" z=\"0\" w=\"0\" />", RegexOptions.None, TimeSpan.FromSeconds(5));
		}
		return xml;
	};

	internal static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	internal static string F(double x) => Math.Abs(x) < 1E-09 ? "0" : x.ToString("0.#####", Inv);

	/// <summary>Swaps a sky model's geometry for <paramref name="g"/> (as BlockClouds.PutModel does, with real normals).</summary>
	internal static (Vector3 Min, Vector3 Max) PutModel(string rpfPath, string model, Geo g, Func<string, string>? edit)
	{
		RpfFileEntry entry = BlockClouds.Entry(CloudRpf.Scan(rpfPath), model + ".ydr");
		var ydr = new YdrFile(entry);
		ydr.Load(entry.File.ExtractFile(entry), entry);
		string xml = YdrXml.GetXml(ydr);
		var vb = new StringBuilder("\n");
		foreach (Vert v in g.Verts)
		{
			vb.Append("       ").Append(F(v.X)).Append(' ').Append(F(v.Y)).Append(' ').Append(F(v.Z)).Append("   ")
				.Append(F(Math.Round(v.Nx, 4))).Append(' ').Append(F(Math.Round(v.Ny, 4))).Append(' ').Append(F(Math.Round(v.Nz, 4)))
				.Append("   255 255 255 255   ").Append(F(v.U)).Append(' ').Append(F(v.V)).Append('\n');
		}
		var ib = new StringBuilder("\n");
		for (int i = 0; i < g.Index.Count; i += 24)
		{
			ib.Append("       ").Append(string.Join(' ', g.Index.Skip(i).Take(24))).Append('\n');
		}
		var min = new Vector3(g.Verts.Min(v => v.X), g.Verts.Min(v => v.Y), g.Verts.Min(v => v.Z));
		var max = new Vector3(g.Verts.Max(v => v.X), g.Verts.Max(v => v.Y), g.Verts.Max(v => v.Z));
		Vector3 c = (min + max) * 0.5f;
		double rad = g.Verts.Max(v => Math.Sqrt(Math.Pow(v.X - c.X, 2) + Math.Pow(v.Y - c.Y, 2) + Math.Pow(v.Z - c.Z, 2)));
		int Once(Regex re, Func<Match, string> to)
		{
			int n = 0;
			xml = re.Replace(xml, m => { n++; return to(m); }, 1);
			return n;
		}
		if (Once(new Regex("<Data2>.*?</Data2>", RegexOptions.Singleline), _ => "<Data2>" + vb + "      </Data2>") != 1
			|| Once(new Regex("(<IndexBuffer>\\s*<Data>).*?(</Data>)", RegexOptions.Singleline), m => m.Groups[1].Value + ib + "      " + m.Groups[2].Value) != 1
			|| Once(new Regex("<BoundingSphereCenter[^>]*/>"), _ => Box3("BoundingSphereCenter", c, false)) != 1
			|| Once(new Regex("<BoundingSphereRadius[^>]*/>"), _ => "<BoundingSphereRadius value=\"" + F(rad) + "\" />") != 1)
		{
			throw new InvalidDataException("The " + model + " model in that RPF isn't laid out the way the dragon scene expects.");
		}
		xml = Regex.Replace(xml, "<BoundingBoxMin x=\"[^\"]*\" y=\"[^\"]*\" z=\"[^\"]*\"( w=\"[^\"]*\")?\\s*/>", m => Box3("BoundingBoxMin", min, m.Groups[1].Success));
		xml = Regex.Replace(xml, "<BoundingBoxMax x=\"[^\"]*\" y=\"[^\"]*\" z=\"[^\"]*\"( w=\"[^\"]*\")?\\s*/>", m => Box3("BoundingBoxMax", max, m.Groups[1].Success));
		if (edit != null)
		{
			xml = edit(xml);
		}
		YdrFile made = XmlYdr.GetYdr(xml);
		RpfFile.CreateFile(entry.Parent, entry.Name, made.Save());
		return (min, max);
		static string Box3(string tag, Vector3 p, bool w) => $"<{tag} x=\"{F(p.X)}\" y=\"{F(p.Y)}\" z=\"{F(p.Z)}\"" + (w ? " w=\"0\"" : "") + " />";
	}

	/// <summary>
	/// Puts the scene (both models, at the same spot) in the map file that places aurora3_bc, in
	/// place of everything it placed. Each other map file keeps one entity, switched to a curtain
	/// end whose picture is now empty (an empty map file is left out of the pack's streaming).
	/// </summary>
	internal static void Place(string rpfPath, Vector3 at, Vector3 min, Vector3 max)
	{
		uint glowHash = JenkHash.GenHash(GlowModel), solidHash = JenkHash.GenHash(SolidModel);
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
		var target = maps.FirstOrDefault(m => m.Map.AllEntities.Any(x => x._CEntityDef.archetypeName.Hash == glowHash));
		if (target.Map == null)
		{
			throw new InvalidDataException("That RPF's map files don't place aurora3_bc, so there's nowhere to put the dragon scene.");
		}
		CEntityDef template = target.Map.AllEntities.First(x => x._CEntityDef.archetypeName.Hash == glowHash)._CEntityDef;
		foreach (var (entry, map) in maps)
		{
			if (map == target.Map)
			{
				foreach (YmapEntityDef old in map.AllEntities.ToList())
				{
					map.RemoveEntity(old);
				}
				int n = 0;
				// The solid model first, then the glow over it.
				foreach (uint model in new[] { solidHash, glowHash })
				{
					CEntityDef def = template;
					def.archetypeName = new MetaHash(model);
					def.position = at;
					def.rotation = new Vector4(0f, 0f, 0f, 1f);
					def.scaleXY = 1f;
					def.scaleZ = 1f;
					def.guid = (uint)(1220709000 + n);
					map.AddEntity(new YmapEntityDef(map, n, ref def));
					n++;
				}
			}
			else
			{
				YmapEntityDef keep = map.AllEntities.OrderByDescending(x => x.Position.X * x.Position.X + x.Position.Y * x.Position.Y).First();
				CEntityDef def = keep._CEntityDef;
				def.archetypeName = new MetaHash(HiddenModel);
				foreach (YmapEntityDef old in map.AllEntities.ToList())
				{
					map.RemoveEntity(old);
				}
				map.AddEntity(new YmapEntityDef(map, 0, ref def));
			}
			map.CalcExtents();
			map.CalcFlags();
			if (map == target.Map)
			{
				// The models aren't loaded here, so the map's boxes come out as a point: set them by
				// hand. The streaming box is where the player has to be for the map file to load.
				float lod = Math.Max(template.lodDist, 16000f);
				map._CMapData.entitiesExtentsMin = at + min;
				map._CMapData.entitiesExtentsMax = at + max;
				map._CMapData.streamingExtentsMin = at + min - new Vector3(lod, lod, lod);
				map._CMapData.streamingExtentsMax = at + max + new Vector3(lod, lod, lod);
			}
			RpfFile.CreateFile(entry.Parent, entry.Name, map.Save());
		}
	}

	public static Options Read(JsonObject a)
	{
		return new Options(D("x", -300.0), D("y", -700.0), D("height", 0.0), D("length", 340.0), D("flight", 900.0), D("tallest", 1100.0),
			(int)D("pillars", 12.0), (int)D("seed", 3.0), D("loop", 10.0), a["beams"]?.GetValue<bool>() ?? true, a["allHours"]?.GetValue<bool>() ?? true, D("glow", 1.0),
			a["island"]?.GetValue<bool>() ?? false, D("spread", 2200.0), (int)D("floating", 10.0), a["dragon"]?.GetValue<bool>() ?? false);
		double D(string k, double d)
		{
			return a[k]?.GetValue<double>() ?? d;
		}
	}
}
