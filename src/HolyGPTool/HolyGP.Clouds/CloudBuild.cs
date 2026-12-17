using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using HolyGP.Textures;

namespace HolyGP.Clouds;

internal static class CloudBuild
{
	public record Made(string Archive, string Ytd, string Picture, string Normal, int Width, int Height, string? DdsFolder, bool Square = false, double Copies = 0.0, double Reach = 0.0);

	public static Made Build(string baseArchive, byte[] image, string name, string destDir, int width, int height, double relief, bool saveDds, byte[]? reliefImage = null, bool square = false, bool fine = false)
	{
		name = string.Concat(name.Trim().Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
		if (name.Length == 0)
		{
			throw new ArgumentException("Give the cloud a name.");
		}
		bool flag = ((width < 64 || width > 8192) ? true : false);
		bool flag2 = flag;
		if (!flag2)
		{
			bool flag3 = ((height < 64 || height > 8192) ? true : false);
			flag2 = flag3;
		}
		if (flag2)
		{
			throw new ArgumentException("That size isn't usable for a cloud texture.");
		}
		width = width / 4 * 4;
		height = height / 4 * 4;
		byte[] array = Grey(image, width, height);
		int num = (fine ? 1 : 2);
		int w = Math.Max(4, width / num / 4 * 4);
		int num2 = Math.Max(4, height / num / 4 * 4);
		byte[] array2 = Grey(reliefImage ?? image, w, num2);
		double copies = 0.0;
		double reach = 0.0;
		if (square)
		{
			try
			{
				List<RpfFileEntry> source = (from e in CloudRpf.Files(CloudRpf.Scan(baseArchive))
					where e.NameLower.EndsWith(".ydr") && CloudRpf.KindOf(e.Name) == "hat"
					select e).ToList();
				RpfFileEntry rpfFileEntry = source.FirstOrDefault((RpfFileEntry e) => e.NameLower.Contains("rain")) ?? source.FirstOrDefault();
				if (rpfFileEntry == null)
				{
					square = false;
				}
				else
				{
					DomeMesh domeMesh = DomeMesh.Load(rpfFileEntry);
					double num3 = domeMesh.DegreesPerCopy();
					copies = 360.0 / num3;
					reach = Squared(array, width, height, domeMesh.HeightOfRows(height), num3, (double)width / (double)height);
					Squared(array2, w, num2, domeMesh.HeightOfRows(num2), num3, (double)width / (double)height);
				}
			}
			catch
			{
				square = false;
				array = Grey(image, width, height);
				array2 = Grey(reliefImage ?? image, w, num2);
			}
		}
		Texture texture = TextureDoc.Make(array, width, height, TextureFormat.D3DFMT_DXT1);
		Texture texture2 = TextureDoc.Make(Normals(array2, w, num2, relief), w, num2, TextureFormat.D3DFMT_ATI2);
		Directory.CreateDirectory(destDir);
		string text = Path.Combine(destDir, name + ".rpf");
		int num4 = 2;
		while (File.Exists(text))
		{
			text = Path.Combine(destDir, $"{name} ({num4}).rpf");
			num4++;
		}
		File.Copy(baseArchive, text);
		try
		{
			List<RpfFileEntry> source2 = (from e in CloudRpf.Files(CloudRpf.Scan(text))
				where e.NameLower.EndsWith(".ytd") && CloudRpf.KindOf(e.Name) == "hat"
				select e).ToList();
			RpfFileEntry rpfFileEntry2 = source2.FirstOrDefault((RpfFileEntry e) => e.NameLower.Contains("rain")) ?? source2.FirstOrDefault() ?? throw new InvalidDataException("That archive has no cloud hat textures (cloudhat_….ytd) to build on. Pick another one.");
			TextureDoc textureDoc = TextureDoc.LoadFromArchive(rpfFileEntry2);
			if (textureDoc.Textures.Count == 0)
			{
				throw new InvalidDataException(rpfFileEntry2.Name + " has no textures in it.");
			}
			Texture nrm = textureDoc.Textures.FirstOrDefault((Texture t) => IsNormal(t.Name));
			Texture texture3 = textureDoc.Textures.FirstOrDefault((Texture t) => t != nrm && t.Name.EndsWith("_ap", StringComparison.OrdinalIgnoreCase)) ?? textureDoc.Textures.First((Texture t) => t != nrm);
			textureDoc.ReplaceWith(texture3.Name, texture);
			if (nrm != null)
			{
				textureDoc.ReplaceWith(nrm.Name, texture2);
			}
			textureDoc.SaveToArchive();
			List<string> list = CloudRpf.Verify(text);
			if (list != null && list.Count > 0)
			{
				throw new InvalidDataException("The new cloud archive didn't come out sound (" + string.Join("; ", list.Take(3)) + "), so it wasn't kept.");
			}
			string text2 = null;
			if (saveDds)
			{
				text2 = Path.Combine(destDir, Path.GetFileNameWithoutExtension(text) + " dds");
				Directory.CreateDirectory(text2);
				File.WriteAllBytes(Path.Combine(text2, texture3.Name + ".dds"), DDSIO.GetDDSFile(texture));
				if (nrm != null)
				{
					File.WriteAllBytes(Path.Combine(text2, nrm.Name + ".dds"), DDSIO.GetDDSFile(texture2));
				}
			}
			return new Made(text, rpfFileEntry2.Name, texture3.Name, nrm?.Name ?? "", width, height, text2, square, copies, reach);
		}
		catch
		{
			try
			{
				File.Delete(text);
			}
			catch
			{
			}
			throw;
		}
		static bool IsNormal(string n)
		{
			return Regex.IsMatch(n, "(_n\\d*|_nrm|_normal)$", RegexOptions.IgnoreCase);
		}
	}

	public static object Material(string baseArchive)
	{
		List<RpfFileEntry> source = (from e in CloudRpf.Files(CloudRpf.Scan(baseArchive))
			where e.NameLower.EndsWith(".ytd") && CloudRpf.KindOf(e.Name) == "hat"
			select e).ToList();
		RpfFileEntry rpfFileEntry = source.FirstOrDefault((RpfFileEntry e) => e.NameLower.Contains("rain")) ?? source.FirstOrDefault();
		if (rpfFileEntry == null)
		{
			return new
			{
				ok = true,
				found = false
			};
		}
		TextureDoc textureDoc = TextureDoc.LoadFromArchive(rpfFileEntry);
		Texture nrm = textureDoc.Textures.FirstOrDefault((Texture t) => IsNormal(t.Name));
		Texture texture = textureDoc.Textures.FirstOrDefault((Texture t) => t != nrm && t.Name.EndsWith("_ap", StringComparison.OrdinalIgnoreCase)) ?? textureDoc.Textures.FirstOrDefault((Texture t) => t != nrm);
		byte[] array = ((texture == null) ? null : textureDoc.Png(texture, 2048));
		if (array == null)
		{
			return new
			{
				ok = true,
				found = false
			};
		}
		return new
		{
			ok = true,
			found = true,
			name = texture.Name,
			image = "data:image/png;base64," + Convert.ToBase64String(array)
		};
		static bool IsNormal(string n)
		{
			return Regex.IsMatch(n, "(_n\\d*|_nrm|_normal)$", RegexOptions.IgnoreCase);
		}
	}

	private static double Squared(byte[] px, int w, int h, double[] up, double each, double shape)
	{
		byte[] array = (byte[])px.Clone();
		double tall = each * Math.PI / 180.0 / shape;
		double num = Math.Max(2.0, (double)h * 0.03);
		for (int i = 0; i < h; i++)
		{
			double num2 = Row((i > 0) ? ((up[i] + up[i - 1]) / 2.0) : up[i]);
			double num3 = Row((i < h - 1) ? ((up[i] + up[i + 1]) / 2.0) : up[i]);
			int num4 = Math.Clamp((int)Math.Ceiling(Math.Abs(num3 - num2)), 1, 12);
			for (int j = 0; j < w; j++)
			{
				double num5 = 0.0;
				for (int k = 0; k < num4; k++)
				{
					double num6 = num2 + (num3 - num2) * ((double)k + 0.5) / (double)num4;
					if (num6 <= -0.5)
					{
						num5 += 255.0;
						continue;
					}
					double num7 = Math.Clamp((num6 + 0.5) / num, 0.0, 1.0);
					num6 = Math.Clamp(num6, 0.0, h - 1);
					int num8 = (int)num6;
					int num9 = Math.Min(h - 1, num8 + 1);
					double num10 = num6 - (double)num8;
					double num11 = (double)(int)array[(num8 * w + j) * 4] * (1.0 - num10) + (double)(int)array[(num9 * w + j) * 4] * num10;
					num5 += 255.0 + (num11 - 255.0) * num7;
				}
				byte b = (byte)Math.Clamp((int)Math.Round(num5 / (double)num4), 0, 255);
				int num12 = (i * w + j) * 4;
				px[num12] = (px[num12 + 1] = (px[num12 + 2] = b));
			}
		}
		return (2.0 * Math.Atan(Math.Exp(tall)) - Math.PI / 2.0) * 180.0 / Math.PI;
		double Row(double e)
		{
			return (1.0 - Math.Log(Math.Tan(Math.PI / 4.0 + Math.Clamp(e, 0.0, 1.5) / 2.0)) / tall) * (double)h - 0.5;
		}
	}

	private static byte[] Grey(byte[] image, int w, int h)
	{
		using MemoryStream stream = new MemoryStream(image);
		using Bitmap bitmap = new Bitmap(stream);
		using Bitmap bitmap2 = new Bitmap(w, h, PixelFormat.Format32bppArgb);
		using (Graphics graphics = Graphics.FromImage(bitmap2))
		{
			graphics.Clear(Color.Black);
			graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
			graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
			using ImageAttributes imageAttributes = new ImageAttributes();
			imageAttributes.SetWrapMode(WrapMode.TileFlipXY);
			graphics.DrawImage(bitmap, new Rectangle(0, 0, w, h), 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel, imageAttributes);
		}
		BitmapData bitmapData = bitmap2.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		byte[] array = new byte[w * h * 4];
		for (int i = 0; i < h; i++)
		{
			Marshal.Copy(bitmapData.Scan0 + i * bitmapData.Stride, array, i * w * 4, w * 4);
		}
		bitmap2.UnlockBits(bitmapData);
		for (int j = 0; j < array.Length; j += 4)
		{
			byte b = (byte)Math.Clamp((int)Math.Round(0.0722 * (double)(int)array[j] + 0.7152 * (double)(int)array[j + 1] + 0.2126 * (double)(int)array[j + 2]), 0, 255);
			array[j] = (array[j + 1] = (array[j + 2] = b));
			array[j + 3] = byte.MaxValue;
		}
		return array;
	}

	private static float[] BoxBlur(float[] a, int w, int h, int r)
	{
		float[] array = new float[a.Length];
		float[] array2 = new float[a.Length];
		float num = 2 * r + 1;
		for (int i = 0; i < h; i++)
		{
			float num2 = 0f;
			int num3 = i * w;
			for (int j = -r; j <= r; j++)
			{
				num2 += a[num3 + (j % w + w) % w];
			}
			for (int k = 0; k < w; k++)
			{
				array[num3 + k] = num2 / num;
				num2 += a[num3 + (k + r + 1) % w] - a[num3 + ((k - r) % w + w) % w];
			}
		}
		for (int l = 0; l < w; l++)
		{
			float num4 = 0f;
			for (int m = -r; m <= r; m++)
			{
				num4 += array[Math.Clamp(m, 0, h - 1) * w + l];
			}
			for (int n = 0; n < h; n++)
			{
				array2[n * w + l] = num4 / num;
				num4 += array[Math.Min(h - 1, n + r + 1) * w + l] - array[Math.Max(0, n - r) * w + l];
			}
		}
		return array2;
	}

	private static byte[] Normals(byte[] grey, int w, int h, double relief)
	{
		return NormalsFrom(grey, w, h, Math.Clamp(relief, 0.0, 20.0) * 6.0, Math.Max(2, w / 400));
	}

	internal static byte[] NormalsFrom(byte[] grey, int w, int h, double strength, int smooth = 0)
	{
		float[] array = new float[w * h];
		for (int i = 0; i < h; i++)
		{
			for (int j = 0; j < w; j++)
			{
				int num = 0;
				int num2 = 0;
				for (int k = -1; k <= 1; k++)
				{
					for (int l = -1; l <= 1; l++)
					{
						int num3 = (j + l + w) % w;
						int num4 = Math.Clamp(i + k, 0, h - 1);
						num += 255 - grey[(num4 * w + num3) * 4];
						num2++;
					}
				}
				array[i * w + j] = (float)num / (float)num2 / 255f;
			}
		}
		for (int m = 0; m < ((smooth > 0) ? 3 : 0); m++)
		{
			array = BoxBlur(array, w, h, smooth);
		}
		byte[] array2 = new byte[w * h * 4];
		float num5 = (float)Math.Max(0.0, strength);
		for (int n = 0; n < h; n++)
		{
			for (int num6 = 0; num6 < w; num6++)
			{
				float num7 = array[n * w + (num6 - 1 + w) % w];
				float num8 = array[n * w + (num6 + 1) % w];
				float num9 = array[Math.Max(0, n - 1) * w + num6];
				float num10 = array[Math.Min(h - 1, n + 1) * w + num6];
				float num11 = (num7 - num8) * num5;
				float num12 = (num9 - num10) * num5;
				float num13 = MathF.Sqrt(num11 * num11 + num12 * num12 + 1f);
				int num14 = (n * w + num6) * 4;
				array2[num14] = byte.MaxValue;
				array2[num14 + 1] = (byte)Math.Clamp((int)MathF.Round(128f + 127f * num12 / num13), 0, 255);
				array2[num14 + 2] = (byte)Math.Clamp((int)MathF.Round(128f + 127f * num11 / num13), 0, 255);
				array2[num14 + 3] = byte.MaxValue;
			}
		}
		return array2;
	}
}
