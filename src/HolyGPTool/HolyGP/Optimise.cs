using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HolyGP.Timecycle;

namespace HolyGP;

internal static class Optimise
{
	public record Options(bool Water, bool Grass, bool Occlusion, bool Modifiers, bool Clouds);

	private const string EmptyWater = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<WaterData>\n</WaterData>\n";

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private const string Water = "levels\\gta5\\water.xml";

	private const string Grass = "materials\\procedural.meta";

	private const string Hbao = "hbaosettings.xml";

	private const string Ssao = "cpqsmix_ssaosettings.xml";

	private const string CloudsFile = "clouds.xml";

	private static readonly string[] Mods = (from i in Enumerable.Range(1, 4)
		select $"timecycle\\timecycle_mods_{i}.xml").ToArray();

	private static readonly HashSet<string> KeepModifiers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "nextgen" };

	private static readonly Regex Foliage = new Regex("bush|grass|plant|weed|fern|flower|leaf|shrub|scrub|sage|lupin|twig|cactus|sapling|reed|ivy", RegexOptions.IgnoreCase);

	private static readonly Regex Modifier = new Regex("(<modifier\\s+name=\"([^\"]*)\"[^>]*(?<!/)>)(.*?)</modifier>", RegexOptions.Singleline);

	public static string DataDir(string folder)
	{
		string[] array = new string[4] { "", "data", "common\\data", "citizen\\common\\data" };
		foreach (string text in array)
		{
			string text2 = ((text.Length == 0) ? folder : Path.Combine(folder, text));
			if (Path.GetFileName(text2.TrimEnd(new char[2] { '\\', '/' })).Equals("data", StringComparison.OrdinalIgnoreCase) && Directory.Exists(text2))
			{
				return Path.GetFullPath(text2);
			}
		}
		throw new DirectoryNotFoundException("That isn't a pack: pick its citizen folder (or the common\\data folder inside it).");
	}

	public static string? FiveMData()
	{
		InlineArray6<string> buffer = default;
		buffer[0] = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		buffer[1] = "FiveM";
		buffer[2] = "FiveM.app";
		buffer[3] = "citizen";
		buffer[4] = "common";
		buffer[5] = "data";
		string text = Path.Combine(buffer);
		if (!Directory.Exists(text))
		{
			return null;
		}
		return text;
	}

	public static object Scan(string folder)
	{
		string data = DataDir(folder);
		string text = Read("levels\\gta5\\water.xml");
		string text2;
		if (text != null)
		{
			(int Total, int Hidden) tuple = WaterQuads(text);
			int item = tuple.Total;
			int item2 = tuple.Hidden;
			if (item > 0 && item2 == item)
			{
				text2 = "removed";
			}
			else
			{
				text2 = ((item == 0) ? "removed" : "there");
			}
		}
		else
		{
			text2 = "default";
		}
		string water = text2;
		string text3 = Read("materials\\procedural.meta");
		string text4;
		if (text3 != null)
		{
			List<double> list = PlantDensities(text3);
			text4 = ((list.Count > 0 && list.All((double v) => v == 0.0)) ? "removed" : "there");
		}
		else
		{
			text4 = "default";
		}
		string grass = text4;
		string[] source = new string[2]
		{
			Read("hbaosettings.xml"),
			Read("cpqsmix_ssaosettings.xml")
		};
		string occlusion;
		if (source.All((string x) => x == null))
		{
			occlusion = "default";
		}
		else
		{
			occlusion = (source.All((string x) => x != null && Values(x).All((double v) => v == 0.0)) ? "removed" : "there");
		}
		int num = 0;
		int num2 = 0;
		bool flag = false;
		string[] mods = Mods;
		for (int num3 = 0; num3 < mods.Length; num3++)
		{
			string text5 = Read(mods[num3]);
			if (text5 == null)
			{
				continue;
			}
			flag = true;
			foreach (Match item5 in Modifier.Matches(text5))
			{
				num++;
				if (item5.Groups[3].Value.Trim().Length == 0)
				{
					num2++;
				}
			}
		}
		string text6 = Read("clouds.xml");
		string text7;
		if (text6 != null)
		{
			(int Hats, int Extra) tuple2 = CloudLayers(text6);
			int item3 = tuple2.Hats;
			int item4 = tuple2.Extra;
			text7 = ((item3 > 0 && item4 == 0) ? "cut" : "there");
		}
		else
		{
			text7 = "default";
		}
		string clouds = text7;
		return new
		{
			ok = true,
			data = data,
			water = water,
			grass = grass,
			occlusion = occlusion,
			modifiers = (flag ? new int?(num) : ((int?)null)),
			gutted = (flag ? new int?(num2) : ((int?)null)),
			clouds = clouds,
			canRestore = File.Exists(ManifestPath(data))
		};
		string? Read(string rel)
		{
			if (!File.Exists(Path.Combine(data, rel)))
			{
				return null;
			}
			return File.ReadAllText(Path.Combine(data, rel));
		}
	}

	public static object Apply(string folder, string? gta, Options o)
	{
		string data = DataDir(folder);
		List<string> manifest = LoadManifest(data);
		List<string> changed = new List<string>();
		IReadOnlyDictionary<string, byte[]> defaults = null;
		if (o.Water)
		{
			string path = Path.Combine(data, "levels\\gta5\\water.xml");
			Write("levels\\gta5\\water.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<WaterData>\n</WaterData>\n", File.Exists(path) ? File.ReadAllText(path) : null);
		}
		if (o.Grass)
		{
			string text = Source("materials\\procedural.meta", "materials\\procedural.meta");
			if (text != null)
			{
				string xml = InSection(text, "plantInfos", (string s) => Regex.Replace(s, "(<(?:Density|DensityRange)\\s+value=\")[^\"]*(\")", "${1}0.000000${2}"));
				xml = InSection(xml, "procObjInfos", (string s) => Regex.Replace(s, "<Item>.*?</Item>", (Match m) =>
				{
					Match match = Regex.Match(m.Value, "<ModelName>([^<]*)</ModelName>");
					return (match == null || !match.Success || !Foliage.IsMatch(match.Groups[1].Value)) ? m.Value : Regex.Replace(m.Value, "(<Spacing\\s+value=\")[^\"]*(\")", "${1}99999.000000${2}");
				}, RegexOptions.Singleline));
				Write("materials\\procedural.meta", xml, text);
			}
		}
		if (o.Occlusion)
		{
			(string, string)[] array = new (string, string)[2]
			{
				("hbaosettings.xml", "hbaosettings.xml"),
				("cpqsmix_ssaosettings.xml", "cpqsmix_ssaosettings.xml")
			};
			for (int num = 0; num < array.Length; num++)
			{
				(string, string) tuple = array[num];
				string item = tuple.Item1;
				string item2 = tuple.Item2;
				string text2 = Source(item, item2);
				if (text2 != null)
				{
					Write(item, Regex.Replace(text2, "(\\svalue=\")[^\"]*(\")", "${1}0.000000${2}"), text2);
				}
			}
		}
		if (o.Modifiers)
		{
			string[] mods = Mods;
			foreach (string text3 in mods)
			{
				string text4 = Source(text3, text3);
				if (text4 != null)
				{
					Write(text3, Modifier.Replace(text4, (Match m) => (!KeepModifiers.Contains(m.Groups[2].Value)) ? (m.Groups[1].Value + "\n  </modifier>") : m.Value), text4);
				}
			}
		}
		if (o.Clouds)
		{
			string text5 = Source("clouds.xml", "clouds.xml");
			if (text5 != null)
			{
				Write("clouds.xml", Regex.Replace(text5, "(<mLayers>)(.*?)(</mLayers>)", (Match m) =>
				{
					int n = 0;
					return m.Groups[1].Value + Regex.Replace(m.Groups[2].Value, "(<mFilename>)([^<]*)(</mFilename>)", (Match f) => (n++ != 0) ? (f.Groups[1].Value + "-" + f.Groups[3].Value) : f.Value) + m.Groups[3].Value;
				}, RegexOptions.Singleline), text5);
			}
		}
		SaveManifest(data, manifest);
		return new
		{
			ok = true,
			data = data,
			changed = changed
		};
		string? Source(string rel, string defaultKey)
		{
			string path2 = Path.Combine(data, rel);
			if (File.Exists(path2))
			{
				return File.ReadAllText(path2);
			}
			if (gta == null)
			{
				throw new DirectoryNotFoundException("Couldn't find GTA V on this PC. Pick its folder (the one with GTA5.exe in it) — the files this pack doesn't have start from the game's.");
			}
			if (defaults == null)
			{
				defaults = GameDefaults.LevelFiles(gta);
			}
			if (!defaults.TryGetValue(defaultKey, out byte[] value))
			{
				return null;
			}
			string text6 = Encoding.UTF8.GetString(value);
			if (text6.Length <= 0 || text6[0] != '\ufeff')
			{
				return text6;
			}
			return text6.Substring(1);
		}
		void Write(string rel, string text6, string? was)
		{
			if (!(text6 == was) || !File.Exists(Path.Combine(data, rel)))
			{
				string text7 = Path.Combine(data, rel);
				if (File.Exists(text7))
				{
					Backups.Keep(text7);
				}
				else if (!manifest.Contains(rel, StringComparer.OrdinalIgnoreCase))
				{
					manifest.Add(rel);
				}
				Directory.CreateDirectory(Path.GetDirectoryName(text7));
				File.WriteAllText(text7, text6, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				changed.Add(rel);
			}
		}
	}

	public static object WaterBack(string folder)
	{
		string text = DataDir(folder);
		string text2 = Path.Combine(text, "levels\\gta5\\water.xml");
		if (!File.Exists(text2))
		{
			return new
			{
				ok = true,
				data = text,
				changed = false,
				why = "This pack uses the game's own water already."
			};
		}
		var (num, num2) = WaterQuads(File.ReadAllText(text2));
		if (num > 0 && num2 < num)
		{
			return new
			{
				ok = true,
				data = text,
				changed = false,
				why = "This pack has its own water - it isn't missing."
			};
		}
		Backups.Keep(text2);
		File.Delete(text2);
		List<string> list = LoadManifest(text);
		if (list.RemoveAll((string m) => m.Equals("levels\\gta5\\water.xml", StringComparison.OrdinalIgnoreCase)) > 0)
		{
			SaveManifest(text, list);
		}
		return new
		{
			ok = true,
			data = text,
			changed = true,
			why = (string)null
		};
	}

	public static object Restore(string folder)
	{
		string text = DataDir(folder);
		List<string> source = LoadManifest(text);
		List<string> list = new List<string>();
		List<string> list2 = new List<string>();
		foreach (string item in new string[5] { "levels\\gta5\\water.xml", "materials\\procedural.meta", "hbaosettings.xml", "cpqsmix_ssaosettings.xml", "clouds.xml" }.Concat(Mods))
		{
			string text2 = Path.Combine(text, item);
			if (source.Contains(item, StringComparer.OrdinalIgnoreCase))
			{
				if (File.Exists(text2))
				{
					File.Delete(text2);
					list2.Add(item);
				}
				continue;
			}
			string text3 = Backups.PathFor(text2);
			if (File.Exists(text3) && File.Exists(text2))
			{
				File.Copy(text3, text2, overwrite: true);
				list.Add(item);
			}
		}
		if (File.Exists(ManifestPath(text)))
		{
			File.Delete(ManifestPath(text));
		}
		return new
		{
			ok = true,
			data = text,
			restored = list,
			removed = list2
		};
	}

	private static (int Total, int Hidden) WaterQuads(string xml)
	{
		int num = xml.IndexOf("<WaterQuads>", StringComparison.Ordinal);
		int num2 = xml.IndexOf("</WaterQuads>", StringComparison.Ordinal);
		if (num < 0 || num2 < num)
		{
			return (Total: 0, Hidden: 0);
		}
		int num3 = num;
		string input = xml.Substring(num3, num2 - num3);
		return (Total: Regex.Matches(input, "<IsInvisible\\s").Count, Hidden: Regex.Matches(input, "<IsInvisible\\s+value=\"\\s*true\\s*\"", RegexOptions.IgnoreCase).Count);
	}

	private static List<double> PlantDensities(string meta)
	{
		int num = meta.IndexOf("<plantInfos>", StringComparison.Ordinal);
		int num2 = meta.IndexOf("</plantInfos>", StringComparison.Ordinal);
		if (num < 0 || num2 < num)
		{
			return new List<double>();
		}
		int num3 = num;
		return (from m in Regex.Matches(meta.Substring(num3, num2 - num3), "<Density\\s+value=\"([^\"]*)\"")
			select (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, Inv, out var result)) ? 1.0 : result).ToList();
	}

	private static IEnumerable<double> Values(string xml)
	{
		return from m in Regex.Matches(xml, "\\svalue=\"([^\"]*)\"")
			select (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, Inv, out var result)) ? 1.0 : result;
	}

	private static (int Hats, int Extra) CloudLayers(string xml)
	{
		int num = 0;
		int num2 = 0;
		foreach (Match item in Regex.Matches(xml, "<mLayers>(.*?)</mLayers>", RegexOptions.Singleline))
		{
			num++;
			num2 += Regex.Matches(item.Groups[1].Value, "<mFilename>([^<]*)</mFilename>").Skip(1).Count((Match f) =>
			{
				string text = f.Groups[1].Value.Trim();
				bool flag = ((text == "-" || (text != null && text.Length == 0)) ? true : false);
				return !flag;
			});
		}
		return (Hats: num, Extra: num2);
	}

	private static string InSection(string xml, string name, Func<string, string> change)
	{
		int num = xml.IndexOf("<" + name + ">", StringComparison.Ordinal);
		int num2 = xml.IndexOf("</" + name + ">", StringComparison.Ordinal);
		if (num >= 0 && num2 >= num)
		{
			string text = xml.Substring(0, num);
			int num3 = num;
			return text + change(xml.Substring(num3, num2 - num3)) + xml.Substring(num2);
		}
		return xml;
	}

	private static string ManifestPath(string data)
	{
		string text = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(data.ToLowerInvariant()))).Substring(0, 16);
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HolyGP", "optimiser", text + ".json");
	}

	private static List<string> LoadManifest(string data)
	{
		try
		{
			return File.Exists(ManifestPath(data)) ? (JsonSerializer.Deserialize<List<string>>(File.ReadAllText(ManifestPath(data))) ?? new List<string>()) : new List<string>();
		}
		catch
		{
			return new List<string>();
		}
	}

	private static void SaveManifest(string data, List<string> added)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(ManifestPath(data)));
		File.WriteAllText(ManifestPath(data), JsonSerializer.Serialize(added));
	}
}
