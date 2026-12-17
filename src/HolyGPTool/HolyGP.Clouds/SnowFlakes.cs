using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using HolyGP.Textures;
using HolyGP.Timecycle;

namespace HolyGP.Clouds;

internal static class SnowFlakes
{
	private const string File_ = "fxweather.ytd";

	private const string Picture = "snow";

	private const string OwnPack = "holy_snow";

	private static readonly string[] RenderFiles = new string[3] { "snowlight_render_drop.xml", "snowheavy_render_drop.xml", "blizzard_render_drop.xml" };

	private static readonly double[] GameLayout = new double[4] { 2.0, 2.0, 0.0, 3.0 };

	private static RpfFileEntry? FindIn(string archive)
	{
		return CloudRpf.Files(CloudRpf.Scan(archive)).FirstOrDefault((RpfFileEntry e) => e.Name.Equals("fxweather.ytd", StringComparison.OrdinalIgnoreCase));
	}

	public static object Info(string source)
	{
		RpfFileEntry rpfFileEntry = FindIn(source);
		if (rpfFileEntry == null)
		{
			return new
			{
				ok = true,
				found = false,
				width = 0,
				height = 0,
				format = (string)null,
				picture = (string)null
			};
		}
		TextureDoc textureDoc = TextureDoc.LoadFromArchive(rpfFileEntry);
		Texture texture = textureDoc.Textures.FirstOrDefault((Texture x) => x.Name.Equals("snow", StringComparison.OrdinalIgnoreCase));
		if (texture == null)
		{
			return new
			{
				ok = true,
				found = false,
				width = 0,
				height = 0,
				format = (string)null,
				picture = (string)null
			};
		}
		byte[] array = textureDoc.Png(texture, 256);
		return new
		{
			ok = true,
			found = true,
			width = (int)texture.Width,
			height = (int)texture.Height,
			format = TextureDoc.FormatName(texture.Format),
			picture = ((array == null) ? null : ("data:image/png;base64," + Convert.ToBase64String(array)))
		};
	}

	internal static byte[] GameFile(string gta, string fileName = "fxweather.ytd")
	{
		GameDefaults.WeatherFiles(gta);
		string[] array = new string[6]
		{
			Path.Combine("update", "update.rpf"),
			"x64a.rpf",
			"x64b.rpf",
			"x64c.rpf",
			"x64d.rpf",
			"x64e.rpf"
		};
		foreach (string text in array)
		{
			string text2 = Path.Combine(gta, text);
			RpfFileEntry hit;
			if (File.Exists(text2))
			{
				RpfFile rpfFile = new RpfFile(text2, text);
				rpfFile.ScanStructure(null, (string _) =>
				{
				});
				hit = null;
				Walk(rpfFile);
				if (hit != null)
				{
					byte[] data = hit.File.ExtractFile(hit) ?? throw new InvalidDataException("Couldn't read the game's weather textures.");
					return ResourceBuilder.AddResourceHeader((hit as RpfResourceFileEntry) ?? throw new InvalidDataException("The game's weather textures aren't a resource file."), ResourceBuilder.Compress(data));
				}
			}
			void Walk(RpfFile r)
			{
				foreach (RpfEntry item in r.AllEntries ?? new List<RpfEntry>())
				{
					if (hit == null && item is RpfFileEntry rpfFileEntry && rpfFileEntry.Path.EndsWith("\\textures\\" + fileName, StringComparison.OrdinalIgnoreCase))
					{
						hit = rpfFileEntry;
					}
				}
				foreach (RpfFile item2 in r.Children ?? new List<RpfFile>())
				{
					if (hit == null)
					{
						Walk(item2);
					}
				}
			}
		}
		throw new FileNotFoundException("Couldn't find the game's " + fileName + " in that GTA V install.");
	}

