using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HolyGP.Timecycle;

namespace HolyGP.Clouds;

internal static class CloudHold
{
	private sealed record Kept(List<string> Angular, List<string> Uv, List<string> Anim, List<string> Altitude, Dictionary<string, string?> Visual);

	private static readonly string[] VisualKeys = new string[8] { "cloud.speed.large", "cloud.speed.small", "cloud.speed.overall", "cloud.speed.edge", "cloud.speed.hats", "sky.GameCloudSpeed", "weather.ChangeCloudOnSameCloudTypeChance", "weather.ChangeCloudOnSameWeatherTypeChance" };

	private static readonly Regex Angular = new Regex("<mAngularVelocity\\s[^>]*/>");

	private static readonly Regex UvBlock = new Regex("(<mUVVelocity[^>]*>)(.*?)(</mUVVelocity>)", RegexOptions.Singleline);

	private static readonly Regex Anim = new Regex("<mEnableAnimations\\s+value=\"[^\"]*\"\\s*/>");

	private static readonly Regex Altitude = new Regex("<mAltitudeScrollScaler\\s+value=\"[^\"]*\"\\s*/>");

	private static string Store(string data)
	{
		string text = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(data).ToLowerInvariant()))).Substring(0, 16);
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HolyGP", "cloudhold", text + ".json");
	}

	private static string? DataDir(string timecycle)
	{
		string path = Path.GetDirectoryName(Path.GetFullPath(timecycle)) ?? "";
		if (!Path.GetFileName(path).Equals("timecycle", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		return Path.GetDirectoryName(path);
	}

	private static Regex VisualLine(string key)
	{
		return new Regex("^(\\s*" + Regex.Escape(key) + "[ \\t]+)(\\S+)", RegexOptions.Multiline);
	}

	public static bool IsHeld(string timecycle)
	{
		string text = DataDir(timecycle);
		if (text != null)
		{
			return File.Exists(Store(text));
		}
		return false;
	}

	public static object Set(string timecycle, bool hold, string? gta)
	{
		string text = DataDir(timecycle);
		if (text == null)
		{
			return new
			{
				ok = true,
				done = false,
				why = "The timecycle isn't inside a pack, so there are no cloud files to hold."
			};
		}
		string path = Store(text);
		string text2 = Path.Combine(text, "clouds.xml");
		string text3 = Path.Combine(text, "visualsettings.dat");
		if (hold)
		{
			string text4 = Read(text2, "clouds.xml");
			string visual = Read(text3, "visualsettings.dat");
			if (text4 == null && visual == null)
			{
				return new
				{
					ok = true,
					done = false,
					why = "The pack has no clouds.xml or visualsettings.dat, and GTA V wasn't found to start them from."
				};
			}
			if (!File.Exists(path))
			{
				Kept value = new Kept((text4 == null) ? new List<string>() : (from m in Angular.Matches(text4)
					select m.Value).ToList(), (text4 == null) ? new List<string>() : (from m in UvBlock.Matches(text4)
					select m.Groups[2].Value).ToList(), (text4 == null) ? new List<string>() : (from m in Anim.Matches(text4)
					select m.Value).ToList(), (text4 == null) ? new List<string>() : (from m in Altitude.Matches(text4)
					select m.Value).ToList(), VisualKeys.ToDictionary((string result) => result, (string key3) =>
				{
					if (visual != null)
					{
						Match match = VisualLine(key3).Match(visual);
						if (match != null && match.Success)
						{
							return match.Groups[2].Value;
						}
					}
					return (string)null;
				}));
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				File.WriteAllText(path, JsonSerializer.Serialize(value));
			}
			int n = 0;
			if (text4 != null)
			{
				string input = Angular.Replace(text4, (Match _) =>
				{
					n++;
					return "<mAngularVelocity x=\"0.000000\" y=\"0.000000\" z=\"0.000000\" />";
				});
				input = UvBlock.Replace(input, (Match m) =>
				{
					n++;
					IEnumerable<string> values = from r in m.Groups[2].Value.Split('\n')
						select (r.Trim().Length != 0) ? (r.Substring(0, r.Length - r.TrimStart().Length) + "0.000000\t0.000000\t") : r;
					return m.Groups[1].Value + string.Join("\n", values) + m.Groups[3].Value;
				});
				input = Anim.Replace(input, (Match _) =>
				{
					n++;
					return "<mEnableAnimations value=\"false\" />";
				});
				input = Altitude.Replace(input, (Match _) =>
				{
					n++;
					return "<mAltitudeScrollScaler value=\"0.000000\" />";
				});
				Write(text2, text4, input);
			}
			if (visual != null)
			{
				string text5 = visual;
				string[] visualKeys = VisualKeys;
				foreach (string key in visualKeys)
				{
					text5 = SetVisual(text5, key, "0.0");
				}
				Write(text3, visual, text5);
			}
			return new
			{
				ok = true,
				done = true,
				held = true,
				changed = n,
				why = (string)null
			};
		}
		if (!File.Exists(path))
		{
			return new
			{
				ok = true,
				done = false,
				why = (string)null
			};
		}
		Kept kept = JsonSerializer.Deserialize<Kept>(File.ReadAllText(path));
		if (File.Exists(text2))
		{
			string text6 = File.ReadAllText(text2);
			int i = 0;
			int j = 0;
			int k = 0;
			int l = 0;
			string input2 = Angular.Replace(text6, (Match m) => (i >= kept.Angular.Count) ? m.Value : kept.Angular[i++]);
			input2 = UvBlock.Replace(input2, (Match m) => (j >= kept.Uv.Count) ? m.Value : (m.Groups[1].Value + kept.Uv[j++] + m.Groups[3].Value));
			input2 = Anim.Replace(input2, (Match m) => (k >= kept.Anim.Count) ? m.Value : kept.Anim[k++]);
			input2 = Altitude.Replace(input2, (Match m) => (l >= kept.Altitude.Count) ? m.Value : kept.Altitude[l++]);
			Write(text2, text6, input2);
		}
		if (File.Exists(text3))
		{
			string text7 = File.ReadAllText(text3);
			string text8 = text7;
			foreach (var (key2, text11) in kept.Visual)
			{
				if (text11 != null)
				{
					text8 = SetVisual(text8, key2, text11);
				}
			}
			Write(text3, text7, text8);
		}
		File.Delete(path);
		return new
		{
			ok = true,
			done = true,
			held = false,
			why = (string)null
		};
		string? Read(string file, string name)
		{
			if (File.Exists(file))
			{
				return File.ReadAllText(file);
			}
			if (!hold || gta == null)
			{
				return null;
			}
			return GameDefaults(gta, name);
		}
	}

	private static string SetVisual(string text, string key, string value)
	{
		Regex regex = VisualLine(key);
		if (!regex.IsMatch(text))
		{
			return text.TrimEnd(new char[2] { '\r', '\n' }) + Environment.NewLine + key + "\t\t\t\t" + value + Environment.NewLine;
		}
		return regex.Replace(text, "${1}" + value, 1);
	}

	private static void Write(string file, string was, string next)
	{
		if (!File.Exists(file) || !(was == next))
		{
			if (File.Exists(file))
			{
				Backups.Keep(file);
			}
			File.WriteAllText(file, next, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		}
	}

	private static string? GameDefaults(string gta, string name)
	{
		if (!HolyGP.Timecycle.GameDefaults.LevelFiles(gta).TryGetValue(name, out byte[] value))
		{
			return null;
		}
		return Encoding.UTF8.GetString(value).TrimStart('\ufeff');
	}
}
