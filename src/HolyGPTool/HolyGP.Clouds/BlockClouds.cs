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

internal static class BlockClouds
{
	public record Options(int Seed = 11, double Block = 58.0, double Size = 1.0, double Thick = 1.0, double Spread = 0.35, double Spacing = 1050.0, double Low = 650.0, double High = 900.0);

	public record Mesh(List<(float X, float Y, float Z, int Nx, int Ny, int Nz, float U, float V)> Verts, List<int> Index, int Blocks);

	private const string Model = "aurora3_bc";

	private static readonly uint ModelHash = JenkHash.GenHash("aurora3_bc");

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static string ModsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM", "FiveM.app", "mods");

	public static Mesh Build(Options o)
	{
		Random random = new Random(o.Seed);
		double num = Math.Clamp(o.Block, 20.0, 120.0);
		int num2 = Math.Max(4, (int)Math.Round(17.0 * o.Size));
		int num3 = Math.Max(3, (int)Math.Round(11.0 * o.Size));
		int num4 = Math.Max(2, (int)Math.Round(4.0 * o.Thick));
		while (Math.Sqrt(Math.Pow((double)num2 * num / 2.0, 2.0) + Math.Pow((double)num3 * num / 2.0, 2.0) + Math.Pow((double)num4 * num, 2.0)) > 1150.0)
		{
			if (num2 > 4)
			{
				num2--;
			}
			if (num3 > 3)
			{
				num3--;
			}
		}
		HashSet<(int, int, int)> cells = new HashSet<(int, int, int)>();
		int num5 = Math.Max(3, (int)Math.Round(14.0 * o.Size * o.Size));
		for (int i = 0; i < num5; i++)
		{
			double num6 = 2.0 + random.NextDouble() * (double)(num2 - 5);
			double num7 = 2.0 + random.NextDouble() * (double)(num3 - 5);
			double num8 = 1.3 + random.NextDouble() * 1.9;
			double num9 = 1.2 + random.NextDouble() * 1.4;
			double num10 = (0.9 + random.NextDouble() * 1.5) * o.Thick;
			for (int j = 0; j < num2; j++)
			{
				for (int k = 0; k < num3; k++)
				{
					for (int l = 0; l < num4; l++)
					{
						if (Math.Pow(((double)j - num6) / num8, 2.0) + Math.Pow(((double)k - num7) / num9, 2.0) + Math.Pow(((double)l - 0.6) / num10, 2.0) < 1.0 && random.NextDouble() > 0.22)
						{
							cells.Add((j, k, l));
						}
					}
				}
			}
		}
		cells.RemoveWhere(((int, int, int) c) => c.Item3 > 0 && !cells.Contains((c.Item1, c.Item2, c.Item3 - 1)));
		(int, int, int, (int, int, int)[], float)[] array = new (int, int, int, (int, int, int)[], float)[6]
		{
			(0, 0, 1, new (int, int, int)[4]
			{
				(0, 0, 1),
				(1, 0, 1),
				(1, 1, 1),
				(0, 1, 1)
			}, 0.015f),
			(1, 0, 0, new (int, int, int)[4]
			{
				(1, 0, 0),
				(1, 1, 0),
				(1, 1, 1),
				(1, 0, 1)
			}, 0.05f),
			(-1, 0, 0, new (int, int, int)[4]
			{
				(0, 1, 0),
				(0, 0, 0),
				(0, 0, 1),
				(0, 1, 1)
			}, 0.05f),
			(0, 1, 0, new (int, int, int)[4]
			{
				(1, 1, 0),
				(0, 1, 0),
				(0, 1, 1),
				(1, 1, 1)
			}, 0.085f),
			(0, -1, 0, new (int, int, int)[4]
			{
				(0, 0, 0),
				(1, 0, 0),
				(1, 0, 1),
				(0, 0, 1)
			}, 0.085f),
			(0, 0, -1, new (int, int, int)[4]
			{
				(0, 1, 0),
				(1, 1, 0),
				(1, 0, 0),
				(0, 0, 0)
			}, 0.112f)
		};
		double num11 = (double)(-num2) * num / 2.0;
		double num12 = (double)(-num3) * num / 2.0;
		List<(float, float, float, int, int, int, float, float)> list = new List<(float, float, float, int, int, int, float, float)>();
		List<int> list2 = new List<int>();
		foreach (var item9 in from c in cells
			orderby c.Item1, c.Item2, c.Item3
			select c)
		{
			int item = item9.Item1;
			int item2 = item9.Item2;
			int item3 = item9.Item3;
			(int, int, int, (int, int, int)[], float)[] array2 = array;
			for (int num13 = 0; num13 < array2.Length; num13++)
			{
				var (num14, num15, num16, array3, item4) = array2[num13];
				if (!cells.Contains((item + num14, item2 + num15, item3 + num16)))
				{
					int count = list.Count;
					(int, int, int)[] array4 = array3;
					for (int num17 = 0; num17 < array4.Length; num17++)
					{
						(int, int, int) tuple2 = array4[num17];
						int item5 = tuple2.Item1;
						int item6 = tuple2.Item2;
						int item7 = tuple2.Item3;
						double num18 = ((double)(item + item5) / (double)num2 * 0.85 + (double)(item3 + item7) / (double)num4 * 0.15) * Math.Clamp(o.Spread, 0.05, 1.0);
						float item8 = (float)(-0.496 + num18 * 0.11699999999999999);
						list.Add(((float)(num11 + (double)(item + item5) * num), (float)(num12 + (double)(item2 + item6) * num), (float)((double)(item3 + item7) * num), num14, num15, num16, item4, item8));
					}
					list2.AddRange(new _003C_003Ez__ReadOnlyArray<int>(new int[6]
					{
						count,
						count + 1,
						count + 2,
						count,
						count + 2,
						count + 3
					}));
				}
			}
		}
		if (list.Count >= 65535)
		{
			throw new InvalidOperationException("That cloud has too many blocks for one model. Make the blocks bigger or the cloud smaller.");
		}
		return new Mesh(list, list2, cells.Count);
	}

