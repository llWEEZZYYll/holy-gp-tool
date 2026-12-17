using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using HolyGP.Textures;

namespace HolyGP.Clouds;

internal static class CloudCheck
{
	public static object Pictures(string archive)
	{
		List<object> list = new List<object>();
		foreach (RpfFileEntry item in from e in CloudRpf.Files(CloudRpf.Scan(archive))
			where (e.NameLower.EndsWith(".ytd") || e.NameLower.EndsWith(".ydr")) && CloudRpf.KindOf(e.Name) == "hat"
			select e)
		{
			TextureDoc textureDoc;
			try
			{
				textureDoc = TextureDoc.LoadFromArchive(item);
			}
			catch
			{
				continue;
			}
			if (textureDoc.Textures.Count == 0)
			{
				continue;
			}
			foreach (Texture texture2 in textureDoc.Textures)
			{
				if (TextureDoc.IsNormalName(texture2.Name))
				{
					continue;
				}
				string n = textureDoc.NormalFor(texture2.Name);
				Texture texture = ((n != null) ? textureDoc.Textures.FirstOrDefault((Texture x) => x.Name == n) : null);
				byte[] array = null;
				byte[] array2 = null;
				try
				{
					array = Small(textureDoc.Png(texture2, 512));
				}
				catch
				{
				}
				try
				{
					if (texture != null)
					{
						array2 = Small(textureDoc.Png(texture, 512));
					}
				}
				catch
				{
				}
				if (array != null)
				{
					list.Add(new
					{
						hat = Path.GetFileNameWithoutExtension(item.Name),
						inModel = item.NameLower.EndsWith(".ydr"),
						name = texture2.Name,
						width = (int)texture2.Width,
						height = (int)texture2.Height,
						format = TextureDoc.FormatName(texture2.Format),
						picture = "data:image/png;base64," + Convert.ToBase64String(array),
						shading = ((array2 == null) ? null : ("data:image/png;base64," + Convert.ToBase64String(array2)))
					});
				}
			}
		}
		return new
		{
			ok = true,
			archive = archive,
			hats = list
		};
	}

	private static byte[]? Small(byte[]? png)
	{
		if (png == null)
		{
			return null;
		}
		using Bitmap bitmap = new Bitmap(new MemoryStream(png));
		if (Math.Max(bitmap.Width, bitmap.Height) <= 512)
		{
			return png;
		}
		double num = 512.0 / (double)Math.Max(bitmap.Width, bitmap.Height);
		using Bitmap bitmap2 = new Bitmap(bitmap, Math.Max(1, (int)((double)bitmap.Width * num)), Math.Max(1, (int)((double)bitmap.Height * num)));
		using MemoryStream memoryStream = new MemoryStream();
		bitmap2.Save(memoryStream, ImageFormat.Png);
		return memoryStream.ToArray();
	}
}
