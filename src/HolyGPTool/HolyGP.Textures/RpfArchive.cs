using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;

namespace HolyGP.Textures;

internal sealed class RpfArchive
{
	public string Path { get; }

	public RpfFile Root { get; }

	public List<RpfFileEntry> Ytds { get; } = new List<RpfFileEntry>();

	public string? BackupPath { get; private set; }

	private RpfArchive(string path, RpfFile root)
	{
		Path = path;
		Root = root;
	}

	public static RpfArchive Open(string path)
	{
		using (FileStream fileStream = File.OpenRead(path))
		{
			byte[] array = new byte[16];
			if (fileStream.Read(array, 0, 16) < 16 || BitConverter.ToUInt32(array, 0) != 1380992567)
			{
				throw new InvalidDataException("This isn't a GTA V archive (no RPF7 header).");
			}
			RpfEncryption rpfEncryption = (RpfEncryption)BitConverter.ToUInt32(array, 12);
			if ((rpfEncryption == RpfEncryption.NG || rpfEncryption == RpfEncryption.AES) ? true : false)
			{
				throw new InvalidDataException("This archive is " + ((rpfEncryption == RpfEncryption.NG) ? "NG" : "AES") + "-encrypted, which needs the game's keys to open — not supported yet. Archives made for FiveM mods are usually OPEN and work fine.");
			}
		}
		List<string> errors = new List<string>();
		RpfFile rpfFile = new RpfFile(path, System.IO.Path.GetFileName(path));
		rpfFile.ScanStructure(null, (string e) =>
		{
			errors.Add(e);
		});
		if (rpfFile.LastException != null || rpfFile.AllEntries == null)
		{
			throw new InvalidDataException("Couldn't read the archive: " + (rpfFile.LastException?.Message ?? errors.FirstOrDefault() ?? "unknown error"));
		}
		RpfArchive rpfArchive = new RpfArchive(path, rpfFile);
		rpfArchive.Collect(rpfFile);
		return rpfArchive;
	}

	private void Collect(RpfFile rpf)
	{
		foreach (RpfEntry item in rpf.AllEntries ?? new List<RpfEntry>())
		{
			if (item is RpfFileEntry rpfFileEntry && TextureDoc.CanHold(rpfFileEntry.Name) && TextureDoc.HasTextures(rpfFileEntry))
			{
				Ytds.Add(rpfFileEntry);
			}
		}
		foreach (RpfFile item2 in rpf.Children ?? new List<RpfFile>())
		{
			Collect(item2);
		}
	}

	public RpfFileEntry Find(string entryPath)
	{
		return Ytds.FirstOrDefault((RpfFileEntry e) => e.Path.Equals(entryPath, StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException("No textures at " + entryPath);
	}

	public void EnsureBackup()
	{
		if (BackupPath == null)
		{
			BackupPath = Backups.Keep(Path);
		}
	}

	public string Display(RpfFileEntry e)
	{
		string path = e.Path;
		string path2 = Root.Path;
		if (!path.StartsWith(path2, StringComparison.OrdinalIgnoreCase))
		{
			return path;
		}
		return path.Substring(path2.Length).TrimStart('\\');
	}
}
