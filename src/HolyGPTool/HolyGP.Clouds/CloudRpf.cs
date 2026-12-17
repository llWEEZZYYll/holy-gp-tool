using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using HolyGP.Textures;
using HolyGP.Timecycle;
using Microsoft.VisualBasic.FileIO;

namespace HolyGP.Clouds;

internal static class CloudRpf
{
	public record Item(string Entry, string Display, string Name, long Size, string Kind);

	internal static string KindOf(string name)
	{
		string text = name.ToLowerInvariant();
		if (text.Contains("cloudhat") || text.StartsWith("cloud"))
		{
			return "hat";
		}
		if (text.Contains("skydome") || text.Contains("starfield") || text.Contains("moon"))
		{
			return "sky";
		}
		return "other";
	}

	internal static RpfFile Scan(string path)
	{
		using (FileStream fileStream = File.OpenRead(path))
		{
			byte[] array = new byte[16];
			if (fileStream.Read(array, 0, 16) < 16 || BitConverter.ToUInt32(array, 0) != 1380992567)
			{
				throw new InvalidDataException("This isn't a GTA V archive (no RPF7 header).");
			}
			RpfEncryption rpfEncryption = (RpfEncryption)BitConverter.ToUInt32(array, 12);
			if ((rpfEncryption == RpfEncryption.NG || rpfEncryption == RpfEncryption.AES) ? true : false)
			{
				throw new InvalidDataException("This archive is encrypted with the game's keys, so it can't be read here. Archives made for FiveM packs are usually open and work fine.");
			}
		}
		List<string> errors = new List<string>();
		RpfFile rpfFile = new RpfFile(path, Path.GetFileName(path));
		rpfFile.ScanStructure(null, (string e) =>
		{
			errors.Add(e);
		});
		if (rpfFile.LastException != null || rpfFile.AllEntries == null)
		{
			throw new InvalidDataException("Couldn't read the archive: " + (rpfFile.LastException?.Message ?? errors.FirstOrDefault() ?? "unknown error"));
		}
		return rpfFile;
	}

