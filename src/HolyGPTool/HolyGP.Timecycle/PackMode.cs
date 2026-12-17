using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HolyGP.Clouds;

namespace HolyGP.Timecycle;

internal static class PackMode
{
	private const double DayHour = 12.0;

	private const double NightHour = 0.0;

	private static List<string> Files(string timecycle)
	{
		return new string[1] { Path.GetFullPath(timecycle) }.Concat(TimeLock.PackFiles(timecycle).Select(Path.GetFullPath)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase)
			.ToList();
	}

	private static string CloudFile(string timecycle)
	{
		return Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(timecycle))), "cloudkeyframes.xml");
	}

	private static string Store(string timecycle)
	{
		string s = Path.GetDirectoryName(Path.GetFullPath(timecycle)).ToLowerInvariant();
		string path = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(s))).Substring(0, 16);
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HolyGP", "packtypes", path);
	}

	private static string Master(string timecycle)
	{
		return Path.Combine(Store(timecycle), "day-and-night");
	}

	private static string StateFile(string timecycle)
	{
		return Path.Combine(Store(timecycle), "type.txt");
	}

	private static bool IsFlat(string file)
	{
		return TimecycleDoc.Load(file).Cycles.All((TimecycleDoc.Cycle c) => c.Regions.All((TimecycleDoc.Region r) => r.Variables.All((TimecycleDoc.Variable v) => v.Values.All((double x) => x == v.Values[0]))));
	}

	private static bool HasMaster(string timecycle)
	{
		if (Directory.Exists(Master(timecycle)))
		{
			return Directory.EnumerateFiles(Master(timecycle), "*.xml").Any();
		}
		return false;
	}

	public static string Current(string timecycle)
	{
		bool flag = IsFlat(timecycle);
		string text = (File.Exists(StateFile(timecycle)) ? File.ReadAllText(StateFile(timecycle)).Trim() : "");
		if (!flag)
		{
			return "cycle";
		}
		if ((!(text == "day") && !(text == "night")) || 1 == 0)
		{
			return "locked";
		}
		return text;
	}

	public static object Info(string timecycle)
	{
		return new
		{
			ok = true,
			type = Current(timecycle),
			saved = HasMaster(timecycle),
			files = Files(timecycle).Count,
			allDay = DayNight.LooksAllDay(TimecycleDoc.Load(timecycle))
		};
	}

	public static object Set(string timecycle, string type, bool sun, string? gta, bool? still = null)
	{
		bool flag;
		switch (type)
		{
		case "cycle":
		case "day":
		case "night":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			throw new ArgumentException("Unknown pack type: " + type);
		}
		List<string> list = Files(timecycle);
		string cloud = CloudFile(timecycle);
		string master = Master(timecycle);
		string text = Current(timecycle);
		if (type == "cycle" && text == "cycle")
		{
			return new
			{
				ok = true,
				type = type,
				changed = 0,
				files = list.Count,
				note = "This pack is already day and night."
			};
		}
		if (type != "cycle" && (text == type || text == "locked"))
		{
			double hour = ((type == "day") ? 12.0 : 0.0);
			foreach (string item in list)
			{
				TimecycleDoc timecycleDoc = TimecycleDoc.Load(item);
				if (sun)
				{
					TimeLock.LockSun(timecycleDoc, hour);
				}
				else
				{
					TimeLock.FreeSun(timecycleDoc);
				}
				if (timecycleDoc.Dirty)
				{
					timecycleDoc.Save();
				}
			}
			if (still.HasValue)
			{
				CloudHold.Set(list[0], still.Value, gta);
			}
			Directory.CreateDirectory(Store(timecycle));
			File.WriteAllText(StateFile(timecycle), type);
			return new
			{
				ok = true,
				type = type,
				changed = 0,
				files = list.Count,
				note = "This pack is already locked to one look, so it's kept as it is — nothing in its sky was changed. It's marked as " + ((type == "day") ? "all day" : "all night") + " now."
			};
		}
		if (text != "cycle" && HasMaster(timecycle) && !FingerprintFits(list, timecycle))
		{
			throw new InvalidOperationException("This pack has changed since its day-and-night version was saved (it may be a different pack in the same folder), so that version wasn't put back - it would undo this pack's own look, which is kept as it is. To give this pack a day and night, use \"Give it a day and night\" instead.");
		}
		if (text == "cycle" && type != "cycle")
		{
			SaveMaster(list, cloud, master);
		}
		if (!HasMaster(timecycle))
		{
			string text2 = ((type == "cycle") ? "the full day" : ((type == "day") ? "the day look" : "the night look"));
			throw new InvalidOperationException("This pack is already locked to one look, and there's no day-and-night version of it saved to take " + text2 + " from. It was locked before this was added (or on another PC). Open the pack as it was before locking, then pick the type here.");
		}
		int changed = RestoreMaster(master, list, cloud);
		if (type != "cycle")
		{
			double hour2 = ((type == "day") ? 12.0 : 0.0);
			foreach (string item2 in list)
			{
				TimecycleDoc timecycleDoc2 = TimecycleDoc.Load(item2);
				TimeLock.Apply(timecycleDoc2, hour2);
				if (sun)
				{
					TimeLock.LockSun(timecycleDoc2, hour2);
				}
				else
				{
					TimeLock.FreeSun(timecycleDoc2);
				}
				if (timecycleDoc2.Dirty)
				{
					timecycleDoc2.Save();
				}
			}
			CloudLock.Lock(list[0], hour2, gta);
			TimeLock.MoonDim(list[0], sun, gta);
			if (still.HasValue)
			{
				CloudHold.Set(list[0], still.Value, gta);
			}
		}
		else
		{
			TimeLock.MoonDim(list[0], hold: false, gta);
			CloudHold.Set(list[0], hold: false, gta);
		}
		Directory.CreateDirectory(Store(timecycle));
		File.WriteAllText(StateFile(timecycle), type);
		if (type != "cycle")
		{
			Fingerprint(list, timecycle);
		}
		return new
		{
			ok = true,
			type = type,
			changed = changed,
			files = list.Count,
			note = (string)null
		};
	}

	private static string FingerprintFile(string timecycle)
	{
		return Path.Combine(Store(timecycle), "locked.json");
	}

	private static Dictionary<string, string> Hashes(List<string> files)
	{
		return files.ToDictionary((string f) => Path.GetFileName(f).ToLowerInvariant(), (string f) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));
	}

	private static void Fingerprint(List<string> files, string timecycle)
	{
		Directory.CreateDirectory(Store(timecycle));
		File.WriteAllText(FingerprintFile(timecycle), JsonSerializer.Serialize(Hashes(files)));
	}

	private static bool FingerprintFits(List<string> files, string timecycle)
	{
		string path = FingerprintFile(timecycle);
		if (!File.Exists(path))
		{
			return true;
		}
		Dictionary<string, string> dictionary = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new Dictionary<string, string>();
		Dictionary<string, string> now = Hashes(files);
		if (dictionary.Count == now.Count)
		{
			return dictionary.All((KeyValuePair<string, string> kv) => now.TryGetValue(kv.Key, out string value) && value == kv.Value);
		}
		return false;
	}

	private static void SaveMaster(List<string> files, string cloud, string master)
	{
		if (Directory.Exists(master))
		{
			Directory.Delete(master, recursive: true);
		}
		Directory.CreateDirectory(master);
		foreach (string file in files)
		{
			File.Copy(file, Path.Combine(master, Path.GetFileName(file)), overwrite: true);
		}
		if (File.Exists(cloud))
		{
			File.Copy(cloud, Path.Combine(master, "cloudkeyframes.keep"), overwrite: true);
		}
		File.WriteAllText(Path.Combine(master, "saved.json"), JsonSerializer.Serialize(new
		{
			saved = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
			from = Path.GetDirectoryName(files[0])
		}));
	}

	private static int RestoreMaster(string master, List<string> files, string cloud)
	{
		int num = 0;
		foreach (string file in files)
		{
			string text = Path.Combine(master, Path.GetFileName(file));
			if (File.Exists(text))
			{
				Backups.Keep(file);
				File.Copy(text, file, overwrite: true);
				num++;
			}
		}
		string text2 = Path.Combine(master, "cloudkeyframes.keep");
		if (File.Exists(text2))
		{
			if (File.Exists(cloud))
			{
				Backups.Keep(cloud);
			}
			File.Copy(text2, cloud, overwrite: true);
		}
		else if (File.Exists(cloud))
		{
			Backups.Keep(cloud);
			File.Delete(cloud);
		}
		return num;
	}
}
