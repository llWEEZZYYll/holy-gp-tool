using System;
using HolyGP.Clouds;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using System.Text;

namespace HolyGP.Timecycle;

/// <summary>
/// The "purple space" look: a deep purple sky day and night, purple-lavender light over everything
/// (so snow and roads come out lavender), purple fog and lilac clouds. It works on every weather
/// timecycle in a pack's timecycle folder at once (each file is backed up first), and can also take
/// all the snow out of the pack (<see cref="NoSnow"/>).
///
/// Colours are swapped, not set: each colour keeps its strength (its strongest channel) at each time
/// of day and only its hue changes, so the pack's own day/night brightness stays as it was. The night sky is lifted to
/// a share of the day sky's brightness (<see cref="Options.Night"/>) so it is purple, not black.
/// </summary>
internal static class PurpleSky
{
	/// <summary>Palette: "purple" (the purple space look) or "red" (the blood-red genjutsu look).</summary>
	public record Options(double Strength = 1.0, double Night = 1.0, double Light = 0.65, bool NoSnow = true, string? Gta = null, string Palette = "purple");

	/// <summary>The colours one look swaps in: sky top, sky horizon, clouds, fog, light, colour grade.</summary>
	private record Look(double[] Zenith, double[] Horizon, double[] Clouds, double[] Fog, double[] Light, double[] Grade);

	private static readonly Look Purple = new(
		new[] { 0.30, 0.07, 0.78 }, new[] { 0.62, 0.18, 0.98 }, new[] { 0.72, 0.52, 1.0 },
		new[] { 0.48, 0.24, 0.88 }, new[] { 0.80, 0.60, 1.0 }, new[] { 1.0, 0.82, 1.22 });

	private static readonly Look Red = new(
		new[] { 0.55, 0.02, 0.03 }, new[] { 1.0, 0.10, 0.06 }, new[] { 1.0, 0.30, 0.26 },
		new[] { 0.90, 0.10, 0.08 }, new[] { 1.0, 0.50, 0.45 }, new[] { 1.22, 0.78, 0.78 });

	private static Look LookFor(Options o) => string.Equals(o.Palette, "red", StringComparison.OrdinalIgnoreCase) ? Red : Purple;

	private static readonly string[] Lights = { "light_dir_col", "light_directional_amb_col", "light_natural_amb_down_col", "light_natural_amb_up_col" };

	private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

	private static bool SkyStem(string stem) =>
		stem.StartsWith("sky_", StringComparison.OrdinalIgnoreCase) && stem.Contains("col", StringComparison.OrdinalIgnoreCase)
		&& !stem.Contains("sun", StringComparison.OrdinalIgnoreCase) && !stem.Contains("moon", StringComparison.OrdinalIgnoreCase)
		&& !stem.Contains("star", StringComparison.OrdinalIgnoreCase);

