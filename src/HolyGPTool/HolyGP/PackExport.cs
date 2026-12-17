using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using HolyGP.Clouds;

namespace HolyGP;

internal static class PackExport
{
	public sealed record Item(string Source, string ZipPath, long Size);

	public sealed record Plan(string Citizen, List<Item> Files, long LeftOutBytes, int LeftOutFiles, long JunkBytes, int JunkFiles, List<string> Clouds);

	private static readonly string[] JunkEndings = new string[5] { ".holybak", ".bak", ".tmp", ".old", ".new" };

	private static readonly string[] JunkNames = new string[3] { ".gitignore", "desktop.ini", "thumbs.db" };

	private const string InstallNote = "How to install.txt";

	private static bool IsJunk(string path)
	{
		string name = Path.GetFileName(path).ToLowerInvariant();
		if (!JunkNames.Contains(name) && !JunkEndings.Any((string e) => name.EndsWith(e)))
		{
			return name.Contains(".before-");
		}
		return true;
	}

	public static string FindCitizen(string folder)
	{
		if (Directory.Exists(Path.Combine(folder, "common", "data")))
		{
			return folder;
		}
		string text = Path.Combine(folder, "citizen");
		if (Directory.Exists(Path.Combine(text, "common", "data")))
		{
			return text;
		}
		throw new InvalidDataException("No pack found here — pick the pack's citizen folder (the one with common\\data inside).");
	}

	public static Plan Scan(string folder, IEnumerable<string> extraRpfs)
	{
		string text = FindCitizen(folder);
		string text2 = Path.Combine(text, "common");
		List<Item> list = new List<Item>();
		long num = 0L;
		long num2 = 0L;
		int num3 = 0;
		int num4 = 0;
		foreach (string item in Directory.EnumerateFiles(text, "*", SearchOption.AllDirectories))
		{
			long length = new FileInfo(item).Length;
			if (!item.StartsWith(text2 + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
			{
				num2 += length;
				num4++;
			}
			else if (IsJunk(item))
			{
				num += length;
				num3++;
			}
			else
			{
				list.Add(new Item(item, "citizen/" + Path.GetRelativePath(text, item).Replace('\\', '/'), length));
			}
		}
		List<string> list2 = extraRpfs.Where(File.Exists).Select(Path.GetFullPath).ToList();
		List<string> list3 = new List<string>();
		string path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(text).TrimEnd(new char[2] { '\\', '/' })) ?? "", "mods");
		if (Directory.Exists(path))
		{
			foreach (string item2 in Directory.GetFiles(path, "*.rpf").OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase))
			{
				if (list2.Contains(Path.GetFullPath(item2), StringComparer.OrdinalIgnoreCase))
				{
					continue;
				}
				try
				{
					if (CloudRpf.List(item2).Any((CloudRpf.Item i) => i.Kind != "other" || i.Name.Equals("fxweather.ytd", StringComparison.OrdinalIgnoreCase)))
					{
						list3.Add(item2);
					}
				}
				catch
				{
				}
			}
		}
		foreach (string item3 in list3.Concat(list2))
		{
			list.Add(new Item(item3, "mods/" + Path.GetFileName(item3), new FileInfo(item3).Length));
		}
		return new Plan(text, list, num2, num4, num, num3, list3);
	}

	public static long Export(Plan plan, string zipPath)
	{
		string text = zipPath + ".part";
		if (File.Exists(text))
		{
			File.Delete(text);
		}
		using (ZipArchive zipArchive = ZipFile.Open(text, ZipArchiveMode.Create))
		{
			foreach (Item file in plan.Files)
			{
				zipArchive.CreateEntryFromFile(file.Source, file.ZipPath, CompressionLevel.Optimal);
			}
			if (plan.Files.Any((Item f) => f.ZipPath.StartsWith("mods/")))
			{
				using StreamWriter streamWriter = new StreamWriter(zipArchive.CreateEntry("How to install.txt", CompressionLevel.Optimal).Open());
				streamWriter.Write("How to install this pack\r\n\r\n1. Close FiveM.\r\n2. Open your FiveM Application Data folder (right-click the FiveM shortcut > Open file location > FiveM Application Data).\r\n3. Copy the \"citizen\" folder from this zip over the one there.\r\n4. Copy the \"mods\" folder from this zip over the one there (make it if there isn't one).\r\n   The pack's clouds are in mods - without this step you get the sky but not the clouds.\r\n5. Start FiveM.\r\n");
			}
		}
		File.Move(text, zipPath, overwrite: true);
		return new FileInfo(zipPath).Length;
	}
}
