using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using HolyGP.Clouds;

namespace HolyGP.Timecycle;

internal static class Snow
{
	public record Options(double[] Rgb, double Opacity, double Size, double Amount, double Density = 1.0, double Fall = 1.0, double Spin = 1.0, double Drift = 1.0, double Far = 1.0);

	private const double GameFar = 100.0;

	private const string Emitter = "snowlight_emitter_drop.xml";

	private const double GameBoxArea = 250.0;

	private const double GameGravity = -0.5;

	private const double GameSpin = 5.0;

	private const double GameWander = 0.1;

	private const double GameWind = 1.0;

	private const string Flakes = "snowlight_render_drop.xml";

	private const string Mist = "snowheavy_render_ground.xml";

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static readonly Regex CycleName = new Regex("<cycle\\s+name=\"([^\"]*)\"");

	private static readonly string[] Xyzw = new string[4] { "x", "y", "z", "w" };

	private static string DataDir(string timecycle)
	{
		string? path = Path.GetDirectoryName(Path.GetFullPath(timecycle)) ?? "";
		if (!Path.GetFileName(path).Equals("timecycle", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException("Snow is added to a pack, so the timecycle has to be inside one: …\\citizen\\common\\data\\timecycle. Open the pack's timecycle (or make a pack with New pack) first.");
		}
		return Path.GetDirectoryName(path);
	}

	private static string WeatherXml(string data)
	{
		return Path.Combine(data, "levels", "gta5", "weather.xml");
	}

	private static string EffectDir(string data)
	{
		return Path.Combine(data, "levels", "gta5", "weather");
	}

	public static object Info(string timecycle)
	{
		string text;
		try
		{
			text = DataDir(timecycle);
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
		string path = Path.Combine(EffectDir(text), "snowlight_render_drop.xml");
		double[] array = null;
		double? opacity = null;
		double? size = null;
		if (File.Exists(path))
		{
			string xml = File.ReadAllText(path);
			double[] array2 = Attrs(xml, "colour");
			if (array2 != null && array2.Length >= 4)
			{
				array = new double[3]
				{
					array2[0],
					array2[1],
					array2[2]
				};
				opacity = array2[3];
			}
			double[] array3 = Attrs(xml, "sizeMinMax");
			if (array3 != null && array3.Length >= 1)
			{
				size = array3[0] / 0.025;
			}
		}
		double? density = null;
		double? fall = null;
		double? spin = null;
		double? drift = null;
		double? far = null;
		string path2 = Path.Combine(EffectDir(text), "snowlight_emitter_drop.xml");
		if (File.Exists(path2))
		{
			double[] array4 = Attrs(File.ReadAllText(path2), "boxSize");
			if (array4 != null && array4.Length >= 2 && array4[0] * array4[1] > 0.0)
			{
				density = 250.0 / (array4[0] * array4[1]);
			}
		}
		if (File.Exists(path2))
		{
			double[] array5 = Attrs(File.ReadAllText(path2), "velocityMax");
			if (array5 != null && array5.Length >= 1)
			{
				drift = Math.Abs(array5[0]) / 0.1;
			}
		}
		if (File.Exists(path))
		{
			double[] array6 = Attrs(File.ReadAllText(path), "rotSpeedMinMax");
			if (array6 != null && array6.Length >= 2)
			{
				spin = Math.Abs(array6[1]) / 5.0;
			}
		}
		if (File.Exists(path))
		{
			double[] array7 = Attrs(File.ReadAllText(path), "fadeNearFar");
			if (array7 != null && array7.Length >= 2)
			{
				far = array7[1] / 100.0;
			}
		}
		bool snowing = false;
		double? num = null;
		string usedFile = null;
		bool ownList = false;
		string path3 = WeatherXml(text);
		if (File.Exists(path3))
		{
			string text2 = File.ReadAllText(path3);
			Match match = Regex.Match(text2, "<Name>\\s*VFX_SNOW_LIGHT_DROP\\s*</Name>.*?<gravity\\s+value=\"([^\"]+)\"", RegexOptions.Singleline);
			if (match != null && match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.Float, Inv, out var result) && result < 0.0)
			{
				fall = result / -0.5;
			}
			Match match2 = Regex.Match(text2, "<Item>\\s*<Name>\\s*SNOWLIGHT\\s*</Name>.*?</Item>", RegexOptions.Singleline);
			int count = Regex.Matches(TypesSection(text2), "<Name>").Count;
			ownList = true;
			Match match3 = Regex.Match(Regex.Replace(TypesSection(text2), "<!--.*?-->", "", RegexOptions.Singleline), "<TimeCycleFilename>\\s*([^<]*?)\\s*</TimeCycleFilename>");
			if (match3.Success)
			{
				usedFile = match3.Groups[1].Value.Replace('\\', '/').Split('/').Last();
			}
			if (match2.Success)
			{
				Match match4 = Regex.Match(match2.Value, "<Snow\\s+value=\"([^\"]+)\"");
				if (match4.Success)
				{
					num = double.Parse(match4.Groups[1].Value, Inv);
				}
				snowing = count == 1 && num > 0.0;
			}
		}
		return new
		{
			ok = true,
			inPack = true,
			hasTimecycle = File.Exists(Path.Combine(text, "timecycle", "w_snowlight.xml")),
			hasFlakes = (array != null),
			snowing = snowing,
			rgb = array,
			opacity = opacity,
			size = size,
			amount = num,
			ownList = ownList,
			usedFile = usedFile,
			density = density,
			fall = fall,
			spin = spin,
			drift = drift,
			far = far,
			pack = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(text))),
			customFlakes = SnowFlakes.InPack(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(text))))
		};
	}

	public static object Apply(string timecycle, string gta, Options o)
	{
		if (o.Rgb.Length != 3)
		{
			throw new ArgumentException("The snow colour needs red, green and blue.");
		}
		string text = DataDir(timecycle);
		IReadOnlyDictionary<string, byte[]> readOnlyDictionary = GameDefaults.LevelFiles(gta);
		if (!readOnlyDictionary.TryGetValue("weather.xml", out var value) || !readOnlyDictionary.TryGetValue("weather\\snowlight_render_drop.xml", out var value2))
		{
			throw new InvalidDataException("Couldn't read the game's default snow files from that GTA V install.");
		}
		List<string> list = new List<string>();
		string text2 = File.ReadAllText(timecycle);
		if (!CycleName.IsMatch(text2))
		{
			throw new InvalidDataException("That file isn't a weather timecycle.");
		}
		UTF8Encoding encoding = new UTF8Encoding(text2.StartsWith('\ufeff'));
		string text3 = CycleName.Replace(text2, "<cycle name=\"SNOWLIGHT\"", 1);
		string text4 = WeatherXml(text);
		string text5;
		string text6;
		if (File.Exists(text4))
		{
			text5 = ConvertOwn(File.ReadAllText(text4), Decode(value), Path.GetFileName(timecycle), o.Amount);
			text6 = timecycle;
			if (text3 != text2)
			{
				Keep(timecycle);
				File.WriteAllText(timecycle, text3, encoding);
				list.Add("timecycle\\" + Path.GetFileName(timecycle));
			}
		}
		else
		{
			text5 = SnowOnly(Decode(value), o.Amount);
			text6 = Path.Combine(text, "timecycle", "w_snowlight.xml");
			if (!string.Equals(Path.GetFullPath(timecycle), Path.GetFullPath(text6), StringComparison.OrdinalIgnoreCase) || text3 != text2)
			{
				Keep(text6);
				File.WriteAllText(text6, text3, encoding);
				list.Add("timecycle\\w_snowlight.xml");
			}
		}
		Match match = Regex.Match(text5, "<Item>\\s*<Name>\\s*VFX_SNOW_LIGHT_DROP\\s*</Name>.*?</Item>", RegexOptions.Singleline);
		if (match.Success)
		{
			string text7 = (-0.5 * Math.Clamp(o.Fall, 0.1, 6.0)).ToString("0.000000", Inv);
			string input = Regex.Replace(match.Value, "(<gravity\\s+value=\")[^\"]*(\")", "${1}" + text7 + "${2}");
			string text8 = Math.Clamp(1.0 * o.Drift, 0.0, 3.0).ToString("0.000000", Inv);
			input = Regex.Replace(input, "(<windInfluence\\s+value=\")[^\"]*(\")", "${1}" + text8 + "${2}");
			text5 = text5.Substring(0, match.Index) + input + text5.Substring(match.Index + match.Length);
		}
		Match match2 = Regex.Match(text5, "<Item>\\s*<Name>\\s*SNOWLIGHT\\s*</Name>.*?</Item>", RegexOptions.Singleline);
		if (match2.Success)
		{
			double num = Math.Clamp(o.Drift, 0.0, 4.0);
			string input2 = Regex.Replace(match2.Value, "(<WindMin\\s+value=\")[^\"]*(\")", "${1}" + (0.1 * num).ToString("0.000000", Inv) + "${2}");
			input2 = Regex.Replace(input2, "(<WindMax\\s+value=\")[^\"]*(\")", "${1}" + (0.4 * num).ToString("0.000000", Inv) + "${2}");
			text5 = text5.Substring(0, match2.Index) + input2 + text5.Substring(match2.Index + match2.Length);
		}
		Directory.CreateDirectory(Path.GetDirectoryName(text4));
		Keep(text4);
		File.WriteAllText(text4, text5, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		list.Add("levels\\gta5\\weather.xml");
		string text9 = EffectDir(text);
		Directory.CreateDirectory(text9);
		string text10 = Path.Combine(text9, "snowlight_render_drop.xml");
		string xml = (File.Exists(text10) ? File.ReadAllText(text10) : Decode(value2));
		double[] array = Attrs(Decode(value2), "sizeMinMax");
		xml = SetAttrs(xml, "colour", new double[4]
		{
			o.Rgb[0],
			o.Rgb[1],
			o.Rgb[2],
			Math.Clamp(o.Opacity, 0.0, 1.0)
		});
		double[] array2 = Attrs(xml, "fadeNearFar");
		if (array2 != null && array2.Length >= 2)
		{
			xml = SetAttrs(xml, "fadeNearFar", new double[2]
			{
				array2[0],
				100.0 * Math.Clamp(o.Far, 0.1, 2.0)
			});
		}
		if (Attrs(xml, "rotSpeedMinMax") != null)
		{
			double num2 = 5.0 * Math.Clamp(o.Spin, 0.0, 6.0);
			xml = SetAttrs(xml, "rotSpeedMinMax", new double[2]
			{
				0.0 - num2,
				num2
			});
		}
		if (array != null && Attrs(xml, "sizeMinMax") != null)
		{
			xml = SetAttrs(xml, "sizeMinMax", array.Select((double v) => v * Math.Clamp(o.Size, 0.1, 20.0)).ToArray());
		}
		Keep(text10);
		File.WriteAllText(text10, xml, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		list.Add("levels\\gta5\\weather\\snowlight_render_drop.xml");
		if (readOnlyDictionary.TryGetValue("weather\\snowlight_emitter_drop.xml", out var value3))
		{
			string text11 = Path.Combine(text9, "snowlight_emitter_drop.xml");
			string text12 = Decode(value3);
			string xml2 = (File.Exists(text11) ? File.ReadAllText(text11) : text12);
			double[] array3 = Attrs(text12, "boxSize");
			double[] array4 = Attrs(text12, "boxCentreOffset");
			if (array3 != null && array3.Length == 3 && array4 != null && array4.Length == 3 && Attrs(xml2, "boxSize") != null && Attrs(xml2, "boxCentreOffset") != null)
			{
				double num3 = 1.0 / Math.Sqrt(Math.Clamp(o.Density, 0.25, 6.0));
				xml2 = SetAttrs(xml2, "boxSize", new double[3]
				{
					array3[0] * num3,
					array3[1] * num3,
					array3[2]
				});
				xml2 = SetAttrs(xml2, "boxCentreOffset", new double[3]
				{
					array4[0],
					array4[1] * num3,
					array4[2]
				});
				double[] array5 = Attrs(text12, "velocityMin");
				if (array5 != null && array5.Length == 3)
				{
					double[] array6 = Attrs(text12, "velocityMax");
					if (array6 != null && array6.Length == 3 && Attrs(xml2, "velocityMin") != null && Attrs(xml2, "velocityMax") != null)
					{
						double num4 = Math.Clamp(o.Drift, 0.0, 6.0);
						xml2 = SetAttrs(xml2, "velocityMin", new double[3]
						{
							array5[0] * num4,
							array5[1] * num4,
							array5[2]
						});
						xml2 = SetAttrs(xml2, "velocityMax", new double[3]
						{
							array6[0] * num4,
							array6[1] * num4,
							array6[2]
						});
					}
				}
				Keep(text11);
				File.WriteAllText(text11, xml2, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				list.Add("levels\\gta5\\weather\\snowlight_emitter_drop.xml");
			}
		}
		string text13 = Path.Combine(text9, "snowheavy_render_ground.xml");
		if (Regex.IsMatch(TypesSection(text5), "<GroundSettingName>\\s*VFX_SNOW_HEAVY_GROUND\\s*</GroundSettingName>") && (File.Exists(text13) || readOnlyDictionary.ContainsKey("weather\\snowheavy_render_ground.xml")))
		{
			string xml3 = (File.Exists(text13) ? File.ReadAllText(text13) : Decode(readOnlyDictionary["weather\\snowheavy_render_ground.xml"]));
			double[] array7 = Attrs(xml3, "colour");
			if (array7 != null && array7.Length >= 4)
			{
				xml3 = SetAttrs(xml3, "colour", new double[4]
				{
					o.Rgb[0] * 0.85,
					o.Rgb[1] * 0.85,
					o.Rgb[2] * 0.85,
					array7[3]
				});
				Keep(text13);
				File.WriteAllText(text13, xml3, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				list.Add("levels\\gta5\\weather\\snowheavy_render_ground.xml");
			}
		}
		return new
		{
			ok = true,
			timecycle = text6,
			data = text,
			written = list,
			ownList = (text6 == timecycle)
		};
	}

	private static string ConvertOwn(string xml, string gameXml, string timecycleFile, double amount)
	{
		int num = xml.IndexOf("<WeatherTypes>", StringComparison.OrdinalIgnoreCase);
		int num2 = xml.IndexOf("</WeatherTypes>", StringComparison.OrdinalIgnoreCase);
		if (num < 0 || num2 < num)
		{
			throw new InvalidDataException("This pack's weather.xml has no weather list in it.");
		}
		int num3 = num;
		List<string> list = (from m in Regex.Matches(Regex.Replace(xml.Substring(num3, num2 - num3), "<!--.*?-->", "", RegexOptions.Singleline), "<Item>.*?</Item>", RegexOptions.Singleline)
			select m.Value).ToList();
		if (list.Count == 0)
		{
			throw new InvalidDataException("This pack's weather.xml has no weathers in it.");
		}
		string text = list.FirstOrDefault((string i) => FileOf(i).Equals(timecycleFile, StringComparison.OrdinalIgnoreCase)) ?? list[0];
		amount = Math.Clamp(amount, 0.0, 1.0);
		text = Set(text, "Name", "SNOWLIGHT", attr: false);
		text = Set(text, "Snow", amount.ToString("0.000000", Inv), attr: true);
		text = Set(text, "SnowMist", (amount * 2.0 / 3.0).ToString("0.000000", Inv), attr: true);
		text = Set(text, "DropSettingName", "VFX_SNOW_LIGHT_DROP", attr: false);
		if (!FileOf(text).Equals(timecycleFile, StringComparison.OrdinalIgnoreCase))
		{
			text = Set(text, "TimeCycleFilename", "COMMON:/DATA/TIMECYCLE/" + timecycleFile, attr: false);
		}
		string text2 = xml.Substring(0, num) + "<WeatherTypes>\n  " + text + "\n  " + xml.Substring(num2);
		if (!Regex.IsMatch(text2, "<Name>\\s*VFX_SNOW_LIGHT_DROP\\s*</Name>"))
		{
			Match match = Regex.Match(gameXml, "<Item>\\s*<Name>\\s*VFX_SNOW_LIGHT_DROP\\s*</Name>.*?</Item>", RegexOptions.Singleline);
			int num4 = text2.IndexOf("</WeatherGpuFx>", StringComparison.OrdinalIgnoreCase);
			if (!match.Success || num4 < 0)
			{
				throw new InvalidDataException("This pack's weather.xml has no snow effect and none could be added.");
			}
			text2 = text2.Substring(0, num4) + match.Value + "\n  " + text2.Substring(num4);
		}
		int num5 = text2.IndexOf("<WeatherCycles>", StringComparison.OrdinalIgnoreCase);
		int num6 = text2.IndexOf("</WeatherCycles>", StringComparison.OrdinalIgnoreCase);
		if (num5 >= 0 && num6 > num5)
		{
			text2 = text2.Substring(0, num5) + "<WeatherCycles>\n    <Item>\n      <CycleName>SNOWLIGHT</CycleName>\n      <TimeMult value=\"1\"/>\n    </Item>\n  " + text2.Substring(num6);
		}
		return text2;
		static string FileOf(string item)
		{
			Match match2 = Regex.Match(item, "<TimeCycleFilename>\\s*([^<]*?)\\s*</TimeCycleFilename>");
			if (match2 == null || !match2.Success)
			{
				return "";
			}
			return match2.Groups[1].Value.Replace('\\', '/').Split('/').Last();
		}
		static string Set(string input, string element, string value, bool attr)
		{
			Regex regex = (attr ? new Regex("(<" + element + "\\s+value=\")[^\"]*(\")") : new Regex("(<" + element + ">)[^<]*(</" + element + ">)"));
			if (regex.IsMatch(input))
			{
				return regex.Replace(input, "${1}" + value + "${2}", 1);
			}
			string text3 = (attr ? $"<{element} value=\"{value}\"/>" : $"<{element}>{value}</{element}>");
			return Regex.Replace(input, "(</Name>)", "$1\n    " + text3, RegexOptions.None, TimeSpan.FromSeconds(2L));
		}
	}

	public static object Remove(string timecycle)
	{
		string text = DataDir(timecycle);
		string text2 = WeatherXml(text);
		int weathers = ZeroWeatherList(text2);
		string directoryName = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(text)));
		bool flag = SnowFlakes.InPack(directoryName);
		if (flag)
		{
			SnowFlakes.Remove(directoryName);
		}
		return new
		{
			ok = true,
			weathers = weathers,
			flakes = flag,
			hasList = File.Exists(text2)
		};
	}

	/// <summary>Takes the snow out of every snowy weather in one weather list. Returns how many weathers changed.</summary>
	internal static int ZeroWeatherList(string text2)
	{
		int weathers = 0;
		if (File.Exists(text2))
		{
			string text3 = File.ReadAllText(text2);
			int num = text3.IndexOf("<WeatherTypes>", StringComparison.OrdinalIgnoreCase);
			int num2 = text3.IndexOf("</WeatherTypes>", StringComparison.OrdinalIgnoreCase);
			if (num >= 0 && num2 > num)
			{
				int num3 = num;
				string text4 = string.Concat(str1: Regex.Replace(text3.Substring(num3, num2 - num3), "<Item>.*?</Item>", (Match m) =>
				{
					string value = m.Value;
					Match match = Regex.Match(value, "<Snow\\s+value=\"([^\"]*)\"");
					if ((!match.Success || !double.TryParse(match.Groups[1].Value, NumberStyles.Float, Inv, out var result) || !(result > 0.0)) && !Regex.IsMatch(value, "<DropSettingName>\\s*(VFX_SNOW|BLIZZARD)", RegexOptions.IgnoreCase))
					{
						return value;
					}
					weathers++;
					value = Regex.Replace(value, "(<Snow\\s+value=\")[^\"]*(\")", "${1}0.000000${2}");
					value = Regex.Replace(value, "(<SnowMist\\s+value=\")[^\"]*(\")", "${1}0.000000${2}");
					value = Regex.Replace(value, "(<DropSettingName>)\\s*(VFX_SNOW[^<]*|BLIZZARD[^<]*)\\s*(</DropSettingName>)", "${1}-${3}", RegexOptions.IgnoreCase);
					value = Regex.Replace(value, "(<MistSettingName>)\\s*(VFX_SNOW[^<]*|BLIZZARD[^<]*)\\s*(</MistSettingName>)", "${1}-${3}", RegexOptions.IgnoreCase);
					return Regex.Replace(value, "(<GroundSettingName>)\\s*(VFX_SNOW[^<]*|BLIZZARD[^<]*)\\s*(</GroundSettingName>)", "${1}-${3}", RegexOptions.IgnoreCase);
				}, RegexOptions.Singleline), str0: text3.Substring(0, num), str2: text3.Substring(num2));
				if (text4 != text3)
				{
					Keep(text2);
					File.WriteAllText(text2, text4, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				}
			}
		}
		return weathers;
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

	private static string SnowOnly(string xml, double amount)
	{
		int num = xml.IndexOf("<WeatherTypes>", StringComparison.OrdinalIgnoreCase);
		int num2 = xml.IndexOf("</WeatherTypes>", StringComparison.OrdinalIgnoreCase);
		int num3 = xml.IndexOf("<WeatherCycles>", StringComparison.OrdinalIgnoreCase);
		int num4 = xml.IndexOf("</WeatherCycles>", StringComparison.OrdinalIgnoreCase);
		if (num < 0 || num2 < num || num3 < num2 || num4 < num3)
		{
			throw new InvalidDataException("The game's weather list isn't laid out as expected.");
		}
		int num5 = num;
		Match match = Regex.Match(xml.Substring(num5, num2 - num5), "<Item>\\s*<Name>\\s*SNOWLIGHT\\s*</Name>.*?</Item>", RegexOptions.Singleline);
		if (!match.Success)
		{
			throw new InvalidDataException("The game's weather list has no SNOWLIGHT weather.");
		}
		string value = match.Value;
		amount = Math.Clamp(amount, 0.0, 1.0);
		value = Regex.Replace(value, "(<Snow\\s+value=\")[^\"]*(\")", "${1}" + amount.ToString("0.000000", Inv) + "${2}");
		value = Regex.Replace(value, "(<SnowMist\\s+value=\")[^\"]*(\")", "${1}" + (amount * 2.0 / 3.0).ToString("0.000000", Inv) + "${2}");
		value = Regex.Replace(value, "<!--.*?-->\\s*", "", RegexOptions.Singleline);
		string[] array = new string[7]
		{
			xml.Substring(0, num),
			"<WeatherTypes>\n  ",
			value,
			"\n  ",
			null,
			null,
			null
		};
		num5 = num2;
		array[4] = xml.Substring(num5, num3 - num5);
		array[5] = "<WeatherCycles>\n    <Item>\n      <CycleName>SNOWLIGHT</CycleName>\n      <TimeMult value=\"1\"/>\n    </Item>\n  ";
		array[6] = xml.Substring(num4);
		return string.Concat(array);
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
			throw new InvalidDataException("The snow file has no <" + element + "> line.");
		}
		return regex.Replace(xml, $"<{element} {value} />", 1);
	}
}
