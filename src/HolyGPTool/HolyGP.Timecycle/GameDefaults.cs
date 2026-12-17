using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using CodeWalker.GameFiles;

namespace HolyGP.Timecycle;

internal static class GameDefaults
{
	private static readonly object gate = new object();

	private static string? loadedFrom;

	private static Dictionary<string, byte[]>? files;

	private static Dictionary<string, byte[]>? level;

	public static string? FindGta()
	{
		List<string> list = new List<string>();
		string[] array;
		try
		{
			string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM", "FiveM.app", "CitizenFX.ini");
			if (File.Exists(path))
			{
				array = File.ReadAllLines(path);
				foreach (string text in array)
				{
					if (text.StartsWith("IVPath=", StringComparison.OrdinalIgnoreCase))
					{
						list.Add(text.Substring("IVPath=".Length).Trim());
					}
				}
			}
		}
		catch
		{
		}
		array = new string[2]
		{
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
		};
		foreach (string text2 in array)
		{
			list.Add(Path.Combine(text2, "Rockstar Games", "Grand Theft Auto V Legacy"));
			list.Add(Path.Combine(text2, "Rockstar Games", "Grand Theft Auto V"));
			InlineArray5<string> buffer = default;
			buffer[0] = text2;
			buffer[1] = "Steam";
			buffer[2] = "steamapps";
			buffer[3] = "common";
			buffer[4] = "Grand Theft Auto V Legacy";
			list.Add(Path.Combine(buffer));
			InlineArray5<string> buffer2 = default;
			buffer2[0] = text2;
			buffer2[1] = "Steam";
			buffer2[2] = "steamapps";
			buffer2[3] = "common";
			buffer2[4] = "Grand Theft Auto V";
			list.Add(Path.Combine(buffer2));
			list.Add(Path.Combine(text2, "Epic Games", "GTAV"));
		}
		return list.FirstOrDefault(IsGta);
	}

	public static bool IsGta(string? folder)
	{
		if (!string.IsNullOrWhiteSpace(folder) && File.Exists(Path.Combine(folder, "common.rpf")))
		{
			if (!File.Exists(Path.Combine(folder, "GTA5.exe")))
			{
				return File.Exists(Path.Combine(folder, "GTA5_Enhanced.exe"));
			}
			return true;
		}
		return false;
	}

	public static IReadOnlyDictionary<string, byte[]> LevelFiles(string gta)
	{
		WeatherFiles(gta);
		lock (gate)
		{
			return level;
		}
	}

	public static IReadOnlyDictionary<string, byte[]> WeatherFiles(string gta)
	{
		lock (gate)
		{
			if (files != null && string.Equals(loadedFrom, gta, StringComparison.OrdinalIgnoreCase))
			{
				return files;
			}
			if (!IsGta(gta))
			{
				throw new DirectoryNotFoundException("That isn't a GTA V folder (it needs GTA5.exe and common.rpf): " + gta);
			}
			bool gen = !File.Exists(Path.Combine(gta, "GTA5.exe"));
			try
			{
				GTA5Keys.LoadFromPath(gta, gen);
			}
			catch (Exception ex)
			{
				throw new InvalidOperationException("Couldn't work out the game's keys from its GTA5.exe: " + ex.Message, ex);
			}
			Dictionary<string, byte[]> found = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, byte[]> levels = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
			string[] array = new string[2]
			{
				"common.rpf",
				Path.Combine("update", "update.rpf")
			};
			foreach (string text in array)
			{
				string text2 = Path.Combine(gta, text);
				if (File.Exists(text2))
				{
					RpfFile rpfFile = new RpfFile(text2, text);
					rpfFile.ScanStructure(null, (string _) =>
					{
					});
					if (rpfFile.AllEntries != null)
					{
						Walk(rpfFile);
					}
				}
			}
			if (!found.ContainsKey("w_extrasunny.xml"))
			{
				throw new InvalidDataException("Couldn't read the default weather files from that GTA V install. Is it a complete, unmodded install?");
			}
			loadedFrom = gta;
			level = levels;
			return files = found;
			void Walk(RpfFile rpf)
			{
				foreach (RpfEntry item in rpf.AllEntries ?? new List<RpfEntry>())
				{
					if (!(item is RpfFileEntry rpfFileEntry))
					{
						continue;
					}
					string text3 = rpfFileEntry.Path.ToLowerInvariant();
					if (!text3.EndsWith(".xml") && !text3.EndsWith(".meta") && !text3.EndsWith("\\visualsettings.dat"))
					{
						continue;
					}
					int num = text3.IndexOf("\\data\\levels\\gta5\\", StringComparison.Ordinal);
					string text4 = ((num < 0) ? null : text3.Substring(num + "\\data\\levels\\gta5\\".Length));
					int num2;
					switch (text4)
					{
					default:
						num2 = (text4.StartsWith("weather\\") ? 1 : 0);
						break;
					case "weather.xml":
					case "water.xml":
					case "time.xml":
						num2 = 1;
						break;
					case null:
						num2 = 0;
						break;
					}
					bool flag = (byte)num2 != 0;
					string text5;
					bool flag2;
					if (!flag)
					{
						int num3 = text3.IndexOf("update.rpf\\common\\data\\", StringComparison.Ordinal);
						if (text3.StartsWith("common.rpf\\data\\", StringComparison.Ordinal))
						{
							text5 = text3.Substring("common.rpf\\data\\".Length);
						}
						else
						{
							text5 = ((num3 >= 0) ? text3.Substring(num3 + "update.rpf\\common\\data\\".Length) : null);
						}
						if (text5 != null)
						{
							int length = text5.Length;
							if (length <= 18)
							{
								if (length != 10)
								{
									if (length != 16)
									{
										if (length == 18)
										{
											char c = text5[0];
											if (c != 'c')
											{
												if (c == 'v' && text5 == "visualsettings.dat")
												{
													goto IL_01ec;
												}
											}
											else if (text5 == "cloudkeyframes.xml")
											{
												goto IL_01ec;
											}
										}
									}
									else if (text5 == "hbaosettings.xml")
									{
										goto IL_01ec;
									}
								}
								else if (text5 == "clouds.xml")
								{
									goto IL_01ec;
								}
							}
							else if (length != 24)
							{
								if (length != 25)
								{
									if (length == 32 && text5 == "effects\\vfxlightningsettings.xml")
									{
										goto IL_01ec;
									}
								}
								else if (text5 == "materials\\procedural.meta")
								{
									goto IL_01ec;
								}
							}
							else if (text5 == "cpqsmix_ssaosettings.xml")
							{
								goto IL_01ec;
							}
						}
						flag2 = false;
						goto IL_01f4;
					}
					goto IL_021f;
					IL_01f4:
					if (flag2 || (text5 != null && text5.StartsWith("timecycle\\timecycle_mods_") && text5.EndsWith(".xml")))
					{
						flag = true;
						text4 = text5;
					}
					goto IL_021f;
					IL_021f:
					if (flag || (text3.EndsWith(".xml") && text3.Contains("\\data\\timecycle\\w_")))
					{
						byte[] array2 = rpf.ExtractFile(rpfFileEntry);
						if (array2 != null && array2.Length != 0)
						{
							if (flag)
							{
								levels[text4] = array2;
							}
							else
							{
								found[rpfFileEntry.Name.ToLowerInvariant()] = array2;
							}
						}
					}
					continue;
					IL_01ec:
					flag2 = true;
					goto IL_01f4;
				}
				foreach (RpfFile item2 in rpf.Children ?? new List<RpfFile>())
				{
					Walk(item2);
				}
			}
		}
	}
}
