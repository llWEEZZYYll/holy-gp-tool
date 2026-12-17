using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using HolyGP.Textures;

namespace HolyGP.Clouds;

internal static class SkyMoon
{
	private const string File_ = "skydome.ytd";

	private const string Moon = "moon-new";

	private const int Size = 1024;

	private static readonly string[] LookKeys = new string[5] { "sky_moon_disc_size", "sky_moon_iten", "sky_moon_col_r", "sky_moon_col_g", "sky_moon_col_b" };

	public static object UsePicture(byte[] png, string pack, string gta)
	{
		(byte[] Px, int Side) tuple = Prepare(png, out var cleared);
		byte[] item = tuple.Px;
		int item2 = tuple.Side;
		Texture tex = TextureDoc.Make(item, item2, item2, TextureFormat.D3DFMT_A8R8G8B8);
		var (target, backup) = SnowFlakes.PutGameTexture(pack, gta, "skydome.ytd", "moon-new", tex, fresh: false);
		return new
		{
			ok = true,
			target = target,
			backup = backup,
			size = item2,
			cleared = cleared,
			picture = "data:image/png;base64," + Convert.ToBase64String(TextureDoc.EncodePng(item, item2, item2))
		};
	}

	public static object Remove(string pack, string gta)
	{
		string text = Path.Combine(Path.GetTempPath(), "holy-moon-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			RpfFile.CreateFile(RpfFile.CreateNew(text, "game.rpf").Root, "skydome.ytd", SnowFlakes.GameFile(gta, "skydome.ytd"));
			Texture tex = TextureDoc.LoadFromArchive(CloudRpf.Files(CloudRpf.Scan(Path.Combine(text, "game.rpf"))).First((RpfFileEntry e) => e.Name.Equals("skydome.ytd", StringComparison.OrdinalIgnoreCase))).Textures.First((Texture t) => t.Name.Equals("moon-new", StringComparison.OrdinalIgnoreCase));
			var (target, backup) = SnowFlakes.PutGameTexture(pack, gta, "skydome.ytd", "moon-new", tex, fresh: false);
			return new
			{
				ok = true,
				target = target,
				backup = backup
			};
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static string Store(string data)
	{
		string text = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(data).ToLowerInvariant()))).Substring(0, 16);
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HolyGP", "moon-look", text + ".json");
	}

	private static List<string> UsedCycles(string data)
	{
		string path = Path.Combine(data, "timecycle");
		if (!Directory.Exists(path))
		{
			return new List<string>();
		}
		List<string> source = (from f in Directory.GetFiles(path, "*.xml")
			where File.ReadAllText(f).Contains("<timecycle_keyframe_data")
			select f).ToList();
		string path2 = Path.Combine(data, "levels", "gta5", "weather.xml");
		if (!File.Exists(path2))
		{
			return source.Where((string f) => Path.GetFileName(f).StartsWith("w_", StringComparison.OrdinalIgnoreCase)).ToList();
		}
		string text = File.ReadAllText(path2);
		int num = text.IndexOf("<WeatherTypes", StringComparison.OrdinalIgnoreCase);
		int num2 = text.IndexOf("</WeatherTypes>", StringComparison.OrdinalIgnoreCase);
		string text2;
		if (num < 0 || num2 <= num)
		{
			text2 = "";
		}
		else
		{
			int num3 = num;
			text2 = Regex.Replace(text.Substring(num3, num2 - num3), "<!--.*?-->", "", RegexOptions.Singleline);
		}
		string input = text2;
		HashSet<string> names = (from m in Regex.Matches(input, "<TimeCycleFilename>\\s*([^<]+?)\\s*</TimeCycleFilename>")
			select m.Groups[1].Value.Replace('\\', '/').Split('/').Last()).ToHashSet(StringComparer.OrdinalIgnoreCase);
		return source.Where((string f) => names.Contains(Path.GetFileName(f))).ToList();
	}

	public static object Look(string pack, double size, double bright, bool ownColours, bool hideByDay)
	{
		string data = Path.Combine(pack, "citizen", "common", "data");
		List<string> list = UsedCycles(data);
		if (list.Count == 0)
		{
			throw new InvalidOperationException("This pack has no weather files (citizen\\common\\data\\timecycle) for the moon settings to go in.");
		}
		string path = Store(data);
		Dictionary<string, Dictionary<string, List<string>>> dictionary = (File.Exists(path) ? (JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, List<string>>>>(File.ReadAllText(path)) ?? new Dictionary<string, Dictionary<string, List<string>>>()) : new Dictionary<string, Dictionary<string, List<string>>>());
		int[] hours = StarsByDay.Hours(data);
		CultureInfo inv = CultureInfo.InvariantCulture;
		int num = 0;
		foreach (string item in list)
		{
			string key = Path.GetFileName(item).ToLowerInvariant();
			string text = File.ReadAllText(item);
			if (!dictionary.TryGetValue(key, out var value))
			{
				value = (dictionary[key] = new Dictionary<string, List<string>>());
			}
			string text2 = text;
			string[] lookKeys = LookKeys;
			foreach (string key2 in lookKeys)
			{
				Regex regex = new Regex("<" + key2 + ">([^<]*)</" + key2 + ">");
				List<string> list2 = (from m in regex.Matches(text2)
					select m.Groups[1].Value).ToList();
				if (list2.Count == 0)
				{
					continue;
				}
				if (!value.ContainsKey(key2))
				{
					value[key2] = list2;
				}
				List<string> was = value[key2];
				int i2 = 0;
				text2 = regex.Replace(text2, (Match m) =>
				{
					double[] orig = (from v in ((i2 < was.Count) ? was[i2] : m.Groups[1].Value).Split(new char[4] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
						select double.Parse(v, inv)).ToArray();
					i2++;
					IEnumerable<double> source = orig.Select((double v, int c) =>
					{
						string text3 = key2;
						if (text3 == "sky_moon_disc_size")
						{
							return v * size;
						}
						return (text3 == "sky_moon_iten") ? (v * bright * ((hideByDay && orig.Length == hours.Length) ? StarsByDay.At(hours[c]) : 1.0)) : (ownColours ? 1.0 : v);
					});
					return string.Concat(new string[7]
					{
						"<",
						key2,
						">",
						string.Concat(source.Select((double v) => " " + v.ToString("0.0000", inv))),
						"</",
						key2,
						">"
					});
				});
			}
			if (!(text2 == text))
			{
				Backups.Keep(item);
				File.WriteAllText(item, text2, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				num++;
			}
		}
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		File.WriteAllText(path, JsonSerializer.Serialize(dictionary));
		return new
		{
			ok = true,
			files = num,
			size = size,
			bright = bright,
			ownColours = ownColours,
			hideByDay = hideByDay
		};
	}

	private static (byte[] Px, int Side) Prepare(byte[] png, out bool cleared)
	{
		using Bitmap bitmap = new Bitmap(new MemoryStream(png));
		double num = Math.Min(1.0, 2048.0 / (double)Math.Max(bitmap.Width, bitmap.Height));
		int num2 = Math.Max(4, (int)((double)bitmap.Width * num));
		int num3 = Math.Max(4, (int)((double)bitmap.Height * num));
		using Bitmap bitmap2 = new Bitmap(num2, num3, PixelFormat.Format32bppArgb);
		using (Graphics graphics = Graphics.FromImage(bitmap2))
		{
			graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
			graphics.Clear(Color.Transparent);
			graphics.DrawImage(bitmap, 0, 0, num2, num3);
		}
		byte[] px = new byte[num2 * num3 * 4];
		BitmapData bitmapData = bitmap2.LockBits(new Rectangle(0, 0, num2, num3), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		for (int i = 0; i < num3; i++)
		{
			Marshal.Copy(bitmapData.Scan0 + i * bitmapData.Stride, px, i * num2 * 4, num2 * 4);
		}
		bitmap2.UnlockBits(bitmapData);
		int num4 = num2 * num3;
		int num5 = 0;
		for (int j = 0; j < num4; j++)
		{
			if (px[j * 4 + 3] < 250)
			{
				num5++;
			}
		}
		cleared = (double)num5 < (double)num4 * 0.05;
		bool[] bg;
		Stack<int> stack;
		if (cleared)
		{
			bg = new bool[num4];
			stack = new Stack<int>();
			for (int k = 0; k < num2; k++)
			{
				Seed(k);
				Seed((num3 - 1) * num2 + k);
			}
			for (int l = 0; l < num3; l++)
			{
				Seed(l * num2);
				Seed(l * num2 + num2 - 1);
			}
			while (stack.Count > 0)
			{
				int num6 = stack.Pop();
				int num7 = num6 % num2;
				int num8 = num6 / num2;
				if (num7 > 0)
				{
					Seed(num6 - 1);
				}
				if (num7 < num2 - 1)
				{
					Seed(num6 + 1);
				}
				if (num8 > 0)
				{
					Seed(num6 - num2);
				}
				if (num8 < num3 - 1)
				{
					Seed(num6 + num2);
				}
			}
			for (int m = 0; m < num4; m++)
			{
				if (bg[m])
				{
					px[m * 4 + 3] = 0;
					continue;
				}
				int num9 = m % num2;
				int num10 = m / num2;
				int num11 = 0;
				if (num9 > 0 && bg[m - 1])
				{
					num11++;
				}
				if (num9 < num2 - 1 && bg[m + 1])
				{
					num11++;
				}
				if (num10 > 0 && bg[m - num2])
				{
					num11++;
				}
				if (num10 < num3 - 1 && bg[m + num2])
				{
					num11++;
				}
				px[m * 4 + 3] = (byte)((num11 > 0) ? 150u : 255u);
			}
		}
		int num12 = num2;
		int num13 = num3;
		int num14 = -1;
		int num15 = -1;
		for (int n = 0; n < num4; n++)
		{
			if (px[n * 4 + 3] > 16)
			{
				int val = n % num2;
				int val2 = n / num2;
				num12 = Math.Min(num12, val);
				num14 = Math.Max(num14, val);
				num13 = Math.Min(num13, val2);
				num15 = Math.Max(num15, val2);
			}
		}
		if (num14 < num12)
		{
			throw new InvalidDataException("Couldn't find a moon in that picture - it came out empty once its background was taken out.");
		}
		int num16 = (int)Math.Ceiling((double)Math.Max(num14 - num12 + 1, num15 - num13 + 1) * 1.04);
		double num17 = (double)num16 / 1024.0;
		int num18 = (num12 + num14) / 2;
		int num19 = (num13 + num15) / 2;
		byte[] array = new byte[4194304];
		for (int num20 = 0; num20 < 1024; num20++)
		{
			for (int num21 = 0; num21 < 1024; num21++)
			{
				double num22 = (double)num18 - (double)num16 / 2.0 + (double)num21 * num17;
				double num23 = (double)num19 - (double)num16 / 2.0 + (double)num20 * num17;
				double num24 = 0.0;
				double num25 = 0.0;
				double num26 = 0.0;
				double num27 = 0.0;
				int num28 = 0;
				for (int num29 = (int)Math.Floor(num23); num29 < (int)Math.Ceiling(num23 + Math.Max(1.0, num17)); num29++)
				{
					for (int num30 = (int)Math.Floor(num22); num30 < (int)Math.Ceiling(num22 + Math.Max(1.0, num17)); num30++)
					{
						num28++;
						if (num30 >= 0 && num29 >= 0 && num30 < num2 && num29 < num3)
						{
							int num31 = (num29 * num2 + num30) * 4;
							double num32 = (double)(int)px[num31 + 3] / 255.0;
							num24 += num32;
							num27 += (double)(int)px[num31] * num32;
							num26 += (double)(int)px[num31 + 1] * num32;
							num25 += (double)(int)px[num31 + 2] * num32;
						}
					}
				}
				int num33 = (num20 * 1024 + num21) * 4;
				array[num33] = (byte)((num24 > 0.0) ? (num27 / num24) : 0.0);
				array[num33 + 1] = (byte)((num24 > 0.0) ? (num26 / num24) : 0.0);
				array[num33 + 2] = (byte)((num24 > 0.0) ? (num25 / num24) : 0.0);
				array[num33 + 3] = (byte)Math.Round(Math.Clamp((num28 > 0) ? (num24 / (double)num28) : 0.0, 0.0, 1.0) * 255.0);
			}
		}
		return (Px: array, Side: 1024);
		bool Bg(int num34)
		{
			int val3 = px[num34 * 4];
			int val4 = px[num34 * 4 + 1];
			byte val5 = px[num34 * 4 + 2];
			int num35 = Math.Max(val5, Math.Max(val4, val3));
			int num36 = Math.Min(val5, Math.Min(val4, val3));
			if (num35 - num36 < 20)
			{
				return num35 >= 185;
			}
			return false;
		}
		void Seed(int num34)
		{
			if (!bg[num34] && Bg(num34))
			{
				bg[num34] = true;
				stack.Push(num34);
			}
		}
	}
}
