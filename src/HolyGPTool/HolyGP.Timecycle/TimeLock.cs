using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HolyGP.Timecycle;

internal static class TimeLock
{
	private static readonly double[] Hours13 = new double[13]
	{
		0.0, 5.0, 6.0, 7.0, 9.0, 12.0, 16.0, 17.0, 18.0, 19.0,
		20.0, 21.0, 22.0
	};

	public static double[] Hours(int n)
	{
		if (n != 13)
		{
			return (from i in Enumerable.Range(0, n)
				select (double)i * 24.0 / (double)n).ToArray();
		}
		return Hours13;
	}

	public static double At(double[] values, double[] hours, double hour)
	{
		int num = Math.Min(values.Length, hours.Length);
		switch (num)
		{
		case 0:
			return 0.0;
		case 1:
			return values[0];
		default:
		{
			hour = (hour % 24.0 + 24.0) % 24.0;
			for (int i = 0; i < num; i++)
			{
				double num2 = hours[i];
				double num3 = ((i + 1 < num) ? hours[i + 1] : (hours[0] + 24.0));
				double num4 = ((hour < hours[0]) ? (hour + 24.0) : hour);
				if (num4 >= num2 && num4 <= num3)
				{
					double num5 = ((num3 > num2) ? ((num4 - num2) / (num3 - num2)) : 0.0);
					double num6 = values[i];
					double num7 = values[(i + 1) % num];
					return num6 + (num7 - num6) * num5;
				}
			}
			return values[0];
		}
		}
	}

	public static int Apply(TimecycleDoc d, double hour)
	{
		double[] hours = Hours(d.Keyframes);
		int num = 0;
		foreach (TimecycleDoc.Cycle cycle in d.Cycles)
		{
			num += d.ApplyPerRegion(cycle.Name, "*", (TimecycleDoc.Region r) => r.Variables.ToDictionary((TimecycleDoc.Variable v) => v.Name, (TimecycleDoc.Variable v) => Enumerable.Repeat(At(v.Values, hours, hour), d.Keyframes).ToArray()));
		}
		return num;
	}

	public static (double X, double Y, double Z) SunAt(double hour)
	{
		hour = (hour % 24.0 + 24.0) % 24.0;
		if (hour < 6.0 || hour > 18.0)
		{
			hour = (hour + 12.0) % 24.0;
		}
		double num = (hour - 6.0) / 12.0 * Math.PI;
		double num2 = Math.PI * 8.0 / 45.0;
		double num3 = Math.Max(Math.Sin(num), 0.12);
		double num4 = Math.Cos(num);
		double num5 = (0.0 - num3) * Math.Sin(num2);
		double num6 = num3 * Math.Cos(num2);
		double num7 = Math.Sqrt(num4 * num4 + num5 * num5 + num6 * num6);
		return (X: num4 / num7, Y: num5 / num7, Z: num6 / num7);
	}

	public static int LockSun(TimecycleDoc d, double hour)
	{
		(double X, double Y, double Z) tuple = SunAt(hour);
		double item = tuple.X;
		double item2 = tuple.Y;
		double item3 = tuple.Z;
		Dictionary<string, double> set = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
		{
			["light_direction_override"] = 1.0,
			["light_direction_override_overrides_sun"] = 1.0,
			["sun_direction_x"] = item,
			["sun_direction_y"] = item2,
			["sun_direction_z"] = item3,
			["moon_direction_x"] = item,
			["moon_direction_y"] = item2,
			["moon_direction_z"] = item3
		};
		int num = 0;
		foreach (TimecycleDoc.Cycle cycle in d.Cycles)
		{
			num += d.ApplyPerRegion(cycle.Name, "*", (TimecycleDoc.Region r) => r.Variables.Where((TimecycleDoc.Variable v) => set.ContainsKey(v.Name)).ToDictionary((TimecycleDoc.Variable v) => v.Name, (TimecycleDoc.Variable v) => Enumerable.Repeat(set[v.Name], d.Keyframes).ToArray()));
		}
		return num;
	}