	public static object Use(string source, string pack, string gta)
	{
		TextureDoc textureDoc = TextureDoc.LoadFromArchive(FindIn(source) ?? throw new InvalidDataException("That archive has no weather textures (fxweather.ytd) with a snowflake picture in it."));
		Texture texture = textureDoc.Textures.FirstOrDefault((Texture x) => x.Name.Equals("snow", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException("That archive's weather textures have no snowflake picture (\"snow\") in them.");
		(Texture? Made, bool Single, bool Whitened) tuple = Prepare(textureDoc, texture);
		Texture item = tuple.Made;
		bool item2 = tuple.Single;
		bool item3 = tuple.Whitened;
		(string Target, string? Backup) tuple2 = Insert(pack, gta, item ?? texture);
		string item4 = tuple2.Target;
		string item5 = tuple2.Backup;
		List<string> layout = (item2 ? SetLayout(pack, gta, new double[4] { 1.0, 1.0, 0.0, 0.0 }) : new List<string>());
		return new
		{
			ok = true,
			target = item4,
			backup = item5,
			width = (int)texture.Width,
			height = (int)texture.Height,
			format = TextureDoc.FormatName(texture.Format),
			single = item2,
			whitened = item3,
			layout = layout
		};
	}

	public static object UsePicture(byte[] png, string pack, string gta, bool colourable = true)
	{
		Texture flake = FromPicture(png, colourable, out int w, out int h, out bool keyed, out byte[] preview);
		(string Target, string? Backup) tuple = Insert(pack, gta, flake);
		string item = tuple.Target;
		string item2 = tuple.Backup;
		List<string> layout = SetLayout(pack, gta, new double[4] { 1.0, 1.0, 0.0, 0.0 });
		return new
		{
			ok = true,
			target = item,
			backup = item2,
			width = w,
			height = h,
			keyed = keyed,
			layout = layout,
			colourable = colourable,
			picture = "data:image/png;base64," + Convert.ToBase64String(preview)
		};
	}

	public static object UsePictures(IReadOnlyList<byte[]> pngs, string pack, string gta, bool colourable = true)
	{
		if (pngs.Count == 0)
		{
			throw new ArgumentException("No pictures given.");
		}
		if (pngs.Count == 1)
		{
			return UsePicture(pngs[0], pack, gta, colourable);
		}
		if (pngs.Count > 4)
		{
			throw new ArgumentException("Up to 4 pictures - the game's snowflake grid has four squares.");
		}
		List<byte[]> list = pngs.Select((byte[] p) =>
		{
			FromPicture(p, colourable, out int _, out int _, out bool _, out byte[] preview);
			return preview;
		}).ToList();
		using Bitmap bitmap = new Bitmap(1024, 1024, PixelFormat.Format32bppArgb);
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.Clear(Color.Transparent);
			graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
			graphics.CompositingMode = CompositingMode.SourceCopy;
			for (int num = 0; num < 4; num++)
			{
				using Bitmap image = new Bitmap(new MemoryStream(list[num % list.Count]));
				graphics.DrawImage(image, num % 2 * 512, num / 2 * 512, 512, 512);
			}
		}
		byte[] array = new byte[4194304];
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, 1024, 1024), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		for (int num2 = 0; num2 < 1024; num2++)
		{
			Marshal.Copy(bitmapData.Scan0 + num2 * bitmapData.Stride, array, num2 * 1024 * 4, 4096);
		}
		bitmap.UnlockBits(bitmapData);
		(string Target, string? Backup) tuple = Insert(pack, gta, TextureDoc.Make(array, 1024, 1024, TextureFormat.D3DFMT_A8R8G8B8));
		string item = tuple.Target;
		string item2 = tuple.Backup;
		List<string> layout = SetLayout(pack, gta, GameLayout);
		return new
		{
			ok = true,
			target = item,
			backup = item2,
			pictures = pngs.Count,
			width = 1024,
			height = 1024,
			layout = layout,
			colourable = colourable,
			picture = "data:image/png;base64," + Convert.ToBase64String(TextureDoc.EncodePng(array, 1024, 1024))
		};
	}