	public static object Preview(Options o)
	{
		Mesh mesh = Build(o);
		return new
		{
			ok = true,
			blocks = mesh.Blocks,
			triangles = mesh.Index.Count / 3,
			pos = mesh.Verts.SelectMany(((float X, float Y, float Z, int Nx, int Ny, int Nz, float U, float V) v) => new float[3] { v.X, v.Y, v.Z }).ToArray(),
			uv = mesh.Verts.SelectMany(((float X, float Y, float Z, int Nx, int Ny, int Nz, float U, float V) v) => new float[2] { v.U, v.V }).ToArray(),
			index = mesh.Index
		};
	}

	public static List<(float X, float Y, float Z, float Yaw)> Places(Options o)
	{
		Random random = new Random(o.Seed * 7919 + 3);
		List<(float, float, float, float)> list = new List<(float, float, float, float)>();
		double num = Math.Clamp(o.Spacing, 500.0, 4000.0);
		double num2 = Math.Min(o.Low, o.High);
		double num3 = Math.Max(o.Low, o.High);
		for (double num4 = -3400.0; num4 < 4600.0; num4 += num)
		{
			for (double num5 = -3900.0; num5 < 8000.0; num5 += num)
			{
				if (!(random.NextDouble() < 0.18))
				{
					list.Add(((float)(num4 + (random.NextDouble() - 0.5) * num * 0.45), (float)(num5 + (random.NextDouble() - 0.5) * num * 0.45), (float)(num2 + random.NextDouble() * (num3 - num2)), (float)(random.NextDouble() * 360.0)));
				}
			}
		}
		return list;
	}

