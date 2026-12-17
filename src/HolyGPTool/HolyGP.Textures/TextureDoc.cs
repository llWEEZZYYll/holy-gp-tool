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
using HolyGP.Clouds;

namespace HolyGP.Textures;

internal sealed class TextureDoc
{
	public enum ImportFormat
	{
		SameAsOriginal,
		Dxt1,
		Dxt5,
		Uncompressed
	}

	private readonly GameFile file;

	private readonly List<TextureDictionary> dicts;

	private readonly Dictionary<string, int> owner = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

	private readonly List<Texture>[] hidden;

	private readonly Dictionary<string, Texture> originals = new Dictionary<string, Texture>(StringComparer.OrdinalIgnoreCase);

	private readonly HashSet<string> replaced = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

	private byte[]? raw;

	private uint systemSize;

	private RpfResourceFileEntry? resEntry;

	private byte[]? header;

	private readonly Dictionary<string, (ulong Pointer, int Length, TextureFormat Format, int Width, int Height, int Levels)> slots = new Dictionary<string, (ulong, int, TextureFormat, int, int, int)>(StringComparer.OrdinalIgnoreCase);

	private static readonly Regex NormalName = new Regex("(_n\\d*|_nrm|_normal)$", RegexOptions.IgnoreCase);

	public string Path { get; private set; }

	public List<Texture> Textures { get; private set; }

	public bool Dirty { get; private set; }

	public string Kind
	{
		get
		{
			if (!(file is YtdFile))
			{
				return "model";
			}
			return "texture dictionary";
		}
	}

	public bool IsModel => !(file is YtdFile);

	public DrawableBase? OwnModel
	{
		get
		{
			GameFile gameFile = file;
			if (!(gameFile is YdrFile ydrFile))
			{
				if (!(gameFile is YddFile { Drawables: var drawables }))
				{
					if (gameFile is YftFile { Fragment: var fragment })
					{
						return fragment?.Drawable;
					}
					return null;
				}
				return drawables?.FirstOrDefault();
			}
			return ydrFile.Drawable;
		}
	}

	public RpfFileEntry? ArchiveEntry { get; private set; }

	private void KeepRaw(byte[] unpacked, uint system)
	{
		raw = unpacked;
		systemSize = system;
		foreach (Texture texture in Textures)
		{
			if (texture.Data?.FullData != null)
			{
				slots[texture.Name] = (texture.DataPointer, texture.Data.FullData.Length, texture.Format, texture.Width, texture.Height, texture.Levels);
			}
		}
	}

	private byte[] Patched()
	{
		if (raw == null)
		{
			throw new InvalidOperationException("This model can't be saved: it wasn't read in a way that can be written back.");
		}
		byte[] array = (byte[])raw.Clone();
		foreach (string item2 in replaced)
		{
			Texture texture = Get(item2);
			if (!slots.TryGetValue(item2, out (ulong, int, TextureFormat, int, int, int) value))
			{
				throw new InvalidOperationException(item2 + " can't be saved back into this model.");
			}
			byte[] array2 = texture.Data?.FullData;
			if (array2 == null || texture.Format != value.Item3 || texture.Width != value.Item4 || texture.Height != value.Item5 || texture.Levels != value.Item6 || array2.Length != value.Item2)
			{
				throw new InvalidOperationException($"{item2} is inside a model, so it has to stay exactly as it was made: {value.Item4}×{value.Item5}, {FormatName(value.Item3)}, {value.Item6} mip level{((value.Item6 == 1) ? "" : "s")}. Replace it with a picture (it's fitted to that size and format), or a .dds made that way.");
			}
			long item = (long)value.Item1;
			if ((item & 0xF0000000u) != 1610612736)
			{
				throw new InvalidOperationException(item2 + "'s picture isn't where a model keeps them; it can't be saved back.");
			}
			long num = systemSize + (item - 1610612736);
			if (num < 0 || num + value.Item2 > array.Length)
			{
				throw new InvalidOperationException(item2 + "'s place in the model is out of range; it can't be saved back.");
			}
			Buffer.BlockCopy(array2, 0, array, (int)num, value.Item2);
		}
		return array;
	}

	private TextureDoc(string path, GameFile file, List<TextureDictionary> dicts)
	{
		Path = path;
		this.file = file;
		this.dicts = dicts;
		hidden = dicts.Select((TextureDictionary _) => new List<Texture>()).ToArray();
		Textures = new List<Texture>();
		for (int num = 0; num < dicts.Count; num++)
		{
			Texture[] array = dicts[num].Textures?.data_items ?? Array.Empty<Texture>();
			foreach (Texture texture in array)
			{
				if (texture != null)
				{
					if (owner.ContainsKey(texture.Name))
					{
						hidden[num].Add(texture);
						continue;
					}
					owner[texture.Name] = num;
					Textures.Add(texture);
				}
			}
		}
		foreach (Texture texture2 in Textures)
		{
			originals[texture2.Name] = texture2;
		}
	}

