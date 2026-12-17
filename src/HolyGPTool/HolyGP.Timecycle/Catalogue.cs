using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace HolyGP.Timecycle;

internal static class Catalogue
{
	public sealed record Entry(string Name, string Label, string Kind, string[] Members);

	public sealed record Group(string Section, string Name, string Glyph, List<Entry> Entries);

	private static readonly (string section, string group, string glyph, Regex match)[] Rules = new (string, string, string, Regex)[26]
	{
		("Sky & Atmosphere", "Sky colouring", "\ue706", new Regex("^sky_(zenith|azimuth|plane|hdr|colou?r|tint|horizon|scatter|mie|rayleigh)|^sky_\\w*_col")),
		("Sky & Atmosphere", "Sun", "\ue706", new Regex("^(sky_)?sun_|^sky_sun")),
		("Sky & Atmosphere", "Moon & stars", "\ue708", new Regex("^(sky_)?(moon|stars?|starfield)")),
		("Sky & Atmosphere", "Clouds", "\ue753", new Regex("^(sky_)?(small_)?cloud|^cloudgen|^sky_clouds?")),
		("Sky & Atmosphere", "Fog & haze", "\ue9ca", new Regex("^(sky_)?(fog|haze|mist)|^fogvolume|^sky_fog")),
		("Sky & Atmosphere", "Other sky", "\ue706", new Regex("^sky_")),
		("Lighting", "Sun light", "\uea80", new Regex("^light_dir")),
		("Lighting", "Ambient light", "\uea80", new Regex("^light_(natural|artificial)_amb|amb(ient)?_|^light_natural_push")),
		("Lighting", "Artificial light", "\uea80", new Regex("^light_artificial_(int|ext)")),
		("Lighting", "Characters & vehicles", "\ue77b", new Regex("^(light_)?(ped|veh|vehicle|char)")),
		("Lighting", "Reflections", "\uea80", new Regex("reflection|^mirror|^light_ray|^specular")),
		("Lighting", "Shadows & AO", "\uea80", new Regex("^ssao|^dir_shadow|^shadow_")),
		("Lighting", "Lights & sprites", "\uea80", new Regex("^sprite_|^lodlight|^particle_|^vfxlightning|^light_(falloff|dynamic)")),
		("Lighting", "Other lighting", "\uea80", new Regex("^light_|^lights?_")),
		("Post Processing", "Exposure & tone", "\ue790", new Regex("^postfx_(exposure|tonemap|filmic|white|adapt)|^exposure|^tonemap")),
		("Post Processing", "Bloom", "\ue790", new Regex("bloom|^postfx_bright_pass")),
		("Post Processing", "Colour grading", "\ue790", new Regex("^postfx_(desat|gamma|colou?r|col|tint|contrast|saturation|brightness|correct|shift)|^col_")),
		("Post Processing", "Screen gradient", "\ue790", new Regex("^postfx_grad")),
		("Post Processing", "Lens & depth of field", "\ue722", new Regex("^(postfx_)?(dof|lens|vignett|noise|grain|chrom|blur|motionblur|scanline)|^bokeh|^environmental_blur|^screen_blur")),
		("Post Processing", "Night vision", "\ue7b3", new Regex("^nv_")),
		("Post Processing", "Heat haze", "\ue9ca", new Regex("^hh_")),
		("Post Processing", "Other effects", "\ue790", new Regex("^postfx_")),
		("Environment", "Water", "\ue9e8", new Regex("^water|^ocean|^puddle|^wet")),
		("Environment", "Weather", "\ue9e8", new Regex("^(rain|snow|wind|lightning|storm|temperature|no_|time_offset)")),
		("Environment", "Draw distance & LOD", "\ue81e", new Regex("^lod_|^far_clip|^entity_reject|^portal_|^render_|^enable_")),
		("Environment", "Other", "\ue8fd", new Regex("."))
	};

	private static readonly Regex Channel = new Regex("^(?<stem>.+?)_(?<c>r|g|b|red|green|blue)$", RegexOptions.IgnoreCase);

	private static readonly Dictionary<string, string> Words;

	private static readonly Regex CamelBreak;

	private static readonly (string from, string to)[] Prefixes;

	public static List<Group> Build(TimecycleDoc.Region region)
	{
		List<Group> list = new List<Group>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (TimecycleDoc.Variable variable in region.Variables)
		{
			if (hashSet.Contains(variable.Name))
			{
				continue;
			}
			Match match = Channel.Match(variable.Name);
			Entry entry;
			if (match.Success && TryColour(region, match.Groups["stem"].Value, match.Groups["c"].Value, out string[] members))
			{
				string[] array = members;
				foreach (string item in array)
				{
					hashSet.Add(item);
				}
				entry = new Entry(match.Groups["stem"].Value, Label(match.Groups["stem"].Value), "color", members);
			}
			else
			{
				hashSet.Add(variable.Name);
				entry = new Entry(variable.Name, Label(variable.Name), "number", new string[1] { variable.Name });
			}
			string key = entry.Name.ToLowerInvariant();
			(string section, string group, string glyph, Regex match) rule = Rules.First(((string section, string group, string glyph, Regex match) r) => r.match.IsMatch(key));
			Group obj = list.FirstOrDefault((Group g) => g.Name == rule.group);
			if (obj == null)
			{
				list.Add(obj = new Group(rule.section, rule.group, rule.glyph, new List<Entry>()));
			}
			obj.Entries.Add(entry);
		}
		return list.OrderBy((Group g) => Array.FindIndex(Rules, ((string section, string group, string glyph, Regex match) r) => r.group == g.Name)).ToList();
	}

