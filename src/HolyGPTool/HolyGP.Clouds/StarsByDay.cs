using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HolyGP.Clouds;

internal static class StarsByDay
{
	private static readonly int[] GameHours = new int[13]
	{
		0, 5, 6, 7, 10, 12, 16, 17, 18, 19,
		20, 21, 22
	};

	private static readonly (double H, double K)[] Curve = new (double, double)[10]
	{
		(0.0, 1.0),
		(4.0, 1.0),
		(5.0, 0.6),
		(6.0, 0.15),
		(7.0, 0.0),
		(18.0, 0.0),
		(19.0, 0.15),
		(20.0, 0.6),
		(21.0, 1.0),
		(24.0, 1.0)
	};

	internal static double At(double hour)
	{
		for (int i = 1; i < Curve.Length; i++)
		{
			if (hour <= Curve[i].H)
			{
				var (num, num2) = Curve[i - 1];
				var (num3, num4) = Curve[i];
				return num2 + (num4 - num2) * (hour - num) / Math.Max(1E-06, num3 - num);
			}
		}
		return 1.0;
	}

	internal static int[] Hours(string data)
	{
		string path = Path.Combine(data, "levels", "gta5", "time.xml");
		if (!File.Exists(path))
		{
			return GameHours;
		}
		int[] array = (from m in Regex.Matches(File.ReadAllText(path), "<sample\\b[^>]*\\bhour=\"(\\d+)\"")
			select int.Parse(m.Groups[1].Value)).ToArray();
		if (array.Length == 0)
		{
			return GameHours;
		}
		return array;
	}

	private static string Store(string data)
	{
		string text = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(data).ToLowerInvariant()))).Substring(0, 16);
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HolyGP", "stars-day", text + ".json");
	}

	public static bool IsOn(string pack)
	{
		return File.Exists(Store(Path.Combine(pack, "citizen", "common", "data")));
	}

	public static object Set(string pack, bool on)
	{
		string text = Path.Combine(pack, "citizen", "common", "data");
		string path = Path.Combine(text, "timecycle");
		if (!Directory.Exists(path))
		{
			throw new DirectoryNotFoundException("That pack has no timecycle folder (citizen\\common\\data\\timecycle).");
		}
		string path2 = Store(text);
		Dictionary<string, List<string>> dictionary = (File.Exists(path2) ? (JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(path2)) ?? new Dictionary<string, List<string>>()) : new Dictionary<string, List<string>>());
		if (!on && dictionary.Count == 0)
		{
			return new
			{
				ok = true,
				on = on,
				files = 0
			};
		}
		int[] hours = Hours(text);
		Regex regex = new Regex("<sky_stars_iten>([^<]*)</sky_stars_iten>");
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
				if (!on)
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
				if (!on)
				{
					return "<sky_stars_iten>" + text5 + "</sky_stars_iten>";
				}
				string[] array = text5.Split(new char[4] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
				return (array.Length != hours.Length) ? ("<sky_stars_iten>" + text5 + "</sky_stars_iten>") : string.Concat("<sky_stars_iten>", string.Concat(array.Select((string x, int c) => " " + (double.Parse(x, inv) * At(hours[c])).ToString("0.0000", inv))), "</sky_stars_iten>");
			});
			if (!(text4 == text3))
			{
				Backups.Keep(text2);
				File.WriteAllText(text2, text4, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				num++;
			}
		}
		if (on)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path2));
			File.WriteAllText(path2, JsonSerializer.Serialize(dictionary));
		}
		else if (File.Exists(path2))
		{
			File.Delete(path2);
		}
		return new
		{
			ok = true,
			on = on,
			files = num
		};
	}
}