	private static List<TextureDictionary> DictsOf(GameFile f)
	{
		IEnumerable<TextureDictionary> source;
		if (f is YtdFile ytdFile)
		{
			source = new _003C_003Ez__ReadOnlySingleElementList<TextureDictionary>(ytdFile.TextureDict);
		}
		else if (f is YdrFile { Drawable: var drawable })
		{
			source = new _003C_003Ez__ReadOnlySingleElementList<TextureDictionary>(drawable?.ShaderGroup?.TextureDictionary);
		}
		else if (f is YddFile yddFile)
		{
			source = (yddFile.Drawables ?? Array.Empty<Drawable>()).Select((Drawable x) => x?.ShaderGroup?.TextureDictionary);
		}
		else
		{
			source = ((!(f is YftFile yftFile)) ? Array.Empty<TextureDictionary>() : (from x in new DrawableBase[2]
				{
					yftFile.Fragment?.Drawable,
					yftFile.Fragment?.DrawableCloth
				}.Concat(yftFile.Fragment?.DrawableArray?.data_items ?? Array.Empty<FragDrawable>())
				select x?.ShaderGroup?.TextureDictionary));
		}
		return source.Where((TextureDictionary t) => t != null && (t.Textures?.data_items?.Length).GetValueOrDefault() > 0).Distinct().ToList();
	}

