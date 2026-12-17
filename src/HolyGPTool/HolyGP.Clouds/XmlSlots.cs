using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace HolyGP.Clouds;

internal sealed class XmlSlots
{
	public enum Kind
	{
		Number,
		Integer,
		Bool,
		Text
	}

	public sealed class Slot
	{
		public required int Id { get; init; }

		public required Kind Kind { get; init; }

		public required XmlNode Node { get; init; }

		public int Token { get; init; } = -1;

		public string Original { get; set; } = "";
	}

	private sealed record Edit(List<(XmlNode node, string before, string after)> Changes);

	private readonly List<Slot> slots = new List<Slot>();

	private readonly Stack<Edit> undo = new Stack<Edit>();

	private readonly Stack<Edit> redo = new Stack<Edit>();

	private Edit? savedTop;

	private bool bom;

	private bool crlf;

	private static readonly Regex NumberToken = new Regex("(?<![\\w.])-?(?:\\d+\\.?\\d*|\\.\\d+)(?:[eE][-+]?\\d+)?(?![\\w.])");

	private readonly Dictionary<(XmlNode, int), string> originals = new Dictionary<(XmlNode, int), string>();

	public string Path { get; private set; }

	public XmlDocument Xml { get; }

	public bool Dirty => (object)((undo.Count == 0) ? null : undo.Peek()) != savedTop;

	public bool CanUndo => undo.Count > 0;

	public bool CanRedo => redo.Count > 0;

	private XmlSlots(string path, XmlDocument xml)
	{
		Path = path;
		Xml = xml;
	}

	public static XmlSlots Load(string path)
	{
		XmlDocument xmlDocument = new XmlDocument
		{
			PreserveWhitespace = true,
			XmlResolver = null
		};
		using (XmlReader reader = XmlReader.Create(path, new XmlReaderSettings
		{
			DtdProcessing = DtdProcessing.Prohibit
		}))
		{
			xmlDocument.Load(reader);
		}
		XmlSlots xmlSlots = new XmlSlots(path, xmlDocument);
		byte[] array = new byte[3];
		using (FileStream fileStream = File.OpenRead(path))
		{
			xmlSlots.bom = fileStream.Read(array, 0, 3) == 3 && array[0] == 239 && array[1] == 187 && array[2] == 191;
		}
		using StreamReader streamReader = new StreamReader(path);
		char[] array2 = new char[8192];
		int length = streamReader.Read(array2, 0, array2.Length);
		xmlSlots.crlf = new string(array2, 0, length).Contains("\r\n");
		return xmlSlots;
	}

	public Slot? Attr(XmlElement? e, string attr, Kind kind = Kind.Number)
	{
		XmlAttribute xmlAttribute = e?.GetAttributeNode(attr);
		if (xmlAttribute != null)
		{
			return Add(new Slot
			{
				Id = slots.Count,
				Kind = kind,
				Node = xmlAttribute
			});
		}
		return null;
	}

	public Slot? Text(XmlElement? e)
	{
		if (e == null)
		{
			return null;
		}
		XmlText xmlText = e.ChildNodes.OfType<XmlText>().FirstOrDefault();
		if (xmlText == null)
		{
			xmlText = Xml.CreateTextNode("");
			e.AppendChild(xmlText);
		}
		return Add(new Slot
		{
			Id = slots.Count,
			Kind = Kind.Text,
			Node = xmlText
		});
	}

	public List<Slot> Numbers(XmlElement? e)
	{
		List<Slot> list = new List<Slot>();
		XmlText xmlText = ((e != null) ? e.ChildNodes.OfType<XmlText>().FirstOrDefault() : null);
		if (xmlText == null)
		{
			return list;
		}
		int count = NumberToken.Matches(xmlText.Value ?? "").Count;
		string attribute = e.GetAttribute("content");
		Kind kind = ((attribute.StartsWith("int", StringComparison.OrdinalIgnoreCase) || attribute.StartsWith("char", StringComparison.OrdinalIgnoreCase)) ? Kind.Integer : Kind.Number);
		for (int i = 0; i < count; i++)
		{
			list.Add(Add(new Slot
			{
				Id = slots.Count,
				Kind = kind,
				Node = xmlText,
				Token = i
			}));
		}
		return list;
	}

	private Slot Add(Slot s)
	{
		(XmlNode, int) key = (s.Node, s.Token);
		if (!originals.TryGetValue(key, out string value))
		{
			value = (originals[key] = Read(s));
		}
		s.Original = value;
		slots.Add(s);
		return s;
	}

	public XmlSlots Fresh()
	{
		slots.Clear();
		return this;
	}

	public Slot Get(int id)
	{
		if (id < 0 || id >= slots.Count)
		{
			throw new ArgumentException("Unknown field " + id);
		}
		return slots[id];
	}