	private static bool TryColour(TimecycleDoc.Region region, string stem, string channel, out string[] members)
	{
		string[] source = ((channel.Length <= 1) ? new string[3]
		{
			stem + "_r",
			stem + "_g",
			stem + "_b"
		} : new string[3]
		{
			stem + "_red",
			stem + "_green",
			stem + "_blue"
		});
		members = source.Select((string n) => (!region.ByName.TryGetValue(n, out TimecycleDoc.Variable value)) ? "" : value.Name).ToArray();
		return members.All((string n) => n.Length > 0);
	}

	public static string Label(string name)
	{
		(string, string)[] prefixes = Prefixes;
		for (int i = 0; i < prefixes.Length; i++)
		{
			var (text, text2) = prefixes[i];
			if (name.StartsWith(text, StringComparison.OrdinalIgnoreCase))
			{
				name = text2 + name.Substring(text.Length);
				break;
			}
		}
		string[] array = new string[4] { "sky_", "postfx_", "nv_", "hh_" };
		foreach (string text3 in array)
		{
			if (name.StartsWith(text3, StringComparison.OrdinalIgnoreCase) && name.Length > text3.Length)
			{
				name = name.Substring(text3.Length);
				break;
			}
		}
		name = CamelBreak.Replace(name, "_");
		List<string> list = (from w in name.Split('_', StringSplitOptions.RemoveEmptyEntries)
			select (!Words.TryGetValue(w, out string value)) ? w : value into w
			where w.Length > 0
			select w).ToList();
		if (list.Count == 0)
		{
			return name;
		}
		for (int num = list.Count - 1; num > 0; num--)
		{
			if (list[num].Equals(list[num - 1], StringComparison.OrdinalIgnoreCase))
			{
				list.RemoveAt(num);
			}
		}
		string text4 = string.Join(' ', list);
		return char.ToUpperInvariant(text4[0]) + text4.Substring(1);
	}

	static Catalogue()
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		dictionary["col"] = "colour";
		dictionary["color"] = "colour";
		dictionary["mult"] = "strength";
		dictionary["amb"] = "ambient";
		dictionary["dir"] = "direction";
		dictionary["hdr"] = "intensity";
		dictionary["desat"] = "desaturation";
		dictionary["pos"] = "position";
		dictionary["dist"] = "distance";
		dictionary["intens"] = "intensity";
		dictionary["int"] = "intensity";
		dictionary["min"] = "min";
		dictionary["max"] = "max";
		dictionary["exp"] = "exponent";
		dictionary["tex"] = "texture";
		dictionary["dof"] = "DOF";
		dictionary["ped"] = "character";
		dictionary["veh"] = "vehicle";
		dictionary["lod"] = "LOD";
		dictionary["ao"] = "AO";
		dictionary["ssao"] = "SSAO";
		dictionary["rim"] = "rim";
		dictionary["spec"] = "specular";
		dictionary["refl"] = "reflection";
		dictionary["vol"] = "volume";
		dictionary["lum"] = "luminance";
		dictionary["az"] = "azimuth";
		dictionary["trans"] = "transition";
		dictionary["str"] = "strength";
		dictionary["scale"] = "scale";
		dictionary["offs"] = "offset";
		dictionary["nat"] = "natural";
		dictionary["art"] = "artificial";
		dictionary["fx"] = "FX";
		dictionary["uv"] = "UV";
		dictionary["id"] = "ID";
		dictionary["inten"] = "intensity";
		dictionary["thresh"] = "threshold";
		dictionary["grad"] = "gradient";
		dictionary["cp"] = "CP";
		dictionary["qs"] = "QS";
		dictionary["vfxlightning"] = "lightning FX";
		dictionary["gpu"] = "GPU";
		dictionary["nv"] = "night vision";
		dictionary["hh"] = "heat haze";
		dictionary["hd"] = "HD";
		dictionary["slod1"] = "SLOD1";
		dictionary["slod2"] = "SLOD2";
		dictionary["slod4"] = "SLOD4";
		dictionary["orphanhd"] = "orphan HD";
		dictionary["bokeh"] = "bokeh";
		dictionary["ssao"] = "SSAO";
		dictionary["tex1"] = "texture 1";
		dictionary["tex2"] = "texture 2";
		Words = dictionary;
		CamelBreak = new Regex("(?<=[a-z0-9])(?=[A-Z])");
		Prefixes = new (string, string)[7]
		{
			("light_dir_", "sun_light_"),
			("light_natural_amb_", "natural_ambient_"),
			("light_artificial_int_amb_", "interior_artificial_ambient_"),
			("light_artificial_ext_amb_", "exterior_artificial_ambient_"),
			("sky_zenith_transition_", "zenith_transition_"),
			("sky_azimuth_", "azimuth_"),
			("sky_hdr", "overall_sky_brightness")
		};
	}
}
