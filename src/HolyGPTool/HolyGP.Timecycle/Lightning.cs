using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HolyGP.Timecycle;

internal static class Lightning
{
	public record Options(bool On, double Chance, double[] Rgb, double Bolt, double Flash, double Shake, bool ScreenFlash = true);

	private static readonly (string Element, string Default)[] FlashMods = new (string, string)[4]
	{
		("tcLightningDirectionalBurst", "lightning"),
		("tcLightningCloudBurst", "lightning_cloud"),
		("tcLightningStrikeOnly", "lightning_weak"),
		("tcLightningDirectionalBurstWithStrike", "lightning_strong")
	};

	private const string FileName = "vfxlightningsettings.xml";

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static string DataDir(string timecycle)
	{
		string? path = Path.GetDirectoryName(Path.GetFullPath(timecycle)) ?? "";
		if (!Path.GetFileName(path).Equals("timecycle", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException("Lightning is added to a pack, so the timecycle has to be inside one: …\\citizen\\common\\data\\timecycle. Open the pack's timecycle (or make a pack with New pack) first.");
		}
		return Path.GetDirectoryName(path);
	}

	private static string WeatherXml(string data)
	{
		return Path.Combine(data, "levels", "gta5", "weather.xml");
	}

	private static string Main(string data)
	{
		return Path.Combine(data, "effects", "vfxlightningsettings.xml");
	}

	private static string Extra(string data)
	{
		return Path.Combine(data, "vfxlightningsettings.xml");
	}

	public static object Info(string timecycle)
	{
		string data;
		try
		{
			data = DataDir(timecycle);
		}
		catch (Exception ex)
		{
			return new
			{
				ok = true,
				inPack = false,
				why = ex.Message
			};
		}
		bool? flag = null;
		int num = 0;
		int num2 = 0;
		string path = WeatherXml(data);
		if (File.Exists(path))
		{
			string input = TypesSection(File.ReadAllText(path));
			num = Regex.Matches(input, "<Lightning\\s+value=\"[^\"]*\"").Count;
			num2 = Regex.Matches(input, "<Lightning\\s+value=\"\\s*true\\s*\"", RegexOptions.IgnoreCase).Count;
			flag = num > 0 && num2 == num;
		}
		string text;
		if (File.Exists(Main(data)))
		{
			text = Main(data);
		}
		else
		{
			text = (File.Exists(Extra(data)) ? Extra(data) : null);
		}
		double? chance = null;
		double? bolt = null;
		double? flash = null;
		double? shake = null;
		double[] rgb = null;
		bool? screenFlash = null;
		if (text != null)
		{
			string x = File.ReadAllText(text);
			chance = Num(x, "lightningOccurranceChance");
			shake = Num(x, "lightningShakeIntensity");
			bolt = Num(Section(x, "StrikeSettings"), "IntensityMax");
			flash = Num(Section(x, "CloudBurstSettings"), "BurstIntensityMax");
			rgb = Colour(Section(x, "StrikeSettings"), "BaseColor");
			screenFlash = Num(Section(x, "DirectionalBurstSettings"), "BurstIntensityMax").GetValueOrDefault() > 0.0 || FlashMods.Any(((string Element, string Default) f) => Regex.IsMatch(x, "<" + f.Element + ">\\s*\\S[^<]*</" + f.Element + ">"));
		}
		return new
		{
			ok = true,
			inPack = true,
			hasList = File.Exists(path),
			on = flag,
			weathers = num,
			lit = num2,
			hasFile = (text != null),
			chance = chance,
			bolt = bolt,
			flash = flash,
			shake = shake,
			rgb = rgb,
			screenFlash = screenFlash
		};
	}

	public static object Apply(string timecycle, string gta, Options o)
	{
		if (o.Rgb.Length != 3)
		{
			throw new ArgumentException("The lightning colour needs red, green and blue.");
		}
		string text = DataDir(timecycle);
		List<string> list = new List<string>();
		string text2 = WeatherXml(text);
		string text3;
		if (File.Exists(text2))
		{
			text3 = File.ReadAllText(text2);
		}
		else if (!o.On)
		{
			text3 = "";
		}
		else
		{
			if (!GameDefaults.LevelFiles(gta).TryGetValue("weather.xml", out byte[] value))
			{
				throw new InvalidDataException("Couldn't read the game's weather list from that GTA V install.");
			}
			text3 = Decode(value);
		}
		if (text3.Length > 0)
		{
			int num = text3.IndexOf("<WeatherTypes", StringComparison.OrdinalIgnoreCase);
			int num2 = text3.IndexOf("</WeatherTypes>", StringComparison.OrdinalIgnoreCase);
			if (num < 0 || num2 < num)
			{
				throw new InvalidDataException("This pack's weather.xml has no weather list in it.");
			}
			string text4 = text3;
			int num3 = num;
			string text5 = Regex.Replace(Regex.Replace(text4.Substring(num3, num2 - num3), "<Item>(?:(?!</Item>).)*?</Item>", (Match m) => (!Regex.IsMatch(m.Value, "<Lightning\\s") && m.Value.Contains("<Name>")) ? new Regex("(</Name>)").Replace(m.Value, "$1\n    <Lightning value=\"false\"/>", 1) : m.Value, RegexOptions.Singleline), "(<Lightning\\s+value=\")[^\"]*(\")", "${1}" + (o.On ? "true" : "false") + "${2}");
			string text6 = text3.Substring(0, num) + text5 + text3.Substring(num2);
			if (text6 != text3 || !File.Exists(text2))
			{
				Directory.CreateDirectory(Path.GetDirectoryName(text2));
				Keep(text2);
				File.WriteAllText(text2, text6, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				list.Add("levels\\gta5\\weather.xml");
			}
		}
		string text7 = Main(text);
		string xml;
		if (File.Exists(text7))
		{
			xml = File.ReadAllText(text7);
		}
		else if (File.Exists(Extra(text)))
		{
			xml = File.ReadAllText(Extra(text));
		}
		else
		{
			if (!GameDefaults.LevelFiles(gta).TryGetValue("effects\\vfxlightningsettings.xml", out byte[] value2))
			{
				throw new InvalidDataException("Couldn't read the game's lightning settings from that GTA V install.");
			}
			xml = Decode(value2);
		}
		xml = SetNum(xml, "lightningOccurranceChance", Math.Clamp(Math.Round(o.Chance), 1.0, 100000.0), "0");
		xml = SetNum(xml, "lightningShakeIntensity", Math.Clamp(o.Shake, 0.0, 5.0));
		xml = InSection(xml, "StrikeSettings", (string s) =>
		{
			double num4 = Math.Clamp(o.Bolt, 0.0, 100000.0);
			s = SetNum(s, "IntensityMin", num4 * 0.82);
			s = SetNum(s, "IntensityMax", num4);
			s = SetNum(s, "IntensityFlickerMin", (num4 > 0.0) ? 0.6 : 0.0);
			s = SetNum(s, "IntensityFlickerMax", (num4 > 0.0) ? 1 : 0);
			s = SetColour(s, "BaseColor", o.Rgb);
			s = SetColour(s, "FogColor", o.Rgb);
			return s;
		});
		(string, string)[] flashMods = FlashMods;
		for (int num3 = 0; num3 < flashMods.Length; num3++)
		{
			(string, string) tuple = flashMods[num3];
			string item = tuple.Item1;
			string item2 = tuple.Item2;
			Regex regex = new Regex("(<" + item + ">)([^<]*)(</" + item + ">)");
			Match match = regex.Match(xml);
			if (match != null && match.Success)
			{
				string text8 = match.Groups[2].Value.Trim();
				string text9;
				if (o.ScreenFlash)
				{
					text9 = ((text8.Length > 0) ? text8 : item2);
				}
				else
				{
					text9 = "";
				}
				xml = regex.Replace(xml, "${1}" + text9 + "${3}", 1);
			}
		}
		xml = InSection(xml, "DirectionalBurstSettings", (string s) =>
		{
			double valueOrDefault = Num(s, "BurstIntensityMax").GetValueOrDefault();
			if (!o.ScreenFlash)
			{
				s = SetNum(s, "BurstIntensityMin", 0.0);
				return SetNum(s, "BurstIntensityMax", 0.0);
			}
			if (valueOrDefault > 0.0)
			{
				return s;
			}
			s = SetNum(s, "BurstIntensityMin", 0.1);
			return SetNum(s, "BurstIntensityMax", 1.5);
		});
		xml = InSection(xml, "StrikeSettings", (string s) =>
		{
			double num4 = Num(s, "BurstThresholdIntensity") ?? 0.7;
			if (!o.ScreenFlash)
			{
				return SetNum(s, "BurstThresholdIntensity", 1000000.0);
			}
			return (!(num4 >= 100000.0)) ? s : SetNum(s, "BurstThresholdIntensity", 0.7);
		});
		xml = InSection(xml, "CloudBurstSettings", (string s) =>
		{
			double num4 = Math.Clamp(o.Flash, 0.0, 100000.0);
			s = SetNum(s, "BurstIntensityMin", num4 / 2.0);
			s = SetNum(s, "BurstIntensityMax", num4);
			return SetColour(s, "LightColor", o.Rgb);
		});
		string[] array = ((!File.Exists(Extra(text))) ? new string[1] { text7 } : new string[2]
		{
			text7,
			Extra(text)
		});
		foreach (string text10 in array)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(text10));
			Keep(text10);
			File.WriteAllText(text10, xml, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			list.Add(text10.Substring(text.Length + 1));
		}
		return new
		{
			ok = true,
			data = text,
			written = list
		};
	}

	private static void Keep(string file)
	{
		if (File.Exists(file))
		{
			Backups.Keep(file);
		}
	}

	private static string Decode(byte[] bytes)
	{
		string text = Encoding.UTF8.GetString(bytes);
		if (text.Length <= 0 || text[0] != '\ufeff')
		{
			return text;
		}
		return text.Substring(1);
	}

	private static string TypesSection(string weatherXml)
	{
		int num = weatherXml.IndexOf("<WeatherTypes", StringComparison.OrdinalIgnoreCase);
		int num2 = weatherXml.IndexOf("</WeatherTypes>", StringComparison.OrdinalIgnoreCase);
		if (num >= 0 && num2 >= num)
		{
			int num3 = num;
			return weatherXml.Substring(num3, num2 - num3);
		}
		return "";
	}

	private static string Section(string xml, string name)
	{
		int num = xml.IndexOf("<" + name + ">", StringComparison.Ordinal);
		int num2 = xml.LastIndexOf("</" + name + ">", StringComparison.Ordinal);
		if (num >= 0 && num2 >= num)
		{
			int num3 = num;
			return xml.Substring(num3, num2 - num3);
		}
		return "";
	}

	private static string InSection(string xml, string name, Func<string, string> change)
	{
		int num = xml.IndexOf("<" + name + ">", StringComparison.Ordinal);
		int num2 = xml.LastIndexOf("</" + name + ">", StringComparison.Ordinal);
		if (num < 0 || num2 < num)
		{
			throw new InvalidDataException("The lightning file has no <" + name + "> part.");
		}
		string text = xml.Substring(0, num);
		int num3 = num;
		return text + change(xml.Substring(num3, num2 - num3)) + xml.Substring(num2);
	}

	private static Regex Value(string name)
	{
		return new Regex("(<" + name + "\\s+value=\")([^\"]*)(\")");
	}

	private static double? Num(string xml, string name)
	{
		Match match = Value(name).Match(xml);
		if (match == null || !match.Success || !double.TryParse(match.Groups[2].Value, NumberStyles.Float, Inv, out var result))
		{
			return null;
		}
		return result;
	}

	private static string SetNum(string xml, string name, double value, string format = "0.000000")
	{
		Regex regex = Value(name);
		if (!regex.IsMatch(xml))
		{
			return xml;
		}
		return regex.Replace(xml, "${1}" + value.ToString(format, Inv) + "${3}", 1);
	}

	private static double[]? Colour(string xml, string name)
	{
		Match match = Value(name).Match(xml);
		if (match == null || !match.Success)
		{
			return null;
		}
		string text = match.Groups[2].Value.Trim();
		if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			text = text.Substring(2);
		}
		if (text.Length >= 6)
		{
			string text2 = text;
			if (uint.TryParse(text2.Substring(text2.Length - 6), NumberStyles.HexNumber, Inv, out var result))
			{
				return new double[3]
				{
					(double)((result >> 16) & 0xFF) / 255.0,
					(double)((result >> 8) & 0xFF) / 255.0,
					(double)(result & 0xFF) / 255.0
				};
			}
		}
		return null;
	}

	private static string SetColour(string xml, string name, double[] rgb)
	{
		Regex regex = Value(name);
		Match match = regex.Match(xml);
		if (match == null || !match.Success)
		{
			return xml;
		}
		string text = match.Groups[2].Value.Trim();
		string text2 = (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text.Substring(2) : text);
		string text3 = ((text2.Length == 8) ? text2.Substring(0, 2) : "");
		return regex.Replace(xml, "${1}0x" + text3 + B(rgb[0]) + B(rgb[1]) + B(rgb[2]) + "${3}", 1);
		static string B(double c)
		{
			return ((int)Math.Round(Math.Clamp(c, 0.0, 1.0) * 255.0)).ToString("X2", Inv);
		}
	}
}
