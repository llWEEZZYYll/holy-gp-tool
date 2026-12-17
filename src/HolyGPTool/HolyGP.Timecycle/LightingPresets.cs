using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace HolyGP.Timecycle;

internal static class LightingPresets
{
	private static readonly Dictionary<string, Dictionary<string, double[]>> cache = new Dictionary<string, Dictionary<string, double[]>>();

	private static readonly Regex Line = new Regex("<(\\w+)>\\s*([-\\d.\\s]+?)\\s*</\\1>");

	public static Dictionary<string, double[]> Get(string preset)
	{
		string text;
		if (!(preset == "day"))
		{
			if (!(preset == "night"))
			{
				throw new ArgumentException("Unknown lighting preset " + preset);
			}
			text = "allnight-lighting.txt";
		}
		else
		{
			text = "allday-lighting.txt";
		}
		string text2 = text;
		lock (cache)
		{
			if (cache.TryGetValue(text2, out Dictionary<string, double[]> value))
			{
				return value;
			}
			using Stream stream = typeof(LightingPresets).Assembly.GetManifestResourceStream("presets/" + text2) ?? throw new InvalidOperationException("Missing preset " + text2);
			string input = new StreamReader(stream).ReadToEnd();
			Dictionary<string, double[]> dictionary = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);
			foreach (Match item in Line.Matches(input))
			{
				dictionary[item.Groups[1].Value] = (from v in item.Groups[2].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
					select double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
			}
			cache[text2] = dictionary;
			return dictionary;
		}
	}
}
