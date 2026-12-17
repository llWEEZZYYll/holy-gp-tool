using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace HolyGP.Timecycle;

internal static class Rain
{
	public record Options(double[] Rgb, double Opacity, double Strength, double Size);

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static readonly string[] Xyzw = new string[4] { "x", "y", "z", "w" };

	private static readonly string[] Storms = new string[2] { "rainstorm", "thunder" };

	private static readonly string[] Parts = new string[3] { "drop", "mist", "ground" };

	private const string Main = "rainstorm_render_drop.xml";

	private static readonly Regex TypeItem = new Regex("<Item>\\s*<Name>([^<]*)</Name>.*?</Item>", RegexOptions.Singleline);

	private static string? DataDir(string timecycle)
	{
		string path = Path.GetDirectoryName(Path.GetFullPath(timecycle)) ?? "";
		if (!Path.GetFileName(path).Equals("timecycle", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		return Path.GetDirectoryName(path);
	}

	private static string EffectDir(string data)
	{
		return Path.Combine(data, "levels", "gta5", "weather");
	}

	public static object Info(string timecycle)
	{
		string text = DataDir(timecycle);
		if (text == null)
		{
			return new
			{
				ok = true,
				inPack = false,
				own = false
			};
		}
		string path = Path.Combine(EffectDir(text), "rainstorm_render_drop.xml");
		if (!File.Exists(path))
		{
			var (mode, amount) = Mode(text);
			return new
			{
				ok = true,
				inPack = true,
				own = false,
				mode = mode,
				amount = amount
			};
		}
		string text2 = File.ReadAllText(path);
		double[] array = Attrs(text2, "colour");
		Match match = Regex.Match(text2, "<particleColorPercentage\\s+value=\"([^\"]*)\"");
		double? strength = ((match != null && match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.Float, Inv, out var result)) ? new double?(result) : ((double?)null));
		var (mode2, amount2) = Mode(text);
		return new
		{
			ok = true,
			inPack = true,
			own = true,
			mode = mode2,
			amount = amount2,
			rgb = ((array != null && array.Length >= 3) ? Normal(array[..3]) : null),
			opacity = ((array != null && array.Length >= 4) ? new double?(array[3]) : ((double?)null)),
			strength = strength
		};
	}

	private static double[] Normal(double[] rgb)
	{
		double peak = rgb.Max();
		if (!(peak <= 1E-06))
		{
			return rgb.Select((double v) => v / peak).ToArray();
		}
		return new double[3] { 1.0, 1.0, 1.0 };
	}

	public static object Apply(string timecycle, string gta, Options o, bool reset = false)
	{
		string data = DataDir(timecycle) ?? throw new InvalidOperationException("Rain is coloured for a pack: open a timecycle that's inside one (…\\citizen\\common\\data\\timecycle).");
		if (o.Rgb.Length != 3)
		{
			throw new ArgumentException("The rain colour needs red, green and blue.");
		}
		IReadOnlyDictionary<string, byte[]> readOnlyDictionary = GameDefaults.LevelFiles(gta);
		string text = EffectDir(data);
		Directory.CreateDirectory(text);
		List<string> list = new List<string>();
		string[] storms = Storms;
		foreach (string text2 in storms)
		{
			string[] parts = Parts;
			foreach (string text3 in parts)
			{
				string text4 = text2 + "_render_" + text3 + ".xml";
				if (!readOnlyDictionary.TryGetValue("weather\\" + text4, out var value))
				{
					if (text4 == "rainstorm_render_drop.xml")
					{
						throw new InvalidDataException("Couldn't read the game's rain files from that GTA V install.");
					}
					continue;
				}
				string text5 = Decode(value);
				string text6 = Path.Combine(text, text4);
				string text7 = text5;
				if (!reset)
				{
					double[] array = Attrs(text5, "colour");
					if (array == null || array.Length < 4)
					{
						continue;
					}
					double num = Math.Max(array[0], Math.Max(array[1], array[2]));
					double num2 = ((text3 == "drop") ? o.Opacity : Math.Clamp(array[3] * (o.Opacity / 0.2), 0.0, 1.0));
					text7 = SetAttrs(text7, "colour", new double[4]
					{
						o.Rgb[0] * num,
						o.Rgb[1] * num,
						o.Rgb[2] * num,
						num2
					});
					text7 = Regex.Replace(text7, "(<particleColorPercentage\\s+value=\")[^\"]*(\")", "${1}" + Math.Clamp(o.Strength, 0.0, 1.0).ToString("0.000000", Inv) + "${2}");
					if (text3 == "drop")
					{
						double[] array2 = Attrs(text5, "sizeMinMax");
						if (array2 != null && array2.Length >= 4)
						{
							text7 = SetAttrs(text7, "sizeMinMax", array2.Select((double v) => v * o.Size).ToArray());
						}
					}
				}
				if (File.Exists(text6))
				{
					if (File.ReadAllText(text6) == text7)
					{
						continue;
					}
					Backups.Keep(text6);
				}
				File.WriteAllText(text6, text7, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				list.Add(text4);
			}
		}
		return new
		{
			ok = true,
			data = data,
			written = list,
			reset = reset
		};
	}

	public static object SetMode(string timecycle, string gta, string mode, double amount)
	{
		bool flag;
		switch (mode)
		{
		case "always":
		case "off":
		case "game":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			throw new ArgumentException("Unknown rain setting: " + mode);
		}
		string? text = DataDir(timecycle) ?? throw new InvalidOperationException("Rain is set for a pack: open a timecycle that's inside one (…\\citizen\\common\\data\\timecycle).");
		string text2 = Path.Combine(text, "levels", "gta5", "weather.xml");
		bool changed = false;
		if (mode != "game" || File.Exists(text2))
		{
			if (!GameDefaults.LevelFiles(gta).TryGetValue("weather.xml", out byte[] value))
			{
				throw new InvalidDataException("Couldn't read the game's weather list from that GTA V install.");
			}
			string text3 = Decode(value);
			string text4 = (File.Exists(text2) ? File.ReadAllText(text2) : text3);
			string text5 = RainList(text4, text3, mode, Math.Clamp(amount, 0.05, 1.0));
			if (text5 != text4 || !File.Exists(text2))
			{
				if (File.Exists(text2))
				{
					Backups.Keep(text2);
				}
				Directory.CreateDirectory(Path.GetDirectoryName(text2));
				File.WriteAllText(text2, text5, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				changed = true;
			}
		}
		var (mode2, amount2) = Mode(text);
		return new
		{
			ok = true,
			mode = mode2,
			amount = amount2,
			changed = changed
		};
	}

	private static (int Start, int End) Types(string xml)
	{
		int num = xml.IndexOf("<WeatherTypes", StringComparison.OrdinalIgnoreCase);
		int num2 = xml.IndexOf("</WeatherTypes>", StringComparison.OrdinalIgnoreCase);
		if (num >= 0 && num2 >= num)
		{
			return (Start: num, End: num2);
		}
		return (Start: 0, End: 0);
	}

	private static double Num(string item, string tag)
	{
		Match match = Regex.Match(item, "<" + tag + "\\s+value=\"([^\"]*)\"");
		if (match == null || !match.Success || !double.TryParse(match.Groups[1].Value.Trim(), NumberStyles.Float, Inv, out var result))
		{
			return 0.0;
		}
		return result;
	}

	private static string Name(string item, string tag)
	{
		Match match = Regex.Match(item, "<" + tag + ">([^<]*)</" + tag + ">");
		if (match == null || !match.Success)
		{
			return "";
		}
		return match.Groups[1].Value.Trim();
	}

	private static string SetNum(string item, string tag, double v)
	{
		return Regex.Replace(item, "(<" + tag + "\\s+value=\")[^\"]*(\")", "${1}" + v.ToString("0.000000", Inv) + "${2}");
	}

	private static string SetName(string item, string tag, string v)
	{
		return Regex.Replace(item, "(<" + tag + ">)[^<]*(</" + tag + ">)", "${1}" + v + "${2}");
	}

	private static string RainList(string xml, string gameXml, string mode, double amount)
	{
		var (num, num2) = Types(xml);
		if (num2 == 0)
		{
			return xml;
		}
		Dictionary<string, string> game = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		var (num3, num4) = Types(gameXml);
		int num5;
		if (num4 > 0)
		{
			Regex typeItem = TypeItem;
			num5 = num3;
			foreach (Match item2 in typeItem.Matches(gameXml.Substring(num5, num4 - num5)))
			{
				game[item2.Groups[1].Value.Trim()] = item2.Value;
			}
		}
		string[] tags = new string[3] { "DropSettingName", "MistSettingName", "GroundSettingName" };
		Regex typeItem2 = TypeItem;
		num5 = num;
		string text = typeItem2.Replace(xml.Substring(num5, num2 - num5), (Match m) =>
		{
			string value = m.Value;
			if (Num(value, "Snow") > 0.0)
			{
				return value;
			}
			game.TryGetValue(m.Groups[1].Value.Trim(), out string value2);
			bool flag = value2 != null && Num(value2, "Rain") > 0.0;
			string[] array;
			if (mode == "off")
			{
				value = SetNum(value, "Rain", 0.0);
				array = tags;
				foreach (string tag in array)
				{
					value = SetName(value, tag, "-");
				}
				return value;
			}
			if (mode == "always" && !flag)
			{
				value = SetNum(value, "Rain", amount);
				value = SetName(value, "DropSettingName", "RAINSTORM_DROP");
				value = SetName(value, "MistSettingName", "RAINSTORM_MIST");
				return SetName(value, "GroundSettingName", "RAINSTORM_GROUND");
			}
			if (value2 == null)
			{
				return value;
			}
			value = SetNum(value, "Rain", Num(value2, "Rain"));
			array = tags;
			foreach (string tag2 in array)
			{
				string item = value;
				string text2 = Name(value2, tag2);
				value = SetName(item, tag2, (text2 != null && text2.Length > 0) ? text2 : "-");
			}
			return value;
		});
		return xml.Substring(0, num) + text + xml.Substring(num2);
	}

	private static (string Mode, double Amount) Mode(string data)
	{
		string path = Path.Combine(data, "levels", "gta5", "weather.xml");
		if (!File.Exists(path))
		{
			return (Mode: "game", Amount: 0.0);
		}
		string text = File.ReadAllText(path);
		(int Start, int End) tuple = Types(text);
		int item = tuple.Start;
		int item2 = tuple.End;
		int num = 0;
		int num2 = 0;
		double num3 = -1.0;
		if (item2 > 0)
		{
			Regex typeItem = TypeItem;
			int num4 = item;
			foreach (Match item4 in typeItem.Matches(text.Substring(num4, item2 - num4)))
			{
				if (!(Num(item4.Value, "Snow") > 0.0))
				{
					double num5 = Num(item4.Value, "Rain");
					if (num3 < 0.0)
					{
						num3 = num5;
					}
					if (num5 > 0.0)
					{
						num2++;
					}
					else
					{
						num++;
					}
				}
			}
		}
		string item3;
		if (num2 == 0 && num > 0)
		{
			item3 = "off";
		}
		else
		{
			item3 = ((num == 0 && num2 > 0) ? "always" : "game");
		}
		return (Mode: item3, Amount: Math.Max(0.0, num3));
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

	private static double[]? Attrs(string xml, string element)
	{
		Match match = Regex.Match(xml, "<" + element + "\\b([^>]*)/>");
		if (!match.Success)
		{
			return null;
		}
		List<double> list = new List<double>();
		string[] xyzw = Xyzw;
		foreach (string text in xyzw)
		{
			Match match2 = Regex.Match(match.Groups[1].Value, "\\b" + text + "=\"([^\"]*)\"");
			if (!match2.Success)
			{
				break;
			}
			list.Add(double.Parse(match2.Groups[1].Value, Inv));
		}
		return list.ToArray();
	}

	private static string SetAttrs(string xml, string element, double[] values)
	{
		string value = string.Join(" ", values.Select((double v, int i) => Xyzw[i] + "=\"" + v.ToString("0.000000", Inv) + "\""));
		Regex regex = new Regex("<" + element + "\\b[^>]*/>");
		if (!regex.IsMatch(xml))
		{
			return xml;
		}
		return regex.Replace(xml, $"<{element} {value} />", 1);
	}
}