	internal static IEnumerable<RpfFileEntry> Files(RpfFile rpf)
	{
		return (from e in (rpf.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>()
			where !e.NameLower.EndsWith(".rpf")
			select e).Concat((rpf.Children ?? new List<RpfFile>()).SelectMany(Files));
	}

	private static string Display(RpfFile rpf, RpfEntry e)
	{
		if (!e.Path.StartsWith(rpf.Path, StringComparison.OrdinalIgnoreCase))
		{
			return e.Path;
		}
		return e.Path.Substring(rpf.Path.Length).TrimStart('\\');
	}

	public static List<Item> List(string path)
	{
		RpfFile rpf = Scan(path);
		return (from e in Files(rpf)
			select new Item(e.Path, Display(rpf, e), e.Name, e.GetFileSize(), KindOf(e.Name)) into i
			orderby (!(i.Kind == "hat")) ? ((i.Kind == "sky") ? 1 : 2) : 0
			select i).ThenBy((Item i) => i.Display, StringComparer.OrdinalIgnoreCase).ToList();
	}

	private static byte[] Raw(RpfFileEntry e)
	{
		if (e is RpfResourceFileEntry)
		{
			return Stored(e);
		}
		return e.File.ExtractFile(e) ?? throw new InvalidDataException("Couldn't read " + e.Name + " from the archive.");
	}

	public static void Guarded(string archive, Action write)
	{
		string text = Path.Combine(Path.GetTempPath(), "holy-save-" + Guid.NewGuid().ToString("N") + ".tmp");
		File.Copy(archive, text, overwrite: true);
		try
		{
			List<string> list;
			try
			{
				write();
				list = Verify(archive);
			}
			catch
			{
				File.Copy(text, archive, overwrite: true);
				throw;
			}
			if (list.Count > 0)
			{
				File.Copy(text, archive, overwrite: true);
				throw new InvalidDataException("The save was undone — it would have left the archive broken (" + string.Join("; ", list.Take(3)) + "). The archive is as it was before. Close and open it again before trying another change.");
			}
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

	public static object Take(string source, IReadOnlyCollection<string> entries, string target)
	{
		if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
		{
			throw new ArgumentException("That's the same archive — pick a different one to take clouds from.");
		}
		RpfFile from = Scan(source);
		List<RpfFileEntry> list = (from rpfFileEntry in Files(@from)
			where KindOf(rpfFileEntry.Name) != "other"
			select rpfFileEntry).ToList();
		List<RpfFileEntry> list2 = ((entries.Count == 0) ? list : list.Where((RpfFileEntry rpfFileEntry) => entries.Contains(rpfFileEntry.Path, StringComparer.OrdinalIgnoreCase)).ToList());
		if (list2.Count == 0)
		{
			throw new ArgumentException((list.Count == 0) ? "There are no cloud files in that archive." : "Nothing picked to take.");
		}
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(target)));
		if (!File.Exists(target))
		{
			File.Copy(source, target);
			if (list2.Count < list.Count)
			{
				HashSet<string> keep = list2.Select((RpfFileEntry e2) => Display(from, e2)).ToHashSet(StringComparer.OrdinalIgnoreCase);
				RpfFile copy = Scan(target);
				foreach (RpfFileEntry item in (from rpfFileEntry in Files(copy)
					where KindOf(rpfFileEntry.Name) != "other" && !keep.Contains(Display(copy, rpfFileEntry))
					select rpfFileEntry).ToList())
				{
					RpfFile.DeleteEntry(item);
				}
			}
			return new
			{
				ok = true,
				target = target,
				made = true,
				copied = list2.Count,
				replaced = 0,
				backup = (string)null
			};
		}
		RpfFile rpf = Scan(target);
		RpfDirectoryEntry rpfDirectoryEntry = Files(rpf).FirstOrDefault((RpfFileEntry rpfFileEntry) => KindOf(rpfFileEntry.Name) != "other")?.Parent;
		string text = Backups.Keep(target);
		int num = 0;
		foreach (RpfFileEntry e in list2)
		{
			RpfDirectoryEntry obj = rpfDirectoryEntry ?? Mirror(rpf, Display(from, e)) ?? throw new InvalidDataException("The pack's cloud archive is laid out differently and has no cloud files to go beside. Remove it from the pack first and the whole archive will be copied instead.");
			if (obj.Files.Any((RpfFileEntry f) => f.Name.Equals(e.Name, StringComparison.OrdinalIgnoreCase)))
			{
				num++;
			}
			RpfFile.CreateFile(obj, e.Name, Raw(e));
		}
		List<string> list3 = Verify(target);
		if (list3 != null && list3.Count > 0)
		{
			if (text != null && File.Exists(text))
			{
				File.Copy(text, target, overwrite: true);
			}
			throw new InvalidDataException("Adding the clouds was undone — it would have left the pack's archive broken (" + string.Join("; ", list3.Take(3)) + ").");
		}
		return new
		{
			ok = true,
			target = target,
			made = false,
			copied = list2.Count,
			replaced = num,
			backup = text
		};
	}

	internal static byte[] Stored(RpfFileEntry e)
	{
		using FileStream fileStream = File.OpenRead(e.File.GetPhysicalFilePath());
		fileStream.Position = e.File.StartPos + (long)e.FileOffset * 512L;
		uint num;
		if (e is RpfResourceFileEntry { FileSize: >0u } rpfResourceFileEntry)
		{
			num = rpfResourceFileEntry.FileSize;
		}
		else if (e is RpfBinaryFileEntry rpfBinaryFileEntry)
		{
			num = ((rpfBinaryFileEntry.FileSize != 0) ? rpfBinaryFileEntry.FileSize : rpfBinaryFileEntry.FileUncompressedSize);
		}
		else
		{
			num = e.FileSize;
		}
		byte[] array = new byte[num];
		fileStream.ReadExactly(array);
		return array;
	}

	public static List<string> Verify(string path)
	{
		List<string> problems = new List<string>();
		Walk(Scan(path));
		return problems;
		void Walk(RpfFile a)
		{
			foreach (RpfResourceFileEntry item in (a.AllEntries ?? new List<RpfEntry>()).OfType<RpfResourceFileEntry>())
			{
				try
				{
					byte[] array = Stored(item);
					if (array.Length < 16 || BitConverter.ToUInt32(array, 0) != 927159122)
					{
						problems.Add(item.Name + ": no RSC7 header where the file should start");
					}
					else
					{
						uint num = BitConverter.ToUInt32(array, 8);
						uint num2 = BitConverter.ToUInt32(array, 12);
						if (num != (uint)item.SystemFlags || num2 != (uint)item.GraphicsFlags)
						{
							problems.Add($"{item.Name}: the file list says sizes {item.SystemFlags:x8}/{item.GraphicsFlags:x8} but the file's own header says {num:x8}/{num2:x8}");
						}
						long num3 = (long)RpfResourceFileEntry.GetSizeFromFlags(num) + (long)RpfResourceFileEntry.GetSizeFromFlags(num2);
						long num4 = 0L;
						bool flag = true;
						try
						{
							using DeflateStream deflateStream = new DeflateStream(new MemoryStream(array, 16, array.Length - 16), CompressionMode.Decompress);
							byte[] array2 = new byte[81920];
							int num5;
							while ((num5 = deflateStream.Read(array2, 0, array2.Length)) > 0)
							{
								num4 += num5;
							}
						}
						catch (Exception)
						{
							flag = false;
						}
						if (!flag)
						{
							problems.Add($"{item.Name}: its data is cut short (unpacked {num4:N0} of {num3:N0} bytes before it broke off)");
						}
						else if (num4 != num3)
						{
							problems.Add($"{item.Name}: unpacks to {num4:N0} bytes but its header says {num3:N0}");
						}
					}
				}
				catch (Exception ex2)
				{
					problems.Add(item.Name + ": couldn't be read (" + ex2.Message + ")");
				}
			}
			foreach (RpfFile item2 in a.Children ?? new List<RpfFile>())
			{
				Walk(item2);
			}
		}
	}

	public static object Export(string source, IReadOnlyCollection<string> entries, string folder)
	{
		List<RpfFileEntry> list = (from e in Files(Scan(source))
			where KindOf(e.Name) != "other"
			select e).ToList();
		List<RpfFileEntry> list2 = ((entries.Count == 0) ? list : list.Where((RpfFileEntry e) => entries.Contains(e.Path, StringComparer.OrdinalIgnoreCase)).ToList());
		if (list2.Count == 0)
		{
			throw new ArgumentException("Nothing picked to export.");
		}
		Directory.CreateDirectory(folder);
		string text = Path.Combine(folder, "files");
		Directory.CreateDirectory(text);
		int num = 0;
		List<string> list3 = new List<string>();
		foreach (RpfFileEntry item in list2)
		{
			File.WriteAllBytes(Path.Combine(text, item.Name), Raw(item));
			if (item.NameLower.EndsWith(".ytd"))
			{
				try
				{
					num += TextureDoc.LoadFromArchive(item).ExportAll(Path.Combine(folder, Path.GetFileNameWithoutExtension(item.Name)), dds: false);
				}
				catch (Exception ex)
				{
					list3.Add(item.Name + ": " + ex.Message);
				}
			}
		}
		return new
		{
			ok = true,
			folder = folder,
			files = list2.Count,
			textures = num,
			failed = list3
		};
	}

	public static (string Path, bool Exists) PackArchive(string pack)
	{
		string text = Path.Combine(pack, "mods");
		string text2 = Path.Combine(text, "clouds.rpf");
		if (File.Exists(text2))
		{
			return (Path: text2, Exists: true);
		}
		if (Directory.Exists(text))
		{
			foreach (string item in Directory.GetFiles(text, "*.rpf").OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase))
			{
				try
				{
					if (List(item).Any((Item i) => i.Kind != "other"))
					{
						return (Path: item, Exists: true);
					}
				}
				catch
				{
				}
			}
		}
		return (Path: text2, Exists: false);
	}

