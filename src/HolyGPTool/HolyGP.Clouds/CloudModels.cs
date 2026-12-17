using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;

namespace HolyGP.Clouds;

internal static class CloudModels
{
	private static readonly Dictionary<string, (string label, string[] columns)> Tracks = new Dictionary<string, (string, string[])>(StringComparer.OrdinalIgnoreCase)
	{
		["CloudColor"] = ("Cloud colour", new string[4] { "R", "G", "B", "Alpha" }),
		["CloudLightColor"] = ("Sun light on clouds", new string[4] { "R", "G", "B", "Alpha" }),
		["CloudAmbientColor"] = ("Ambient colour", new string[4] { "R", "G", "B", "Alpha" }),
		["CloudSkyColor"] = ("Sky colour on clouds", new string[4] { "R", "G", "B", "Alpha" }),
		["CloudBounceColor"] = ("Bounce light colour", new string[4] { "R", "G", "B", "Alpha" }),
		["CloudEastColor"] = ("East side colour", new string[4] { "R", "G", "B", "Alpha" }),
		["CloudWestColor"] = ("West side colour", new string[4] { "R", "G", "B", "Alpha" }),
		["CloudScaleFillColors"] = ("Fill colour scale", new string[4] { "R", "G", "B", "Alpha" }),
		["CloudDensityShift_Scale_ScatteringConst_Scale"] = ("Density & scattering", new string[4] { "Density shift", "Density scale", "Scattering", "Scattering scale" }),
		["CloudPiercingLightPower_Strength_NormalStrength_Thickness"] = ("Sun through clouds", new string[4] { "Piercing power", "Piercing strength", "Normal strength", "Thickness" }),
		["CloudScaleDiffuseFillAmbient_WrapAmount"] = ("Lighting scales", new string[4] { "Diffuse scale", "Fill scale", "Ambient scale", "Wrap amount" })
	};

	private static XmlElement? Child(XmlElement? e, string name)
	{
		if (e == null)
		{
			return null;
		}
		return e.ChildNodes.OfType<XmlElement>().FirstOrDefault((XmlElement c) => c.Name == name);
	}

	private static IEnumerable<XmlElement> Items(XmlElement? e)
	{
		return ((e != null) ? (from c in e.ChildNodes.OfType<XmlElement>()
			where c.Name == "Item"
			select c) : null) ?? Array.Empty<XmlElement>();
	}

	private static JsonObject? Num(XmlSlots d, XmlElement? e, string label, string? hint = null)
	{
		XmlSlots.Slot slot = d.Attr(e, "value");
		if (slot != null)
		{
			return Field(d, slot, "num", label, hint);
		}
		return null;
	}

	private static JsonObject? Bool(XmlSlots d, XmlElement? e, string label, string? hint = null)
	{
		XmlSlots.Slot slot = d.Attr(e, "value", XmlSlots.Kind.Bool);
		if (slot == null)
		{
			return null;
		}
		JsonObject jsonObject = Field(d, slot, "bool", label, hint);
		string text = d.Read(slot).Trim();
		if (!text.Equals("true", StringComparison.OrdinalIgnoreCase) && !text.Equals("false", StringComparison.OrdinalIgnoreCase))
		{
			jsonObject["warning"] = "Written as \"" + text + "\", which isn't true or false — the game most likely reads it as off.";
		}
		return jsonObject;
	}

	private static JsonObject? Vec(XmlSlots d, XmlElement? e, string label, string? hint = null)
	{
		if (e == null)
		{
			return null;
		}
		JsonArray jsonArray = new JsonArray();
		string[] array = new string[4] { "x", "y", "z", "w" };
		foreach (string text in array)
		{
			XmlSlots.Slot slot = d.Attr(e, text);
			if (slot != null)
			{
				jsonArray.Add(Field(d, slot, "num", text.ToUpperInvariant(), null));
			}
		}
		return new JsonObject
		{
			["type"] = "vec",
			["label"] = label,
			["hint"] = hint,
			["parts"] = jsonArray
		};
	}

	private static JsonObject? Text(XmlSlots d, XmlElement? e, string label)
	{
		XmlSlots.Slot slot = d.Text(e);
		if (slot != null)
		{
			return Field(d, slot, "text", label, null);
		}
		return null;
	}

	private static JsonObject Field(XmlSlots d, XmlSlots.Slot s, string type, string label, string? hint)
	{
		JsonObject jsonObject = new JsonObject();
		jsonObject["type"] = ((type == "num" && s.Kind == XmlSlots.Kind.Integer) ? "int" : type);
		jsonObject["id"] = s.Id;
		jsonObject["label"] = label;
		jsonObject["hint"] = hint;
		JsonObject jsonObject2 = jsonObject;
		JsonNode? value;
		if ((type == "num" || type == "int") ? true : false)
		{
			value = d.Num(s);
		}
		else
		{
			value = ((type == "bool") ? ((JsonNode)XmlSlots.IsTrue(d.Read(s))) : ((JsonNode?)d.Read(s)));
		}
		jsonObject2["value"] = value;
		jsonObject["changed"] = d.Changed(s);
		return jsonObject;
	}

