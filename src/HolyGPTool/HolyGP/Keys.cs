using System;
using System.IO;
using System.Linq;

namespace HolyGP;

internal static class Keys
{
	public enum Tier : byte
	{
		Angel = 1,
		AngelPlus,
		Seraph,
		God,
		Holy
	}

	public sealed record TierInfo(Tier Tier, string Id, string Name, int Days, int Daily);

	public static readonly TierInfo[] Tiers = new TierInfo[5]
	{
		new TierInfo(Tier.Angel, "angel", "Angel tier", 3, 3),
		new TierInfo(Tier.AngelPlus, "angelplus", "Angel tier plus", 7, 3),
		new TierInfo(Tier.Seraph, "seraph", "Seraph tier", 30, 5),
		new TierInfo(Tier.God, "god", "God tier", 0, 10),
		new TierInfo(Tier.Holy, "holy", "Holy tier", 0, -1)
	};

	private static string StoreDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HolyGP");

	private static string KeyFile => Path.Combine(StoreDir, "licence.key");

	public static TierInfo Info(Tier t)
	{
		return Tiers.First((TierInfo x) => x.Tier == t);
	}

	public static TierInfo? Find(string id)
	{
		return Tiers.FirstOrDefault((TierInfo x) => x.Id.Equals(id.Replace(" ", "").Replace("-", "").Replace("tier", "", StringComparison.OrdinalIgnoreCase), StringComparison.OrdinalIgnoreCase));
	}

	public static string? LoadSaved()
	{
		try
		{
			return File.Exists(KeyFile) ? File.ReadAllText(KeyFile).Trim() : null;
		}
		catch
		{
			return null;
		}
	}

	public static void Save(string key)
	{
		Directory.CreateDirectory(StoreDir);
		File.WriteAllText(KeyFile, key.Trim());
	}

	public static void Forget()
	{
		try
		{
			File.Delete(KeyFile);
		}
		catch
		{
		}
	}
}