	public static object Replace(string source, IReadOnlyCollection<string> entries, string pack, string? gta)
	{
		string text = Path.Combine(pack, "citizen", "common", "data");
		if (!Directory.Exists(text))
		{
			throw new DirectoryNotFoundException("That isn't a pack folder (it has no citizen\\common\\data in it): " + pack);
		}
		string item = PackArchive(pack).Path;
		if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(item), StringComparison.OrdinalIgnoreCase))
		{
			throw new ArgumentException("That's the pack's own archive — pick a different one to take clouds from.");
		}
		List<Item> list = (from i in List(source)
			where i.Kind != "other"
			select i).ToList();
		List<Item> list2 = ((entries.Count == 0) ? list : list.Where((Item i) => entries.Contains(i.Entry, StringComparer.OrdinalIgnoreCase)).ToList());
		if (list2.Count == 0)
		{
			throw new ArgumentException("Nothing picked to use.");
		}
		List<string> list3 = (from i in list2
			where i.Name.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase)
			select Path.GetFileNameWithoutExtension(i.Name)).ToList();
		string text2 = null;
		int hats = 0;
		if (list3.Count > 0)
		{
			text2 = Path.Combine(text, "clouds.xml");
			string xml;
			if (File.Exists(text2))
			{
				xml = File.ReadAllText(text2);
			}
			else
			{
				if (gta == null)
				{
					throw new DirectoryNotFoundException("Couldn't find GTA V on this PC. Pick its folder (the one with GTA5.exe in it) — the pack has no clouds.xml, so it starts from the game's.");
				}
				if (!GameDefaults.LevelFiles(gta).TryGetValue("clouds.xml", out byte[] value))
				{
					throw new InvalidDataException("Couldn't read the game's clouds.xml.");
				}
				xml = Encoding.UTF8.GetString(value).TrimStart('\ufeff');
			}
			string contents = UseModels(xml, list3, out hats);
			if (File.Exists(text2))
			{
				Backups.Keep(text2);
			}
			File.WriteAllText(text2, contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		}
		string backup = null;
		if (File.Exists(item))
		{
			backup = Backups.Keep(item);
			File.Delete(item);
		}
		Take(source, (list2.Count == list.Count) ? new List<string>() : list2.Select((Item i) => i.Entry).ToList(), item);
		return new
		{
			ok = true,
			target = item,
			made = true,
			copied = list2.Count,
			replaced = 0,
			backup = backup,
			xml = text2,
			hats = hats,
			models = list3
		};
	}

	public static object GameLight(string pack, string? gta, string? hold = null, bool night = true, bool? stars = null)
	{
		string text = Path.Combine(pack, "citizen", "common", "data");
		if (!Directory.Exists(text))
		{
			throw new DirectoryNotFoundException("That isn't a pack folder (it has no citizen\\common\\data in it): " + pack);
		}
		if (gta == null)
		{
			throw new DirectoryNotFoundException("Couldn't find GTA V on this PC. Pick its folder (the one with GTA5.exe in it) — the game's cloud lighting is read from it.");
		}
		if (!GameDefaults.LevelFiles(gta).TryGetValue("cloudkeyframes.xml", out byte[] value) || value.Length == 0)
		{
			throw new InvalidDataException("Couldn't read the game's cloud lighting (cloudkeyframes.xml) from that GTA V install.");
		}
		string text2 = Path.Combine(text, "cloudkeyframes.xml");
		string backup = (File.Exists(text2) ? Backups.Keep(text2) : null);
		string[] array = (Directory.Exists(Path.Combine(text, "timecycle")) ? Directory.GetFiles(Path.Combine(text, "timecycle"), "w_*.xml") : Array.Empty<string>());
		string path = Path.Combine(text, "levels", "gta5", "weather.xml");
		if (File.Exists(path))
		{
			Match match = Regex.Match(File.ReadAllText(path), "<WeatherTypes>.*?<TimeCycleFilename>\\s*([^<]*?)\\s*</TimeCycleFilename>", RegexOptions.Singleline);
			if (match != null && match.Success)
			{
				string name = match.Groups[1].Value.Replace('\\', '/').Split('/').Last();
				string used = (Directory.Exists(Path.Combine(text, "timecycle")) ? Directory.GetFiles(Path.Combine(text, "timecycle"), "*.xml").FirstOrDefault((string f) => Path.GetFileName(f).Equals(name, StringComparison.OrdinalIgnoreCase)) : null);
				if (used != null)
				{
					List<string> list = new List<string>();
					list.Add(used);
					list.AddRange(array.Where((string c) => !string.Equals(c, used, StringComparison.OrdinalIgnoreCase)));
					array = list.ToArray();
				}
			}
		}
		bool flag = ((hold == "day" || hold == "night") ? true : false);
		string text3;
		if (flag)
		{
			text3 = hold;
		}
		else
		{
			text3 = ((array.Length != 0) ? PackMode.Current(array[0]) : "cycle");
		}
		string text4 = Encoding.UTF8.GetString(value).TrimStart('\ufeff');
		if (text3 == "night")
		{
			text4 = NightStrength(text4);
		}
		else if (night && text3 != "day")
		{
			text4 = NightLift(text4);
		}
		File.WriteAllText(text2, text4, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		flag = array.Length != 0;
		if (flag)
		{
			bool flag2 = ((text3 == "day" || text3 == "night") ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			CloudLock.Lock(array[0], (text3 == "day") ? 12 : 0, gta);
		}
		int starFiles = (stars.HasValue ? Stars(text, stars.Value) : 0);
		return new
		{
			ok = true,
			file = text2,
			backup = backup,
			type = text3,
			nightLift = (night && text3 != "day" && text3 != "night"),
			stars = stars,
			starFiles = starFiles
		};
	}

	private static string NightLift(string xml)
	{
		CultureInfo inv = CultureInfo.InvariantCulture;
		Dictionary<int, double> weight = new Dictionary<int, double>
		{
			[0] = 1.0,
			[24] = 1.0,
			[22] = 0.85,
			[21] = 0.65,
			[20] = 0.35,
			[4] = 0.6,
			[5] = 0.25
		};
		Dictionary<string, (int, double)[]> dictionary = new Dictionary<string, (int, double)[]>();
		dictionary["CloudDensityShift_Scale_ScatteringConst_Scale"] = new (int, double)[2]
		{
			(1, 0.75),
			(2, 0.75)
		};
		dictionary["CloudPiercingLightPower_Strength_NormalStrength_Thickness"] = new (int, double)[1] { (2, 0.65) };
		dictionary["CloudScaleDiffuseFillAmbient_WrapAmount"] = new (int, double)[3]
		{
			(0, 0.12),
			(1, 0.12),
			(2, 0.12)
		};
		foreach (KeyValuePair<string, (int, double)[]> item3 in dictionary)
		{
			string text2;
			(int Index, double Share)[] parts;
			(text2, parts) = item3;
			xml = Regex.Replace(xml, "(<" + text2 + ">\\s*<keyData>.*?<keyEntryData[^>]*>)(.*?)(</keyEntryData>)", (Match m) =>
			{
				string[] array2 = m.Groups[2].Value.Split('\n');
				double[] noon = null;
				double num = double.MaxValue;
				string[] array3 = array2;
				for (int i = 0; i < array3.Length; i++)
				{
					string[] array4 = array3[i].Split(new char[3] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
					if (array4.Length >= 5 && double.TryParse(array4[0], NumberStyles.Float, inv, out var result) && Math.Abs(result - 12.0) < num)
					{
						num = Math.Abs(result - 12.0);
						noon = (from v in array4.Skip(1).Take(4)
							select double.Parse(v, inv)).ToArray();
					}
				}
				if (noon == null)
				{
					return m.Value;
				}
				IEnumerable<string> values = array2.Select((string line) =>
				{
					string[] array5 = line.Split(new char[3] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
					if (array5.Length < 5 || !double.TryParse(array5[0], NumberStyles.Float, inv, out var result2))
					{
						return line;
					}
					if (!weight.TryGetValue((int)Math.Round(result2), out var value))
					{
						return line;
					}
					double[] array6 = (from x in array5.Skip(1).Take(4)
						select double.Parse(x, inv)).ToArray();
					(int, double)[] array7 = parts;
					for (int num2 = 0; num2 < array7.Length; num2++)
					{
						(int, double) tuple = array7[num2];
						int item = tuple.Item1;
						double item2 = tuple.Item2;
						double num3 = noon[item] * item2;
						if (num3 > array6[item])
						{
							array6[item] += value * (num3 - array6[item]);
						}
					}
					string text3 = line.Substring(0, line.Length - line.TrimStart().Length);
					return text3 + array5[0] + "\t" + string.Join("\t", array6.Select((double x) => x.ToString("0.000000", inv))) + "\t" + (line.EndsWith('\r') ? "\r" : "");
				});
				return m.Groups[1].Value + string.Join("\n", values) + m.Groups[3].Value;
			}, RegexOptions.Singleline);
		}
		return xml;
	}

	public static int Stars(string data, bool soft)
	{
		string path = Path.Combine(data, "timecycle");
		if (!Directory.Exists(path))
		{
			return 0;
		}
		string text = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(data).ToLowerInvariant()))).Substring(0, 16);
		string path2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HolyGP", "stars", text + ".json");
		Regex regex = new Regex("<sky_stars_iten>([^<]*)</sky_stars_iten>");
		Dictionary<string, List<string>> dictionary = (File.Exists(path2) ? (JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(path2)) ?? new Dictionary<string, List<string>>()) : new Dictionary<string, List<string>>());
		if (!soft && dictionary.Count == 0)
		{
			return 0;
		}
		CultureInfo inv = CultureInfo.InvariantCulture;
		int num = 0;
		string[] files = Directory.GetFiles(path, "w_*.xml");
		foreach (string text2 in files)
		{
			string key = Path.GetFileName(text2).ToLowerInvariant();
			string text3 = File.ReadAllText(text2);
			List<string> list = (from m in regex.Matches(text3)
				select m.Groups[1].Value).ToList();
			if (list.Count == 0)
			{
				continue;
			}
			if (!dictionary.ContainsKey(key))
			{
				if (!soft)
				{
					continue;
				}
				dictionary[key] = list;
			}
			List<string> was = dictionary[key];
			int i2 = 0;
			string text4 = regex.Replace(text3, (Match m) =>
			{
				string text5 = ((i2 < was.Count) ? was[i2] : m.Groups[1].Value);
				i2++;
				string text6 = (soft ? string.Concat(from v in text5.Split(new char[4] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
					select " " + (double.Parse(v, inv) * 0.35).ToString("0.0000", inv)) : text5);
				return "<sky_stars_iten>" + text6 + "</sky_stars_iten>";
			});
			if (!(text4 == text3))
			{
				Backups.Keep(text2);
				File.WriteAllText(text2, text4, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				num++;
			}
		}
		if (soft)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path2));
			File.WriteAllText(path2, JsonSerializer.Serialize(dictionary));
		}
		else if (File.Exists(path2))
		{
			File.Delete(path2);
		}
		return num;
	}

	private static string NightStrength(string xml)
	{
		CultureInfo inv = CultureInfo.InvariantCulture;
		Dictionary<string, double[]> dictionary = new Dictionary<string, double[]>();
		dictionary["CloudDensityShift_Scale_ScatteringConst_Scale"] = new double[4] { 1.0, 1.0, 1.0, 1.0 };
		dictionary["CloudPiercingLightPower_Strength_NormalStrength_Thickness"] = new double[4] { 1.0, 0.1, 1.0, 1.0 };
		dictionary["CloudScaleDiffuseFillAmbient_WrapAmount"] = new double[4] { 0.6, 0.6, 0.6, 1.0 };
		dictionary["CloudScaleFillColors"] = new double[4] { 0.6, 0.6, 0.6, 0.6 };
		foreach (KeyValuePair<string, double[]> item in dictionary)
		{
			var (text2, scale) = item;
			xml = Regex.Replace(xml, "(<" + text2 + ">\\s*<keyData>.*?<keyEntryData[^>]*>)(.*?)(</keyEntryData>)", (Match m) =>
			{
				string[] array2 = m.Groups[2].Value.Split('\n');
				double[] array3 = null;
				double num = double.MaxValue;
				string[] array4 = array2;
				for (int i = 0; i < array4.Length; i++)
				{
					string[] array5 = array4[i].Split(new char[3] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
					if (array5.Length >= 5 && double.TryParse(array5[0], NumberStyles.Float, inv, out var result) && Math.Abs(result - 12.0) < num)
					{
						num = Math.Abs(result - 12.0);
						array3 = (from v in array5.Skip(1).Take(4)
							select double.Parse(v, inv)).ToArray();
					}
				}
				if (array3 == null)
				{
					return m.Value;
				}
				string vals = string.Join("\t", array3.Select((double v, int num2) => (v * scale[num2]).ToString("0.000000", inv)));
				IEnumerable<string> values = array2.Select((string line) =>
				{
					string[] array6 = line.Split(new char[3] { ' ', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries);
					if (array6.Length < 5)
					{
						return line;
					}
					string text3 = line.Substring(0, line.Length - line.TrimStart().Length);
					return text3 + array6[0] + "\t" + vals + "\t" + (line.EndsWith('\r') ? "\r" : "");
				});
				return m.Groups[1].Value + string.Join("\n", values) + m.Groups[3].Value;
			}, RegexOptions.Singleline);
		}
		return xml;
	}

	public static object UseGameClouds(string pack, string gta, IReadOnlyList<string>? models)
	{
		string text = Path.Combine(pack, "citizen", "common", "data");
		if (!Directory.Exists(text))
		{
			throw new DirectoryNotFoundException("That isn't a pack folder (it has no citizen\\common\\data in it): " + pack);
		}
		string text2 = Path.Combine(text, "clouds.xml");
		string text3 = Encoding.UTF8.GetString(GameDefaults.LevelFiles(gta)["clouds.xml"]).TrimStart('\ufeff');
		if (File.Exists(text2))
		{
			Backups.Keep(text2);
		}
		int hats = 0;
		string contents = ((models != null && models.Count > 0) ? UseModels(text3, models, out hats) : text3);
		File.WriteAllText(text2, contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		return new
		{
			ok = true,
			file = text2,
			hats = hats,
			models = models
		};
	}

	public static string UseModels(string xml, IReadOnlyList<string> models, out int hats)
	{
		int n = 0;
		string result = Regex.Replace(xml, "(<mName>)([^<]*)(</mName>\\s*<mLayers>)(.*?)(</mLayers>)", (Match m) =>
		{
			string name = m.Groups[2].Value.ToLowerInvariant().Replace(" ", "");
			List<string> order = (from x in models
				orderby name.StartsWith(Key(x)) || Key(x).StartsWith(name) descending, x.Contains("fog", StringComparison.OrdinalIgnoreCase)
				select x).ToList();
			int layer = 0;
			string text = Regex.Replace(m.Groups[4].Value, "<Item>.*?</Item>", (Match item) =>
			{
				bool used = layer < order.Count;
				string text2 = Regex.Replace(item.Value, "(<mFilename>)[^<]*(</mFilename>)", (Match f) => f.Groups[1].Value + (used ? order[layer] : "-") + f.Groups[2].Value);
				layer++;
				if (!used)
				{
					return text2;
				}
				text2 = Regex.Replace(text2, "(<mHeightTigger\\s+value=\")[^\"]*(\")", "${1}0.000000${2}");
				text2 = Regex.Replace(text2, "(<mHeightFadeRange\\s+value=\")[^\"]*(\")", "${1}0.000000${2}");
				return Regex.Replace(text2, "(<mCostFactor\\s+value=\")0\\.0+(\")", "${1}0.100000${2}");
			}, RegexOptions.Singleline);
			if (layer > 0)
			{
				n++;
			}
			return m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + text + m.Groups[5].Value;
		}, RegexOptions.Singleline);
		hats = n;
		return result;
		static string Key(string model)
		{
			return Regex.Replace(model.ToLowerInvariant(), "^cloudhat_|_[a-z]$", "");
		}
	}

	public static string LibraryDir(string? account = null)
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Holy GP Tool", "Cloud archives");
		string text2 = ((account == null) ? "" : new string(account.Where(char.IsLetterOrDigit).ToArray()));
		if (text2.Length > 0)
		{
			text = Path.Combine(text, text2);
		}
		Directory.CreateDirectory(text);
		return text;
	}

	private static string Summary(IEnumerable<Item> items, string join = ", ")
	{
		List<string> list = (from n in (from i in items
				where i.Kind == "hat"
				select Regex.Match(i.Name.ToLowerInvariant(), "^cloud(?:hat)?_?([a-z0-9]+)").Groups[1].Value into n
				where n.Length > 0
				select n).Distinct()
			orderby n
			select n).ToList();
		if (list.Count <= 0)
		{
			return "clouds";
		}
		return string.Join(join, list);
	}

	public static string AddToLibrary(string path, string? account = null)
	{
		string text = LibraryDir(account);
		string fullPath = Path.GetFullPath(path);
		if (fullPath.StartsWith(text + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
		{
			return fullPath;
		}
		List<Item> list = List(fullPath);
		if (!list.Any((Item i) => i.Kind != "other"))
		{
			throw new InvalidDataException("There are no cloud files in that archive.");
		}
		long length = new FileInfo(fullPath).Length;
		byte[] array = null;
		string[] files = Directory.GetFiles(text, "*.rpf");
		foreach (string text2 in files)
		{
			if (new FileInfo(text2).Length == length && ((ReadOnlySpan<byte>)Hash(text2).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)(array ?? (array = Hash(fullPath)))))
			{
				return text2;
			}
		}
		string text3 = Path.GetFileNameWithoutExtension(fullPath) + " - " + Summary(list, " ") + (list.Any((Item i) => i.Kind == "sky") ? " sky" : "");
		string text4 = Path.Combine(text, text3 + ".rpf");
		int num2 = 2;
		while (File.Exists(text4))
		{
			text4 = Path.Combine(text, $"{text3} ({num2}).rpf");
			num2++;
		}
		File.Copy(fullPath, text4);
		return text4;
		static byte[] Hash(string f)
		{
			using FileStream source = File.OpenRead(f);
			return SHA256.HashData(source);
		}
	}

	public static void Forget(string path, string? account)
	{
		string text = LibraryDir(account);
		string fullPath = Path.GetFullPath(path);
		if (!fullPath.StartsWith(text + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !fullPath.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException("That isn't one of your saved clouds.");
		}
		if (File.Exists(fullPath))
		{
			FileSystem.DeleteFile(fullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
		}
		string text2 = Path.Combine(text, Path.GetFileNameWithoutExtension(fullPath) + " dds");
		if (Directory.Exists(text2))
		{
			FileSystem.DeleteDirectory(text2, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
		}
	}

	public static List<object> Library(string? account = null)
	{
		List<object> list = new List<object>();
		string text = LibraryDir(account);
		if (account != null)
		{
			string[] files = Directory.GetFiles(LibraryDir(), "*.rpf");
			foreach (string text2 in files)
			{
				string text3 = Path.Combine(text, Path.GetFileName(text2));
				try
				{
					if (!File.Exists(text3))
					{
						File.Move(text2, text3);
					}
				}
				catch
				{
				}
			}
		}
		foreach (string item in Directory.GetFiles(text, "*.rpf").OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase))
		{
			try
			{
				List<Item> list2 = List(item);
				list.Add(new
				{
					path = item,
					name = Path.GetFileNameWithoutExtension(item),
					clouds = Summary(list2) + (list2.Any((Item item) => item.Kind == "sky") ? " + sky" : ""),
					count = Enumerable.Count(list2, (Item item) => item.Kind != "other")
				});
			}
			catch
			{
			}
		}
		return list;
	}

	public static string Compare(string a, string b)
	{
		List<RpfFileEntry> source = (from e in Files(Scan(a))
			where KindOf(e.Name) != "other"
			select e).ToList();
		Dictionary<string, RpfFileEntry> fb = (from e in Files(Scan(b))
			where KindOf(e.Name) != "other"
			select e).ToDictionary((RpfFileEntry e) => e.Name, StringComparer.OrdinalIgnoreCase);
		int num = 0;
		int num2 = 0;
		foreach (RpfFileEntry item in source.Where((RpfFileEntry e) => fb.ContainsKey(e.Name)))
		{
			if (((ReadOnlySpan<byte>)item.File.ExtractFile(item).AsSpan()).SequenceEqual((ReadOnlySpan<byte>)fb[item.Name].File.ExtractFile(fb[item.Name])))
			{
				num++;
			}
			else
			{
				num2++;
			}
		}
		return $"same data: {num}, different: {num2}";
	}

	private static RpfDirectoryEntry? Mirror(RpfFile rpf, string display)
	{
		RpfDirectoryEntry dir = rpf.Root;
		string[] subArray = display.Split('\\', StringSplitOptions.RemoveEmptyEntries)[..^1];
		foreach (string part in subArray)
		{
			RpfDirectoryEntry rpfDirectoryEntry = dir.Directories.FirstOrDefault((RpfDirectoryEntry d) => d.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
			if (rpfDirectoryEntry == null)
			{
				RpfFile rpfFile = (dir.File.Children ?? new List<RpfFile>()).FirstOrDefault((RpfFile c) => c.Name.Equals(part, StringComparison.OrdinalIgnoreCase) && c.ParentFileEntry?.Parent == dir);
				if (rpfFile == null)
				{
					return null;
				}
				rpfDirectoryEntry = rpfFile.Root;
			}
			dir = rpfDirectoryEntry;
		}
		return dir;
	}
}
