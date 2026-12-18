using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using HolyGP.Textures;

namespace HolyGP.Clouds;

/// <summary>
/// UFOs on a Northern Lights sky pack. Unlike the shooting stars, which swap every flipbook in
/// aurora.ytd for the same one, this puts the UFOs only on the curtain-end flipbooks
/// (aurora_l_end / aurora_r_end): those few sheets show one picture of the flipbook the right way
/// up, while "aurora" is used by dozens of long curtains that show it turned on its side and four
/// pictures long (a wall of stretched saucers). "aurora" gets its own picture instead - normally
/// an empty one, so the long curtains disappear. A pack with no *_end pictures gets the UFOs on
/// every picture, as the shooting stars do.
/// </summary>
internal static class Ufos
{
	private static string ModsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM", "FiveM.app", "mods");

	private static bool IsEnd(Texture t) => t.Name.EndsWith("_end", StringComparison.OrdinalIgnoreCase);

	public static object Make(string src, string dest, byte[] ends, byte[]? main)
	{
		if (!File.Exists(src))
		{
			throw new FileNotFoundException("That RPF isn't there any more: " + src);
		}
		string tag = Guid.NewGuid().ToString("N").Substring(0, 8);
		string rpf = Path.Combine(Path.GetTempPath(), "holygp-ufos-" + tag + ".rpf");
		string endsPng = Path.Combine(Path.GetTempPath(), "holygp-ufos-" + tag + "-ends.png");
		string mainPng = Path.Combine(Path.GetTempPath(), "holygp-ufos-" + tag + "-main.png");
		File.Copy(src, rpf, overwrite: true);
		File.WriteAllBytes(endsPng, ends);
		if (main != null)
		{
			File.WriteAllBytes(mainPng, main);
		}
		try
		{
			RpfArchive archive = RpfArchive.Open(rpf);
			RpfFileEntry entry = archive.Ytds.FirstOrDefault((RpfFileEntry e) => e.Name.Equals("aurora.ytd", StringComparison.OrdinalIgnoreCase))
				?? throw new InvalidDataException("That RPF has no aurora.ytd, so it isn't a Northern Lights sky pack.");
			TextureDoc doc = TextureDoc.LoadFromArchive(entry);
			if (doc.Textures.Count == 0)
			{
				throw new InvalidDataException("aurora.ytd in that RPF has no pictures in it.");
			}
			bool hasEnds = doc.Textures.Any(IsEnd);
			int ufoSheets = 0, cleared = 0;
			foreach (Texture t in doc.Textures.ToList())
			{
				if (!hasEnds || IsEnd(t))
				{
					// A smaller (power-of-two) picture is kept as it is: an empty one needs no room.
					doc.Replace(t.Name, endsPng, TextureDoc.ImportFormat.SameAsOriginal, matchSize: false);
					ufoSheets++;
				}
				else if (main != null)
				{
					// A bigger picture (twice the size: sharper pictures in the same places) is kept as it is.
					doc.Replace(t.Name, mainPng, TextureDoc.ImportFormat.SameAsOriginal, matchSize: false);
					cleared++;
				}
			}
			doc.SaveToArchive();
			List<string> problems = CloudRpf.Verify(rpf);
			if (problems != null && problems.Count > 0)
			{
				throw new InvalidDataException("The new RPF didn't come out sound (" + string.Join("; ", problems.Take(3)) + "), so it wasn't kept.");
			}
			Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dest)));
			if (File.Exists(dest))
			{
				Backups.Keep(dest);
			}
			File.Copy(rpf, dest, overwrite: true);
			return new
			{
				ok = true,
				rpf = dest,
				textures = ufoSheets + cleared,
				ufoSheets,
				cleared,
				endsOnly = hasEnds
			};
		}
		finally
		{
			foreach (string f in new[] { rpf, endsPng, mainPng })
			{
				try
				{
					File.Delete(f);
				}
				catch
				{
				}
			}
		}
	}

	public static object Install(string src, string name, byte[] ends, byte[]? main)
	{
		name = string.Concat(name.Trim().Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
		if (name.Length == 0)
		{
			name = "holy_ufos";
		}
		if (!Directory.Exists(ModsDir))
		{
			throw new DirectoryNotFoundException("FiveM's mods folder wasn't found. Start FiveM once, or use Save as… and copy the file yourself.");
		}
		return Make(src, Path.Combine(ModsDir, name + ".rpf"), ends, main);
	}
}