	/// <summary>Turns one timecycle file purple: every cycle, every region. Returns how many values changed.</summary>
	public static int Apply(TimecycleDoc d, Options o)
	{
		var (Zenith, Horizon, Clouds, Fog, Light, Grade) = LookFor(o);
		double s = Math.Clamp(o.Strength, 0.0, 1.0), night = Math.Clamp(o.Night, 0.0, 2.0), light = Math.Clamp(o.Light, 0.0, 1.0);
		int changed = 0;
		foreach (TimecycleDoc.Cycle cycle in d.Cycles)
		{
			changed += d.ApplyPerRegion(cycle.Name, "*", r =>
			{
				var changes = new Dictionary<string, double[]>();
				foreach (TimecycleDoc.Variable v in r.Variables)
				{
					if (!v.Name.EndsWith("_r", StringComparison.OrdinalIgnoreCase)) continue;
					string stem = v.Name[..^2];
					if (!r.ByName.TryGetValue(stem + "_g", out var vg) || !r.ByName.TryGetValue(stem + "_b", out var vb)) continue;
					double[] hue;
					double amount = s;
					bool floor = false;
					if (SkyStem(stem))
					{
						hue = stem.Contains("cloud", StringComparison.OrdinalIgnoreCase) ? Clouds
							: stem.Contains("zenith", StringComparison.OrdinalIgnoreCase) ? Zenith : Horizon;
						floor = !stem.Contains("cloud", StringComparison.OrdinalIgnoreCase);
					}
					else if (stem.Contains("fog", StringComparison.OrdinalIgnoreCase) && stem.Contains("col", StringComparison.OrdinalIgnoreCase))
					{
						hue = Fog;
					}
					else if (Lights.Contains(stem, StringComparer.OrdinalIgnoreCase))
					{
						hue = Light;
						amount = s * light;
					}
					else if (stem.Equals("postfx_correct_col", StringComparison.OrdinalIgnoreCase))
					{
						// The colour grade: a multiplier, set straight to a lilac tint.
						var tr = new double[d.Keyframes]; var tg = new double[d.Keyframes]; var tb = new double[d.Keyframes];
						for (int t = 0; t < d.Keyframes; t++)
						{
							double r0 = At(v, t), g0 = At(vg, t), b0 = At(vb, t);
							tr[t] = r0 + (Grade[0] - r0) * s * light;
							tg[t] = g0 + (Grade[1] - g0) * s * light;
							tb[t] = b0 + (Grade[2] - b0) * s * light;
						}
						changes[v.Name] = tr; changes[vg.Name] = tg; changes[vb.Name] = tb;
						continue;
					}
					else
					{
						continue;
					}
					// Each colour keeps its strongest channel, so nothing goes brighter than it was.
					double hl = hue.Max();
					double dayMax = Enumerable.Range(0, d.Keyframes).Max(t => Max3(At(v, t), At(vg, t), At(vb, t)));
					var nr = new double[d.Keyframes]; var ng = new double[d.Keyframes]; var nb = new double[d.Keyframes];
					for (int t = 0; t < d.Keyframes; t++)
					{
						double r0 = At(v, t), g0 = At(vg, t), b0 = At(vb, t);
						double l = Max3(r0, g0, b0);
						if (floor) l = Math.Max(l, dayMax * 0.35 * night);
						double k = l / hl;
						nr[t] = r0 + (hue[0] * k - r0) * amount;
						ng[t] = g0 + (hue[1] * k - g0) * amount;
						nb[t] = b0 + (hue[2] * k - b0) * amount;
					}
					changes[v.Name] = nr; changes[vg.Name] = ng; changes[vb.Name] = nb;
				}
				// The sky's brightness multipliers: lift the night ones to a share of the day's.
				if (night > 0)
				{
					foreach (TimecycleDoc.Variable v in r.Variables)
					{
						if (!v.Name.EndsWith("_inten", StringComparison.OrdinalIgnoreCase) || !SkyStem(v.Name)) continue;
						double max = v.Values.Max();
						changes[v.Name] = v.Values.Select(x => Math.Max(x, x + (max * 0.35 * night - x) * s)).ToArray();
					}
				}
				return changes;
			});
		}
		return changed;
	}

	private static double Max3(double a, double b, double c) => Math.Max(a, Math.Max(b, c));

	private static double At(TimecycleDoc.Variable v, int t) => v.Values[Math.Min(t, v.Values.Length - 1)];

	/// <summary>
	/// Turns every weather timecycle in the folder of <paramref name="timecycle"/> purple and saves
	/// them (each backed up first), and makes the pack's snow white if asked.
	/// </summary>
	public static object ApplyPack(string timecycle, Options o)
	{
		string dir = Path.GetDirectoryName(Path.GetFullPath(timecycle)) ?? throw new ArgumentException("No timecycle given.");
		var files = new List<object>();
		int total = 0;
		foreach (string f in Directory.GetFiles(dir, "*.xml").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
		{
			string head;
			using (var sr = new StreamReader(f))
			{
				char[] buf = new char[2048];
				head = new string(buf, 0, sr.Read(buf, 0, buf.Length));
			}
			if (!head.Contains("<timecycle_keyframe_data")) continue;
			TimecycleDoc doc = TimecycleDoc.Load(f);
			int n = Apply(doc, o);
			if (n > 0)
			{
				Backups.Keep(f);
				doc.Save();
			}
			total += n;
			files.Add(new { file = Path.GetFileName(f), changed = n });
		}
		object? snow = o.NoSnow ? NoSnow(timecycle, o.Gta) : null;
		return new { ok = true, files, changed = total, snow };
	}

	/// <summary>
	/// Takes all the snow out, in the pack and in FiveM's own folder (FiveM.app):
	/// every snowy weather in a weather list gets no falling snow, no snow mist and no snow on the ground;
	/// a pack without its own weather list first gets a copy of the game's, so a snowy weather the server
	/// picks (like XMAS) has no snow either. Because a server can still force snow, every snowflake
	/// picture (fxweather.ytd "snow") in the mods folders is made fully see-through too, and if there is
	/// none the game's weather textures go in the pack with a see-through flake - so whatever colour the
	/// flakes were and whatever weather is on, nothing is drawn.
	/// </summary>
	public static object NoSnow(string timecycle, string? gta)
	{
		string timecycleDir = Path.GetDirectoryName(Path.GetFullPath(timecycle)) ?? "";
		string data = Path.GetDirectoryName(timecycleDir) ?? "";
		string list = Path.Combine(data, "levels", "gta5", "weather.xml");
		bool copied = false;
		gta ??= GameDefaults.FindGta();
		if (gta != null && !GameDefaults.IsGta(gta)) gta = null;
		if (!File.Exists(list) && gta != null && GameDefaults.LevelFiles(gta).TryGetValue("weather.xml", out byte[]? game))
		{
			Directory.CreateDirectory(Path.GetDirectoryName(list)!);
			File.WriteAllBytes(list, game);
			copied = true;
		}
		object removed = Snow.Remove(timecycle);
		string pack = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(data))) ?? "";
		var roots = new List<string> { pack };
		string app = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM", "FiveM.app");
		if (Directory.Exists(app) && !Same(app, pack)) roots.Add(app);

