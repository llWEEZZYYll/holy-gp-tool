using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;

namespace HolyGP.Timecycle;

internal sealed class TimecycleDoc
{
	public sealed class Cycle
	{
		public required string Name { get; init; }

		public List<Region> Regions { get; } = new List<Region>();
	}

	public sealed class Region
	{
		public required string Name { get; init; }

		public List<Variable> Variables { get; } = new List<Variable>();

		public Dictionary<string, Variable> ByName { get; } = new Dictionary<string, Variable>(StringComparer.OrdinalIgnoreCase);
	}

	public sealed class Variable
	{
		public required string Name { get; init; }

		public required XmlElement Element { get; init; }

		public List<XmlElement> Copies { get; init; } = new List<XmlElement>();

		public required double[] Values { get; set; }

		public required double[] Original { get; init; }

		public required Style Style { get; init; }
	}

	private sealed record Edit(List<(Variable v, double[] before, double[] after)> Changes);

	public sealed record Style(string Lead, string Separator, string Trail, int Decimals);

	private readonly XmlDocument xml;

	private bool hadBom;

	private bool crlf;

	private readonly Stack<Edit> undo = new Stack<Edit>();

	private readonly Stack<Edit> redo = new Stack<Edit>();

	private Edit? savedTop;

	public const string AllRegions = "*";

	public string? Path { get; private set; }

	public List<Cycle> Cycles { get; } = new List<Cycle>();

	public int Keyframes { get; private set; }

	public List<string> Warnings { get; } = new List<string>();

	public bool Dirty => (object)((undo.Count == 0) ? null : undo.Peek()) != savedTop;

	public bool CanUndo => undo.Count > 0;

	public bool CanRedo => redo.Count > 0;

	private TimecycleDoc(XmlDocument xml)
	{
		this.xml = xml;
	}

