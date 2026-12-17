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

internal static class CloudVariants
{
	private sealed class Img
	{
		public int W;

		public int H;

		public byte[] Px = Array.Empty<byte>();

		public Img Clone()
		{
			return new Img
			{
				W = W,
				H = H,
				Px = (byte[])Px.Clone()
			};
		}
	}

	private sealed record Sky(RpfArchive Archive, RpfFileEntry Entry, TextureDoc Doc, string ApName, string? NormalName, Img Ap, Img? Normal);

	public static readonly string[] Kinds = new string[7] { "scattered", "thick", "light", "shifted", "flipped", "bigger", "mix" };

	private static Img Decode(byte[] png)
	{
		using Bitmap bitmap = new Bitmap(new MemoryStream(png));
		Img img = new Img
		{
			W = bitmap.Width,
			H = bitmap.Height,
			Px = new byte[bitmap.Width * bitmap.Height * 4]
		};
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		for (int i = 0; i < img.H; i++)
		{
			Marshal.Copy(bitmapData.Scan0 + i * bitmapData.Stride, img.Px, i * img.W * 4, img.W * 4);
		}
		bitmap.UnlockBits(bitmapData);
		return img;
	}

	private static void Save(Img img, string file)
	{
		using Bitmap bitmap = new Bitmap(img.W, img.H, PixelFormat.Format32bppArgb);
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, img.W, img.H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
		for (int i = 0; i < img.H; i++)
		{
			Marshal.Copy(img.Px, i * img.W * 4, bitmapData.Scan0 + i * bitmapData.Stride, img.W * 4);
		}
		bitmap.UnlockBits(bitmapData);
		bitmap.Save(file, ImageFormat.Png);
	}

	private static Img Resize(Img img, int w, int h)
	{
		if (img.W == w && img.H == h)
		{
			return img;
		}
		string text = Path.Combine(Path.GetTempPath(), "holy-var-" + Guid.NewGuid().ToString("N") + ".png");
		try
		{
			Save(img, text);
			using Bitmap bitmap = new Bitmap(text);
			using Bitmap bitmap2 = new Bitmap(w, h, PixelFormat.Format32bppArgb);
			using (Graphics graphics = Graphics.FromImage(bitmap2))
			{
				graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
				graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
				using ImageAttributes imageAttributes = new ImageAttributes();
				imageAttributes.SetWrapMode(WrapMode.TileFlipXY);
				graphics.DrawImage(bitmap, new Rectangle(0, 0, w, h), 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel, imageAttributes);
			}
			using MemoryStream memoryStream = new MemoryStream();
			bitmap2.Save(memoryStream, ImageFormat.Png);
			return Decode(memoryStream.ToArray());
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
		}
	}

	private static Sky Open(string archive)
	{
		RpfArchive rpfArchive = RpfArchive.Open(archive);
		List<RpfFileEntry> source = rpfArchive.Ytds.Where((RpfFileEntry e) => CloudRpf.KindOf(e.Name) == "hat" && e.NameLower.EndsWith(".ytd")).ToList();
		RpfFileEntry rpfFileEntry = source.FirstOrDefault((RpfFileEntry e) => e.NameLower.Contains("rain")) ?? source.FirstOrDefault() ?? throw new InvalidDataException("That archive has no cloud hat textures (cloudhat_….ytd) to make a new sky from.");
		TextureDoc textureDoc = TextureDoc.LoadFromArchive(rpfFileEntry);
		Texture nrm = textureDoc.Textures.FirstOrDefault((Texture t) => TextureDoc.IsNormalName(t.Name));
		Texture texture = textureDoc.Textures.FirstOrDefault((Texture t) => t != nrm && t.Name.EndsWith("_ap", StringComparison.OrdinalIgnoreCase)) ?? textureDoc.Textures.FirstOrDefault((Texture t) => t != nrm) ?? throw new InvalidDataException(rpfFileEntry.Name + " has no cloud picture in it.");
		Img ap = Decode(textureDoc.Png(texture, 16384) ?? throw new InvalidDataException(texture.Name + " can't be read."));
		Img normal = null;
		if (nrm != null)
		{
			byte[] array = textureDoc.Png(nrm, 16384);
			if (array != null)
			{
				normal = Decode(array);
			}
		}
		return new Sky(rpfArchive, rpfFileEntry, textureDoc, texture.Name, nrm?.Name, ap, normal);
	}

