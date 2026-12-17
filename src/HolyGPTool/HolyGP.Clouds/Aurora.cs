using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using CodeWalker.GameFiles;
using HolyGP.Textures;

namespace HolyGP.Clouds;

internal static class Aurora
{
	public sealed record Look(string Mode, double[] A, double[] B, double Bright);

	private const int Grid = 8;

	private static string ModsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM", "FiveM.app", "mods");

	private static (RpfFileEntry Entry, TextureDoc Doc) Open(RpfArchive a)
	{
		RpfFileEntry? rpfFileEntry = a.Ytds.FirstOrDefault((RpfFileEntry x) => x.Name.Equals("aurora.ytd", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException("That RPF has no aurora.ytd, so it isn't a Northern Lights sky pack.");
		TextureDoc textureDoc = TextureDoc.LoadFromArchive(rpfFileEntry);
		if (textureDoc.Textures.Count == 0)
		{
			throw new InvalidDataException("aurora.ytd in that RPF has no pictures in it.");
		}
		return (Entry: rpfFileEntry, Doc: textureDoc);
	}

	private static (byte[] Px, int W, int H) Decode(byte[] png)
	{
		using Bitmap bitmap = new Bitmap(new MemoryStream(png));
		byte[] array = new byte[bitmap.Width * bitmap.Height * 4];
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		for (int i = 0; i < bitmap.Height; i++)
		{
			Marshal.Copy(bitmapData.Scan0 + i * bitmapData.Stride, array, i * bitmap.Width * 4, bitmap.Width * 4);
		}
		bitmap.UnlockBits(bitmapData);
		return (Px: array, W: bitmap.Width, H: bitmap.Height);
	}

	private static byte[] Encode(byte[] px, int w, int h, int outW = 0, int outH = 0)
	{
		using Bitmap bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
		for (int i = 0; i < h; i++)
		{
			Marshal.Copy(px, i * w * 4, bitmapData.Scan0 + i * bitmapData.Stride, w * 4);
		}
		bitmap.UnlockBits(bitmapData);
		using MemoryStream memoryStream = new MemoryStream();
		if (outW > 0 && (outW != w || outH != h))
		{
			using Bitmap bitmap2 = new Bitmap(outW, outH, PixelFormat.Format32bppArgb);
			using (Graphics graphics = Graphics.FromImage(bitmap2))
			{
				graphics.InterpolationMode = InterpolationMode.HighQualityBilinear;
				graphics.Clear(Color.Transparent);
				graphics.DrawImage(bitmap, 0, 0, outW, outH);
			}
			bitmap2.Save(memoryStream, ImageFormat.Png);
		}
		else
		{
			bitmap.Save(memoryStream, ImageFormat.Png);
		}
		return memoryStream.ToArray();
	}

	public static object Pictures(string rpf)
	{
		TextureDoc item = Open(RpfArchive.Open(rpf)).Doc;
		List<object> list = new List<object>();
		foreach (Texture texture in item.Textures)
		{
			byte[] array = item.Png(texture, 16384);
			if (array != null)
			{
				(byte[] Px, int W, int H) tuple = Decode(array);
				byte[] item2 = tuple.Px;
				int item3 = tuple.W;
				int item4 = tuple.H;
				int num = Math.Min(1024, item3);
				int outH = Math.Max(1, item4 * num / item3);
				list.Add(new
				{
					name = texture.Name,
					width = item3,
					height = item4,
					picture = "data:image/png;base64," + Convert.ToBase64String(Encode(item2, item3, item4, num, outH))
				});
			}
		}
		return new
		{
			ok = true,
			pictures = list
		};
	}

	private static double Smooth(double t)
	{
		t = Math.Clamp(t, 0.0, 1.0);
		return t * t * (3.0 - 2.0 * t);
	}

	public static void Recolour(byte[] px, int w, int h, Look o, string part)
	{
		int num = w / 8;
		int num2 = h / 8;
		for (int i = 0; i < h; i++)
		{
			for (int j = 0; j < w; j++)
			{
				int num3 = (i * w + j) * 4;
				double num4 = (double)(int)Math.Max(px[num3], Math.Max(px[num3 + 1], px[num3 + 2])) / 255.0;
				if (num4 <= 0.0 && px[num3 + 3] == 0)
				{
					continue;
				}
				string mode = o.Mode;
				double num5;
				if (mode == "across")
				{
					if (part == "left")
					{
						num5 = 0.0;
					}
					else
					{
						num5 = ((part == "right") ? 1.0 : ((double)(j % num) / (double)num));
					}
				}
				else
				{
					num5 = ((!(mode == "height")) ? 0.0 : (1.0 - (double)(i % num2) / (double)num2));
				}
				double num6 = num5;
				num6 = Smooth((o.Mode == "height") ? ((num6 - 0.15) / 0.7) : num6);
				for (int k = 0; k < 3; k++)
				{
					double num7 = o.A[2 - k] * (1.0 - num6) + o.B[2 - k] * num6;
					px[num3 + k] = (byte)Math.Clamp((int)Math.Round(255.0 * num7 * num4 * o.Bright), 0, 255);
				}
			}
		}
	}

	private static string PartOf(string name)
	{
		if (!name.Contains("l_end", StringComparison.OrdinalIgnoreCase) && !name.Contains("left", StringComparison.OrdinalIgnoreCase))
		{
			if (!name.Contains("r_end", StringComparison.OrdinalIgnoreCase) && !name.Contains("right", StringComparison.OrdinalIgnoreCase))
			{
				return "main";
			}
			return "right";
		}
		return "left";
	}

	public static object Make(string src, string dest, Look o)
	{
		if (!File.Exists(src))
		{
			throw new FileNotFoundException("That RPF isn't there any more: " + src);
		}
		string text = Path.Combine(Path.GetTempPath(), "holygp-aurora-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".rpf");
		File.Copy(src, text, overwrite: true);
		List<string> list = new List<string>();
		try
		{
			TextureDoc item = Open(RpfArchive.Open(text)).Doc;
			int num = 0;
			foreach (Texture item2 in item.Textures.ToList())
			{
				byte[] array = item.Png(item2, 16384);
				if (array != null)
				{
					var (px, w, h) = Decode(array);
					Recolour(px, w, h, o, PartOf(item2.Name));
					string text2 = Path.Combine(Path.GetTempPath(), "holygp-aurora-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".png");
					File.WriteAllBytes(text2, Encode(px, w, h));
					list.Add(text2);
					item.Replace(item2.Name, text2, TextureDoc.ImportFormat.SameAsOriginal, matchSize: true);
					num++;
				}
			}
			item.SaveToArchive();
			List<string> list2 = CloudRpf.Verify(text);
			if (list2 != null && list2.Count > 0)
			{
				throw new InvalidDataException("The new RPF didn't come out sound (" + string.Join("; ", list2.Take(3)) + "), so it wasn't kept.");
			}
			Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dest)));
			if (File.Exists(dest))
			{
				Backups.Keep(dest);
			}
			File.Copy(text, dest, overwrite: true);
			return new
			{
				ok = true,
				rpf = dest,
				textures = num
			};
		}
		finally
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
			foreach (string item3 in list)
			{
				try
				{
					File.Delete(item3);
				}
				catch
				{
				}
			}
		}
	}

	public static object Install(string src, string name, Look o)
	{
		name = string.Concat(name.Trim().Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
		if (name.Length == 0)
		{
			name = "holy_aurora";
		}
		if (!Directory.Exists(ModsDir))
		{
			throw new DirectoryNotFoundException("FiveM's mods folder wasn't found. Start FiveM once, or use Save as… and copy the file yourself.");
		}
		return Make(src, Path.Combine(ModsDir, name + ".rpf"), o);
	}
}
