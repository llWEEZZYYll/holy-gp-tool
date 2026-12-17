using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace HolyGP.Timecycle;

internal static class D10
{
	private const string Marker = "holy-d10.json";

	public static string DefaultFolder()
	{
		string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Holy GP Tool", "D10 packs");
		Directory.CreateDirectory(text);
		return text;
	}

	public static NewPack.Result Create(string folder, string name, string gta)
	{
		NewPack.Result result = NewPack.Create(folder, name, "cycle", sameLook: true, gta);
		string text = Path.Combine(result.Citizen, "common", "data");
		foreach (var (text3, bytes) in GameDefaults.LevelFiles(gta))
		{
			if (!text3.StartsWith("weather\\", StringComparison.OrdinalIgnoreCase) && !text3.StartsWith("effects\\", StringComparison.OrdinalIgnoreCase))
			{
				bool flag;
				switch (text3)
				{
				case "weather.xml":
				case "water.xml":
				case "time.xml":
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				string path = (flag ? Path.Combine("levels", "gta5", text3) : text3);
				string path2 = Path.Combine(text, path);
				Directory.CreateDirectory(Path.GetDirectoryName(path2));
				File.WriteAllBytes(path2, bytes);
			}
		}
		return result with
		{
			Files = Directory.GetFiles(text, "*", SearchOption.AllDirectories).Length
		};
	}

	public static void Mark(string pack, string look, string seed, string? swatch)
	{
		if (!Directory.Exists(Path.Combine(pack, "citizen")))
		{
			throw new DirectoryNotFoundException("That isn't a pack: " + pack);
		}
		File.WriteAllText(Path.Combine(pack, "holy-d10.json"), JsonSerializer.Serialize(new
		{
			look = look,
			seed = seed,
			swatch = swatch,
			made = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
		}), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
	}

	public static List<object> List(string folder)
	{
		List<(DateTime, object)> list = new List<(DateTime, object)>();
		if (!Directory.Exists(folder))
		{
			return new List<object>();
		}
		string[] directories = Directory.GetDirectories(folder);
		foreach (string text in directories)
		{
			string path = Path.Combine(text, "holy-d10.json");
			InlineArray6<string> buffer = default;
			buffer[0] = text;
			buffer[1] = "citizen";
			buffer[2] = "common";
			buffer[3] = "data";
			buffer[4] = "timecycle";
			buffer[5] = "w_extrasunny.xml";
			string text2 = Path.Combine(buffer);
			if (!File.Exists(path) || !File.Exists(text2))
			{
				continue;
			}
			string look = null;
			string seed = null;
			string swatch = null;
			string made = null;
			try
			{
				JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
				try
				{
					string? text3 = S("look");
					string? text4 = S("seed");
					string? text5 = S("swatch");
					made = S("made");
					swatch = text5;
					seed = text4;
					look = text3;
				}
				finally
				{
					if (doc != null)
					{
						((IDisposable)doc).Dispose();
					}
				}
				string? S(string k)
				{
					if (!doc.RootElement.TryGetProperty(k, out var value) || value.ValueKind != JsonValueKind.String)
					{
						return null;
					}
					return value.GetString();
				}
			}
			catch
			{
			}
			list.Add((File.GetLastWriteTime(path), new
			{
				name = Path.GetFileName(text),
				pack = text,
				citizen = Path.Combine(text, "citizen"),
				first = text2,
				look = look,
				seed = seed,
				swatch = swatch,
				made = made
			}));
		}
		return list.OrderByDescending(((DateTime When, object Item) x) => x.When).Select(((DateTime When, object Item) x) => x.Item).ToList();
	}
}