	public static object Make(string src, string dest, byte[] flipbook, Options o)
	{
		if (!File.Exists(src))
		{
			throw new FileNotFoundException("That RPF isn't there any more: " + src);
		}
		string text = Path.Combine(Path.GetTempPath(), "holygp-blockclouds-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".rpf");
		try
		{
			Meteors.Make(src, text, flipbook);
			Mesh mesh = Build(o);
			PutModel(text, mesh);
			int clouds = Place(text, Places(o));
			List<string> list = CloudRpf.Verify(text);
			if (list != null && list.Count > 0)
			{
				throw new InvalidDataException("The new RPF didn't come out sound (" + string.Join("; ", list.Take(3)) + "), so it wasn't kept.");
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
				clouds = clouds,
				blocks = mesh.Blocks,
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

	public static object Install(string src, string name, byte[] flipbook, Options o)
	{
		name = string.Concat(name.Trim().Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
		if (name.Length == 0)
		{
			name = "holy_blockclouds";
		}
		if (!Directory.Exists(ModsDir))
		{
			throw new DirectoryNotFoundException("FiveM's mods folder wasn't found. Start FiveM once, or use Save as… and copy the file yourself.");
		}
		return Make(src, Path.Combine(ModsDir, name + ".rpf"), flipbook, o);
	}

	internal static RpfFileEntry Entry(RpfFile rpf, string name)
	{
		return CloudRpf.Files(rpf).FirstOrDefault((RpfFileEntry e) => e.NameLower == name.ToLowerInvariant()) ?? throw new InvalidDataException("That RPF has no " + name + ", so it isn't the Northern Lights sky pack the clouds are built on.");
	}

	internal static void PutModel(string rpfPath, Mesh m)
	{
		RpfFileEntry rpfFileEntry = Entry(CloudRpf.Scan(rpfPath), "aurora3_bc.ydr");
		YdrFile ydrFile = new YdrFile(rpfFileEntry);
		ydrFile.Load(rpfFileEntry.File.ExtractFile(rpfFileEntry), rpfFileEntry);
		string xml = YdrXml.GetXml(ydrFile);
		StringBuilder vb = new StringBuilder("\n");
		foreach (var vert in m.Verts)
		{
			StringBuilder stringBuilder = vb.Append("       ");
			StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(29, 8, stringBuilder);
			handler.AppendFormatted(F(vert.X));
			handler.AppendLiteral(" ");
			handler.AppendFormatted(F(vert.Y));
			handler.AppendLiteral(" ");
			handler.AppendFormatted(F(vert.Z));
			handler.AppendLiteral("   ");
			handler.AppendFormatted(vert.Nx);
			handler.AppendLiteral(" ");
			handler.AppendFormatted(vert.Ny);
			handler.AppendLiteral(" ");
			handler.AppendFormatted(vert.Nz);
			handler.AppendLiteral("   255 255 255 255   ");
			handler.AppendFormatted(F(vert.U));
			handler.AppendLiteral(" ");
			handler.AppendFormatted(F(vert.V));
			stringBuilder.Append(ref handler).Append('\n');
		}
		StringBuilder ib = new StringBuilder("\n");
		for (int i = 0; i < m.Index.Count; i += 24)
		{
			ib.Append("       ").Append(string.Join(' ', m.Index.Skip(i).Take(24))).Append('\n');
		}
		float minX = m.Verts.Min(((float X, float Y, float Z, int Nx, int Ny, int Nz, float U, float V) v) => v.X);
		float minY = m.Verts.Min(((float X, float Y, float Z, int Nx, int Ny, int Nz, float U, float V) v) => v.Y);
		float minZ = m.Verts.Min(((float X, float Y, float Z, int Nx, int Ny, int Nz, float U, float V) v) => v.Z);
		float maxX = m.Verts.Max(((float X, float Y, float Z, int Nx, int Ny, int Nz, float U, float V) v) => v.X);
		float maxY = m.Verts.Max(((float X, float Y, float Z, int Nx, int Ny, int Nz, float U, float V) v) => v.Y);
		float maxZ = m.Verts.Max(((float X, float Y, float Z, int Nx, int Ny, int Nz, float U, float V) v) => v.Z);
		double cx = (minX + maxX) / 2f;
		double cy = (minY + maxY) / 2f;
		double cz = (minZ + maxZ) / 2f;
		double rad = m.Verts.Max(((float X, float Y, float Z, int Nx, int Ny, int Nz, float U, float V) v) => Math.Sqrt(Math.Pow((double)v.X - cx, 2.0) + Math.Pow((double)v.Y - cy, 2.0) + Math.Pow((double)v.Z - cz, 2.0)));
		if (Once(new Regex("<Data2>.*?</Data2>", RegexOptions.Singleline), (Match _) => "<Data2>" + vb?.ToString() + "      </Data2>") != 1 || Once(new Regex("(<IndexBuffer>\\s*<Data>).*?(</Data>)", RegexOptions.Singleline), (Match mm) => mm.Groups[1].Value + ib?.ToString() + "      " + mm.Groups[2].Value) != 1 || Once(new Regex("<BoundingSphereCenter[^>]*/>"), (Match _) => Box("BoundingSphereCenter", cx, cy, cz, w: false)) != 1 || Once(new Regex("<BoundingSphereRadius[^>]*/>"), (Match _) => "<BoundingSphereRadius value=\"" + F(rad) + "\" />") != 1)
		{
			throw new InvalidDataException("The sky sheet model in that RPF isn't laid out the way the clouds expect.");
		}
		xml = Regex.Replace(xml, "<BoundingBoxMin x=\"[^\"]*\" y=\"[^\"]*\" z=\"[^\"]*\"( w=\"[^\"]*\")?\\s*/>", (Match mm) => Box("BoundingBoxMin", minX, minY, minZ, mm.Groups[1].Success));
		xml = Regex.Replace(xml, "<BoundingBoxMax x=\"[^\"]*\" y=\"[^\"]*\" z=\"[^\"]*\"( w=\"[^\"]*\")?\\s*/>", (Match mm) => Box("BoundingBoxMax", maxX, maxY, maxZ, mm.Groups[1].Success));
		YdrFile ydr = XmlYdr.GetYdr(xml);
		RpfFile.CreateFile(rpfFileEntry.Parent, rpfFileEntry.Name, ydr.Save());
		static string Box(string tag, double x, double y, double z, bool w)
		{
			return $"<{tag} x=\"{F(x)}\" y=\"{F(y)}\" z=\"{F(z)}\"" + (w ? " w=\"0\"" : "") + " />";
		}
		static string F(double x)
		{
			if (!(Math.Abs(x) < 1E-09))
			{
				return x.ToString("0.####", Inv);
			}
			return "0";
		}
		int Once(Regex re, Func<Match, string> to)
		{
			int n = 0;
			xml = re.Replace(xml, (Match mm) =>
			{
				n++;
				return to(mm);
			}, 1);
			return n;
		}
	}

	private static int Place(string rpfPath, List<(float X, float Y, float Z, float Yaw)> places)
	{
		RpfFile rpf = CloudRpf.Scan(rpfPath);
		List<(RpfFileEntry, YmapFile)> list = new List<(RpfFileEntry, YmapFile)>();
		foreach (RpfFileEntry item in (from e in CloudRpf.Files(rpf)
			where e.NameLower.EndsWith(".ymap")
			select e).ToList())
		{
			YmapFile ymapFile = new YmapFile(item);
			ymapFile.Load(item.File.ExtractFile(item), item);
			if ((ymapFile.AllEntities?.Length ?? 0) > 0)
			{
				list.Add((item, ymapFile));
			}
		}
		(RpfFileEntry, YmapFile) tuple = list.FirstOrDefault(((RpfFileEntry Entry, YmapFile Map) m) => m.Map.AllEntities.Any((YmapEntityDef x) => x._CEntityDef.archetypeName.Hash == ModelHash));
		if (tuple.Item2 == null)
		{
			throw new InvalidDataException("That RPF's map files don't place aurora3_bc, so there's nowhere to put the clouds.");
		}
		CEntityDef cEntityDef = tuple.Item2.AllEntities.First((YmapEntityDef x) => x._CEntityDef.archetypeName.Hash == ModelHash)._CEntityDef;
		foreach (var (rpfFileEntry, ymapFile2) in list)
		{
			if (ymapFile2 == tuple.Item2)
			{
				foreach (YmapEntityDef item2 in ymapFile2.AllEntities.ToList())
				{
					ymapFile2.RemoveEntity(item2);
				}
				int num = 0;
				foreach (var place in places)
				{
					CEntityDef def = cEntityDef;
					def.position = new Vector3(place.X, place.Y, place.Z);
					double num2 = (double)place.Yaw * Math.PI / 360.0;
					def.rotation = new Vector4(0f, 0f, (float)Math.Sin(num2), (float)Math.Cos(num2));
					def.scaleXY = 1f;
					def.scaleZ = 1f;
					def.guid = (uint)(1220608000 + num);
					ymapFile2.AddEntity(new YmapEntityDef(ymapFile2, num, ref def));
					num++;
				}
			}
			else
			{
				YmapEntityDef ymapEntityDef = ymapFile2.AllEntities.OrderByDescending((YmapEntityDef x) => x.Position.X * x.Position.X + x.Position.Y * x.Position.Y).First();
				foreach (YmapEntityDef item3 in ymapFile2.AllEntities.ToList())
				{
					if (item3 != ymapEntityDef)
					{
						ymapFile2.RemoveEntity(item3);
					}
				}
			}
			ymapFile2.CalcExtents();
			ymapFile2.CalcFlags();
			RpfFile.CreateFile(rpfFileEntry.Parent, rpfFileEntry.Name, ymapFile2.Save());
		}
		return places.Count;
	}

	public static Options Read(JsonObject a)
	{
		return new Options((int)D("seed", 11.0), D("block", 58.0), D("size", 1.0), D("thick", 1.0), D("spread", 0.35), D("spacing", 1050.0), D("low", 650.0), D("high", 900.0));
		double D(string k, double d)
		{
			return a[k]?.GetValue<double>() ?? d;
		}
	}
}
