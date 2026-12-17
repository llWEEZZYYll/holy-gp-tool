using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HolyGP.Timecycle;

internal static class RestoreLighting
{
	private static readonly string[] Exposure = new string[3] { "postfx_exposure", "postfx_exposure_min", "postfx_exposure_max" };

	public static string? BackupOf(TimecycleDoc d)
	{
		if (d.Path == null)
		{
			return null;
		}
		string text = Backups.PathFor(d.Path);
		if (!File.Exists(text))
		{
			return null;
		}
		return text;
	}

	public static int Apply(TimecycleDoc d, string cycle, string region)
	{
		TimecycleDoc timecycleDoc = TimecycleDoc.Load(BackupOf(d) ?? throw new InvalidOperationException("There's no backup of this file from before Holy GP Tool changed it, so its original lighting can't be brought back."));
		HashSet<string> names = LightingPresets.Get("night").Keys.Concat(Exposure).ToHashSet(StringComparer.OrdinalIgnoreCase);
		TimecycleDoc.Cycle from = timecycleDoc.Cycles.FirstOrDefault((TimecycleDoc.Cycle c) => c.Name.Equals(cycle, StringComparison.OrdinalIgnoreCase)) ?? timecycleDoc.Cycles[0];
		return d.ApplyPerRegion(cycle, region, (TimecycleDoc.Region r) => (from.Regions.FirstOrDefault((TimecycleDoc.Region x) => x.Name.Equals(r.Name, StringComparison.OrdinalIgnoreCase)) ?? from.Regions[0]).Variables.Where((TimecycleDoc.Variable v) => names.Contains(v.Name) || v.Name.StartsWith("fog", StringComparison.OrdinalIgnoreCase)).ToDictionary((TimecycleDoc.Variable v) => v.Name, (TimecycleDoc.Variable v) => v.Values, StringComparer.OrdinalIgnoreCase));
	}
}