	public static bool CanHold(string name)
	{
		if (!name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase))
		{
			return name.EndsWith(".yft", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static GameFile Read(string name, byte[] data, RpfFileEntry? entry)
	{
		GameFile gameFile;
		GameFile result = (gameFile = System.IO.Path.GetExtension(name).ToLowerInvariant() switch
		{
			".ydr" => (GameFile)((entry != null) ? new YdrFile(entry) : new YdrFile()), 
			".ydd" => (entry != null) ? new YddFile(entry) : new YddFile(), 
			".yft" => (entry != null) ? new YftFile(entry) : new YftFile(), 
			_ => (entry != null) ? new YtdFile(entry) : new YtdFile(), 
		});
		if (!(gameFile is YtdFile ytdFile))
		{
			if (!(gameFile is YdrFile ydrFile))
			{
				if (!(gameFile is YddFile yddFile))
				{
					if (gameFile is YftFile yftFile)
					{
						if (entry != null)
						{
							yftFile.Load(data, entry);
							return result;
						}
						yftFile.Load(data);
						return result;
					}
					return result;
				}
				if (entry != null)
				{
					yddFile.Load(data, entry);
					return result;
				}
				yddFile.Load(data);
				return result;
			}
			if (entry != null)
			{
				ydrFile.Load(data, entry);
				return result;
			}
			ydrFile.Load(data);
			return result;
		}
		if (entry != null)
		{
			ytdFile.Load(data, entry);
			return result;
		}
		RpfFile.LoadResourceFile(ytdFile, data, 13u);
		return result;
	}

	private byte[] Build()
	{
		int i;
		for (i = 0; i < dicts.Count; i++)
		{
			dicts[i].BuildFromTextureList(Textures.Where((Texture t) => owner.TryGetValue(t.Name, out var value) && value == i).Concat(hidden[i]).ToList());
		}
		GameFile gameFile = file;
		if (!(gameFile is YtdFile ytdFile))
		{
			if (!(gameFile is YdrFile ydrFile))
			{
				if (!(gameFile is YddFile yddFile))
				{
					if (gameFile is YftFile yftFile)
					{
						return yftFile.Save();
					}
					throw new InvalidOperationException("This kind of file can't be saved.");
				}
				return yddFile.Save();
			}
			return ydrFile.Save();
		}
		return ytdFile.Save();
	}

	public static TextureDoc Load(string path)
	{
		byte[] array = File.ReadAllBytes(path);
		if (array.Length < 16 || BitConverter.ToUInt32(array, 0) != 927159122)
		{
			throw new InvalidDataException("This isn't a GTA V texture dictionary or model (no RSC7 header).");
		}
		GameFile f = Read(path, array, null);
		List<TextureDictionary> list = DictsOf(f);
		if (list.Count == 0)
		{
			throw new InvalidDataException("This file has no textures in it.");
		}
		TextureDoc textureDoc = new TextureDoc(path, f, list);
		if (textureDoc.IsModel)
		{
			textureDoc.header = array[..16];
			textureDoc.KeepRaw(ResourceBuilder.Decompress(array[16..]), new RpfResourcePageFlags(BitConverter.ToUInt32(array, 8)).Size);
		}
		return textureDoc;
	}

	public bool IsReplaced(string name)
	{
		return replaced.Contains(name);
	}

	public Texture Get(string name)
	{
		return Textures.FirstOrDefault((Texture t) => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException("No texture called " + name);
	}

	public static string FormatName(TextureFormat f)
	{
		return f switch
		{
			TextureFormat.D3DFMT_DXT1 => "DXT1", 
			TextureFormat.D3DFMT_DXT3 => "DXT3", 
			TextureFormat.D3DFMT_DXT5 => "DXT5", 
			TextureFormat.D3DFMT_ATI1 => "BC4", 
			TextureFormat.D3DFMT_ATI2 => "BC5", 
			TextureFormat.D3DFMT_BC7 => "BC7", 
			TextureFormat.D3DFMT_A8R8G8B8 => "A8R8G8B8", 
			TextureFormat.D3DFMT_X8R8G8B8 => "X8R8G8B8", 
			TextureFormat.D3DFMT_A8B8G8R8 => "A8B8G8R8", 
			TextureFormat.D3DFMT_A1R5G5B5 => "A1R5G5B5", 
			TextureFormat.D3DFMT_A8 => "A8", 
			TextureFormat.D3DFMT_L8 => "L8", 
			_ => f.ToString(), 
		};
	}

	public byte[]? Png(Texture t, int maxSize)
	{
		int i;
		for (i = 0; i < t.Levels - 1 && Math.Max(t.Width >> i, t.Height >> i) > maxSize; i++)
		{
		}
		int num = Math.Max(1, t.Width >> i);
		int num2 = Math.Max(1, t.Height >> i);
		TextureFormat format = t.Format;
		bool flag = ((format == TextureFormat.D3DFMT_ATI1 || format == TextureFormat.D3DFMT_ATI2) ? true : false);
		bool flag2 = flag;
		byte[] array;
		try
		{
			array = (flag2 ? null : DDSIO.GetPixels(t, i));
		}
		catch
		{
			array = null;
		}
		if (array == null || array.Length < num * num2 * 4)
		{
			byte[] array2 = DecodeBc45(t, out var w, out var h);
			if (array2 == null)
			{
				return null;
			}
			if (Math.Max(w, h) <= maxSize)
			{
				return EncodePng(array2, w, h);
			}
			double num3 = (double)maxSize / (double)Math.Max(w, h);
			using Bitmap bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
			BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
			for (int j = 0; j < h; j++)
			{
				Marshal.Copy(array2, j * w * 4, bitmapData.Scan0 + j * bitmapData.Stride, w * 4);
			}
			bitmap.UnlockBits(bitmapData);
			using Bitmap bitmap2 = new Bitmap(bitmap, Math.Max(1, (int)((double)w * num3)), Math.Max(1, (int)((double)h * num3)));
			using MemoryStream memoryStream = new MemoryStream();
			bitmap2.Save(memoryStream, ImageFormat.Png);
			return memoryStream.ToArray();
		}
		if (t.Format == TextureFormat.D3DFMT_L8)
		{
			for (int k = 0; k < num * num2 * 4; k += 4)
			{
				array[k] = (array[k + 1] = array[k + 2]);
				array[k + 3] = byte.MaxValue;
			}
		}
		return EncodePng(array, num, num2);
	}

	private static byte[]? DecodeBc45(Texture t, out int w, out int h)
	{
		w = (h = 0);
		bool flag = t.Format == TextureFormat.D3DFMT_ATI2;
		if (!flag && t.Format != TextureFormat.D3DFMT_ATI1)
		{
			return null;
		}
		byte[] array = t.Data?.FullData;
		if (array == null)
		{
			return null;
		}
		int num = (flag ? 16 : 8);
		int num2 = Math.Max(1, (t.Width + 3) / 4);
		int num3 = Math.Min(Math.Max(1, (t.Height + 3) / 4), array.Length / (num2 * num));
		if (num3 <= 0)
		{
			return null;
		}
		w = t.Width;
		h = Math.Min(t.Height, num3 * 4);
		byte[] array2 = new byte[w * h * 4];
		byte[] array3 = new byte[16];
		byte[] array4 = new byte[16];
		for (int i = 0; i < num3; i++)
		{
			for (int j = 0; j < num2; j++)
			{
				int num4 = (i * num2 + j) * num;
				Bc4Block(array, num4, array3);
				if (flag)
				{
					Bc4Block(array, num4 + 8, array4);
				}
				for (int k = 0; k < 16; k++)
				{
					int num5 = j * 4 + (k & 3);
					int num6 = i * 4 + (k >> 2);
					if (num5 < w && num6 < h)
					{
						int num7 = (num6 * w + num5) * 4;
						array2[num7] = array3[k];
						array2[num7 + 1] = (flag ? array4[k] : array3[k]);
						array2[num7 + 2] = array3[k];
						array2[num7 + 3] = byte.MaxValue;
					}
				}
			}
		}
		return array2;
	}

	private static void Bc4Block(byte[] d, int at, byte[] into)
	{
		int num = d[at];
		int num2 = d[at + 1];
		Span<int> span = stackalloc int[8];
		span[0] = num;
		span[1] = num2;
		if (num > num2)
		{
			for (int i = 1; i < 7; i++)
			{
				span[i + 1] = ((7 - i) * num + i * num2) / 7;
			}
		}
		else
		{
			for (int j = 1; j < 5; j++)
			{
				span[j + 1] = ((5 - j) * num + j * num2) / 5;
			}
			span[6] = 0;
			span[7] = 255;
		}
		ulong num3 = 0uL;
		for (int k = 0; k < 6; k++)
		{
			num3 |= (ulong)d[at + 2 + k] << 8 * k;
		}
		for (int l = 0; l < 16; l++)
		{
			into[l] = (byte)span[(int)((num3 >> 3 * l) & 7)];
		}
	}

	private static int BlockBytes(int w, int h, int perBlock)
	{
		return Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * perBlock;
	}

	public static string? Warning(Texture t)
	{
		if (t.Data?.FullData == null)
		{
			return "This texture has no pixel data.";
		}
		int num;
		switch (t.Format)
		{
		case TextureFormat.D3DFMT_ATI1:
		case TextureFormat.D3DFMT_DXT1:
			num = 8;
			break;
		case TextureFormat.D3DFMT_BC7:
		case TextureFormat.D3DFMT_ATI2:
		case TextureFormat.D3DFMT_DXT3:
		case TextureFormat.D3DFMT_DXT5:
			num = 16;
			break;
		default:
			num = 0;
			break;
		}
		int num2 = num;
		if (num2 > 0 && t.Data.FullData.Length < BlockBytes(t.Width, t.Height, num2))
		{
			TextureFormat format = t.Format;
			if ((format != TextureFormat.D3DFMT_ATI1 && format != TextureFormat.D3DFMT_ATI2) || 1 == 0)
			{
				return $"Its data is smaller than a {t.Width}×{t.Height} {FormatName(t.Format)} texture needs, so it can't be previewed. " + "It may have been made by another tool this way on purpose; it's kept exactly as it is unless you replace it.";
			}
			return $"Its data is smaller than a {t.Width}×{t.Height} {FormatName(t.Format)} texture needs, so only the part that's there is shown. " + "Cloud textures are often made this way on purpose; it's kept exactly as it is unless you replace it.";
		}
		return null;
	}

	internal static byte[] EncodePng(byte[] bgra, int w, int h)
	{
		using Bitmap bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
		for (int i = 0; i < h; i++)
		{
			Marshal.Copy(bgra, i * w * 4, bitmapData.Scan0 + i * bitmapData.Stride, w * 4);
		}
		bitmap.UnlockBits(bitmapData);
		using MemoryStream memoryStream = new MemoryStream();
		bitmap.Save(memoryStream, ImageFormat.Png);
		return memoryStream.ToArray();
	}

	public void Export(Texture t, string file)
	{
		if (file.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
		{
			File.WriteAllBytes(file, DDSIO.GetDDSFile(t));
			return;
		}
		byte[] bytes = Png(t, int.MaxValue) ?? throw new InvalidOperationException(FormatName(t.Format) + " textures can't be turned into PNG yet — export it as .dds instead.");
		File.WriteAllBytes(file, bytes);
	}

	public int ExportAll(string folder, bool dds)
	{
		Directory.CreateDirectory(folder);
		int num = 0;
		foreach (Texture texture in Textures)
		{
			string path = System.IO.Path.Combine(folder, texture.Name + (dds ? ".dds" : ".png"));
			try
			{
				Export(texture, path);
				num++;
			}
			catch when (!dds)
			{
				Export(texture, System.IO.Path.ChangeExtension(path, ".dds"));
				num++;
			}
		}
		return num;
	}

	public Texture Replace(string name, string file, ImportFormat format, bool matchSize, bool fullMips = false)
	{
		Texture texture = Get(name);
		if (IsModel)
		{
			matchSize = true;
			format = ImportFormat.SameAsOriginal;
			fullMips = false;
		}
		Texture texture2;
		if (file.EndsWith(".dds", StringComparison.OrdinalIgnoreCase))
		{
			texture2 = DDSIO.GetTexture(File.ReadAllBytes(file)) ?? throw new InvalidDataException("That DDS couldn't be read.");
		}
		else
		{
			bool flag = format == ImportFormat.SameAsOriginal;
			TextureFormat format2;
			if (flag)
			{
				format2 = texture.Format;
				bool flag2 = ((format2 == TextureFormat.D3DFMT_BC7 || format2 == TextureFormat.D3DFMT_ATI1) ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				throw new InvalidOperationException(texture.Name + " is " + FormatName(texture.Format) + ", which can't be made from a PNG here. Replace it with a .dds in that format, or pick DXT5 on purpose.");
			}
			(byte[] px, int w, int h) tuple = LoadImage(file);
			byte[] px = tuple.px;
			int item = tuple.w;
			int item2 = tuple.h;
			int num = item;
			int num2 = item2;
			if (matchSize || !IsPow2(item) || !IsPow2(item2))
			{
				num = texture.Width;
				num2 = texture.Height;
			}
			if (num != item || num2 != item2)
			{
				px = Resize(px, item, item2, num, num2);
			}
			switch (format)
			{
			case ImportFormat.Dxt1:
				format2 = TextureFormat.D3DFMT_DXT1;
				break;
			case ImportFormat.Dxt5:
				format2 = TextureFormat.D3DFMT_DXT5;
				break;
			case ImportFormat.Uncompressed:
				format2 = TextureFormat.D3DFMT_A8R8G8B8;
				break;
			default:
			{
				TextureFormat textureFormat;
				switch (texture.Format)
				{
				case TextureFormat.D3DFMT_DXT1:
					textureFormat = TextureFormat.D3DFMT_DXT1;
					break;
				case TextureFormat.D3DFMT_ATI2:
					textureFormat = TextureFormat.D3DFMT_ATI2;
					break;
				case TextureFormat.D3DFMT_A8R8G8B8:
				case TextureFormat.D3DFMT_X8R8G8B8:
				case TextureFormat.D3DFMT_A8B8G8R8:
					textureFormat = TextureFormat.D3DFMT_A8R8G8B8;
					break;
				default:
					textureFormat = TextureFormat.D3DFMT_DXT5;
					break;
				}
				format2 = textureFormat;
				break;
			}
			}
			TextureFormat fmt = format2;
			texture2 = Build(px, num, num2, fmt, fullMips ? 16 : Math.Max(1, (int)texture.Levels));
		}
		texture2.Name = texture.Name;
		texture2.NameHash = texture.NameHash;
		if (IsModel && (texture2.Format != texture.Format || texture2.Width != texture.Width || texture2.Height != texture.Height || texture2.Levels != texture.Levels))
		{
			throw new InvalidOperationException($"{texture.Name} is inside a model, so it has to stay {texture.Width}×{texture.Height}, {FormatName(texture.Format)}, {texture.Levels} mip level{((texture.Levels == 1) ? "" : "s")} — this one would come out {texture2.Width}×{texture2.Height}, {FormatName(texture2.Format)}, {texture2.Levels}. " + "Use a PNG (it's fitted for you) or a .dds made exactly that way.");
		}
		Swap(texture, texture2);
		replaced.Add(texture.Name);
		return texture2;
	}

	public static bool IsNormalName(string name)
	{
		return NormalName.IsMatch(name);
	}

	public string? NormalFor(string name)
	{
		if (!IsNormalName(name))
		{
			return Textures.FirstOrDefault((Texture t) => IsNormalName(t.Name) && !t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Name;
		}
		return null;
	}

	private byte[] Pixels(Texture t)
	{
		byte[] array = null;
		TextureFormat format = t.Format;
		if ((format == TextureFormat.D3DFMT_ATI1 || format == TextureFormat.D3DFMT_ATI2) ? true : false)
		{
			byte[] array2 = DecodeBc45(t, out var w, out var h);
			array = ((array2 != null && w == t.Width && h == t.Height) ? array2 : null);
		}
		else
		{
			try
			{
				array = DDSIO.GetPixels(t, 0);
			}
			catch
			{
				array = null;
			}
		}
		if (array == null || array.Length < t.Width * t.Height * 4)
		{
			throw new InvalidOperationException(t.Name + " is " + FormatName(t.Format) + ", which can't be read as a picture here.");
		}
		return array;
	}

	public static byte[] Seamless(byte[] bgra, int w, int h, double blend, bool noise)
	{
		int num = Math.Clamp((int)Math.Round((double)w * blend), 2, w / 2 - 1);
		int num2 = w - num;
		byte[] array = new byte[num2 * h * 4];
		double num3 = Math.PI * 6.0 / (double)h;
		double num4 = Math.PI * 14.0 / (double)h;
		double num5 = Math.PI * 4.0 / (double)num;
		for (int i = 0; i < h; i++)
		{
			for (int j = 0; j < num2; j++)
			{
				int num6 = (i * num2 + j) * 4;
				int num7 = (i * w + j) * 4;
				if (j >= num)
				{
					Buffer.BlockCopy(bgra, num7, array, num6, 4);
					continue;
				}
				double num8 = ((double)j + 0.5) / (double)num;
				if (noise)
				{
					double num9 = 0.6 * Math.Sin((double)i * num3 + 1.7) + 0.4 * Math.Sin((double)i * num4 + (double)j * num5);
					num8 = Math.Clamp(num8 + num9 * 0.45 * 4.0 * num8 * (1.0 - num8), 0.0, 1.0);
					num8 = Math.Clamp((num8 - 0.5) * 2.2 + 0.5, 0.0, 1.0);
				}
				double num10 = num8 * num8 * (3.0 - 2.0 * num8);
				int num11 = (i * w + num2 + j) * 4;
				for (int k = 0; k < 4; k++)
				{
					array[num6 + k] = (byte)Math.Round((double)(int)bgra[num11 + k] * (1.0 - num10) + (double)(int)bgra[num7 + k] * num10);
				}
			}
		}
		return Resize(array, num2, h, w, h);
	}

	public byte[] SeamlessPreview(string name, double blend, bool noise, int maxWidth)
	{
		Texture texture = Get(name);
		byte[] array = Seamless(Pixels(texture), texture.Width, texture.Height, blend, noise);
		if (texture.Format == TextureFormat.D3DFMT_L8)
		{
			for (int i = 0; i < array.Length; i += 4)
			{
				array[i] = (array[i + 1] = array[i + 2]);
				array[i + 3] = byte.MaxValue;
			}
		}
		for (int j = 3; j < array.Length; j += 4)
		{
			array[j] = byte.MaxValue;
		}
		int width = texture.Width;
		int height = texture.Height;
		byte[] array2 = new byte[width * 2 * height * 4];
		for (int k = 0; k < height; k++)
		{
			Buffer.BlockCopy(array, k * width * 4, array2, k * width * 8, width * 4);
			Buffer.BlockCopy(array, k * width * 4, array2, k * width * 8 + width * 4, width * 4);
		}
		int num = Math.Min(maxWidth, width * 2);
		int num2 = Math.Max(1, (int)((long)height * (long)num / (width * 2)));
		return EncodePng((num == width * 2) ? array2 : Resize(array2, width * 2, height, num, num2), num, (num == width * 2) ? height : num2);
	}

	public string? MakeSeamless(string name, double blend, bool noise, bool normal, double strength)
	{
		Texture texture = Get(name);
		TextureFormat textureFormat;
		switch (texture.Format)
		{
		case TextureFormat.D3DFMT_DXT1:
			textureFormat = TextureFormat.D3DFMT_DXT1;
			break;
		case TextureFormat.D3DFMT_DXT3:
		case TextureFormat.D3DFMT_DXT5:
			textureFormat = TextureFormat.D3DFMT_DXT5;
			break;
		case TextureFormat.D3DFMT_ATI2:
			textureFormat = TextureFormat.D3DFMT_ATI2;
			break;
		case TextureFormat.D3DFMT_A8R8G8B8:
		case TextureFormat.D3DFMT_X8R8G8B8:
		case TextureFormat.D3DFMT_A8B8G8R8:
			textureFormat = TextureFormat.D3DFMT_A8R8G8B8;
			break;
		default:
			throw new InvalidOperationException(texture.Name + " is " + FormatName(texture.Format) + ", which can't be written back here after changing it.");
		}
		TextureFormat fmt = textureFormat;
		byte[] array = Seamless(Pixels(texture), texture.Width, texture.Height, blend, noise);
		ReplaceWith(texture.Name, Build(array, texture.Width, texture.Height, fmt, Math.Max(1, (int)texture.Levels)));
		string text = (normal ? NormalFor(name) : null);
		if (text == null)
		{
			return null;
		}
		Texture texture2 = Get(text);
		int num = Math.Max(4, texture2.Width / 4 * 4);
		int num2 = Math.Max(4, texture2.Height / 4 * 4);
		byte[] array2 = ((num == texture.Width && num2 == texture.Height) ? array : Resize(array, texture.Width, texture.Height, num, num2));
		byte[] array3 = new byte[array2.Length];
		for (int i = 0; i < array2.Length; i += 4)
		{
			byte b = (byte)Math.Clamp((int)Math.Round(0.0722 * (double)(int)array2[i] + 0.7152 * (double)(int)array2[i + 1] + 0.2126 * (double)(int)array2[i + 2]), 0, 255);
			array3[i] = (array3[i + 1] = (array3[i + 2] = b));
			array3[i + 3] = byte.MaxValue;
		}
		ReplaceWith(texture2.Name, Build(CloudBuild.NormalsFrom(array3, num, num2, strength), num, num2, TextureFormat.D3DFMT_ATI2, Math.Max(1, (int)texture2.Levels)));
		return texture2.Name;
	}

	public static byte[] Repeat(byte[] bgra, int w, int h, double size, int across, double raise, out string? note)
	{
		note = null;
		int num = w;
		int num2 = h;
		int num3 = -1;
		int num4 = -1;
		for (int i = 0; i < h; i++)
		{
			for (int j = 0; j < w; j++)
			{
				if (bgra[(i * w + j) * 4 + 3] > 8)
				{
					if (j < num)
					{
						num = j;
					}
					if (j > num3)
					{
						num3 = j;
					}
					if (i < num2)
					{
						num2 = i;
					}
					if (i > num4)
					{
						num4 = i;
					}
				}
			}
		}
		if (num3 < 0)
		{
			throw new InvalidOperationException("This texture is see-through all over: there's no picture in it to size or repeat.");
		}
		int num5 = 0;
		for (int k = 3; k < bgra.Length; k += 4)
		{
			if (bgra[k] < 250)
			{
				num5++;
				if (num5 > bgra.Length / 400)
				{
					break;
				}
			}
		}
		if (num5 <= bgra.Length / 400)
		{
			throw new InvalidOperationException("This texture has no see-through background, so there's nothing around the picture to space it out in. Size and repeat is for a picture on a clear background, like a dragon on a cloud model.");
		}
		int num6 = num3 - num + 1;
		int num7 = num4 - num2 + 1;
		byte[] array = new byte[num6 * num7 * 4];
		for (int l = 0; l < num7; l++)
		{
			Buffer.BlockCopy(bgra, ((num2 + l) * w + num) * 4, array, l * num6 * 4, num6 * 4);
		}
		across = Math.Clamp(across, 1, 16);
		double num8 = Math.Max(0.02, size);
		double num9 = (double)w / (double)across;
		if ((double)num6 * num8 > num9)
		{
			num8 = num9 / (double)num6;
			note = $"made {Math.Round(num8 * 100.0)}% so {across} copies fit side by side";
		}
		if ((double)num7 * num8 > (double)h)
		{
			num8 = (double)h / (double)num7;
			note = $"made {Math.Round(num8 * 100.0)}% so it fits the height";
		}
		int num10 = Math.Max(1, (int)Math.Round((double)num6 * num8));
		int num11 = Math.Max(1, (int)Math.Round((double)num7 * num8));
		byte[] array2 = ((num10 == num6 && num11 == num7) ? array : Resize(array, num6, num7, num10, num11));
		int num12 = (int)Math.Round(Math.Clamp((double)(num2 + num4) / 2.0 - raise * (double)h - (double)num11 / 2.0, 0.0, h - num11));
		double num13 = (double)(num + num3) / 2.0 - ((across > 1) ? ((double)w / (double)across * (double)(across - 1) / 2.0) : 0.0);
		byte[] array3 = new byte[w * h * 4];
		for (int m = 0; m < across; m++)
		{
			int num14 = (int)Math.Round(num13 + (double)m * num9 - (double)num10 / 2.0);
			for (int n = 0; n < num11; n++)
			{
				for (int num15 = 0; num15 < num10; num15++)
				{
					int num16 = ((num14 + num15) % w + w) % w;
					int num17 = (n * num10 + num15) * 4;
					int num18 = ((num12 + n) * w + num16) * 4;
					if (array2[num17 + 3] > array3[num18 + 3])
					{
						Buffer.BlockCopy(array2, num17, array3, num18, 4);
					}
				}
			}
		}
		return array3;
	}

	public byte[] RepeatPreview(string name, double size, int across, double raise, int maxWidth, out string? note)
	{
		Texture texture = Get(name);
		byte[] array = Repeat(Pixels(texture), texture.Width, texture.Height, size, across, raise, out note);
		int num = Math.Min(maxWidth, texture.Width);
		int num2 = Math.Max(1, (int)((long)texture.Height * (long)num / texture.Width));
		return EncodePng((num == texture.Width) ? array : Resize(array, texture.Width, texture.Height, num, num2), num, (num == texture.Width) ? texture.Height : num2);
	}

	public byte[] SkyPreview(string name, DomeMesh mesh, (double Size, int Across, double Raise)? layout, out string? note)
	{
		note = null;
		Texture texture = Get(name);
		byte[] array = Pixels(texture);
		if (layout.HasValue)
		{
			(double, int, double) valueOrDefault = layout.GetValueOrDefault();
			array = Repeat(array, texture.Width, texture.Height, valueOrDefault.Item1, valueOrDefault.Item2, valueOrDefault.Item3, out note);
		}
		int num = texture.Width;
		int num2 = texture.Height;
		if (num > 2048)
		{
			int num3 = 2048;
			int num4 = Math.Max(1, num2 * 2048 / num);
			array = Resize(array, num, num2, num3, num4);
			num = num3;
			num2 = num4;
		}
		return EncodePng(mesh.SkyView(array, num, num2, 1600, 400), 1600, 400);
	}

	public string? MakeRepeat(string name, double size, int across, double raise)
	{
		Texture texture = Get(name);
		TextureFormat fmt = texture.Format switch
		{
			TextureFormat.D3DFMT_DXT1 => TextureFormat.D3DFMT_DXT1, 
			TextureFormat.D3DFMT_DXT5 => TextureFormat.D3DFMT_DXT5, 
			TextureFormat.D3DFMT_A8R8G8B8 => TextureFormat.D3DFMT_A8R8G8B8, 
			_ => throw new InvalidOperationException(texture.Name + " is " + FormatName(texture.Format) + ", which can't be written back here after changing it."), 
		};
		byte[] px = Repeat(Pixels(texture), texture.Width, texture.Height, size, across, raise, out string note);
		ReplaceWith(texture.Name, Build(px, texture.Width, texture.Height, fmt, Math.Max(1, (int)texture.Levels)));
		return note;
	}

	public void Revert(string name)
	{
		if (originals.TryGetValue(name, out Texture value))
		{
			Swap(Get(name), value);
			replaced.Remove(name);
		}
	}

	private void Swap(Texture old, Texture tex)
	{
		int index = Textures.IndexOf(old);
		Textures[index] = tex;
		Dirty = true;
	}

	private static bool IsPow2(int v)
	{
		if (v >= 4)
		{
			return (v & (v - 1)) == 0;
		}
		return false;
	}

	private static (byte[] px, int w, int h) LoadImage(string file)
	{
		using Bitmap bitmap = new Bitmap(file);
		using Bitmap bitmap2 = ((bitmap.PixelFormat == PixelFormat.Format32bppArgb) ? ((Bitmap)bitmap.Clone()) : ToArgb(bitmap));
		BitmapData bitmapData = bitmap2.LockBits(new Rectangle(0, 0, bitmap2.Width, bitmap2.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		byte[] array = new byte[bitmap2.Width * bitmap2.Height * 4];
		for (int i = 0; i < bitmap2.Height; i++)
		{
			Marshal.Copy(bitmapData.Scan0 + i * bitmapData.Stride, array, i * bitmap2.Width * 4, bitmap2.Width * 4);
		}
		bitmap2.UnlockBits(bitmapData);
		return (px: array, w: bitmap2.Width, h: bitmap2.Height);
	}

	private static Bitmap ToArgb(Bitmap src)
	{
		Bitmap bitmap = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
		using Graphics graphics = Graphics.FromImage(bitmap);
		graphics.CompositingMode = CompositingMode.SourceCopy;
		graphics.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height));
		return bitmap;
	}

	private static byte[] Resize(byte[] px, int w, int h, int tw, int th)
	{
		using Bitmap bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
		for (int i = 0; i < h; i++)
		{
			Marshal.Copy(px, i * w * 4, bitmapData.Scan0 + i * bitmapData.Stride, w * 4);
		}
		bitmap.UnlockBits(bitmapData);
		using Bitmap bitmap2 = new Bitmap(tw, th, PixelFormat.Format32bppArgb);
		using (Graphics graphics = Graphics.FromImage(bitmap2))
		{
			graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
			graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
			graphics.CompositingMode = CompositingMode.SourceCopy;
			using ImageAttributes imageAttributes = new ImageAttributes();
			imageAttributes.SetWrapMode(WrapMode.TileFlipXY);
			graphics.DrawImage(bitmap, new Rectangle(0, 0, tw, th), 0, 0, w, h, GraphicsUnit.Pixel, imageAttributes);
		}
		BitmapData bitmapData2 = bitmap2.LockBits(new Rectangle(0, 0, tw, th), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		byte[] array = new byte[tw * th * 4];
		for (int j = 0; j < th; j++)
		{
			Marshal.Copy(bitmapData2.Scan0 + j * bitmapData2.Stride, array, j * tw * 4, tw * 4);
		}
		bitmap2.UnlockBits(bitmapData2);
		return array;
	}

	public static Texture Make(byte[] bgra, int w, int h, TextureFormat fmt)
	{
		return Build(bgra, w, h, fmt, 1);
	}

	public void ReplaceWith(string name, Texture tex)
	{
		Texture texture = Get(name);
		tex.Name = texture.Name;
		tex.NameHash = texture.NameHash;
		Swap(texture, tex);
		replaced.Add(texture.Name);
	}

	private static Texture Build(byte[] px, int w, int h, TextureFormat fmt, int maxLevels)
	{
		List<byte[]> list = new List<byte[]>();
		int num = w;
		int num2 = h;
		byte[] array = px;
		bool flag = ((fmt == TextureFormat.D3DFMT_DXT1 || fmt == TextureFormat.D3DFMT_ATI2 || fmt == TextureFormat.D3DFMT_DXT5) ? true : false);
		bool flag2 = flag;
		while (true)
		{
			byte[] bgra = array;
			int num3 = num;
			int num4 = num2;
			if (flag2 && (num < 4 || num2 < 4))
			{
				num3 = Math.Max(4, num);
				num4 = Math.Max(4, num2);
				bgra = Spread(array, num, num2, num3, num4);
			}
			List<byte[]> list2 = list;
			list2.Add(fmt switch
			{
				TextureFormat.D3DFMT_DXT1 => BcEncoder.Encode(bgra, num3, num4, alpha: false), 
				TextureFormat.D3DFMT_DXT5 => BcEncoder.Encode(bgra, num3, num4, alpha: true), 
				TextureFormat.D3DFMT_ATI2 => BcEncoder.EncodeBc5(bgra, num3, num4), 
				_ => array, 
			});
			if (list.Count >= maxLevels || (num <= 1 && num2 <= 1) || (maxLevels >= 16 && (num <= 4 || num2 <= 4)))
			{
				break;
			}
			array = Half(array, num, num2);
			num = Math.Max(1, num / 2);
			num2 = Math.Max(1, num2 / 2);
		}
		int num5 = ((fmt == TextureFormat.D3DFMT_DXT1) ? 8 : 16);
		int num6 = ((fmt == TextureFormat.D3DFMT_A8R8G8B8) ? (w * 4) : (Math.Max(1, (w + 3) / 4) * num5 / 4));
		return new Texture
		{
			Width = (ushort)w,
			Height = (ushort)h,
			Depth = 1,
			Levels = (byte)list.Count,
			Format = fmt,
			Stride = (ushort)num6,
			Data = new TextureData
			{
				FullData = list.SelectMany((byte[] l) => l).ToArray()
			}
		};
	}

	private static byte[] Spread(byte[] px, int w, int h, int nw, int nh)
	{
		byte[] array = new byte[nw * nh * 4];
		for (int i = 0; i < nh; i++)
		{
			for (int j = 0; j < nw; j++)
			{
				Buffer.BlockCopy(px, (i * h / nh * w + j * w / nw) * 4, array, (i * nw + j) * 4, 4);
			}
		}
		return array;
	}

	private static byte[] Half(byte[] px, int w, int h)
	{
		int num = Math.Max(1, w / 2);
		int num2 = Math.Max(1, h / 2);
		byte[] array = new byte[num * num2 * 4];
		for (int i = 0; i < num2; i++)
		{
			for (int j = 0; j < num; j++)
			{
				int num3 = Math.Min(2 * j, w - 1);
				int num4 = Math.Min(2 * j + 1, w - 1);
				int num5 = Math.Min(2 * i, h - 1);
				int num6 = Math.Min(2 * i + 1, h - 1);
				for (int k = 0; k < 4; k++)
				{
					int num7 = px[(num5 * w + num3) * 4 + k] + px[(num5 * w + num4) * 4 + k] + px[(num6 * w + num3) * 4 + k] + px[(num6 * w + num4) * 4 + k];
					array[(i * num + j) * 4 + k] = (byte)((num7 + 2) / 4);
				}
			}
		}
		return array;
	}

	public static TextureDoc LoadFromArchive(RpfFileEntry entry)
	{
		byte[] array = entry.File.ExtractFile(entry) ?? throw new InvalidDataException("Couldn't read " + entry.Name + " from the archive" + ((entry.File.LastException != null) ? (": " + entry.File.LastException.Message) : "."));
		GameFile f = Read(entry.Name, array, entry);
		List<TextureDictionary> list = DictsOf(f);
		if (list.Count == 0)
		{
			throw new InvalidDataException(entry.Name + " has no textures in it.");
		}
		TextureDoc textureDoc = new TextureDoc(entry.Path, f, list)
		{
			ArchiveEntry = entry
		};
		if (textureDoc.IsModel && entry is RpfResourceFileEntry rpfResourceFileEntry)
		{
			textureDoc.resEntry = rpfResourceFileEntry;
			textureDoc.KeepRaw((byte[])array.Clone(), rpfResourceFileEntry.SystemFlags.Size);
		}
		return textureDoc;
	}

	public static bool HasTextures(RpfFileEntry entry)
	{
		if (entry.NameLower.EndsWith(".ytd"))
		{
			return true;
		}
		try
		{
			byte[] array = entry.File.ExtractFile(entry);
			return array != null && DictsOf(Read(entry.Name, array, entry)).Count > 0;
		}
		catch
		{
			return false;
		}
	}

	public void SaveToArchive()
	{
		if (ArchiveEntry == null)
		{
			throw new InvalidOperationException("This texture dictionary isn't inside an archive.");
		}
		byte[] data2;
		if (IsModel)
		{
			if (resEntry == null)
			{
				throw new InvalidOperationException("This model can't be saved back into its archive.");
			}
			byte[] data = Patched();
			data2 = ResourceBuilder.AddResourceHeader(resEntry, ResourceBuilder.Compress(data));
			raw = data;
		}
		else
		{
			data2 = Build();
		}
		ArchiveEntry = RpfFile.CreateFile(ArchiveEntry.Parent, ArchiveEntry.Name, data2);
		if (ArchiveEntry is RpfResourceFileEntry rpfResourceFileEntry)
		{
			resEntry = rpfResourceFileEntry;
		}
		Dirty = false;
		foreach (Texture texture in Textures)
		{
			originals[texture.Name] = texture;
		}
		replaced.Clear();
	}

	public void Save(string? path = null)
	{
		if (path == null)
		{
			path = Path;
		}
		byte[] array2;
		if (IsModel)
		{
			byte[] data = Patched();
			byte[] array = ResourceBuilder.Compress(data);
			if (header != null)
			{
				array2 = new byte[16 + array.Length];
				Buffer.BlockCopy(header, 0, array2, 0, 16);
				Buffer.BlockCopy(array, 0, array2, 16, array.Length);
			}
			else
			{
				if (resEntry == null)
				{
					throw new InvalidOperationException("This model can't be saved.");
				}
				array2 = ResourceBuilder.AddResourceHeader(resEntry, array);
			}
			raw = data;
		}
		else
		{
			array2 = Build();
		}
		string text = path + ".tmp";
		File.WriteAllBytes(text, array2);
		File.Move(text, path, overwrite: true);
		Path = path;
		ArchiveEntry = null;
		Dirty = false;
		foreach (Texture texture in Textures)
		{
			originals[texture.Name] = texture;
		}
		replaced.Clear();
	}
}
