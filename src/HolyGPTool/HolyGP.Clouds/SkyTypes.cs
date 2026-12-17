using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using SharpDX;

namespace HolyGP.Clouds;

/// <summary>
/// Changes to a Northern Lights pack's model list (its .ytyp) and its flipbook clip (its .ycd)
/// that the 3D sky builds share.
///  - The pack's sky models are "time" models that only show between 8 pm and 6 am (their time
///    flags have hours 20-23 and 0-5 set). <see cref="Fix"/> can turn every hour on, so the models
///    show all day too.
///  - A model is only drawn while its box (from the model list) is on screen, so a model that has
///    had new geometry put in it gets its box set to fit the new geometry.
///  - <see cref="SetLoop"/> sets how long the pack's 64-picture flipbook takes to play once.
/// </summary>
internal static class SkyTypes
{
	public const uint AllHours = 0xFFFFFF;

	/// <summary>The time flags with every hour of the day turned on (the flags above hour 23 are kept).</summary>
	public static uint WithAllHours(uint flags) => flags | AllHours;

	public static int Fix(string rpfPath, bool allHours, IDictionary<uint, (Vector3 Min, Vector3 Max)> bounds)
	{
		RpfFile rpf = CloudRpf.Scan(rpfPath);
		RpfFileEntry entry = CloudRpf.Files(rpf).FirstOrDefault(e => e.NameLower.EndsWith(".ytyp"))
			?? throw new InvalidDataException("That RPF has no model list (.ytyp), so it isn't the Northern Lights sky pack.");
		var ytyp = new YtypFile(entry);
		ytyp.Load(entry.File.ExtractFile(entry), entry);
		int changed = 0;
		foreach (Archetype a in ytyp.AllArchetypes ?? Array.Empty<Archetype>())
		{
			uint hash = a._BaseArchetypeDef.name.Hash;
			if (bounds != null && bounds.TryGetValue(hash, out var b))
			{
				Vector3 c = (b.Min + b.Max) * 0.5f;
				float r = (b.Max - b.Min).Length() * 0.5f;
				a._BaseArchetypeDef.bbMin = b.Min;
				a._BaseArchetypeDef.bbMax = b.Max;
				a._BaseArchetypeDef.bsCentre = c;
				a._BaseArchetypeDef.bsRadius = r;
				a._BaseArchetypeDef.lodDist = Math.Max(a._BaseArchetypeDef.lodDist, 16000f);
				if (a is TimeArchetype tb)
				{
					tb._TimeArchetypeDef._BaseArchetypeDef = a._BaseArchetypeDef;
				}
				changed++;
			}
			// Only the models that were given: the pack has a few one-hour models that are left as they are.
			if (allHours && a is TimeArchetype t && bounds != null && bounds.ContainsKey(hash) && (t.TimeFlags & AllHours) != AllHours)
			{
				t.SetTimeFlags(WithAllHours(t.TimeFlags));
				t._TimeArchetypeDef._TimeArchetypeDef.timeFlags = WithAllHours(t._TimeArchetypeDef._TimeArchetypeDef.timeFlags);
				changed++;
			}
		}
		if (changed > 0)
		{
			RpfFile.CreateFile(entry.Parent, entry.Name, ytyp.Save());
		}
		return changed;
	}

	/// <summary>
	/// Makes one play of the pack's flipbook clip(s) last <paramref name="seconds"/> (the pack's own
	/// is about 5 s). Every picture still shows for the same share of the loop; only the speed changes.
	/// </summary>
	public static int SetLoop(string rpfPath, double seconds)
	{
		float s = (float)Math.Clamp(seconds, 2.0, 60.0);
		RpfFile rpf = CloudRpf.Scan(rpfPath);
		RpfFileEntry entry = CloudRpf.Files(rpf).FirstOrDefault(e => e.NameLower.EndsWith(".ycd"));
		if (entry == null)
		{
			return 0;
		}
		var ycd = new YcdFile(entry);
		ycd.Load(entry.File.ExtractFile(entry), entry);
		int n = 0;
		var seen = new HashSet<Animation>();
		foreach (ClipMapEntry cme in ycd.ClipMapEntries ?? Array.Empty<ClipMapEntry>())
		{
			if (cme.Clip is ClipAnimation ca && ca.Animation != null)
			{
				if (seen.Add(ca.Animation))
				{
					ca.Animation.Duration = s;
				}
				ca.StartTime = 0f;
				ca.EndTime = s;
				n++;
			}
		}
		if (n > 0)
		{
			RpfFile.CreateFile(entry.Parent, entry.Name, ycd.Save());
		}
		return n;
	}
}
