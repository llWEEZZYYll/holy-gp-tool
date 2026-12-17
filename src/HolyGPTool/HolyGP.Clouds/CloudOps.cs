using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace HolyGP.Clouds;

internal static class CloudOps
{
	private static readonly Dictionary<string, XmlSlots> docs = new Dictionary<string, XmlSlots>();

	private static XmlSlots Doc(JsonObject a)
	{
		string text = Kind(a);
		if (!docs.TryGetValue(text, out XmlSlots value))
		{
			throw new InvalidOperationException("Open a " + ((text == "hats") ? "clouds.xml" : "cloudkeyframes.xml") + " first.");
		}
		return value;
	}

	private static string Kind(JsonObject a)
	{
		if (!(Bridge.Str(a, "kind") == "keys"))
		{
			return "hats";
		}
		return "keys";
	}

	public static void Register(Bridge b)
	{
		b.Register("cx.open", (JsonObject a) =>
		{
			XmlSlots xmlSlots = XmlSlots.Load(Bridge.Str(a, "path") ?? throw new ArgumentException("No file given."));
			string text = xmlSlots.Xml.DocumentElement?.Name;
			string text2;
			if (!(text == "CloudHatManager"))
			{
				if (!(text == "CloudSettingsMap"))
				{
					throw new InvalidDataException("This XML is <" + text + ">, not a clouds.xml or cloudkeyframes.xml.");
				}
				text2 = "keys";
			}
			else
			{
				text2 = "hats";
			}
			string text3 = text2;
			docs[text3] = xmlSlots;
			return Task.FromResult((object)Model(text3));
		});
		b.Register("cx.get", (JsonObject a) => Task.FromResult((object)(docs.ContainsKey(Kind(a)) ? Model(Kind(a)) : new JsonObject
		{
			["ok"] = true,
			["open"] = false,
			["kind"] = Kind(a)
		})));
		b.Register("cx.set", (JsonObject a) =>
		{
			XmlSlots xmlSlots = Doc(a);
			IEnumerable<(int, string)> changes = from c in a["changes"].AsArray()
				select (c["id"].GetValue<int>(), c["value"].ToString());
			xmlSlots.Set(changes);
			return Task.FromResult((object)Model(Kind(a)));
		});
		b.Register("cx.undo", (JsonObject a) =>
		{
			Doc(a).Undo();
			return Task.FromResult((object)Model(Kind(a)));
		});
		b.Register("cx.redo", (JsonObject a) =>
		{
			Doc(a).Redo();
			return Task.FromResult((object)Model(Kind(a)));
		});
		b.Register("cx.save", (JsonObject a) =>
		{
			string text = Bridge.Str(a, "path") ?? Doc(a).Path;
			if (text != null && File.Exists(text))
			{
				Backups.Keep(text);
			}
			Doc(a).Save(Bridge.Str(a, "path"));
			return Task.FromResult((object)Model(Kind(a)));
		});
	}

	private static JsonObject Model(string kind)
	{
		XmlSlots xmlSlots = docs[kind];
		JsonObject jsonObject = ((kind == "hats") ? CloudModels.Hats(xmlSlots.Fresh()) : CloudModels.Keys(xmlSlots.Fresh()));
		jsonObject["ok"] = true;
		jsonObject["open"] = true;
		jsonObject["path"] = xmlSlots.Path;
		jsonObject["dirty"] = xmlSlots.Dirty;
		jsonObject["canUndo"] = xmlSlots.CanUndo;
		jsonObject["canRedo"] = xmlSlots.CanRedo;
		return jsonObject;
	}
}