	private static float[] Density(Img ap)
	{
		float[] array = new float[ap.W * ap.H];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = 1f - (float)(int)ap.Px[i * 4 + 2] / 255f;
		}
		return array;
	}

	private static Img FromDensity(float[] d, Img like)
	{
		Img img = like.Clone();
		for (int i = 0; i < d.Length; i++)
		{
			byte b = (byte)Math.Clamp((int)MathF.Round((1f - d[i]) * 255f), 0, 255);
			img.Px[i * 4] = (img.Px[i * 4 + 1] = (img.Px[i * 4 + 2] = b));
		}
		return img;
	}

	private static Img Roll(Img img, int dx)
	{
		Img img2 = img.Clone();
		dx = (dx % img.W + img.W) % img.W;
		for (int i = 0; i < img.H; i++)
		{
			for (int j = 0; j < img.W; j++)
			{
				Buffer.BlockCopy(img.Px, (i * img.W + j) * 4, img2.Px, (i * img.W + (j + dx) % img.W) * 4, 4);
			}
		}
		return img2;
	}

	private static Img FlipV(Img img, bool normal)
	{
		Img img2 = img.Clone();
		for (int i = 0; i < img.H; i++)
		{
			Buffer.BlockCopy(img.Px, i * img.W * 4, img2.Px, (img.H - 1 - i) * img.W * 4, img.W * 4);
		}
		if (normal)
		{
			for (int j = 0; j < img2.Px.Length; j += 4)
			{
				img2.Px[j + 1] = (byte)(255 - img2.Px[j + 1]);
			}
		}
		return img2;
	}

	private static (Img Ap, Img? N) Bigger(Img ap, Img? n, double scale)
	{
		int w = ap.W;
		int h = ap.H;
		int cw = (int)((double)w / scale);
		int band = Math.Max(16, (int)((double)cw * 0.22));
		int a0 = cw - band;
		int b0 = w - band;
		float[] d = Density(ap);
		double[] array = new double[band];
		double[] array2 = new double[band];
		int[] array3 = new int[h * band];
		int num = 8;
		int num2 = band - 9;
		for (int i = 0; i < band; i++)
		{
			array[i] = ((i < num || i > num2) ? 1E+18 : Differ(0, i));
		}
		for (int j = 1; j < h; j++)
		{
			for (int k = 0; k < band; k++)
			{
				if (k < num || k > num2)
				{
					array2[k] = 1E+18;
					continue;
				}
				double num3 = 1E+18;
				int num4 = k;
				for (int l = k - 2; l <= k + 2; l++)
				{
					if (array[l] < num3)
					{
						num3 = array[l];
						num4 = l;
					}
				}
				array2[k] = num3 + Differ(j, k);
				array3[j * band + k] = num4;
			}
			double[] array4 = array2;
			array2 = array;
			array = array4;
		}
		int num5 = num;
		for (int m = num; m <= num2; m++)
		{
			if (array[m] < array[num5])
			{
				num5 = m;
			}
		}
		int[] cut = new int[h];
		for (int num6 = h - 1; num6 >= 0; num6--)
		{
			cut[num6] = num5;
			num5 = array3[num6 * band + num5];
		}
		return (Ap: Join(ap, normal: false), N: (n == null) ? null : Join(n, normal: true));
		double Differ(int y, int num8)
		{
			double num7 = d[y * w + a0 + num8];
			double num9 = d[y * w + b0 + num8];
			return (Math.Abs(num7 - num9) + 0.5 * (num7 + num9)) * 255.0 + Math.Abs((double)num8 / (double)band - 0.5) * 6.0;
		}
		Img Join(Img img, bool normal)
		{
			double num7 = (double)img.W / (double)w;
			double num8 = (double)img.H / (double)h;
			int w2 = img.W;
			int h2 = img.H;
			int num9 = (int)Math.Round((double)cw * num7);
			int num10 = Math.Max(4, (int)Math.Round((double)band * num7));
			int num11 = num9 - num10;
			int num12 = w2 - num10;
			Img img2 = new Img
			{
				W = num9,
				H = h2,
				Px = new byte[num9 * h2 * 4]
			};
			for (int num13 = 0; num13 < h2; num13++)
			{
				Buffer.BlockCopy(img.Px, num13 * w2 * 4, img2.Px, num13 * num9 * 4, num9 * 4);
			}
			double num14 = 14.0 * num7;
			for (int num15 = 0; num15 < h2; num15++)
			{
				double num16 = (double)cut[Math.Min(h - 1, (int)((double)num15 / num8))] * num7;
				for (int num17 = 0; num17 < num10; num17++)
				{
					double num18 = Math.Clamp(((double)num17 - num16) / num14 + 0.5, 0.0, 1.0);
					if (!(num18 <= 0.0))
					{
						int num19 = (num15 * num9 + num11 + num17) * 4;
						int num20 = (num15 * w2 + num12 + num17) * 4;
						int num21 = (num15 * w2 + num11 + num17) * 4;
						for (int num22 = 0; num22 < 4; num22++)
						{
							img2.Px[num19 + num22] = (byte)Math.Round((double)(int)img.Px[num21 + num22] * (1.0 - num18) + (double)(int)img.Px[num20 + num22] * num18);
						}
					}
				}
			}
			Img img3 = Resize(img2, w2, h2);
			if (normal)
			{
				for (int num23 = 0; num23 < img3.Px.Length; num23 += 4)
				{
					for (int num24 = 1; num24 <= 2; num24++)
					{
						img3.Px[num23 + num24] = (byte)Math.Clamp((int)Math.Round(128.0 + (double)(img3.Px[num23 + num24] - 128) * 1.15), 0, 255);
					}
				}
			}
			return img3;
		}
	}

	private static (Img Ap, Img? N) Mix(Sky a, Sky b, double kb)
	{
		Img ap = Resize(b.Ap, a.Ap.W, a.Ap.H);
		float[] array = Density(a.Ap);
		float[] array2 = Density(ap);
		float[] array3 = new float[array.Length];
		float[] array4 = new float[array.Length];
		for (int i = 0; i < array3.Length; i++)
		{
			float num = (float)((double)array2[i] * kb);
			array4[i] = ((num > array[i]) ? 1 : 0);
			array3[i] = Math.Max(array[i], num);
		}
		Img img = a.Normal;
		if (a.Normal != null && b.Normal != null)
		{
			Img normal = a.Normal;
			Img img2 = Resize(b.Normal, normal.W, normal.H);
			img = normal.Clone();
			for (int j = 0; j < normal.H; j++)
			{
				for (int k = 0; k < normal.W; k++)
				{
					double num2 = 0.0;
					int num3 = 0;
					for (int l = -1; l <= 1; l++)
					{
						for (int m = -1; m <= 1; m++)
						{
							int num4 = ((k + m) * a.Ap.W / normal.W + a.Ap.W) % a.Ap.W;
							int num5 = Math.Clamp((j + l) * a.Ap.H / normal.H, 0, a.Ap.H - 1);
							num2 += (double)array4[num5 * a.Ap.W + num4];
							num3++;
						}
					}
					double num6 = num2 / (double)num3;
					int num7 = (j * normal.W + k) * 4;
					for (int n = 0; n < 4; n++)
					{
						img.Px[num7 + n] = (byte)Math.Round((double)(int)normal.Px[num7 + n] * (1.0 - num6) + (double)(int)img2.Px[num7 + n] * num6);
					}
				}
			}
		}
		return (Ap: FromDensity(array3, a.Ap), N: img);
	}

	private static float Smooth(float t)
	{
		t = Math.Clamp(t, 0f, 1f);
		return t * t * (3f - 2f * t);
	}

	public static object Make(string archive, string kind, double? amount, string? with, string destDir)
	{
		if (!Kinds.Contains(kind))
		{
			throw new ArgumentException("Unknown kind of new sky: " + kind);
		}
		if (kind == "mix" && string.IsNullOrEmpty(with))
		{
			throw new ArgumentException("Pick the other cloud archive to mix in.");
		}
		Sky sky = Open(archive);
		(Img, Img) tuple;
		string text;
		switch (kind)
		{
		case "scattered":
		{
			float num = (float)(amount ?? 0.4);
			float[] array = Density(sky.Ap);
			for (int i = 0; i < array.Length; i++)
			{
				array[i] *= Smooth((array[i] - num) / 0.18f);
			}
			tuple = (FromDensity(array, sky.Ap), sky.Normal);
			text = "scattered";
			break;
		}
		case "thick":
		{
			float num3 = (float)(amount ?? 1.22);
			float[] array3 = Density(sky.Ap);
			for (int k = 0; k < array3.Length; k++)
			{
				array3[k] = Math.Min(0.86f, array3[k] * num3);
			}
			tuple = (FromDensity(array3, sky.Ap), sky.Normal);
			text = "thick";
			break;
		}
		case "light":
		{
			float num2 = (float)(amount ?? 0.7);
			float[] array2 = Density(sky.Ap);
			for (int j = 0; j < array2.Length; j++)
			{
				array2[j] *= num2;
			}
			tuple = (FromDensity(array2, sky.Ap), sky.Normal);
			text = "light";
			break;
		}
		case "shifted":
			tuple = (Roll(sky.Ap, sky.Ap.W / 2), (sky.Normal == null) ? null : Roll(sky.Normal, sky.Normal.W / 2));
			text = "shifted";
			break;
		case "flipped":
			tuple = (FlipV(sky.Ap, normal: false), (sky.Normal == null) ? null : FlipV(sky.Normal, normal: true));
			text = "flipped";
			break;
		case "bigger":
			tuple = Bigger(sky.Ap, sky.Normal, amount ?? 1.35);
			text = "bigger clouds";
			break;
		default:
		{
			Sky b = Open(with);
			tuple = Mix(sky, b, amount ?? 0.85);
			text = "+ " + Path.GetFileNameWithoutExtension(with).Split(" - ")[0];
			break;
		}
		}
		string text2 = Path.GetFileNameWithoutExtension(archive).Split(" - ")[0].Trim();
		string text3 = string.Concat((text.StartsWith('+') ? (text2 + " " + text) : (text2 + " - " + text)).Split(Path.GetInvalidFileNameChars())).Trim();
		Directory.CreateDirectory(destDir);
		string text4 = Path.Combine(destDir, text3 + ".rpf");
		int num4 = 2;
		while (File.Exists(text4))
		{
			text4 = Path.Combine(destDir, $"{text3} ({num4}).rpf");
			num4++;
		}
		File.Copy(archive, text4);
		string text5 = Path.Combine(Path.GetTempPath(), "holy-var-ap-" + Guid.NewGuid().ToString("N") + ".png");
		string text6 = Path.Combine(Path.GetTempPath(), "holy-var-n-" + Guid.NewGuid().ToString("N") + ".png");
		try
		{
			Sky sky2 = Open(text4);
			Save(tuple.Item1, text5);
			sky2.Doc.Replace(sky2.ApName, text5, TextureDoc.ImportFormat.SameAsOriginal, matchSize: true);
			if (tuple.Item2 != null && sky2.NormalName != null && tuple.Item2 != sky.Normal)
			{
				Save(tuple.Item2, text6);
				sky2.Doc.Replace(sky2.NormalName, text6, TextureDoc.ImportFormat.SameAsOriginal, matchSize: true);
			}
			sky2.Doc.SaveToArchive();
			List<string> list = CloudRpf.Verify(text4);
			if (list != null && list.Count > 0)
			{
				throw new InvalidDataException("The new sky didn't come out sound (" + string.Join("; ", list.Take(3)) + "), so it wasn't kept.");
			}
			return new
			{
				ok = true,
				path = text4,
				name = Path.GetFileNameWithoutExtension(text4),
				kind = kind
			};
		}
		catch
		{
			try
			{
				File.Delete(text4);
			}
			catch
			{
			}
			throw;
		}
		finally
		{
			try
			{
				File.Delete(text5);
			}
			catch
			{
			}
			try
			{
				File.Delete(text6);
			}
			catch
			{
			}
		}
	}
}
