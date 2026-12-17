using System;
using System.Collections.Generic;
using System.Linq;

namespace HolyGP.Timecycle;

internal static class NightBrightness
{
	private static readonly string[] Exposure = new string[3] { "postfx_exposure", "postfx_exposure_min", "postfx_exposure_max" };

	private static readonly string[] SkyBrightness = new string[7] { "sky_hdr", "sky_sun_hdr", "sky_moon_iten", "sky_stars_iten", "sky_cloud_hdr", "fog_hdr", "fog_haze_hdr" };

	private static readonly double[] Hours13 = new double[13]
	{
		0.0, 5.0, 6.0, 7.0, 9.0, 12.0, 16.0, 17.0, 18.0, 19.0,
		20.0, 21.0, 22.0
	};

	private static double NightWeight(double hour)
	{
		if (!(hour >= 21.0) && !(hour < 4.5))
		{
			if ((!(hour >= 4.5) || !(hour < 5.5)) && (!(hour >= 19.5) || !(hour < 21.0)))
			{
				return 0.0;
			}
			return 0.5;
		}
		return 1.0;
	}

	private static double[] Hours(TimecycleDoc d)
	{
		if (d.Keyframes != 13)
		{
			return (from i in Enumerable.Range(0, d.Keyframes)
				select (double)i * 24.0 / (double)d.Keyframes).ToArray();
		}
		return Hours13;
	}

	public static int Apply(TimecycleDoc d, string cycle, string region, double stops, bool allTimes = false, bool keepSky = true)
	{
		double[] hours = Hours(d);
		int noon = Enumerable.Range(0, hours.Length).MinBy((int i) => Math.Abs(hours[i] - 12.0));
		return d.ApplyPerRegion(cycle, region, (TimecycleDoc.Region r) =>
		{
			Dictionary<string, double[]> dictionary = new Dictionary<string, double[]>();
			double[] moved = new double[d.Keyframes];
			string[] exposure = Exposure;
			foreach (string text in exposure)
			{
				if (r.ByName.TryGetValue(text, out TimecycleDoc.Variable value))
				{
					double[] array = new double[d.Keyframes];
					double num = value.Values[Math.Min(noon, value.Values.Length - 1)];
					for (int j = 0; j < d.Keyframes; j++)
					{
						double num2 = value.Values[Math.Min(j, value.Values.Length - 1)];
						double num3 = (allTimes ? 1.0 : NightWeight(hours[j]));
						array[j] = ((num3 == 0.0) ? num2 : (num + (stops - num) * num3));
						if (text == Exposure[0])
						{
							moved[j] = array[j] - num2;
						}
					}
					dictionary[text] = array;
				}
			}
			if (keepSky && r.ByName.ContainsKey(Exposure[0]))
			{
				foreach (var item3 in SkyRows(r, d.Keyframes, (int t) => 0.0 - moved[t]))
				{
					string item = item3.Name;
					double[] item2 = item3.Row;
					dictionary[item] = item2;
				}
			}
			return dictionary;
		});
	}

	public static int Sky(TimecycleDoc d, string cycle, string region, double stops, bool allTimes = false)
	{
		double[] hours = Hours(d);
		return d.ApplyPerRegion(cycle, region, (TimecycleDoc.Region r) => SkyRows(r, d.Keyframes, (int t) => stops * (allTimes ? 1.0 : NightWeight(hours[t]))).ToDictionary(((string Name, double[] Row) x) => x.Name, ((string Name, double[] Row) x) => x.Row));
	}

	private static IEnumerable<(string Name, double[] Row)> SkyRows(TimecycleDoc.Region r, int keyframes, Func<int, double> stopsAt)
	{
		string[] skyBrightness = SkyBrightness;
		foreach (string text in skyBrightness)
		{
			if (r.ByName.TryGetValue(text, out TimecycleDoc.Variable value))
			{
				double[] array = new double[keyframes];
				for (int j = 0; j < keyframes; j++)
				{
					array[j] = value.Values[Math.Min(j, value.Values.Length - 1)] * Math.Pow(2.0, stopsAt(j));
				}
				yield return (Name: text, Row: array);
			}
		}
	}
}