		var weathers = new List<string>();
		var effects = new List<string>();
		var pictures = new List<string>();
		foreach (string root in roots)
		{
			string d = Path.Combine(root, "citizen", "common", "data");
			string w = Path.Combine(d, "levels", "gta5", "weather.xml");
			if (!Same(root, pack) && File.Exists(w) && Snow.ZeroWeatherList(w) > 0) weathers.Add(w);
			effects.AddRange(HideFlakes(Path.Combine(d, "levels", "gta5", "weather")));
			pictures.AddRange(SnowFlakes.HideAll(Path.Combine(root, "mods")));
		}
		string? added = null;
		string? note = null;
		if (pictures.Count == 0)
		{
			if (gta != null)
			{
				try { added = SnowFlakes.HideWithGame(pack, gta); }
				catch (Exception ex) { note = "Couldn't add a see-through snowflake: " + ex.Message; }
			}
			else note = "GTA V wasn't found, so the game's snowflake picture couldn't be made see-through.";
		}
		return new { removed, copiedGameList = copied, hasList = File.Exists(list), otherLists = weathers, effects, pictures, added, note };
	}

	/// <summary>
	/// One-click "no snow" for FiveM itself (FiveM.app), no pack needed: takes the snow out of every
	/// weather list in FiveM.app (adding the game's first if there is none and GTA V is found), makes every
	/// snowflake picture in FiveM.app\mods invisible, and if there is none adds an invisible one.
	/// Nothing is deleted; every file changed is backed up first.
	/// </summary>
	public record FiveMResult(string App, int Weathers, bool CopiedGameList, List<string> Effects, List<string> Pictures, string? Added, string? Note);

	public static FiveMResult NoSnowFiveM(string? gta)
	{
		string app = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM", "FiveM.app");
		if (!Directory.Exists(app)) throw new DirectoryNotFoundException("Couldn't find FiveM on this PC (" + app + ").");
		gta ??= GameDefaults.FindGta();
		if (gta != null && !GameDefaults.IsGta(gta)) gta = null;
		string d = Path.Combine(app, "citizen", "common", "data");
		string list = Path.Combine(d, "levels", "gta5", "weather.xml");
		bool copied = false;
		if (!File.Exists(list) && gta != null && GameDefaults.LevelFiles(gta).TryGetValue("weather.xml", out byte[]? game))
		{
			Directory.CreateDirectory(Path.GetDirectoryName(list)!);
			File.WriteAllBytes(list, game);
			copied = true;
		}
		int weathers = File.Exists(list) ? Snow.ZeroWeatherList(list) : 0;
		List<string> effects = HideFlakes(Path.Combine(d, "levels", "gta5", "weather"));
		List<string> pictures = SnowFlakes.HideAll(Path.Combine(app, "mods"));
		string? added = null, note = null;
		if (pictures.Count == 0)
		{
			if (gta != null)
			{
				try { added = SnowFlakes.HideWithGame(app, gta); }
				catch (Exception ex) { note = "Couldn't add an invisible snowflake: " + ex.Message; }
			}
			else note = "GTA V wasn't found, so an invisible snowflake couldn't be added.";
		}
		return new FiveMResult(app, weathers, copied, effects, pictures, added, note);
	}

	public record PurpleResult(string Folder, List<string> Files, List<string> InMods, bool CopiedGame, int Changed, string? Note);

	/// <summary>
	/// One-click purple for FiveM itself (FiveM.app), no pack needed: every timecycle file in
	/// FiveM.app\citizen\common\data\timecycle and every timecycle file inside an archive in FiveM.app\mods
	/// goes purple. With no timecycle files anywhere, the game's are copied into the citizen folder
	/// first (needs GTA V found). Each file or archive changed is backed up first.
	/// </summary>
	public static PurpleResult PurpleFiveM(string? gta, Options? options = null)
	{
		Options o = (options ?? new Options()) with { NoSnow = false };
		string app = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM", "FiveM.app");
		if (!Directory.Exists(app)) throw new DirectoryNotFoundException("Couldn't find FiveM on this PC (" + app + ").");
		string dir = Path.Combine(app, "citizen", "common", "data", "timecycle");
		var files = new List<string>();
		var inMods = new List<string>();
		int changed = 0;
		string? note = null;
		bool copied = false;

		foreach (string rpf in Directory.Exists(Path.Combine(app, "mods")) ? Directory.GetFiles(Path.Combine(app, "mods"), "*.rpf").OrderBy(x => x, StringComparer.OrdinalIgnoreCase) : Enumerable.Empty<string>())
		{
			try
			{
				var hits = CloudRpf.Files(CloudRpf.Scan(rpf)).Where(e => e.NameLower.EndsWith(".xml") && (e.NameLower.StartsWith("w_") || e.NameLower.Contains("timecycle")))
					.Select(e => e.Path).ToList();
				var made = new List<(string Path, byte[] Data)>();
				foreach (string path in hits)
				{
					RpfFileEntry e = CloudRpf.Files(CloudRpf.Scan(rpf)).First(x => x.Path == path);
					byte[] raw = e.File.ExtractFile(e);
					if (raw == null || !Encoding.UTF8.GetString(raw, 0, Math.Min(raw.Length, 2048)).Contains("<timecycle_keyframe_data")) continue;
					string tmp = Path.Combine(Path.GetTempPath(), "holy-purple-" + Guid.NewGuid().ToString("N") + ".xml");
					try
					{
						File.WriteAllBytes(tmp, raw);
						TimecycleDoc doc = TimecycleDoc.Load(tmp);
						int n = Apply(doc, o);
						if (n == 0) continue;
						doc.Save();
						made.Add((path, File.ReadAllBytes(tmp)));
						changed += n;
					}
					finally { try { File.Delete(tmp); } catch { } }
				}
				if (made.Count == 0) continue;
				Backups.Keep(rpf);
				CloudRpf.Guarded(rpf, () =>
				{
					foreach (var (path, data) in made)
					{
						RpfFileEntry e = CloudRpf.Files(CloudRpf.Scan(rpf)).First(x => x.Path == path);
						RpfFile.CreateFile(e.Parent, e.Name, data);
					}
				});
				inMods.Add(Path.GetFileName(rpf) + " (" + made.Count + " file" + (made.Count == 1 ? "" : "s") + ")");
			}
			catch (Exception ex)
			{
				inMods.Add(Path.GetFileName(rpf) + " (couldn't change it: " + ex.Message + ")");
			}
		}

		bool Loose() => Directory.Exists(dir) && Directory.GetFiles(dir, "*.xml").Any(f => File.ReadAllText(f).Contains("<timecycle_keyframe_data"));
		if (!Loose() && inMods.Count == 0)
		{
			gta ??= GameDefaults.FindGta();
			if (gta != null && GameDefaults.IsGta(gta))
			{
				Directory.CreateDirectory(dir);
				foreach (var kv in GameDefaults.WeatherFiles(gta))
					if (Encoding.UTF8.GetString(kv.Value, 0, Math.Min(kv.Value.Length, 2048)).Contains("<timecycle_keyframe_data"))
						File.WriteAllBytes(Path.Combine(dir, kv.Key), kv.Value);
				copied = true;
			}
			else note = "No timecycle found in FiveM and GTA V wasn't found to copy the game's.";
		}
		if (Directory.Exists(dir))
		{
			foreach (string f in Directory.GetFiles(dir, "*.xml").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
			{
				if (!File.ReadAllText(f).Contains("<timecycle_keyframe_data")) continue;
				TimecycleDoc doc = TimecycleDoc.Load(f);
				int n = Apply(doc, o);
				if (n == 0) continue;
				Backups.Keep(f);
				doc.Save();
				changed += n;
				files.Add(Path.GetFileName(f));
			}
		}
		return new PurpleResult(app, files, inMods, copied, changed, note);
	}

	private static bool Same(string a, string b) =>
		string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

	/// <summary>Makes the pack's snow flakes (and the snow mist) fully see-through.</summary>
	private static List<string> HideFlakes(string weather)
	{
		var done = new List<string>();
		if (Directory.Exists(weather))
		{
			foreach (string f in Directory.GetFiles(weather, "snow*render*.xml"))
			{
				string xml = File.ReadAllText(f);
				string made = Regex.Replace(xml, "<colour\\b([^>]*)/>", m =>
				{
					string a = m.Groups[1].Value;
					a = Regex.Replace(a, "\\bw=\"[^\"]*\"", "w=\"0\"");
					return "<colour" + a + "/>";
				});
				if (made != xml)
				{
					Backups.Keep(f);
					File.WriteAllText(f, made);
					done.Add(Path.GetFileName(f));
				}
			}
		}
		return done;
	}
}
