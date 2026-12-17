using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;

namespace HolyGP.Clouds;

internal static class Fireworks
{
	private static readonly (string Name, float X, float Y)[] Spots = new (string, float, float)[2]
	{
		("south", 200f, -4730f),
		("north", 450f, 8090f)
	};

	private static string ModsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM", "FiveM.app", "mods");

	public static object Make(string src, string dest, byte[] flipbook, string spots)
	{
		if (!File.Exists(src))
		{
			throw new FileNotFoundException("That RPF isn't there any more: " + src);
		}
		string text = Path.Combine(Path.GetTempPath(), "holygp-fireworks-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".rpf");
		try
		{
			Meteors.Make(src, text, flipbook);
			int sheets = ((spots == "all") ? (-1) : Trim(text, (spots == "south") ? Spots[..1] : Spots));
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
				sheets = sheets,
				spots = spots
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

	public static object Install(string src, string name, byte[] flipbook, string spots)
	{
		name = string.Concat(name.Trim().Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
		if (name.Length == 0)
		{
			name = "holy_fireworks";
		}
		if (!Directory.Exists(ModsDir))
		{
			throw new DirectoryNotFoundException("FiveM's mods folder wasn't found. Start FiveM once, or use Save as… and copy the file yourself.");
		}
		return Make(src, Path.Combine(ModsDir, name + ".rpf"), flipbook, spots);
	}

	private static int Trim(string rpfPath, (string Name, float X, float Y)[] spots)
	{
		RpfFile rpf = CloudRpf.Scan(rpfPath);
		List<(RpfFileEntry, YmapFile)> list = new List<(RpfFileEntry, YmapFile)>();
		foreach (RpfFileEntry item3 in (from e in CloudRpf.Files(rpf)
			where e.NameLower.EndsWith(".ymap")
			select e).ToList())
		{
			YmapFile ymapFile = new YmapFile(item3);
			ymapFile.Load(item3.File.ExtractFile(item3), item3);
			if ((ymapFile.AllEntities?.Length ?? 0) > 0)
			{
				list.Add((item3, ymapFile));
			}
		}
		if (list.Count == 0)
		{
			throw new InvalidDataException("That RPF has no map files placing the sky sheets, so the number of fireworks can't be cut down. Pick \"Every sheet\" or use the original Northern Lights RPF.");
		}
		List<(YmapFile, YmapEntityDef)> source = list.SelectMany(((RpfFileEntry Entry, YmapFile Map) m) => m.Map.AllEntities.Select((YmapEntityDef x) => (Map: m.Map, Ent: x))).ToList();
		float far = source.Max(((YmapFile Map, YmapEntityDef Ent) x) => x.Ent._CEntityDef.lodDist);
		HashSet<YmapEntityDef> hashSet = new HashSet<YmapEntityDef>();
		for (int num = 0; num < spots.Length; num++)
		{
			(string Name, float X, float Y) s = spots[num];
			hashSet.Add(source.Where(((YmapFile Map, YmapEntityDef Ent) x) => x.Ent._CEntityDef.lodDist >= far * 0.99f).OrderBy(((YmapFile Map, YmapEntityDef Ent) x) => Math.Pow(x.Ent.Position.X - s.X, 2.0) + Math.Pow(x.Ent.Position.Y - s.Y, 2.0)).First()
				.Item2);
			}
			int count = hashSet.Count;
			foreach (var item4 in list)
			{
				RpfFileEntry item = item4.Item1;
				YmapFile item2 = item4.Item2;
				List<YmapEntityDef> list2 = item2.AllEntities.Where(hashSet.Contains).ToList();
				if (list2.Count == 0)
				{
					list2.Add(item2.AllEntities.OrderByDescending((YmapEntityDef x) => x.Position.X * x.Position.X + x.Position.Y * x.Position.Y).First());
				}
				foreach (YmapEntityDef item5 in item2.AllEntities.ToList())
				{
					if (!list2.Contains(item5))
					{
						item2.RemoveEntity(item5);
					}
				}
				item2.CalcExtents();
				item2.CalcFlags();
				RpfFile.CreateFile(item.Parent, item.Name, item2.Save());
			}
			return count;
		}
	}