	private static JsonArray Compact(params JsonNode?[] nodes)
	{
		return new JsonArray(nodes.Where((JsonNode n) => n != null).ToArray());
	}

	public static JsonObject Hats(XmlSlots d)
	{
		XmlElement xmlElement = d.Xml.DocumentElement ?? throw new InvalidDataException("Empty file.");
		if (xmlElement.Name != "CloudHatManager")
		{
			throw new InvalidDataException("This isn't a clouds.xml (expected <CloudHatManager>).");
		}
		JsonArray jsonArray = new JsonArray();
		JsonObject jsonObject;
		foreach (XmlElement item in Items(Child(xmlElement, "mCloudHatFrags")))
		{
			JsonArray jsonArray2 = new JsonArray();
			foreach (XmlElement item2 in Items(Child(item, "mLayers")))
			{
				jsonArray2.Add(new JsonObject
				{
					["file"] = Text(d, Child(item2, "mFilename"), "Texture"),
					["fields"] = Compact(Num(d, Child(item2, "mCostFactor"), "Cost factor"), Num(d, Child(item2, "mRotationScale"), "Rotation scale"), Num(d, Child(item2, "mCamPositionScalerAdjust"), "Camera position scaler"), Num(d, Child(item2, "mTransitionInTimePercent"), "Fade-in time %"), Num(d, Child(item2, "mTransitionOutTimePercent"), "Fade-out time %"), Num(d, Child(item2, "mTransitionInDelayPercent"), "Fade-in delay %"), Num(d, Child(item2, "mTransitionOutDelayPercent"), "Fade-out delay %"), Num(d, Child(item2, "mHeightTigger"), "Height trigger"), Num(d, Child(item2, "mHeightFadeRange"), "Height fade range"))
				});
			}
			List<XmlSlots.Slot> list = d.Numbers(Child(item, "mUVVelocity"));
			List<XmlSlots.Slot> list2 = d.Numbers(Child(item, "mAnimMode"));
			List<XmlElement> list3 = Items(Child(item, "mShowLayer")).ToList();
			JsonArray jsonArray3 = new JsonArray();
			for (int i = 0; i < Math.Max(Math.Max(list.Count / 2, list2.Count), list3.Count); i++)
			{
				jsonArray3.Add(new JsonObject
				{
					["label"] = $"Layer {i + 1}",
					["u"] = ((2 * i + 1 < list.Count) ? Field(d, list[2 * i], "num", "U", null) : null),
					["v"] = ((2 * i + 1 < list.Count) ? Field(d, list[2 * i + 1], "num", "V", null) : null),
					["mode"] = ((i < list2.Count) ? Field(d, list2[i], "num", "Mode", null) : null),
					["show"] = ((i < list3.Count) ? Bool(d, list3[i], "Shown") : null)
				});
			}
			jsonObject = new JsonObject
			{
				["name"] = Text(d, Child(item, "mName"), "Name"),
				["enabled"] = Bool(d, Child(item, "mEnabled"), "Enabled")
			};
			JsonObject jsonObject2 = jsonObject;
			InlineArray3<JsonNode> buffer = default;
			buffer[0] = Section("Placement", "\ue7ad", Compact(Vec(d, Child(item, "mPosition"), "Position"), Vec(d, Child(item, "mRotation"), "Rotation"), Vec(d, Child(item, "mScale"), "Scale")));
			buffer[1] = Section("Motion", "\ue7c2", Compact(Vec(d, Child(item, "mAngularVelocity"), "Spin speed"), Vec(d, Child(item, "mAnimBlendWeights"), "Animation blend weights"), Bool(d, Child(item, "mEnableAnimations"), "Animations on")));
			buffer[2] = Section("Fading between weathers", "\ue9ca", Compact(Num(d, Child(item, "mTransitionAlphaRange"), "Transition alpha range"), Num(d, Child(item, "mTransitionMidPoint"), "Transition mid point")));
			jsonObject2["sections"] = new JsonArray(buffer);
			jsonObject["layers"] = jsonArray2;
			jsonObject["animRows"] = jsonArray3;
			jsonArray.Add(jsonObject);
		}
		jsonObject = new JsonObject();
		jsonObject["kind"] = "hats";
		jsonObject["hats"] = jsonArray;
		jsonObject["globals"] = Compact(Num(d, Child(xmlElement, "mDesiredTransitionTimeSec"), "Weather change time (s)", "How long cloud hats take to swap"), Vec(d, Child(xmlElement, "mCamPositionScaler"), "Camera position scaler"), Num(d, Child(xmlElement, "mAltitudeScrollScaler"), "Altitude scroll scaler"));
		return jsonObject;
	}

