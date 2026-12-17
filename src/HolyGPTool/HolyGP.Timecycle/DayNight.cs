using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using HolyGP.Clouds;

namespace HolyGP.Timecycle;

internal static class DayNight
{
	private const int Noon = 5;

	public static bool LooksAllDay(TimecycleDoc d)
	{
		int num = 0;
		int num2 = 0;
		foreach (TimecycleDoc.Cycle cycle in d.Cycles)
		{
			foreach (TimecycleDoc.Region region in cycle.Regions)
			{
				string[] array = new string[4] { "sky_zenith_col_b", "light_dir_mult", "light_natural_amb_down_mult", "sky_azimuth_east_col_r" };
				foreach (string key in array)
				{
					if (region.ByName.TryGetValue(key, out TimecycleDoc.Variable v))
					{
						num2++;
						if (v.Values.All((double x) => Math.Abs(x - v.Values[0]) < 1E-09))
						{
							num++;
						}
					}
				}
			}
		}
		if (num2 > 0)
		{
			return num * 2 >= num2;
		}
		return false;
	}

	public static object Make(string timecycle, string? gta, double strength = 1.0, bool night = false)
	{
		if (gta == null)
		{
			gta = GameDefaults.FindGta() ?? throw new DirectoryNotFoundException("Couldn't find GTA V on this PC. Pick its folder (the one with GTA5.exe in it).");
		}
		strength = Math.Clamp(strength, 0.0, 1.0);
		Dictionary<string, TimecycleDoc.Cycle> dictionary = GameCycles(gta);
		List<string> list = new string[1] { Path.GetFullPath(timecycle) }.Concat(TimeLock.PackFiles(timecycle).Select(Path.GetFullPath)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		int num = 0;
		int settings = 0;
		foreach (string item in list)
		{
			TimecycleDoc timecycleDoc = TimecycleDoc.Load(item);
			if (timecycleDoc.Keyframes != 13)
			{
				continue;
			}
			int num2 = settings;
			foreach (TimecycleDoc.Cycle cycle in timecycleDoc.Cycles)
			{
				TimecycleDoc.Cycle g = dictionary.GetValueOrDefault(cycle.Name) ?? dictionary.GetValueOrDefault("EXTRASUNNY");
				if (g == null)
				{
					continue;
				}
				timecycleDoc.ApplyPerRegion(cycle.Name, "*", (TimecycleDoc.Region r) =>
				{
					TimecycleDoc.Region region = g.Regions.FirstOrDefault((TimecycleDoc.Region x) => x.Name.Equals(r.Name, StringComparison.OrdinalIgnoreCase)) ?? g.Regions[0];
					Dictionary<string, double[]> dictionary2 = new Dictionary<string, double[]>();
					foreach (TimecycleDoc.Variable v in r.Variables)
					{
						int num3 = v.Values.Length;
						bool flag = ((num3 == 1 || num3 == 13) ? true : false);
						if (flag && !v.Values.Any((double x) => Math.Abs(x - v.Values[0]) > 1E-09))
						{
							TimecycleDoc.Variable value;
							if (v.Name.Equals("light_direction_override", StringComparison.OrdinalIgnoreCase))
							{
								if (v.Values[0] != 0.0)
								{
									dictionary2[v.Name] = new double[13];
								}
							}
							else if (region.ByName.TryGetValue(v.Name, out value) && value.Values.Length == 13)
							{
								double[] array = Curve(v.Values[0], value.Values, strength, (!night) ? 5 : 0);
								if (array.Any((double x) => Math.Abs(x - v.Values[0]) > 1E-06))
								{
									dictionary2[v.Name] = array;
								}
							}
						}
					}
					settings += dictionary2.Count;
					return dictionary2;
				});
			}
			if (timecycleDoc.Dirty)
			{
				Backups.Keep(item);
				timecycleDoc.Save();
				num++;
			}
			else
			{
				settings = num2;
			}
		}
		string timeXml = FixTimeXml(timecycle, gta);
		TimeLock.MoonDim(list[0], hold: false, gta);
		CloudHold.Set(list[0], hold: false, gta);
		return new
		{
			ok = true,
			files = num,
			settings = settings,
			timeXml = timeXml
		};
	}

	private static double[] Curve(double pack, double[] g, double strength, int at)
	{
		double num = g[at];
		bool flag = g.All((double x) => x >= 0.0) && num > 0.0001 && pack >= 0.0;
		double[] array = new double[13];
		for (int num2 = 0; num2 < 13; num2++)
		{
			double num3 = (flag ? (pack * Math.Min(g[num2] / num, 8.0)) : (pack + (g[num2] - num)));
			array[num2] = Math.Round(pack + (num3 - pack) * strength, 6);
		}
		return array;
	}

	private static Dictionary<string, TimecycleDoc.Cycle> GameCycles(string gta)
	{
		Dictionary<string, TimecycleDoc.Cycle> dictionary = new Dictionary<string, TimecycleDoc.Cycle>(StringComparer.OrdinalIgnoreCase);
		string text = Path.Combine(Path.GetTempPath(), "holygp-daynight");
		Directory.CreateDirectory(text);
		foreach (var (path, bytes) in GameDefaults.WeatherFiles(gta))
		{
			string path2 = Path.Combine(text, path);
			File.WriteAllBytes(path2, bytes);
			try
			{
				foreach (TimecycleDoc.Cycle cycle in TimecycleDoc.Load(path2).Cycles)
				{
					dictionary.TryAdd(cycle.Name, cycle);
				}
			}
			catch
			{
			}
		}
		return dictionary;
	}

	private static string? FixTimeXml(string timecycle, string gta)
	{
		string text = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(timecycle))), "levels", "gta5", "time.xml");
		if (!File.Exists(text))
		{
			return null;
		}
		int count = Regex.Matches(File.ReadAllText(text), "<sample\\b", RegexOptions.IgnoreCase).Count;
		if (count >= 13)
		{
			return null;
		}
		if (!GameDefaults.LevelFiles(gta).TryGetValue("time.xml", out byte[] value))
		{
			return null;
		}
		Backups.Keep(text);
		File.WriteAllBytes(text, value);
		return $"time.xml had {count} time{((count == 1) ? "" : "s")} of day; the game's own (13) put back";
	}
}