	public string Read(Slot s)
	{
		string text = s.Node.Value ?? "";
		if (s.Token < 0)
		{
			if (s.Kind != Kind.Text)
			{
				return text.Trim();
			}
			return text;
		}
		MatchCollection matchCollection = NumberToken.Matches(text);
		if (s.Token >= matchCollection.Count)
		{
			return "";
		}
		return matchCollection[s.Token].Value;
	}

	public double Num(Slot s)
	{
		if (!double.TryParse(Read(s), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return 0.0;
		}
		return result;
	}

	public static bool IsTrue(string v)
	{
		if (!v.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
		{
			return v.Trim() == "1";
		}
		return true;
	}

	public int Set(IEnumerable<(int id, string value)> changes)
	{
		Edit edit = new Edit(new List<(XmlNode, string, string)>());
		Dictionary<XmlNode, string> dictionary = new Dictionary<XmlNode, string>();
		foreach (var change in changes)
		{
			int item = change.id;
			string item2 = change.value;
			Slot slot = Get(item);
			string current2 = (dictionary.TryGetValue(slot.Node, out var value) ? value : (slot.Node.Value ?? ""));
			string value2 = Replace(slot, current2, item2);
			dictionary[slot.Node] = value2;
		}
		foreach (var (xmlNode2, text2) in dictionary)
		{
			if (text2 != xmlNode2.Value)
			{
				edit.Changes.Add((xmlNode2, xmlNode2.Value ?? "", text2));
			}
		}
		if (edit.Changes.Count == 0)
		{
			return 0;
		}
		Do(edit, forward: true);
		undo.Push(edit);
		redo.Clear();
		return edit.Changes.Count;
	}

	private string Replace(Slot s, string current, string value)
	{
		switch (s.Kind)
		{
		case Kind.Text:
			return value;
		case Kind.Bool:
			if (!IsTrue(value))
			{
				return "false";
			}
			return "true";
		default:
		{
			if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				throw new ArgumentException("\"" + value + "\" isn't a number.");
			}
			if (s.Kind == Kind.Integer)
			{
				result = Math.Round(result);
			}
			if (s.Token < 0)
			{
				return string.Concat(current.Substring(0, current.Length - current.TrimStart().Length), str2: current.Substring(current.TrimEnd().Length), str1: FormatLike(current.Trim(), result));
			}
			MatchCollection matchCollection = NumberToken.Matches(current);
			if (s.Token >= matchCollection.Count)
			{
				return current;
			}
			Match match = matchCollection[s.Token];
			return current.Substring(0, match.Index) + FormatLike(match.Value, result) + current.Substring(match.Index + match.Length);
		}
		}
	}

	private static string FormatLike(string was, double d)
	{
		int num = was.IndexOf('.');
		int num2 = ((num >= 0) ? (was.Length - num - 1) : 0);
		if (!was.Contains('e') && !was.Contains('E'))
		{
			string text = d.ToString("F" + num2, CultureInfo.InvariantCulture);
			if (Math.Abs(double.Parse(text, CultureInfo.InvariantCulture) - d) < 1E-09)
			{
				return text;
			}
		}
		return d.ToString("0.000000", CultureInfo.InvariantCulture);
	}

	private static void Do(Edit e, bool forward)
	{
		IEnumerable<(XmlNode, string, string)> enumerable;
		if (!forward)
		{
			enumerable = Enumerable.Reverse(e.Changes);
		}
		else
		{
			IEnumerable<(XmlNode, string, string)> changes = e.Changes;
			enumerable = changes;
		}
		foreach (var item4 in enumerable)
		{
			XmlNode item = item4.Item1;
			string item2 = item4.Item2;
			string item3 = item4.Item3;
			item.Value = (forward ? item3 : item2);
		}
	}

	public bool Undo()
	{
		if (undo.Count == 0)
		{
			return false;
		}
		Edit edit = undo.Pop();
		Do(edit, forward: false);
		redo.Push(edit);
		return true;
	}

	public bool Redo()
	{
		if (redo.Count == 0)
		{
			return false;
		}
		Edit edit = redo.Pop();
		Do(edit, forward: true);
		undo.Push(edit);
		return true;
	}

	public bool Changed(Slot s)
	{
		return Read(s) != s.Original;
	}

	public void Save(string? path = null)
	{
		if (path == null)
		{
			path = Path;
		}
		string text = Xml.OuterXml;
		if (crlf)
		{
			text = text.Replace("\r\n", "\n").Replace("\n", "\r\n");
		}
		string text2 = path + ".tmp";
		File.WriteAllText(text2, text, new UTF8Encoding(bom));
		File.Move(text2, path, overwrite: true);
		Path = path;
		savedTop = ((undo.Count == 0) ? null : undo.Peek());
	}
}