	private static JsonObject Section(string title, string glyph, JsonArray fields)
	{
		return new JsonObject
		{
			["title"] = title,
			["glyph"] = glyph,
			["fields"] = fields
		};
	}

	private static (string label, string[] columns) TrackInfo(string name)
	{
		if (Tracks.TryGetValue(name, out (string, string[]) value))
		{
			return value;
		}
		string[] array = Regex.Replace(name.Replace("Cloud", ""), "(?<=[a-z])(?=[A-Z])", " ").Split('_', StringSplitOptions.RemoveEmptyEntries);
		bool num = name.Contains("Color", StringComparison.OrdinalIgnoreCase) || name.Contains("Colour", StringComparison.OrdinalIgnoreCase);
		string item = ((array.Length != 0) ? array[0].Trim() : name);
		string[] item2;
		if (num)
		{
			item2 = new string[4] { "R", "G", "B", "Alpha" };
		}
		else
		{
			item2 = ((array.Length == 4) ? array.Select((string w) => w.Trim()).ToArray() : new string[4] { "Value 1", "Value 2", "Value 3", "Value 4" });
		}
		return (label: item, columns: item2);
	}

	public static JsonObject Keys(XmlSlots d)
	{
		XmlElement xmlElement = d.Xml.DocumentElement ?? throw new InvalidDataException("Empty file.");
		if (xmlElement.Name != "CloudSettingsMap")
		{
			throw new InvalidDataException("This isn't a cloudkeyframes.xml (expected <CloudSettingsMap>).");
		}
		JsonArray value = new JsonArray(((IEnumerable<XmlSlots.Slot>)d.Numbers(Child(xmlElement, "KeyframeTimes"))).Select((Func<XmlSlots.Slot, JsonNode>)((XmlSlots.Slot s) => d.Num(s))).ToArray());
		JsonArray jsonArray = new JsonArray();
		foreach (XmlElement item2 in Items(Child(xmlElement, "SettingsMap")))
		{
			XmlElement xmlElement2 = Child(item2, "Settings");
			JsonArray jsonArray2 = new JsonArray();
			foreach (XmlElement item3 in ((xmlElement2 != null) ? xmlElement2.ChildNodes.OfType<XmlElement>() : null) ?? Array.Empty<XmlElement>())
			{
				XmlElement xmlElement3 = Child(Child(item3, "keyData"), "keyEntryData");
				if (xmlElement3 == null)
				{
					continue;
				}
				List<XmlSlots.Slot> nums = d.Numbers(xmlElement3);
				int num = 5;
				(string, string[]) tuple = TrackInfo(item3.Name);
				string item = tuple.Item1;
				string[] columns = tuple.Item2;
				JsonArray jsonArray3 = new JsonArray();
				int i;
				for (i = 0; i + num - 1 < nums.Count; i += num)
				{
					jsonArray3.Add(new JsonObject
					{
						["time"] = d.Num(nums[i]),
						["values"] = new JsonArray(Enumerable.Range(1, 4).Select((Func<int, JsonNode>)((int k) => Field(d, nums[i + k], "num", columns[k - 1], null))).ToArray())
					});
				}
				XmlSlots.Slot slot = d.Attr(Child(Child(item3, "keyData"), "numKeyEntries"), "value");
				jsonArray2.Add(new JsonObject
				{
					["name"] = item3.Name,
					["label"] = item,
					["colour"] = columns[0] == "R",
					["columns"] = new JsonArray(((IEnumerable<string>)columns).Select((Func<string, JsonNode>)((string c) => c)).ToArray()),
					["rows"] = jsonArray3,
					["warning"] = ((slot != null && (int)d.Num(slot) != jsonArray3.Count) ? $"Says {(int)d.Num(slot)} keyframes but has {jsonArray3.Count}." : null)
				});
			}
			List<XmlSlots.Slot> source = d.Numbers(Child(Child(xmlElement2, "CloudList"), "mProbability"));
			jsonArray.Add(new JsonObject
			{
				["name"] = Text(d, Child(item2, "Name"), "Name"),
				["tracks"] = jsonArray2,
				["probability"] = new JsonArray(((IEnumerable<XmlSlots.Slot>)source).Select((Func<XmlSlots.Slot, int, JsonNode>)((XmlSlots.Slot p, int num2) => Field(d, p, "num", $"Cloud {num2 + 1}", null))).ToArray())
			});
		}
		return new JsonObject
		{
			["kind"] = "keys",
			["times"] = value,
			["settings"] = jsonArray
		};
	}
}
