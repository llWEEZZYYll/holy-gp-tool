using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using HolyGP.Clouds;

namespace HolyGP.Timecycle;

internal static class TimecycleOps
{
	private static TimecycleDoc? doc;

	private static readonly HashSet<string> StandardFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"w_extrasunny.xml", "w_clear.xml", "w_clouds.xml", "w_smog.xml", "w_foggy.xml", "w_overcast.xml", "w_rain.xml", "w_thunder.xml", "w_clearing.xml", "w_neutral.xml",
		"w_snow.xml", "w_blizzard.xml", "w_snowlight.xml", "w_xmas.xml", "w_halloween.xml"
	};

	internal static TimecycleDoc? Open => doc;

	private static TimecycleDoc Doc => doc ?? throw new InvalidOperationException("Open a timecycle first.");

	public static void Register(Bridge b)
	{
		Register(b.Register);
	}

	public static void Register(Action<string, Func<JsonObject, Task<object?>>> add)
	{
		add("tc.open", (JsonObject a) =>
		{
			doc = TimecycleDoc.Load(Bridge.Str(a, "path") ?? throw new ArgumentException("No file given."));
			(bool, List<string>) tuple = UsedByGame(doc);
			foreach (string item in tuple.Item2)
			{
				doc.Warnings.Add(item);
			}
			if (!tuple.Item1)
			{
				foreach (string item2 in SameWeatherElsewhere(doc))
				{
					doc.Warnings.Add(item2);
				}
			}
			return Task.FromResult((object)Info());
		});
		add("tc.info", (JsonObject _) => Task.FromResult((doc == null) ? ((object)new
		{
			ok = true,
			open = false
		}) : ((object)Info())));
		add("tc.params", (JsonObject a) =>
		{
			TimecycleDoc.Region region = Doc.ReadRegion(Req(a, "cycle"), Req(a, "region"));
			var groups = from g in Catalogue.Build(region)
				select new
				{
					section = g.Section,
					name = g.Name,
					glyph = g.Glyph,
					entries = g.Entries.Select((Catalogue.Entry e) =>
					{
						double[][] source = e.Members.Select((string m) => region.ByName[m].Values).ToArray();
						double[][] array = source.Select((double[] v) => Pad(v, Doc.Keyframes)).ToArray();
						int num = source.Select((double[] v) => v.Length).FirstOrDefault((int n) => n != Doc.Keyframes);
						return new
						{
							name = e.Name,
							label = e.Label,
							kind = e.Kind,
							members = e.Members,
							values = array,
							flat = array.All((double[] v) => v.All((double x) => Math.Abs(x - v[0]) < 1E-09)),
							changed = e.Members.Any((string m) => !region.ByName[m].Values.SequenceEqual(region.ByName[m].Original)),
							fileCount = ((num == 0) ? ((int?)null) : new int?(num))
						};
					})
				};
			return Task.FromResult((object)new
			{
				ok = true,
				groups = groups
			});
		});
		add("tc.set", (JsonObject a) =>
		{
			Dictionary<string, double[]> dictionary = new Dictionary<string, double[]>();
			foreach (var (key, jsonNode2) in a["changes"].AsObject())
			{
				dictionary[key] = (from x in jsonNode2.AsArray()
					select x.GetValue<double>()).ToArray();
			}
			Doc.Apply(Req(a, "cycle"), Req(a, "region"), dictionary);
			return Task.FromResult((object)Info());
		});
		add("tc.bulk", (JsonObject a) =>
		{
			string cycle = Req(a, "cycle");
			string region = Req(a, "region");
			string text = Req(a, "op");
			double amount = a["amount"]?.GetValue<double>() ?? 0.0;
			int index = a["index"]?.GetValue<int>() ?? 0;
			List<string> list = (from x in a["members"].AsArray()
				select x.GetValue<string>()).ToList();
			TimecycleDoc.Region region2 = Doc.ReadRegion(cycle, region);
			Dictionary<string, double[]> dictionary = new Dictionary<string, double[]>();
			foreach (string item3 in list)
			{
				if (region2.ByName.TryGetValue(item3, out TimecycleDoc.Variable v))
				{
					Dictionary<string, double[]> dictionary2 = dictionary;
					string key = item3;
					dictionary2[key] = text switch
					{
						"scale" => v.Values.Select((double x) => x * amount).ToArray(), 
						"offset" => v.Values.Select((double x) => x + amount).ToArray(), 
						"set" => v.Values.Select((double _) => amount).ToArray(), 
						"hold" => v.Values.Select((double _) => v.Values[Math.Clamp(index, 0, v.Values.Length - 1)]).ToArray(), 
						"revert" => (double[])v.Original.Clone(), 
						_ => throw new ArgumentException("Unknown operation " + text), 
					};
				}
			}
			Doc.Apply(cycle, region, dictionary);
			return Task.FromResult((object)Info());
		});
		add("tc.restoreLighting", (JsonObject a) =>
		{
			int num = RestoreLighting.Apply(Doc, Req(a, "cycle"), Req(a, "region"));
			return Task.FromResult((object)With(Info(), "touched", (JsonNode)num));
		});
		add("tc.hasOriginal", (JsonObject _) => Task.FromResult((object)new
		{
			ok = true,
			has = (doc != null && RestoreLighting.BackupOf(doc) != null)
		}));
		add("tc.lockTime", async (JsonObject a) =>
		{
			double hour = (a["hour"] ?? throw new ArgumentException("No time given.")).GetValue<double>();
			bool num = a["allFiles"]?.GetValue<bool>() ?? false;
			bool? sun = a["sun"]?.GetValue<bool>();
			TimecycleDoc d = Doc;
			TimeLock.Apply(d, hour);
			Sun(d);
			JsonArray results = new JsonArray();
			if (num && d.Path != null)
			{
				await Task.Run(() =>
				{
					foreach (string item4 in TimeLock.PackFiles(d.Path))
					{
						try
						{
							TimecycleDoc timecycleDoc = TimecycleDoc.Load(item4);
							int num2 = TimeLock.Apply(timecycleDoc, hour);
							Sun(timecycleDoc);
							if (num2 > 0 || timecycleDoc.Dirty)
							{
								Backups.Keep(item4);
								timecycleDoc.Save();
							}
							results.Add(new JsonObject
							{
								["target"] = Path.GetFileName(item4),
								["changed"] = num2
							});
						}
						catch (Exception ex2)
						{
							results.Add(new JsonObject
							{
								["target"] = Path.GetFileName(item4),
								["error"] = ex2.Message
							});
						}
					}
				});
			}
			if (sun.HasValue && d.Path != null)
			{
				string gta = Bridge.Str(a, "gta") ?? GameDefaults.FindGta();
				try
				{
					TimeLock.MoonDim(d.Path, sun.Value, gta);
				}
				catch
				{
				}
			}
			bool? flag = a["clouds"]?.GetValue<bool>();
			string text = null;
			if (flag.HasValue && d.Path != null)
			{
				string gta2 = Bridge.Str(a, "gta") ?? GameDefaults.FindGta();
				try
				{
					text = JsonSerializer.SerializeToNode(CloudHold.Set(d.Path, flag.Value, gta2))?["why"]?.GetValue<string>();
				}
				catch (Exception ex)
				{
					text = ex.Message;
				}
			}
			JsonObject jsonObject = Info();
			jsonObject["results"] = results;
			jsonObject["cloudsHeld"] = flag == true && text == null;
			jsonObject["cloudsWhy"] = text;
			return jsonObject;
			void Sun(TimecycleDoc t)
			{
				if (sun == true)
				{
					TimeLock.LockSun(t, hour);
				}
				else if (sun == false)
				{
					TimeLock.FreeSun(t);
				}
			}
		});
		add("tc.lightingPreset", (JsonObject a) => Task.FromResult((object)new
		{
			ok = true,
			values = LightingPresets.Get(Req(a, "preset"))
		}));
		add("tc.nightBrightness", (JsonObject a) =>
		{
			double stops = a["stops"]?.GetValue<double>() ?? 0.0;
			bool allTimes = a["allTimes"]?.GetValue<bool>() ?? false;
			bool keepSky = a["keepSky"]?.GetValue<bool>() ?? true;
			int num = NightBrightness.Apply(Doc, Req(a, "cycle"), Req(a, "region"), stops, allTimes, keepSky);
			return Task.FromResult((object)With(Info(), "touched", (JsonNode)num));
		});
		add("tc.nightSky", (JsonObject a) =>
		{
			double stops = a["stops"]?.GetValue<double>() ?? 0.0;
			bool allTimes = a["allTimes"]?.GetValue<bool>() ?? false;
			int num = NightBrightness.Sky(Doc, Req(a, "cycle"), Req(a, "region"), stops, allTimes);
			return Task.FromResult((object)With(Info(), "touched", (JsonNode)num));
		});
		add("tc.naturalLight", (JsonObject a) =>
		{
			double strength = (a["strength"]?.GetValue<double>() ?? 80.0) / 100.0;
			int num = NaturalLight.Apply(Doc, Req(a, "cycle"), Req(a, "region"), strength);
			return Task.FromResult((object)With(Info(), "touched", (JsonNode)num));
		});
		add("tc.copyTime", (JsonObject a) =>
		{
			IEnumerable<int> to = from x in a["to"].AsArray()
				select x.GetValue<int>();
			int num = Doc.CopyKeyframe(Req(a, "cycle"), Req(a, "region"), a["from"].GetValue<int>(), to);
			return Task.FromResult((object)With(Info(), "touched", (JsonNode)num));
		});
		add("tc.siblings", async (JsonObject a) =>
		{
			TimecycleDoc d = Doc;
			string dir = Path.GetDirectoryName(d.Path ?? "") ?? "";
			JsonArray list = new JsonArray();
			if (Directory.Exists(dir))
			{
				foreach (string item5 in await Task.Run(() => (from f in Directory.GetFiles(dir, "*.xml")
					where !string.Equals(Path.GetFullPath(f), Path.GetFullPath(d.Path), StringComparison.OrdinalIgnoreCase)
					select f).OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase).ToList()))
				{
					try
					{
						using (StreamReader streamReader = new StreamReader(item5))
						{
							char[] array = new char[2048];
							int length = streamReader.Read(array, 0, array.Length);
							if (new string(array, 0, length).Contains("<timecycle_keyframe_data"))
							{
								goto end_IL_011d;
							}
							continue;
							end_IL_011d:;
						}
						TimecycleDoc timecycleDoc = TimecycleDoc.Load(item5);
						list.Add(new JsonObject
						{
							["path"] = item5,
							["name"] = Path.GetFileName(item5),
							["cycles"] = new JsonArray(((IEnumerable<TimecycleDoc.Cycle>)timecycleDoc.Cycles).Select((Func<TimecycleDoc.Cycle, JsonNode>)((TimecycleDoc.Cycle c) => JsonValue.Create(c.Name))).ToArray())
						});
					}
					catch
					{
					}
				}
			}
			return new JsonObject
			{
				["ok"] = true,
				["folder"] = dir,
				["files"] = list,
				["otherCycles"] = new JsonArray(d.Cycles.Where((TimecycleDoc.Cycle c) => c.Name != Bridge.Str(a, "cycle")).Select((Func<TimecycleDoc.Cycle, JsonNode>)((TimecycleDoc.Cycle c) => JsonValue.Create(c.Name))).ToArray())
			};
		});
		add("tc.matchTo", async (JsonObject a) =>
		{
			TimecycleDoc d = Doc;
			string cycle = Req(a, "cycle");
			HashSet<string> sections = a["sections"]?.AsArray().Select((JsonNode x) => x.GetValue<string>()).ToHashSet() ?? new HashSet<string>();
			List<string> files = a["files"]?.AsArray().Select((JsonNode x) => x.GetValue<string>()).ToList() ?? new List<string>();
			List<string> cycles = a["cycles"]?.AsArray().Select((JsonNode x) => x.GetValue<string>()).ToList() ?? new List<string>();
			JsonArray jsonArray = await Task.Run(() => Match(d, cycle, sections, files, cycles));
			if (d.Dirty && d.Path != null)
			{
				Backups.Keep(d.Path);
				d.Save();
				jsonArray.Insert(0, new JsonObject
				{
					["target"] = Path.GetFileName(d.Path) + " (saved)",
					["changed"] = 0,
					["saved"] = true
				});
			}
			JsonObject jsonObject = Info();
			jsonObject["results"] = jsonArray;
			return jsonObject;
		});
		add("tc.undo", (JsonObject _) => Task.FromResult((object)With(Info(), "changed", (JsonNode)Doc.Undo())));
		add("tc.redo", (JsonObject _) => Task.FromResult((object)With(Info(), "changed", (JsonNode)Doc.Redo())));
		add("tc.save", (JsonObject a) =>
		{
			string text = Bridge.Str(a, "path") ?? Doc.Path;
			if (text != null && File.Exists(text))
			{
				Backups.Keep(text);
			}
			Doc.Save(Bridge.Str(a, "path"));
			return Task.FromResult((object)Info());
		});
	}

	public static JsonArray Match(TimecycleDoc d, string cycle, HashSet<string> sections, List<string> files, List<string> cycles)
	{
		TimecycleDoc.Cycle cycle2 = d.GetCycle(cycle);
		Dictionary<string, Dictionary<string, double[]>> picked = new Dictionary<string, Dictionary<string, double[]>>(StringComparer.OrdinalIgnoreCase);
		foreach (TimecycleDoc.Region region2 in cycle2.Regions)
		{
			HashSet<string> inSections = (from g in Catalogue.Build(region2)
				where sections.Count == 0 || sections.Contains(g.Section)
				select g).SelectMany((Catalogue.Group g) => g.Entries).SelectMany((Catalogue.Entry e) => e.Members).ToHashSet(StringComparer.OrdinalIgnoreCase);
			picked[region2.Name] = region2.Variables.Where((TimecycleDoc.Variable v) => inSections.Contains(v.Name)).ToDictionary((TimecycleDoc.Variable v) => v.Name, (TimecycleDoc.Variable v) => (double[])v.Values.Clone(), StringComparer.OrdinalIgnoreCase);
		}
		JsonArray jsonArray = new JsonArray();
		foreach (string cycle3 in cycles)
		{
			int num = Copy(d, d.GetCycle(cycle3));
			jsonArray.Add(new JsonObject
			{
				["target"] = cycle3 + " (this file)",
				["changed"] = num
			});
		}
		foreach (string file in files)
		{
			try
			{
				TimecycleDoc timecycleDoc = TimecycleDoc.Load(file);
				int num2 = 0;
				foreach (TimecycleDoc.Cycle cycle4 in timecycleDoc.Cycles)
				{
					num2 += Copy(timecycleDoc, cycle4);
				}
				if (num2 > 0)
				{
					Backups.Keep(file);
					timecycleDoc.Save();
				}
				lock (jsonArray)
				{
					jsonArray.Add(new JsonObject
					{
						["target"] = Path.GetFileName(file),
						["changed"] = num2
					});
				}
			}
			catch (Exception ex)
			{
				lock (jsonArray)
				{
					jsonArray.Add(new JsonObject
					{
						["target"] = Path.GetFileName(file),
						["error"] = ex.Message
					});
				}
			}
		}
		return jsonArray;
		int Copy(TimecycleDoc target, TimecycleDoc.Cycle into)
		{
			int num3 = 0;
			foreach (TimecycleDoc.Region region in into.Regions)
			{
				Dictionary<string, double[]> dictionary = (picked.TryGetValue(region.Name, out Dictionary<string, double[]> value) ? value : picked.Values.FirstOrDefault());
				if (dictionary != null)
				{
					Dictionary<string, double[]> changes = dictionary.Where((KeyValuePair<string, double[]> kv) => region.ByName.ContainsKey(kv.Key)).ToDictionary((KeyValuePair<string, double[]> kv) => kv.Key, (KeyValuePair<string, double[]> kv) => kv.Value);
					num3 += target.Apply(into.Name, region.Name, changes);
				}
			}
			return num3;
		}
	}

	internal static (bool Known, List<string> Warnings) UsedByGame(TimecycleDoc d)
	{
		List<string> list = new List<string>();
		if (d.Path == null)
		{
			return (Known: false, Warnings: list);
		}
		string directoryName = Path.GetDirectoryName(d.Path);
		if (string.IsNullOrEmpty(directoryName) || !Path.GetFileName(directoryName).Equals("timecycle", StringComparison.OrdinalIgnoreCase))
		{
			return (Known: false, Warnings: list);
		}
		string me = Path.GetFileName(d.Path);
		HashSet<string> mine = d.Cycles.Select((TimecycleDoc.Cycle c) => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		bool flag = mine.Contains("SNOWLIGHT");
		string path = Path.Combine(Path.GetDirectoryName(directoryName) ?? "", "levels", "gta5", "weather.xml");
		int num;
		if (!File.Exists(path))
		{
			if (!StandardFiles.Contains(me))
			{
				num = 1;
				List<string> list2 = new List<string>(num);
				CollectionsMarshal.SetCount(list2, num);
				CollectionsMarshal.AsSpan(list2)[0] = "The game won't load " + me + ": this pack has no weather.xml, so the game only reads the standard weather files (w_extrasunny.xml, w_clear.xml, w_clouds.xml…). Changes here won't show in game — edit one of those, or save this under one of those names.";
				return (Known: true, Warnings: list2);
			}
			List<string> list3;
			if (!flag)
			{
				list3 = list;
			}
			else
			{
				num = 1;
				list3 = new List<string>(num);
				CollectionsMarshal.SetCount(list3, num);
				CollectionsMarshal.AsSpan(list3)[0] = "This is the SNOWLIGHT weather: it only shows in game while the server's weather is SNOWLIGHT. To make the pack snow with this look whatever the server sets, use Snow → Add snow to this pack.";
			}
			return (Known: true, Warnings: list3);
		}
		string text;
		try
		{
			text = File.ReadAllText(path);
		}
		catch
		{
			return (Known: false, Warnings: list);
		}
		int num2 = text.IndexOf("<WeatherTypes", StringComparison.OrdinalIgnoreCase);
		int num3 = text.IndexOf("</WeatherTypes>", StringComparison.OrdinalIgnoreCase);
		if (num2 < 0)
		{
			return (Known: false, Warnings: list);
		}
		num = num2;
		List<(string, string)> list4 = (from m in Regex.Matches(Regex.Replace(text.Substring(num, ((num3 > num2) ? num3 : text.Length) - num), "<!--.*?-->", "", RegexOptions.Singleline), "<Name>\\s*([^<\\s]+)\\s*</Name>(?:(?!<Name>).)*?<TimeCycleFilename>\\s*([^<]+?)\\s*</TimeCycleFilename>", RegexOptions.IgnoreCase | RegexOptions.Singleline)
			select (Weather: m.Groups[1].Value, File: m.Groups[2].Value.Replace('\\', '/').Split('/').Last())).ToList();
		if (list4.Count == 0)
		{
			return (Known: false, Warnings: list);
		}
		List<(string, string)> list5 = list4.Where(((string Weather, string File) x) => x.File.Equals(me, StringComparison.OrdinalIgnoreCase)).ToList();
		if (list5.Count == 0)
		{
			IEnumerable<string> source = list4.GroupBy(((string Weather, string File) x) => x.File, StringComparer.OrdinalIgnoreCase).Select((IGrouping<string, (string Weather, string File)> g) => string.Join(", ", g.Select(((string Weather, string File) x) => x.Weather).Take(4)) + ((g.Count() > 4) ? "…" : "") + " → " + g.Key.ToLowerInvariant());
			string item = list4.FirstOrDefault(((string Weather, string File) x) => x.Weather.Equals("SNOWLIGHT", StringComparison.OrdinalIgnoreCase)).Item2;
			num = 1;
			List<string> list6 = new List<string>(num);
			CollectionsMarshal.SetCount(list6, num);
			CollectionsMarshal.AsSpan(list6)[0] = $"The game won't load {me}. This pack's weather list (levels\\gta5\\weather.xml) only uses: {string.Join("; ", source.Take(4))}. " + ((flag && item != null) ? ("Its SNOWLIGHT weather is in " + item.ToLowerInvariant() + " — open that one to change the snowing look. ") : "Changes here won't show in game — edit that file instead, or change weather.xml to point at this one.");
			return (Known: true, Warnings: list6);
		}
		List<string> list7 = new List<string>();
		List<string> list8 = list5.Where(((string Weather, string File) x) => !mine.Contains(x.Weather)).Select(((string Weather, string File) x) => x.Weather).Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();
		if (list8.Count > 0)
		{
			list7.Add($"The weather list sends {string.Join(", ", list8)} to {me}, but the weather inside this file is named {string.Join(", ", mine)}. The names have to match or the game won't use it (it can show a black screen) — rename the weather in this file to {list8[0]}.");
		}
		if (list5.Any(((string Weather, string File) x) => x.Weather.Equals("SNOWLIGHT", StringComparison.OrdinalIgnoreCase)) && list4.Any(((string Weather, string File) x) => !x.Weather.Equals("SNOWLIGHT", StringComparison.OrdinalIgnoreCase)))
		{
			list7.Add("This is the SNOWLIGHT weather: it only shows in game while the server's weather is SNOWLIGHT. To make the pack snow with this look whatever the server sets, use Snow → Add snow to this pack.");
		}
		return (Known: true, Warnings: list7);
	}

	private static IEnumerable<string> SameWeatherElsewhere(TimecycleDoc d)
	{
		string directoryName = Path.GetDirectoryName(d.Path ?? "");
		if (string.IsNullOrEmpty(directoryName) || !Directory.Exists(directoryName))
		{
			yield break;
		}
		HashSet<string> mine = d.Cycles.Select((TimecycleDoc.Cycle c) => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		Regex cycleName = new Regex("<cycle\\s+name=\"([^\"]+)\"");
		string[] files = Directory.GetFiles(directoryName, "*.xml");
		foreach (string path in files)
		{
			if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(d.Path), StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}
			string text;
			try
			{
				using StreamReader streamReader = new StreamReader(path);
				char[] array = new char[4096];
				text = new string(array, 0, streamReader.Read(array, 0, array.Length));
			}
			catch
			{
				continue;
			}
			if (text.Contains("<timecycle_keyframe_data"))
			{
				List<string> list = (from m in cycleName.Matches(text)
					select m.Groups[1].Value).Where(mine.Contains).Distinct().ToList();
				if (list.Count > 0)
				{
					yield return Path.GetFileName(path) + " in this folder also defines " + string.Join(", ", list) + ". The game only uses one of them, so changes here may not show in game — open that file too and make the same changes (or remove the one you don't use).";
				}
			}
		}
	}

	private static double[] Pad(double[] v, int n)
	{
		if (v.Length == n)
		{
			return v;
		}
		double[] array = new double[n];
		for (int i = 0; i < n; i++)
		{
			array[i] = ((v.Length == 0) ? 0.0 : v[Math.Min(i, v.Length - 1)]);
		}
		return array;
	}

	private static string Req(JsonObject a, string key)
	{
		return Bridge.Str(a, key) ?? throw new ArgumentException("Missing " + key);
	}

	private static JsonObject Info()
	{
		TimecycleDoc timecycleDoc = Doc;
		return new JsonObject
		{
			["ok"] = true,
			["open"] = true,
			["path"] = timecycleDoc.Path,
			["dirty"] = timecycleDoc.Dirty,
			["canUndo"] = timecycleDoc.CanUndo,
			["canRedo"] = timecycleDoc.CanRedo,
			["keyframes"] = timecycleDoc.Keyframes,
			["cycles"] = new JsonArray(((IEnumerable<TimecycleDoc.Cycle>)timecycleDoc.Cycles).Select((Func<TimecycleDoc.Cycle, JsonNode>)((TimecycleDoc.Cycle c) => new JsonObject
			{
				["name"] = c.Name,
				["regions"] = new JsonArray(((IEnumerable<TimecycleDoc.Region>)c.Regions).Select((Func<TimecycleDoc.Region, JsonNode>)((TimecycleDoc.Region r) => JsonValue.Create(r.Name))).ToArray())
			})).ToArray()),
			["warnings"] = new JsonArray(((IEnumerable<string>)timecycleDoc.Warnings).Select((Func<string, JsonNode>)((string w) => JsonValue.Create(w))).ToArray())
		};
	}

	private static JsonObject With(JsonObject o, string key, JsonNode? value)
	{
		o[key] = value;
		return o;
	}
}
