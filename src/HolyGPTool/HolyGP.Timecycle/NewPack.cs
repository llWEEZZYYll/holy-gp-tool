using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace HolyGP.Timecycle;

internal static class NewPack
{
	public record Result(string Pack, string Citizen, string First, int Files);

	private const string Main = "w_extrasunny.xml";

	private static readonly Regex CycleName = new Regex("<cycle\\s+name=\"([^\"]*)\"");

	public static Result Create(string folder, string name, string mode, bool sameLook, string gta)
	{
		name = string.Concat(name.Trim().Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
		if (name.Length == 0)
		{
			throw new ArgumentException("Give the pack a name.");
		}
		if (!Directory.Exists(folder))
		{
			throw new DirectoryNotFoundException("That folder doesn't exist: " + folder);
		}
		string text = Path.Combine(folder, name);
		if (Directory.Exists(text) && Directory.EnumerateFileSystemEntries(text).Any())
		{
			throw new InvalidOperationException("There's already a folder called \"" + name + "\" there with files in it. Pick another name or place.");
		}
		IReadOnlyDictionary<string, byte[]> readOnlyDictionary = GameDefaults.WeatherFiles(gta);
		string text2 = Path.Combine(text, "citizen");
		string text3 = Path.Combine(text2, "common", "data", "timecycle");
		Directory.CreateDirectory(text3);
		bool flag = sameLook;
		bool flag2 = ((mode == "day" || mode == "night") ? true : false);
		sameLook = flag | flag2;
		string input = Decode(readOnlyDictionary["w_extrasunny.xml"]);
		foreach (var (path, bytes) in readOnlyDictionary.OrderBy((KeyValuePair<string, byte[]> x) => x.Key, StringComparer.OrdinalIgnoreCase))
		{
			string text5 = Decode(bytes);
			Match match = CycleName.Match(text5);
			string text6 = ((match != null && match.Success) ? match.Groups[1].Value : null);
			if (text6 == null)
			{
				continue;
			}
			string contents = (sameLook ? CycleName.Replace(input, "<cycle name=\"" + text6 + "\"", 1) : text5);
			string path2 = Path.Combine(text3, path);
			File.WriteAllText(path2, contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			if ((!(mode == "day") && !(mode == "night")) || 1 == 0)
			{
				continue;
			}
			TimecycleDoc doc = TimecycleDoc.Load(path2);
			TimeLock.Apply(doc, (mode == "day") ? 12 : 0);
			int col = ((mode == "day") ? 5 : 0);
			Dictionary<string, double[]> block = LightingPresets.Get(mode);
			doc.ApplyPerRegion(text6, "*", (TimecycleDoc.Region r) => r.Variables.Where((TimecycleDoc.Variable v) => block.TryGetValue(v.Name, out double[] value2) && value2.Length > col).ToDictionary((TimecycleDoc.Variable v) => v.Name, (TimecycleDoc.Variable v) => Enumerable.Repeat(block[v.Name][col], doc.Keyframes).ToArray()));
			doc.Save();
		}
		int num = Directory.GetFiles(text3, "w_*.xml").Length;
		if (num == 0)
		{
			throw new InvalidDataException("No weather files could be made from that GTA V install.");
		}
		IReadOnlyDictionary<string, byte[]> readOnlyDictionary2 = GameDefaults.LevelFiles(gta);
		string[] array2 = new string[2] { "weather.xml", "time.xml" };
		foreach (string text7 in array2)
		{
			if (readOnlyDictionary2.TryGetValue(text7, out var value))
			{
				InlineArray6<string> buffer = default;
				buffer[0] = text2;
				buffer[1] = "common";
				buffer[2] = "data";
				buffer[3] = "levels";
				buffer[4] = "gta5";
				buffer[5] = text7;
				string path3 = Path.Combine(buffer);
				Directory.CreateDirectory(Path.GetDirectoryName(path3));
				File.WriteAllBytes(path3, value);
			}
		}
		return new Result(text, text2, Path.Combine(text3, "w_extrasunny.xml"), num);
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
}