	private static Texture FromPicture(byte[] png, bool colourable, out int w, out int h, out bool keyed, out byte[] preview)
	{
		using Bitmap bitmap = new Bitmap(new MemoryStream(png));
		double num = Math.Min(1.0, 1024.0 / (double)Math.Max(bitmap.Width, bitmap.Height));
		int num2 = Math.Max(4, (int)((double)bitmap.Width * num));
		int num3 = Math.Max(4, (int)((double)bitmap.Height * num));
		using Bitmap bitmap2 = new Bitmap(num2, num3, PixelFormat.Format32bppArgb);
		using (Graphics graphics = Graphics.FromImage(bitmap2))
		{
			graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
			graphics.Clear(Color.Transparent);
			graphics.DrawImage(bitmap, 0, 0, num2, num3);
		}
		byte[] array = new byte[num2 * num3 * 4];
		BitmapData bitmapData = bitmap2.LockBits(new Rectangle(0, 0, num2, num3), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		for (int i = 0; i < num3; i++)
		{
			Marshal.Copy(bitmapData.Scan0 + i * bitmapData.Stride, array, i * num2 * 4, num2 * 4);
		}
		bitmap2.UnlockBits(bitmapData);
		int num4 = num2 * num3;
		int num5 = 0;
		for (int j = 0; j < num4; j++)
		{
			if (array[j * 4 + 3] < 250)
			{
				num5++;
			}
		}
		keyed = (double)num5 < (double)num4 * 0.05;
		float[] array2 = new float[num4];
		for (int k = 0; k < num4; k++)
		{
			int num6 = k * 4;
			if (!keyed)
			{
				array2[k] = (float)(int)array[num6 + 3] / 255f;
				continue;
			}
			float num7 = Math.Clamp(((0.2126f * (float)(int)array[num6 + 2] + 0.7152f * (float)(int)array[num6 + 1] + 0.0722f * (float)(int)array[num6]) / 255f - 0.08f) / 0.32f, 0f, 1f);
			array2[k] = num7 * num7 * (3f - 2f * num7);
			if (array2[k] > 0.01f)
			{
				for (int l = 0; l < 3; l++)
				{
					array[num6 + l] = (byte)Math.Min(255f, (float)(int)array[num6 + l] / Math.Max(array2[k], 0.35f));
				}
			}
		}
		int num8 = Math.Max(2, Math.Max(num2, num3) / 180);
		bool[] array3 = new bool[num4];
		for (int m = 0; m < num4; m++)
		{
			array3[m] = array2[m] > 0.3f;
		}
		bool[] core = Grow(Shrink(array3, num2, num3, num8), num2, num3, num8);
		int[] label = new int[num4];
		List<int> list = new List<int> { 0 };
		Stack<int> stack = new Stack<int>();
		for (int n = 0; n < num4; n++)
		{
			if (!core[n] || label[n] != 0)
			{
				continue;
			}
			int id = list.Count;
			int num9 = 0;
			label[n] = id;
			stack.Push(n);
			while (stack.Count > 0)
			{
				int num10 = stack.Pop();
				num9++;
				int num11 = num10 % num2;
				int num12 = num10 / num2;
				if (num11 > 0)
				{
					Try(num10 - 1);
				}
				if (num11 < num2 - 1)
				{
					Try(num10 + 1);
				}
				if (num12 > 0)
				{
					Try(num10 - num2);
				}
				if (num12 < num3 - 1)
				{
					Try(num10 + num2);
				}
			}
			list.Add(num9);
			void Try(int q)
			{
				if (core[q] && label[q] == 0)
				{
					label[q] = id;
					stack.Push(q);
				}
			}
		}
		int num13 = list.Max();
		bool[] array4 = new bool[num4];
		for (int num14 = 0; num14 < num4; num14++)
		{
			array4[num14] = label[num14] > 0 && list[label[num14]] >= num13 / 5;
		}
		bool[] array5 = Grow(array4, num2, num3, num8 * 3);
		int num15 = num2;
		int num16 = num3;
		int num17 = -1;
		int num18 = -1;
		for (int num19 = 0; num19 < num4; num19++)
		{
			if (!array5[num19])
			{
				array2[num19] = 0f;
			}
			if (array2[num19] > 0.05f)
			{
				int val = num19 % num2;
				int val2 = num19 / num2;
				num15 = Math.Min(num15, val);
				num17 = Math.Max(num17, val);
				num16 = Math.Min(num16, val2);
				num18 = Math.Max(num18, val2);
			}
		}
		if (num17 < num15)
		{
			throw new InvalidDataException("Couldn't find a logo in that picture - it needs a shape on a see-through or dark background.");
		}
		int num20 = (int)Math.Ceiling((double)Math.Max(num17 - num15 + 1, num18 - num16 + 1) * 1.08);
		int num21 = Math.Max(16, Math.Min(512, num20)) / 4 * 4;
		double num22 = (double)num20 / (double)num21;
		int num23 = (num15 + num17) / 2;
		int num24 = (num16 + num18) / 2;
		byte[] array6 = new byte[num21 * num21 * 4];
		for (int num25 = 0; num25 < num21; num25++)
		{
			for (int num26 = 0; num26 < num21; num26++)
			{
				double num27 = (double)num23 - (double)num20 / 2.0 + (double)num26 * num22;
				double num28 = (double)num24 - (double)num20 / 2.0 + (double)num25 * num22;
				double num29 = 0.0;
				double num30 = 0.0;
				double num31 = 0.0;
				double num32 = 0.0;
				int num33 = 0;
				for (int num34 = (int)num28; num34 < (int)Math.Ceiling(num28 + num22); num34++)
				{
					for (int num35 = (int)num27; num35 < (int)Math.Ceiling(num27 + num22); num35++)
					{
						num33++;
						if (num35 >= 0 && num34 >= 0 && num35 < num2 && num34 < num3)
						{
							int num36 = num34 * num2 + num35;
							double num37 = array2[num36];
							num29 += num37;
							num32 += (double)(int)array[num36 * 4] * num37;
							num31 += (double)(int)array[num36 * 4 + 1] * num37;
							num30 += (double)(int)array[num36 * 4 + 2] * num37;
						}
					}
				}
				int num38 = (num25 * num21 + num26) * 4;
				double value = ((num33 > 0) ? (num29 / (double)num33) : 0.0);
				array6[num38] = (byte)((num29 > 0.0) ? Math.Min(255.0, num32 / num29) : 255.0);
				array6[num38 + 1] = (byte)((num29 > 0.0) ? Math.Min(255.0, num31 / num29) : 255.0);
				array6[num38 + 2] = (byte)((num29 > 0.0) ? Math.Min(255.0, num30 / num29) : 255.0);
				array6[num38 + 3] = (byte)Math.Round(Math.Clamp(value, 0.0, 1.0) * 255.0);
			}
		}
		w = (h = num21);
		if (colourable)
		{
			double num39 = 1.0;
			for (int num40 = 0; num40 < num21 * num21; num40++)
			{
				if (array6[num40 * 4 + 3] > 64)
				{
					num39 = Math.Max(num39, 0.2126 * (double)(int)array6[num40 * 4 + 2] + 0.7152 * (double)(int)array6[num40 * 4 + 1] + 0.0722 * (double)(int)array6[num40 * 4]);
				}
			}
			for (int num41 = 0; num41 < num21 * num21; num41++)
			{
				int num42 = num41 * 4;
				double value2 = ((num39 < 24.0) ? 1.0 : ((0.2126 * (double)(int)array6[num42 + 2] + 0.7152 * (double)(int)array6[num42 + 1] + 0.0722 * (double)(int)array6[num42]) / num39));
				byte b = (byte)Math.Clamp((int)Math.Round(255.0 * Math.Pow(Math.Clamp(value2, 0.0, 1.0), 0.6)), 0, 255);
				array6[num42] = (array6[num42 + 1] = (array6[num42 + 2] = b));
			}
		}
		preview = TextureDoc.EncodePng(array6, num21, num21);
		return TextureDoc.Make(array6, num21, num21, TextureFormat.D3DFMT_A8R8G8B8);
	}

	private static bool[] Shrink(bool[] m, int w, int h, int r)
	{
		return Window(m, w, h, r, all: true);
	}

	private static bool[] Grow(bool[] m, int w, int h, int r)
	{
		return Window(m, w, h, r, all: false);
	}

	private static bool[] Window(bool[] m, int w, int h, int r, bool all)
	{
		int[] array = new int[(w + 1) * (h + 1)];
		for (int i = 0; i < h; i++)
		{
			int num = 0;
			for (int j = 0; j < w; j++)
			{
				num += (m[i * w + j] ? 1 : 0);
				array[(i + 1) * (w + 1) + j + 1] = array[i * (w + 1) + j + 1] + num;
			}
		}
		bool[] array2 = new bool[w * h];
		for (int k = 0; k < h; k++)
		{
			for (int l = 0; l < w; l++)
			{
				int num2 = Math.Max(0, l - r);
				int num3 = Math.Max(0, k - r);
				int num4 = Math.Min(w, l + r + 1);
				int num5 = Math.Min(h, k + r + 1);
				int num6 = array[num5 * (w + 1) + num4] - array[num3 * (w + 1) + num4] - array[num5 * (w + 1) + num2] + array[num3 * (w + 1) + num2];
				array2[k * w + l] = (all ? (num6 == (num4 - num2) * (num5 - num3)) : (num6 > 0));
			}
		}
		return array2;
	}

	private static (string Target, string? Backup) Insert(string pack, string gta, Texture flake)
	{
		return PutGameTexture(pack, gta, "fxweather.ytd", "snow", flake, fresh: true);
	}

	internal static (string Target, string? Backup) PutGameTexture(string pack, string gta, string fileName, string texture, Texture tex, bool fresh)
	{
		string target = null;
		string path = Path.Combine(pack, "mods");
		if (Directory.Exists(path))
		{
			foreach (string item2 in Directory.GetFiles(path, "*.rpf").OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
			{
				try
				{
					if (Find(item2) != null)
					{
						target = item2;
						break;
					}
				}
				catch
				{
				}
			}
		}
		if (target == null)
		{
			target = FlakesArchive(pack);
		}
		if (target == null)
		{
			(string Path, bool Exists) tuple = CloudRpf.PackArchive(pack);
			var (text, _) = tuple;
			if (tuple.Exists)
			{
				target = text;
			}
		}
		byte[] game = null;
		if (target == null)
		{
			game = GameFile(gta, fileName);
			target = Path.Combine(pack, "mods", "holy_snow.rpf");
			BuildMod(target, "holy_snow", fileName, game);
		}
		string item = Backups.Keep(target);
		CloudRpf.Guarded(target, () =>
		{
			RpfFileEntry rpfFileEntry = Find(target);
			if ((rpfFileEntry == null) | fresh)
			{
				if (game == null)
				{
					game = GameFile(gta, fileName);
				}
				RpfFile.CreateFile(rpfFileEntry?.Parent ?? FindIn(target)?.Parent ?? CloudRpf.Files(CloudRpf.Scan(target)).FirstOrDefault((RpfFileEntry e) => CloudRpf.KindOf(e.Name) != "other")?.Parent ?? throw new InvalidDataException("The pack's archive has nothing to put " + fileName + " beside."), fileName, game);
			}
			TextureDoc textureDoc = TextureDoc.LoadFromArchive(Find(target) ?? throw new InvalidDataException(fileName + " didn't go into the pack."));
			textureDoc.ReplaceWith(texture, tex);
			textureDoc.SaveToArchive();
		});
		return (Target: target, Backup: item);
		RpfFileEntry? Find(string archive)
		{
			return CloudRpf.Files(CloudRpf.Scan(archive)).FirstOrDefault((RpfFileEntry e) => e.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase));
		}
	}

	public static object Export(string pack, string zipPath, string name)
	{
		name = new string((from c in name.ToLowerInvariant()
			where char.IsLetterOrDigit(c) || c == '_'
			select c).ToArray());
		if (name.Length == 0)
		{
			name = "holy_snow";
		}
		string text = FlakesArchive(pack);
		byte[] ytd = CloudRpf.Stored(((text != null) ? FindIn(text) : null) ?? throw new InvalidOperationException("This pack has no snowflake picture of its own to export - put one in first (Use a picture… or Use flakes from a snow pack…)."));
		string text2 = Path.Combine(Path.GetTempPath(), "holy-snow-export-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text2);
		try
		{
			string text3 = Path.Combine(text2, name + ".rpf");
			BuildMod(text3, name, ytd);
			string path = Path.Combine(pack, "citizen", "common", "data");
			List<(string, string)> list = new List<(string, string)> { (text3, "mods/" + name + ".rpf") };
			string path2 = Path.Combine(path, "levels", "gta5", "weather");
			string[] array = new string[5] { "snowlight_render_drop.xml", "snowlight_emitter_drop.xml", "snowheavy_render_drop.xml", "snowheavy_render_ground.xml", "blizzard_render_drop.xml" };
			foreach (string text4 in array)
			{
				if (File.Exists(Path.Combine(path2, text4)))
				{
					list.Add((Path.Combine(path2, text4), "citizen/common/data/levels/gta5/weather/" + text4));
				}
			}
			string text5 = Path.Combine(path, "levels", "gta5", "weather.xml");
			string text6 = null;
			if (File.Exists(text5))
			{
				list.Add((text5, "citizen/common/data/levels/gta5/weather.xml"));
				Match match = Regex.Match(File.ReadAllText(text5), "<WeatherTypes>.*?<TimeCycleFilename>\\s*([^<]*?)\\s*</TimeCycleFilename>", RegexOptions.Singleline);
				if (match != null && match.Success)
				{
					string file = match.Groups[1].Value.Replace('\\', '/').Split('/').Last();
					string text7 = (Directory.Exists(Path.Combine(path, "timecycle")) ? Directory.GetFiles(Path.Combine(path, "timecycle")).FirstOrDefault((string f) => Path.GetFileName(f).Equals(file, StringComparison.OrdinalIgnoreCase)) : null);
					if (text7 != null)
					{
						list.Add((text7, "citizen/common/data/timecycle/" + Path.GetFileName(text7)));
						text6 = Path.GetFileName(text7);
					}
				}
			}
			string text8 = Path.Combine(text2, "How to install.txt");
			File.WriteAllText(text8, string.Join("\r\n", new string[11]
			{
				"Snow made with Holy GP Tool",
				"",
				"1. Close FiveM.",
				"2. Copy the mods and citizen folders from this zip into your FiveM.app folder",
				"   (%localappdata%\\FiveM\\FiveM.app). Say yes to replacing files.",
				"3. Start FiveM.",
				"",
				"mods\\" + name + ".rpf holds the snowflake picture.",
				"citizen\\...\\weather\\ holds how the flakes look and fall.",
				"weather.xml" + ((text6 != null) ? (" and timecycle\\" + text6) : "") + " make the weather SNOWLIGHT - falling snow only shows in that weather.",
				"Keep a copy of your own weather.xml first if you want to go back."
			}));
			list.Add((text8, "How to install.txt"));
			Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(zipPath)));
			if (File.Exists(zipPath))
			{
				File.Delete(zipPath);
			}
			using (ZipArchive destination = ZipFile.Open(zipPath, ZipArchiveMode.Create))
			{
				foreach (var (sourceFileName, entryName) in list)
				{
					destination.CreateEntryFromFile(sourceFileName, entryName);
				}
			}
			return new
			{
				ok = true,
				path = zipPath,
				name = name,
				files = list.Select(((string From, string To) f) => f.To).ToList()
			};
		}
		finally
		{
			try
			{
				Directory.Delete(text2, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static void BuildMod(string rpfPath, string name, byte[] ytd)
	{
		BuildMod(rpfPath, name, "fxweather.ytd", ytd);
	}

	private static void BuildMod(string rpfPath, string name, string fileName, byte[] ytd)
	{
		string directoryName = Path.GetDirectoryName(Path.GetFullPath(rpfPath));
		Directory.CreateDirectory(directoryName);
		if (File.Exists(rpfPath))
		{
			Backups.Keep(rpfPath);
			File.Delete(rpfPath);
		}
		string text = Path.Combine(directoryName, "build-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			RpfFile.CreateFile(RpfFile.CreateNew(text, "inner.rpf").Root, fileName, ytd);
			RpfFile rpfFile = RpfFile.CreateNew(text, "pack.rpf");
			RpfFile.CreateFile(rpfFile.Root, "content.xml", Xml(new string[8]
			{
				"<CDataFileMgr__ContentsOfDataFileXml>",
				" <dataFiles>",
				"  <Item>",
				"   <filename>mod_" + name + ":/%PLATFORM%/" + name + ".rpf</filename>",
				"   <fileType>RPF_FILE</fileType>",
				"  </Item>",
				" </dataFiles>",
				"</CDataFileMgr__ContentsOfDataFileXml>"
			}));
			RpfFile.CreateFile(rpfFile.Root, "setup2.xml", Xml(new string[3]
			{
				"<SSetupData>",
				" <deviceName>mod_" + name + "</deviceName>",
				"</SSetupData>"
			}));
			RpfFile.CreateFile(RpfFile.CreateDirectory(rpfFile.Root, "x64"), name + ".rpf", File.ReadAllBytes(Path.Combine(text, "inner.rpf")));
			RpfFile rpfFile2 = RpfFile.CreateNew(directoryName, Path.GetFileName(rpfPath));
			RpfFile.CreateFile(rpfFile2.Root, "assembly.xml", Xml(new string[15]
			{
				"<package version=\"2.1\" id=\"{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}\" target=\"Five\">",
				" <metadata>",
				"  <name>" + name + "</name>",
				"  <version><major>1</major><minor>0</minor></version>",
				"  <author><displayName>Holy GP Tool</displayName></author>",
				"  <description><![CDATA[Custom snowflakes.]]></description>",
				" </metadata>",
				" <colors>",
				"  <headerBackground useBlackTextColor=\"true\">$ffffffff</headerBackground>",
				"  <iconBackground>$ffffffff</iconBackground>",
				" </colors>",
				" <content>",
				"  <add source=\"" + name + ".rpf\">update\\x64\\dlcpacks\\" + name + "\\dlc.rpf</add>",
				" </content>",
				"</package>"
			}));
			RpfFile.CreateFile(RpfFile.CreateDirectory(rpfFile2.Root, "content"), name + ".rpf", File.ReadAllBytes(Path.Combine(text, "pack.rpf")));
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
		List<string> list = CloudRpf.Verify(rpfPath);
		if (list != null && list.Count > 0)
		{
			throw new InvalidDataException("The snow pack didn't come out sound (" + string.Join("; ", list.Take(3)) + ").");
		}
		static byte[] Xml(params string[] lines)
		{
			return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n" + string.Join("\r\n", lines) + "\r\n");
		}
	}

	private static string? FlakesArchive(string pack)
	{
		string text = Path.Combine(pack, "mods");
		if (!Directory.Exists(text))
		{
			return null;
		}
		string text2 = Path.Combine(text, "holy_snow.rpf");
		foreach (string item in new string[1] { text2 }.Concat(Directory.GetFiles(text, "*.rpf").OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase)))
		{
			try
			{
				if (File.Exists(item) && FindIn(item) != null)
				{
					return item;
				}
			}
			catch
			{
			}
		}
		return null;
	}

	private static (Texture? Made, bool Single, bool Whitened) Prepare(TextureDoc doc, Texture flake)
	{
		byte[] array = doc.Png(flake, 8192);
		if (array == null)
		{
			return (Made: null, Single: false, Whitened: false);
		}
		using Bitmap bitmap = new Bitmap(new MemoryStream(array));
		int num = bitmap.Width;
		int num2 = bitmap.Height;
		Rectangle rect = new Rectangle(0, 0, num, num2);
		BitmapData bitmapData = bitmap.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
		byte[] array2 = new byte[num * num2 * 4];
		for (int i = 0; i < num2; i++)
		{
			Marshal.Copy(bitmapData.Scan0 + i * bitmapData.Stride, array2, i * num * 4, num * 4);
		}
		int num3 = 0;
		int num4 = 0;
		int num5 = 0;
		for (int j = 0; j < num * num2; j++)
		{
			if (array2[j * 4 + 3] >= 32)
			{
				num3++;
				if (Math.Max(array2[j * 4], Math.Max(array2[j * 4 + 1], array2[j * 4 + 2])) > 40)
				{
					num4++;
				}
			}
		}
		for (int k = 0; k < num; k++)
		{
			if (array2[(num2 / 2 * num + k) * 4 + 3] > 64)
			{
				num5++;
			}
		}
		for (int l = 0; l < num2; l++)
		{
			if (array2[(l * num + num / 2) * 4 + 3] > 64)
			{
				num5++;
			}
		}
		bool flag = (double)num5 > (double)(num + num2) * 0.02;
		bool flag2 = num3 > 0 && (double)num4 < (double)num3 * 0.05;
		bitmap.UnlockBits(bitmapData);
		bool flag3 = false;
		if (flag)
		{
			int num6 = num;
			int num7 = num2;
			int num8 = -1;
			int num9 = -1;
			for (int m = 0; m < num2; m++)
			{
				for (int n = 0; n < num; n++)
				{
					if (array2[(m * num + n) * 4 + 3] > 16)
					{
						num6 = Math.Min(num6, n);
						num8 = Math.Max(num8, n);
						num7 = Math.Min(num7, m);
						num9 = Math.Max(num9, m);
					}
				}
			}
			if (num8 >= num6)
			{
				int num10 = (int)Math.Ceiling((double)Math.Max(num8 - num6 + 1, num9 - num7 + 1) * 1.12);
				num10 = (num10 + 3) / 4 * 4;
				if ((double)num10 < (double)Math.Min(num, num2) * 0.8)
				{
					int num11 = (num6 + num8) / 2;
					int num12 = (num7 + num9) / 2;
					int num13 = num11 - num10 / 2;
					int num14 = num12 - num10 / 2;
					byte[] array3 = new byte[num10 * num10 * 4];
					for (int num15 = 0; num15 < num10; num15++)
					{
						for (int num16 = 0; num16 < num10; num16++)
						{
							int num17 = num13 + num16;
							int num18 = num14 + num15;
							int num19 = (num15 * num10 + num16) * 4;
							if (num17 < 0 || num18 < 0 || num17 >= num || num18 >= num2)
							{
								int num20 = num19 + 1;
								byte b;
								array3[num19 + 2] = (b = byte.MaxValue);
								array3[num19] = (array3[num20] = b);
							}
							else
							{
								Buffer.BlockCopy(array2, (num18 * num + num17) * 4, array3, num19, 4);
							}
						}
					}
					array2 = array3;
					num = (num2 = num10);
					flag3 = true;
				}
			}
		}
		if (!flag2 && !flag3)
		{
			return (Made: null, Single: flag, Whitened: false);
		}
		if (flag2)
		{
			for (int num21 = 0; num21 < num * num2; num21++)
			{
				byte[] array4 = array2;
				int num22 = num21 * 4;
				byte[] array5 = array2;
				int num23 = num21 * 4 + 1;
				byte b;
				array2[num21 * 4 + 2] = (b = byte.MaxValue);
				array4[num22] = (array5[num23] = b);
			}
		}
		return (Made: TextureDoc.Make(array2, num, num2, TextureFormat.D3DFMT_A8R8G8B8), Single: flag, Whitened: flag2);
	}

	private static List<string> SetLayout(string pack, string? gta, double[] layout)
	{
		InlineArray7<string> buffer = default;
		buffer[0] = pack;
		buffer[1] = "citizen";
		buffer[2] = "common";
		buffer[3] = "data";
		buffer[4] = "levels";
		buffer[5] = "gta5";
		buffer[6] = "weather";
		string text = Path.Combine(buffer);
		List<string> list = new List<string>();
		Regex regex = new Regex("<textureRowsColsStartEnd\\b[^>]*/>");
		string[] renderFiles = RenderFiles;
		foreach (string text2 in renderFiles)
		{
			string text3 = Path.Combine(text, text2);
			string text4 = (File.Exists(text3) ? File.ReadAllText(text3) : null);
			if (text4 == null && text2 == RenderFiles[0] && gta != null && GameDefaults.LevelFiles(gta).TryGetValue("weather\\" + text2, out byte[] value))
			{
				text4 = Encoding.UTF8.GetString(value).TrimStart('\ufeff');
			}
			if (text4 == null || !regex.IsMatch(text4))
			{
				continue;
			}
			CultureInfo invariantCulture = CultureInfo.InvariantCulture;
			string replacement = $"<textureRowsColsStartEnd x=\"{layout[0].ToString("0.000000", invariantCulture)}\" y=\"{layout[1].ToString("0.000000", invariantCulture)}\" z=\"{layout[2].ToString("0.000000", invariantCulture)}\" w=\"{layout[3].ToString("0.000000", invariantCulture)}\" />";
			string text5 = regex.Replace(text4, replacement, 1);
			if (!(text5 == text4))
			{
				Directory.CreateDirectory(text);
				if (File.Exists(text3))
				{
					Backups.Keep(text3);
				}
				File.WriteAllText(text3, text5, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
				list.Add(text2);
			}
		}
		return list;
	}

	/// <summary>A fully see-through snowflake picture: flakes still "fall" but nothing is drawn.</summary>
	internal static Texture Clear(int w, int h)
	{
		w = Math.Clamp(w, 4, 256) / 4 * 4;
		h = Math.Clamp(h, 4, 256) / 4 * 4;
		return TextureDoc.Make(new byte[w * h * 4], w, h, TextureFormat.D3DFMT_A8R8G8B8);
	}

	/// <summary>
	/// Makes the snowflake picture in every archive in a mods folder fully see-through, whatever colour
	/// it was (a red flake from another pack included). Returns the archives changed.
	/// </summary>
	public static List<string> HideAll(string modsDir)
	{
		var done = new List<string>();
		if (!Directory.Exists(modsDir)) return done;
		foreach (string rpf in Directory.GetFiles(modsDir, "*.rpf").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
		{
			try
			{
				RpfFileEntry? hit = FindIn(rpf);
				if (hit == null) continue;
				Texture? pic = TextureDoc.LoadFromArchive(hit).Textures.FirstOrDefault(x => x.Name.Equals(Picture, StringComparison.OrdinalIgnoreCase));
				if (pic == null) continue;
				int w = pic.Width, h = pic.Height;
				Backups.Keep(rpf);
				CloudRpf.Guarded(rpf, () =>
				{
					TextureDoc doc = TextureDoc.LoadFromArchive(FindIn(rpf) ?? throw new InvalidDataException("fxweather.ytd went missing."));
					doc.ReplaceWith(Picture, Clear(w, h));
					doc.SaveToArchive();
				});
				done.Add(Path.GetFileName(rpf));
			}
			catch (Exception ex)
			{
				done.Add(Path.GetFileName(rpf) + " (couldn't change it: " + ex.Message + ")");
			}
		}
		return done;
	}

	/// <summary>Puts the game's weather textures in the pack with a see-through snowflake picture.</summary>
	public static string HideWithGame(string pack, string gta)
	{
		return PutGameTexture(pack, gta, File_, Picture, Clear(64, 64), fresh: true).Target;
	}

	public static object Remove(string pack)
	{
		string target = FlakesArchive(pack);
		if (target == null)
		{
			return new
			{
				ok = true,
				removed = false
			};
		}
		Backups.Keep(target);
		if (Path.GetFileNameWithoutExtension(target).Equals("holy_snow", StringComparison.OrdinalIgnoreCase))
		{
			File.Delete(target);
		}
		else
		{
			CloudRpf.Guarded(target, () =>
			{
				RpfFile.DeleteEntry(FindIn(target));
			});
		}
		SetLayout(pack, null, GameLayout);
		return new
		{
			ok = true,
			removed = true
		};
	}

	public static bool InPack(string pack)
	{
		try
		{
			return FlakesArchive(pack) != null;
		}
		catch
		{
			return false;
		}
	}
}
