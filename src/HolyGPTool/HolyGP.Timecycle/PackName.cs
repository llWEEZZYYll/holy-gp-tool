using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HolyGP.Timecycle;

internal static class PackName
{
	private sealed record Use(string Weather, string File);

	private static readonly Regex Ref = new Regex("(<TimeCycleFilename>\\s*)([^<]*?)(\\s*</TimeCycleFilename>)", RegexOptions.IgnoreCase);

	private static readonly Regex Allowed = new Regex("^[A-Za-z0-9_-]{1,40}$");

	private static (string Data, string WeatherXml) Find(string folder)
	{
		string text = Path.Combine(PackExport.FindCitizen(folder), "common", "data");
		return (Data: text, WeatherXml: Path.Combine(text, "levels", "gta5", "weather.xml"));
	}

	private static List<Use> Uses(string xml)
	{
		int num = xml.IndexOf("<WeatherTypes", StringComparison.OrdinalIgnoreCase);
		if (num < 0)
		{
			return new List<Use>();
		}
		int num2 = xml.IndexOf("</WeatherTypes", num, StringComparison.OrdinalIgnoreCase);
		int num3 = num;
		return (from m in Regex.Matches(Regex.Replace(xml.Substring(num3, ((num2 < 0) ? xml.Length : num2) - num3), "<!--.*?-->", "", RegexOptions.Singleline), "<Name>\\s*([^<\\s]+)\\s*</Name>(?:(?!<Name>).)*?<TimeCycleFilename>\\s*([^<]+?)\\s*</TimeCycleFilename>", RegexOptions.IgnoreCase | RegexOptions.Singleline)
			select new Use(m.Groups[1].Value, m.Groups[2].Value.Replace('\\', '/').Split('/').Last())).ToList();
	}

	public static object Info(string folder)
	{
		var (data, path) = Find(folder);
		if (!File.Exists(path))
		{
			return new
			{
				ok = true,
				hasWeather = false,
				files = Array.Empty<object>()
			};
		}
		var files = (from g in Uses(File.ReadAllText(path)).GroupBy((Use u) => u.File, StringComparer.OrdinalIgnoreCase)
			select new
			{
				file = Path.GetFileName(FileOnDisk(data, g.Key) ?? g.Key),
				inPack = (FileOnDisk(data, g.Key) != null),
				weathers = g.Select((Use u) => u.Weather).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
			}).ToArray();
		return new
		{
			ok = true,
			hasWeather = true,
			files = files
		};
	}

	private static string? FileOnDisk(string data, string file)
	{
		string path = Path.Combine(data, "timecycle");
		if (!Directory.Exists(path))
		{
			return null;
		}
		return Directory.GetFiles(path, "*.xml").FirstOrDefault((string f) => Path.GetFileName(f).Equals(file, StringComparison.OrdinalIgnoreCase));
	}

	public static object Rename(string folder, string name)
	{
		name = name.Trim().Replace(' ', '_');
		if (!Allowed.IsMatch(name))
		{
			throw new ArgumentException("Use letters, numbers, - or _ for the name (up to 40), no spaces or other symbols - the game reads it as a file name.");
		}
		var (data, text) = Find(folder);
		if (!File.Exists(text))
		{
			throw new InvalidOperationException("This pack has no weather list (levels\\gta5\\weather.xml), so the game only reads its standard timecycle names (w_extrasunny.xml…) and they can't be renamed. Make the pack with New pack to get one.");
		}
		string text2 = File.ReadAllText(text);
		List<(string Ref, string Disk)> mine = (from f in (from u in Uses(text2)
				select u.File).Distinct(StringComparer.OrdinalIgnoreCase)
			select (Ref: f, Disk: FileOnDisk(data, f)) into x
			where x.Disk != null
			select x).ToList();
		if (mine.Count == 0)
		{
			throw new InvalidOperationException("None of the timecycle files the weather list uses are in this pack, so there's nothing to rename.");
		}
		Dictionary<string, string> plan = mine.ToDictionary(((string Ref, string Disk) x) => x.Ref, ((string Ref, string Disk) x) => (mine.Count != 1) ? (name + "_" + Path.GetFileNameWithoutExtension(x.Disk) + ".xml") : (name + ".xml"), StringComparer.OrdinalIgnoreCase);
		string path = Path.Combine(data, "timecycle");
		string value;
		string key;
		foreach (KeyValuePair<string, string> item in plan)
		{
			item.Deconstruct(out value, out key);
			string file = value;
			string text3 = key;
			string? path2 = FileOnDisk(data, file);
			string path3 = Path.Combine(path, text3);
			if (!string.Equals(Path.GetFullPath(path2), Path.GetFullPath(path3), StringComparison.OrdinalIgnoreCase) && File.Exists(path3))
			{
				throw new IOException("There's already a " + text3 + " in the pack's timecycle folder. Pick another name.");
			}
		}
		Backups.Keep(text);
		List<object> list = new List<object>();
		foreach (KeyValuePair<string, string> item2 in plan)
		{
			item2.Deconstruct(out key, out value);
			string file2 = key;
			string text4 = value;
			string text5 = FileOnDisk(data, file2);
			string text6 = Path.Combine(path, text4);
			if (!(Path.GetFileName(text5) == text4))
			{
				Backups.Keep(text5);
				if (string.Equals(text5, text6, StringComparison.OrdinalIgnoreCase))
				{
					string text7 = text6 + ".rename";
					File.Move(text5, text7);
					File.Move(text7, text6);
				}
				else
				{
					File.Move(text5, text6);
				}
				list.Add(new
				{
					from = text5,
					to = text6
				});
			}
		}
		string contents = Ref.Replace(text2, (Match m) =>
		{
			string value2 = m.Groups[2].Value;
			int num = Math.Max(value2.LastIndexOf('/'), value2.LastIndexOf('\\')) + 1;
			string text8 = value2.Substring(num);
			if (!plan.TryGetValue(text8, out var value3))
			{
				return m.Value;
			}
			string text9 = ((text8 == text8.ToUpperInvariant()) ? value3.ToUpperInvariant() : value3);
			return m.Groups[1].Value + value2.Substring(0, num) + text9 + m.Groups[3].Value;
		});
		File.WriteAllText(text, contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		return new
		{
			ok = true,
			name = name,
			renamed = list,
			weatherXml = text
		};
	}
}
