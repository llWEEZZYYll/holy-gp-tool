using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using HolyGP.Textures;

namespace HolyGP.Clouds;

internal static class Meteors
{
	private static string ModsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM", "FiveM.app", "mods");

	private static RpfFileEntry? Sheets(RpfArchive a)
	{
		return a.Ytds.FirstOrDefault((RpfFileEntry e) => e.Name.Equals("aurora.ytd", StringComparison.OrdinalIgnoreCase));
	}

	public static object Check(string rpf)
	{
		RpfFileEntry rpfFileEntry = Sheets(RpfArchive.Open(rpf));
		if (rpfFileEntry == null)
		{
			return new
			{
				ok = true,
				fits = false,
				textures = Array.Empty<object>()
			};
		}
		TextureDoc textureDoc = TextureDoc.LoadFromArchive(rpfFileEntry);
		return new
		{
			ok = true,
			fits = true,
			textures = textureDoc.Textures.Select((Texture t) => new
			{
				name = t.Name,
				width = (int)t.Width,
				height = (int)t.Height,
				format = TextureDoc.FormatName(t.Format)
			}).ToArray()
		};
	}

	public static string? Installed()
	{
		if (!Directory.Exists(ModsDir))
		{
			return null;
		}
		foreach (string item in Directory.GetFiles(ModsDir, "*.rpf").OrderByDescending(File.GetLastWriteTimeUtc))
		{
			try
			{
				if (Sheets(RpfArchive.Open(item)) != null)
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

	public static object Make(string src, string dest, byte[] flipbook)
	{
		if (!File.Exists(src))
		{
			throw new FileNotFoundException("That RPF isn't there any more: " + src);
		}
		string text = Path.Combine(Path.GetTempPath(), "holygp-meteors-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".rpf");
		string text2 = Path.ChangeExtension(text, ".png");
		File.Copy(src, text, overwrite: true);
		File.WriteAllBytes(text2, flipbook);
		try
		{
			TextureDoc textureDoc = TextureDoc.LoadFromArchive(Sheets(RpfArchive.Open(text)) ?? throw new InvalidDataException("That RPF has no aurora.ytd, so it isn't a Northern Lights sky pack. Pick the Northern Lights RPF (or a shooting-star one made from it)."));
			if (textureDoc.Textures.Count == 0)
			{
				throw new InvalidDataException("aurora.ytd in that RPF has no pictures in it.");
			}
			foreach (Texture item in textureDoc.Textures.ToList())
			{
				textureDoc.Replace(item.Name, text2, TextureDoc.ImportFormat.SameAsOriginal, matchSize: true);
			}
			textureDoc.SaveToArchive();
			List<string> list = CloudRpf.Verify(text);
			if (list != null && list.Count > 0)
			{
				throw new InvalidDataException("The new RPF didn't come out sound (" + string.Join("; ", list.Take(3)) + "), so it wasn't kept.");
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
				textures = textureDoc.Textures.Count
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
			try
			{
				File.Delete(text2);
			}
			catch
			{
			}
		}
	}

	public static object Install(string src, string name, byte[] flipbook)
	{
		name = string.Concat(name.Trim().Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
		if (name.Length == 0)
		{
			name = "holy_shootingstars";
		}
		if (!Directory.Exists(ModsDir))
		{
			throw new DirectoryNotFoundException("FiveM's mods folder wasn't found. Start FiveM once, or use Save as… and copy the file yourself.");
		}
		return Make(src, Path.Combine(ModsDir, name + ".rpf"), flipbook);
	}
}