	public static object MoonDim(string timecycle, bool hold, string? gta)
	{
		string path = Path.GetDirectoryName(Path.GetFullPath(timecycle)) ?? "";
		if (!Path.GetFileName(path).Equals("timecycle", StringComparison.OrdinalIgnoreCase))
		{
			return new
			{
				ok = true,
				done = false,
				why = "The timecycle isn't inside a pack, so there's no visualsettings.dat to change."
			};
		}
		string text = Path.Combine(Path.GetDirectoryName(path), "visualsettings.dat");
		Regex regex = new Regex("^(\\s*" + Regex.Escape("misc.MoonDimMult") + "[ \\t]+)(\\S+)", RegexOptions.Multiline);
		bool flag = File.Exists(text);
		string text2;
		if (flag)
		{
			text2 = File.ReadAllText(text);
		}
		else
		{
			if (!hold)
			{
				return new
				{
					ok = true,
					done = false,
					why = (string)null
				};
			}
			if (gta == null)
			{
				return new
				{
					ok = true,
					done = false,
					why = "The pack has no visualsettings.dat and GTA V wasn't found to start one from."
				};
			}
			if (!GameDefaults.LevelFiles(gta).TryGetValue("visualsettings.dat", out byte[] value))
			{
				return new
				{
					ok = true,
					done = false,
					why = "Couldn't read the game's visualsettings.dat from that GTA V install."
				};
			}
			text2 = Encoding.UTF8.GetString(value).TrimStart('\ufeff');
		}
		string text3 = "1.0";
		if (!hold)
		{
			text3 = "0.3";
			string path2 = Backups.PathFor(text);
			if (File.Exists(path2))
			{
				Match match = regex.Match(File.ReadAllText(path2));
				if (match != null && match.Success)
				{
					text3 = match.Groups[2].Value;
				}
			}
		}
		string text4 = (regex.Match(text2).Success ? regex.Replace(text2, "${1}" + text3, 1) : (text2.TrimEnd(new char[2] { '\r', '\n' }) + Environment.NewLine + "misc.MoonDimMult\t\t\t\t" + text3 + Environment.NewLine));
		if ((text4 == text2) & flag)
		{
			return new
			{
				ok = true,
				done = true,
				file = text,
				changed = false,
				why = (string)null
			};
		}
		if (flag & hold)
		{
			Backups.Keep(text);
		}
		File.WriteAllText(text, text4, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		return new
		{
			ok = true,
			done = true,
			file = text,
			changed = true,
			why = (string)null
		};
	}

	public static int FreeSun(TimecycleDoc d)
	{
		int num = 0;
		foreach (TimecycleDoc.Cycle cycle in d.Cycles)
		{
			num += d.ApplyPerRegion(cycle.Name, "*", (TimecycleDoc.Region r) => r.Variables.Where((TimecycleDoc.Variable v) => v.Name.Equals("light_direction_override", StringComparison.OrdinalIgnoreCase)).ToDictionary((TimecycleDoc.Variable v) => v.Name, (TimecycleDoc.Variable v) => new double[d.Keyframes]));
		}
		return num;
	}

	public static IEnumerable<string> PackFiles(string path)
	{
		string directoryName = Path.GetDirectoryName(path);
		if (string.IsNullOrEmpty(directoryName) || !Directory.Exists(directoryName))
		{
			yield break;
		}
		foreach (string item in Directory.GetFiles(directoryName, "*.xml").OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
		{
			if (string.Equals(Path.GetFullPath(item), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text;
			try
			{
				using StreamReader streamReader = new StreamReader(item);
				char[] array = new char[2048];
				text = new string(array, 0, streamReader.Read(array, 0, array.Length));
			}
			catch
			{
				continue;
			}
			if (text.Contains("<timecycle_keyframe_data"))
			{
				yield return item;
			}
		}
	}
}
