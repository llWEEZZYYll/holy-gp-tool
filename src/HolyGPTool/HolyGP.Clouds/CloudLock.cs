using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using HolyGP.Timecycle;

namespace HolyGP.Clouds;

internal static class CloudLock
{
	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	public static object Lock(string timecycle, double hour, string? gta)
	{
		string path = Path.GetDirectoryName(Path.GetFullPath(timecycle)) ?? "";
		if (!Path.GetFileName(path).Equals("timecycle", StringComparison.OrdinalIgnoreCase))
		{
			return new
			{
				ok = true,
				done = false,
				why = "The timecycle isn't inside a pack (…\\common\\data\\timecycle), so there's no cloud file to lock."
			};
		}
		string text = Path.Combine(Path.GetDirectoryName(path), "cloudkeyframes.xml");
		bool flag = File.Exists(text);
		string text2;
		if (flag)
		{
			text2 = File.ReadAllText(text);
		}
		else
		{
			if (gta == null)
			{
				return new
				{
					ok = true,
					done = false,
					why = "The pack has no cloudkeyframes.xml and GTA V wasn't found to start one from."
				};
			}
			if (!GameDefaults.LevelFiles(gta).TryGetValue("cloudkeyframes.xml", out byte[] value))
			{
				return new
				{
					ok = true,
					done = false,
					why = "Couldn't read the game's cloud settings from that GTA V install."
				};
			}
			text2 = Encoding.UTF8.GetString(value);
			if (text2.Length > 0 && text2[0] == '\ufeff')
			{
				text2 = text2.Substring(1);
			}
		}
		hour = (hour % 24.0 + 24.0) % 24.0;
		int tracks = 0;
		string contents = Regex.Replace(text2, "(<keyEntryData[^>]*>)(.*?)(</keyEntryData>)", (Match m) =>
		{
			string[] array = m.Groups[2].Value.Split('\n');
			List<(int, double[])> list = new List<(int, double[])>();
			for (int i = 0; i < array.Length; i++)
			{
				string[] array2 = array[i].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
				if (array2.Length >= 2)
				{
					double[] array3 = new double[array2.Length];
					bool flag2 = true;
					for (int j = 0; (j < array2.Length) & flag2; j++)
					{
						flag2 = double.TryParse(array2[j], NumberStyles.Float, Inv, out array3[j]);
					}
					if (flag2)
					{
						list.Add((i, array3));
					}
				}
			}
			if (list.Count == 0)
			{
				return m.Value;
			}
			double[] at = ValuesAt(list.Select(((int Line, double[] Nums) r) => r.Nums).ToList(), hour);
			foreach (var item2 in list)
			{
				int item = item2.Item1;
				double[] nums = item2.Item2;
				string text3 = array[item].Substring(0, array[item].Length - array[item].TrimStart().Length);
				string text4 = (array[item].EndsWith('\r') ? "\r" : "");
				array[item] = text3 + nums[0].ToString("0.000000", Inv) + "\t" + string.Join("\t", from k in Enumerable.Range(1, nums.Length - 1)
					select ((k - 1 < at.Length) ? at[k - 1] : nums[k]).ToString("0.000000", Inv)) + "\t" + text4;
			}
			tracks++;
			return m.Groups[1].Value + string.Join("\n", array) + m.Groups[3].Value;
		}, RegexOptions.Singleline);
		if (tracks == 0)
		{
			return new
			{
				ok = true,
				done = false,
				why = "The cloud file has no keyframes to lock."
			};
		}
		if (flag)
		{
			Backups.Keep(text);
		}
		File.WriteAllText(text, contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		return new
		{
			ok = true,
			done = true,
			file = text,
			tracks = tracks,
			made = !flag,
			why = (string)null
		};
	}

	private static double[] ValuesAt(List<double[]> rows, double hour)
	{
		rows = rows.OrderBy((double[] r) => r[0]).ToList();
		if (hour <= rows[0][0])
		{
			return Vals(rows[0]);
		}
		for (int num = 0; num + 1 < rows.Count; num++)
		{
			double num2 = rows[num][0];
			double num3 = rows[num + 1][0];
			if (!(hour < num2) && !(hour > num3))
			{
				double t = ((num3 > num2) ? ((hour - num2) / (num3 - num2)) : 0.0);
				double[] source = Vals(rows[num]);
				double[] y = Vals(rows[num + 1]);
				return source.Select((double v, int k) => (k >= y.Length) ? v : (v + (y[k] - v) * t)).ToArray();
			}
		}
		List<double[]> list = rows;
		return Vals(list[list.Count - 1]);
		static double[] Vals(double[] r)
		{
			return r[1..];
		}
	}
}