	public static TimecycleDoc Load(string path)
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
		TimecycleDoc doc = new TimecycleDoc(xmlDocument)
		{
			Path = path
		};
		using (FileStream fileStream = File.OpenRead(path))
		{
			byte[] array = new byte[3];
			doc.hadBom = fileStream.Read(array, 0, 3) == 3 && array[0] == 239 && array[1] == 187 && array[2] == 191;
		}
		using (StreamReader streamReader = new StreamReader(path))
		{
			char[] array2 = new char[4096];
			int length = streamReader.Read(array2, 0, array2.Length);
			doc.crlf = new string(array2, 0, length).Contains("\r\n");
		}
		XmlElement xmlElement = xmlDocument.DocumentElement ?? throw new InvalidDataException("The file is empty.");
		List<XmlElement> list = (from e in xmlElement.ChildNodes.OfType<XmlElement>()
			where HasRegions(e)
			select e).ToList();
		if (list.Count == 0 && HasRegions(xmlElement))
		{
			list.Add(xmlElement);
		}
		if (list.Count == 0)
		{
			throw new InvalidDataException("This doesn't look like a timecycle: no <cycle> with <region>s in it.");
		}
		Dictionary<int, int> dictionary = new Dictionary<int, int>();
		int num = 0;
		int value2;
		int key;
		foreach (XmlElement item in list)
		{
			string attribute = item.GetAttribute("name");
			Cycle cycle2 = new Cycle
			{
				Name = ((attribute != null && attribute.Length > 0) ? attribute : System.IO.Path.GetFileNameWithoutExtension(path).ToUpperInvariant())
			};
			foreach (XmlElement item2 in item.ChildNodes.OfType<XmlElement>().Where(IsRegion))
			{
				string attribute2 = item2.GetAttribute("name");
				Region region2 = new Region
				{
					Name = ((attribute2 != null && attribute2.Length > 0) ? attribute2 : item2.Name)
				};
				foreach (XmlElement item3 in item2.ChildNodes.OfType<XmlElement>())
				{
					if (TryParseList(item3.InnerText, out double[] values, out Style style))
					{
						if (region2.ByName.TryGetValue(item3.Name, out Variable value))
						{
							Variable value3 = new Variable
							{
								Name = item3.Name,
								Element = item3,
								Values = values,
								Original = (double[])values.Clone(),
								Style = style,
								Copies = [.. value.Copies, value.Element]
							};
							region2.ByName[item3.Name] = value3;
							region2.Variables[region2.Variables.IndexOf(value)] = value3;
							num++;
						}
						else
						{
							Variable variable2 = new Variable
							{
								Name = item3.Name,
								Element = item3,
								Values = values,
								Original = (double[])values.Clone(),
								Style = style
							};
							region2.ByName[variable2.Name] = variable2;
							region2.Variables.Add(variable2);
						}
						dictionary[values.Length] = dictionary.GetValueOrDefault(values.Length) + 1;
					}
				}
				cycle2.Regions.Add(region2);
			}
			doc.Cycles.Add(cycle2);
		}
		doc.Keyframes = ((dictionary.Count == 0) ? 13 : dictionary.MaxBy((KeyValuePair<int, int> kv) => kv.Value).Key);
		if (num > 0)
		{
			doc.Warnings.Add($"{num} setting(s) are listed twice in the same region. The game uses the last one, which is what's shown here; edits are written to every copy.");
		}
		foreach (KeyValuePair<int, int> item4 in dictionary.Where((KeyValuePair<int, int> kv) => kv.Key != doc.Keyframes))
		{
			item4.Deconstruct(out key, out value2);
			int value4 = key;
			int value5 = value2;
			doc.Warnings.Add($"{value5} setting(s) have {value4} values instead of {doc.Keyframes}; they are padded or cut to {doc.Keyframes} when edited.");
		}
		return doc;
	}

	private static bool IsRegion(XmlElement e)
	{
		if (!e.Name.Equals("region", StringComparison.OrdinalIgnoreCase))
		{
			if (e.HasAttribute("name"))
			{
				return e.ChildNodes.OfType<XmlElement>().Take(4).Any((XmlElement c) => TryParseList(c.InnerText, out double[] _, out Style _));
			}
			return false;
		}
		return true;
	}

	private static bool HasRegions(XmlElement e)
	{
		return e.ChildNodes.OfType<XmlElement>().Any(IsRegion);
	}

	private static bool TryParseList(string text, out double[] values, out Style style)
	{
		string[] array = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
		values = new double[array.Length];
		style = new Style("", " ", "", 6);
		if (array.Length == 0)
		{
			return false;
		}
		int num = 0;
		for (int i = 0; i < array.Length; i++)
		{
			if (!double.TryParse(array[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]))
			{
				return false;
			}
			int num2 = array[i].IndexOf('.');
			if (num2 >= 0 && !array[i].Contains('e', StringComparison.OrdinalIgnoreCase))
			{
				num = Math.Max(num, array[i].Length - num2 - 1);
			}
		}
		string lead = text.Substring(0, text.Length - text.TrimStart().Length);
		string trail = text.Substring(text.TrimEnd().Length);
		string separator = (text.Trim().Contains('\t') ? "\t" : " ");
		style = new Style(lead, separator, trail, Math.Clamp(num, 4, 8));
		return true;
	}

	public Cycle GetCycle(string name)
	{
		return Cycles.FirstOrDefault((Cycle c) => c.Name == name) ?? throw new ArgumentException("No cycle called " + name);
	}

	public IEnumerable<Region> Targets(string cycle, string region)
	{
		Cycle cycle2 = GetCycle(cycle);
		if (region == "*")
		{
			return cycle2.Regions;
		}
		return new _003C_003Ez__ReadOnlySingleElementList<Region>(cycle2.Regions.FirstOrDefault((Region r) => r.Name == region) ?? throw new ArgumentException("No region called " + region));
	}

	public Region ReadRegion(string cycle, string region)
	{
		return Targets(cycle, region).First();
	}

	public int Apply(string cycle, string region, IReadOnlyDictionary<string, double[]> changes)
	{
		Edit edit = new Edit(new List<(Variable, double[], double[])>());
		foreach (Region item in Targets(cycle, region))
		{
			foreach (var (key, values) in changes)
			{
				if (item.ByName.TryGetValue(key, out Variable v))
				{
					double[] array2 = (from x in Fit(values, Keyframes)
						select Math.Round(x, v.Style.Decimals)).ToArray();
					if (!array2.SequenceEqual(v.Values) || !CopiesMatch(v))
					{
						edit.Changes.Add((v, v.Values, array2));
					}
				}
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

	public int ApplyPerRegion(string cycle, string region, Func<Region, IReadOnlyDictionary<string, double[]>> changesFor)
	{
		Edit edit = new Edit(new List<(Variable, double[], double[])>());
		foreach (Region item in Targets(cycle, region))
		{
			foreach (var (key, values) in changesFor(item))
			{
				if (item.ByName.TryGetValue(key, out Variable v))
				{
					double[] array2 = (from x in Fit(values, Keyframes)
						select Math.Round(x, v.Style.Decimals)).ToArray();
					if (!array2.SequenceEqual(v.Values) || !CopiesMatch(v))
					{
						edit.Changes.Add((v, v.Values, array2));
					}
				}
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

	public int CopyKeyframe(string cycle, string region, int from, IEnumerable<int> to)
	{
		List<int> list = to.Where((int t) => t != from && t >= 0 && t < Keyframes).ToList();
		Edit edit = new Edit(new List<(Variable, double[], double[])>());
		foreach (Region item in Targets(cycle, region))
		{
			foreach (Variable variable in item.Variables)
			{
				if (from >= variable.Values.Length)
				{
					continue;
				}
				double[] array = Fit(variable.Values, Keyframes);
				foreach (int item2 in list)
				{
					array[item2] = variable.Values[from];
				}
				if (!array.SequenceEqual(variable.Values) || !CopiesMatch(variable))
				{
					edit.Changes.Add((variable, variable.Values, array));
				}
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

	private static void Do(Edit e, bool forward)
	{
		IEnumerable<(Variable, double[], double[])> enumerable;
		if (!forward)
		{
			enumerable = Enumerable.Reverse(e.Changes);
		}
		else
		{
			IEnumerable<(Variable, double[], double[])> changes = e.Changes;
			enumerable = changes;
		}
		foreach (var item4 in enumerable)
		{
			Variable item = item4.Item1;
			double[] item2 = item4.Item2;
			double[] item3 = item4.Item3;
			item.Values = (forward ? item3 : item2);
			string innerText = Format(item.Values, item.Style);
			item.Element.InnerText = innerText;
			foreach (XmlElement copy in item.Copies)
			{
				copy.InnerText = innerText;
			}
		}
	}

	private static bool CopiesMatch(Variable v)
	{
		return v.Copies.All((XmlElement c) => c.InnerText == v.Element.InnerText);
	}

	private static double[] Fit(double[] values, int length)
	{
		double[] array = new double[length];
		for (int i = 0; i < length; i++)
		{
			array[i] = ((values.Length == 0) ? 0.0 : values[Math.Min(i, values.Length - 1)]);
		}
		return array;
	}

	public static string Format(double[] values, Style style)
	{
		string f = "0." + new string('0', style.Decimals);
		return style.Lead + string.Join(style.Separator, values.Select((double v) => v.ToString(f, CultureInfo.InvariantCulture))) + style.Trail;
	}

	public void Save(string? path = null)
	{
		if (path == null)
		{
			path = Path ?? throw new InvalidOperationException("Choose where to save it first.");
		}
		string text = path + ".tmp";
		string text2 = xml.OuterXml;
		if (crlf)
		{
			text2 = text2.Replace("\r\n", "\n").Replace("\n", "\r\n");
		}
		File.WriteAllText(text, text2, new UTF8Encoding(hadBom));
		File.Move(text, path, overwrite: true);
		Path = path;
		savedTop = ((undo.Count == 0) ? null : undo.Peek());
	}
}
