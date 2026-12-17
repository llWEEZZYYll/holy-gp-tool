using System;
using System.Collections.Generic;
using System.Linq;

namespace HolyGP.Timecycle;

internal static class NaturalLight
{
	private static readonly string[] Lights = new string[4] { "light_dir_col", "light_directional_amb_col", "light_natural_amb_down_col", "light_natural_amb_up_col" };

	private static readonly string[] Tints = new string[2] { "postfx_correct_col", "postfx_shift_col" };

	private static readonly double[] Hours13 = new double[13]
	{
		0.0, 5.0, 6.0, 7.0, 9.0, 12.0, 16.0, 17.0, 18.0, 19.0,
		20.0, 21.0, 22.0
	};

	private static double[] Hours(int n)
	{
		if (n != 13)
		{
			return (from i in Enumerable.Range(0, n)
				select (double)i * 24.0 / (double)n).ToArray();
		}
		return Hours13;
	}

	private static double Lum(double[] c)
	{
		return 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];
	}

	private static double[] Natural(double hour)
	{
		double[] array = new double[3] { 1.0, 0.96, 0.9 };
		double[] array2 = new double[3] { 1.0, 0.84, 0.66 };
		double[] array3 = new double[3] { 0.86, 0.92, 1.0 };
		double num = Math.Max(Math.Exp(0.0 - Math.Pow((hour - 6.5) / 1.2, 2.0)), Math.Exp(0.0 - Math.Pow((hour - 19.0) / 1.3, 2.0)));
		double num2;
		if (hour >= 6.0 && hour <= 20.0)
		{
			num2 = 1.0;
		}
		else if (hour > 5.0 && hour < 6.0)
		{
			num2 = hour - 5.0;
		}
		else
		{
			num2 = ((hour > 20.0 && hour < 21.0) ? (21.0 - hour) : 0.0);
		}
		double[] array4 = new double[3];
		for (int i = 0; i < 3; i++)
		{
			array4[i] = array3[i] + (array[i] - array3[i]) * num2;
		}
		for (int j = 0; j < 3; j++)
		{
			array4[j] += (array2[j] - array4[j]) * num;
		}
		double l = Lum(array4);
		return array4.Select((double v) => v / l).ToArray();
	}

	public static int Apply(TimecycleDoc d, string cycle, string region, double strength)
	{
		strength = Math.Clamp(strength, 0.0, 1.0);
		double[] hours = Hours(d.Keyframes);
		return d.ApplyPerRegion(cycle, region, (TimecycleDoc.Region r) =>
		{
			Dictionary<string, double[]> dictionary = new Dictionary<string, double[]>();
			foreach (string stem in Lights.Concat(Tints))
			{
				TimecycleDoc.Variable[] array = new string[3] { "_r", "_g", "_b" }.Select((string c) => (!r.ByName.TryGetValue(stem + c, out TimecycleDoc.Variable value)) ? null : value).ToArray();
				if (!array.Any((TimecycleDoc.Variable v) => v == null))
				{
					double[][] array2 = new double[3][]
					{
						new double[d.Keyframes],
						new double[d.Keyframes],
						new double[d.Keyframes]
					};
					int t;
					for (t = 0; t < d.Keyframes; t++)
					{
						double[] array3 = array.Select((TimecycleDoc.Variable v) => v.Values[Math.Min(t, v.Values.Length - 1)]).ToArray();
						double[] array4;
						if (Tints.Contains(stem))
						{
							array4 = new double[3] { 1.0, 1.0, 1.0 };
						}
						else
						{
							double l = Lum(array3);
							array4 = (from v in Natural(hours[t])
								select v * l).ToArray();
						}
						for (int num = 0; num < 3; num++)
						{
							array2[num][t] = array3[num] + (array4[num] - array3[num]) * strength;
						}
					}
					for (int num2 = 0; num2 < 3; num2++)
					{
						dictionary[array[num2].Name] = array2[num2];
					}
				}
			}
			return dictionary;
		});
	}
}
