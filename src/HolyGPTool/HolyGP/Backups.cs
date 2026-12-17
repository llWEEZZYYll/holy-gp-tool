using System;
using System.IO;

namespace HolyGP;

internal static class Backups
{
	public static string Root { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HolyGP", "backups");

	public static string PathFor(string file)
	{
		string fullPath = Path.GetFullPath(file);
		string text = Path.GetPathRoot(fullPath) ?? "";
		string text2 = text.TrimEnd(new char[3] { '\\', '/', ':' }).Replace(":", "");
		if (text2.StartsWith("\\\\"))
		{
			text2 = "unc" + text2.Substring(1);
		}
		return Path.Combine(Root, text2, fullPath.Substring(text.Length));
	}

	public static string Keep(string file)
	{
		string text = PathFor(file);
		if (!File.Exists(text))
		{
			Directory.CreateDirectory(Path.GetDirectoryName(text));
			File.Copy(file, text);
		}
		return text;
	}
}
