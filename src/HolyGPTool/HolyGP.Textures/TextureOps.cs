using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using HolyGP.Clouds;

namespace HolyGP.Textures;

internal static class TextureOps
{
	private static TextureDoc? doc;

	private static RpfArchive? archive;

	private static (string Key, DomeMesh Mesh)? sky;

	private static TextureDoc Doc => doc ?? throw new InvalidOperationException("Open a texture dictionary first.");

	public static void Register(Bridge b)
	{
		b.Register("tx.open", async (JsonObject a) =>
		{
			string path = Bridge.Str(a, "path") ?? throw new ArgumentException("No file given.");
			if (path.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
			{
				RpfArchive opened = await Task.Run(() => RpfArchive.Open(path));
				archive = opened;
				TextureDoc textureDoc = ((opened.Ytds.Count <= 0) ? null : (await Task.Run(() => TextureDoc.LoadFromArchive(opened.Ytds[0]))));
				doc = textureDoc;
			}
			else
			{
				doc = await Task.Run(() => TextureDoc.Load(path));
				archive = null;
			}
			return Info();
		});
		b.Register("tx.openEntry", async (JsonObject a) =>
		{
			if (archive == null)
			{
				throw new InvalidOperationException("No archive is open.");
			}
			RpfFileEntry entry = archive.Find(Req(a, "entry"));
			doc = await Task.Run(() => TextureDoc.LoadFromArchive(entry));
			return Info();
		});
		b.Register("tx.info", (JsonObject _) => Task.FromResult((object)((doc == null) ? new JsonObject
		{
			["ok"] = true,
			["open"] = false
		} : Info())));
		b.Register("tx.image", async (JsonObject a) =>
		{
			Texture t = Doc.Get(Req(a, "name"));
			int size = a["size"]?.GetValue<int>() ?? 256;
			byte[] array = await Task.Run(() => Doc.Png(t, size));
			return new
			{
				ok = true,
				url = ((array == null) ? null : ("data:image/png;base64," + Convert.ToBase64String(array)))
			};
		});
		b.Register("tx.replace", async (JsonObject a) =>
		{
			string name = Req(a, "name");
			string file = Req(a, "file");
			TextureDoc.ImportFormat format = (Enum.TryParse<TextureDoc.ImportFormat>(Bridge.Str(a, "format"), ignoreCase: true, out var result) ? result : TextureDoc.ImportFormat.SameAsOriginal);
			bool match = a["matchSize"]?.GetValue<bool>() ?? false;
			bool mips = a["fullMips"]?.GetValue<bool>() ?? false;
			await Task.Run(() => Doc.Replace(name, file, format, match, mips));
			return Info();
		});
		b.Register("tx.seamlessPreview", async (JsonObject a) =>
		{
			string name = Req(a, "name");
			double blend = (a["blend"]?.GetValue<double>() ?? 22.0) / 100.0;
			bool noise = (Bridge.Str(a, "style") ?? "noise") != "linear";
			return new
			{
				ok = true,
				url = "data:image/png;base64," + Convert.ToBase64String(await Task.Run(() => Doc.SeamlessPreview(name, blend, noise, 1400)))
			};
		});
		b.Register("tx.seamless", async (JsonObject a) =>
		{
			string name = Req(a, "name");
			double blend = (a["blend"]?.GetValue<double>() ?? 22.0) / 100.0;
			bool noise = (Bridge.Str(a, "style") ?? "noise") != "linear";
			bool normal = a["normal"]?.GetValue<bool>() ?? false;
			double strength = a["strength"]?.GetValue<double>() ?? 4.0;
			string text = await Task.Run(() => Doc.MakeSeamless(name, blend, noise, normal, strength));
			JsonObject jsonObject = Info();
			jsonObject["normalRebuilt"] = text;
			return jsonObject;
		});
		b.Register("tx.repeatPreview", async (JsonObject a) =>
		{
			string name = Req(a, "name");
			double size = (a["size"]?.GetValue<double>() ?? 100.0) / 100.0;
			double raise = (a["raise"]?.GetValue<double>() ?? 0.0) / 100.0;
			int across = a["across"]?.GetValue<int>() ?? 1;
			string note = null;
			return new
			{
				ok = true,
				url = "data:image/png;base64," + Convert.ToBase64String(await Task.Run(() => Doc.RepeatPreview(name, size, across, raise, 1400, out note))),
				note = note
			};
		});
		b.Register("tx.repeat", async (JsonObject a) =>
		{
			string name = Req(a, "name");
			double size = (a["size"]?.GetValue<double>() ?? 100.0) / 100.0;
			double raise = (a["raise"]?.GetValue<double>() ?? 0.0) / 100.0;
			int across = a["across"]?.GetValue<int>() ?? 1;
			string text = await Task.Run(() => Doc.MakeRepeat(name, size, across, raise));
			JsonObject jsonObject = Info();
			jsonObject["note"] = text;
			return jsonObject;
		});
		b.Register("tx.skyPreview", async (JsonObject a) =>
		{
			string name = Req(a, "name");
			(double, int, double)? layout = ((a["layout"]?.GetValue<bool>() ?? false) ? new (double, int, double)?(((a["size"]?.GetValue<double>() ?? 100.0) / 100.0, a["across"]?.GetValue<int>() ?? 1, (a["raise"]?.GetValue<double>() ?? 0.0) / 100.0)) : (((double, int, double)?)null));
			string note = null;
			return new
			{
				ok = true,
				url = "data:image/png;base64," + Convert.ToBase64String(await Task.Run(() => Doc.SkyPreview(name, SkyModel(), layout, out note))),
				note = note
			};
		});
		b.Register("tx.revert", (JsonObject a) =>
		{
			Doc.Revert(Req(a, "name"));
			return Task.FromResult((object)Info());
		});
		b.Register("tx.export", async (JsonObject a) =>
		{
			Texture t = Doc.Get(Req(a, "name"));
			string file = Req(a, "file");
			await Task.Run(() =>
			{
				Doc.Export(t, file);
			});
			return new
			{
				ok = true,
				file = file
			};
		});
		b.Register("tx.exportAll", async (JsonObject a) =>
		{
			string folder = Req(a, "folder");
			bool dds = a["dds"]?.GetValue<bool>() ?? false;
			return new
			{
				ok = true,
				count = await Task.Run(() => Doc.ExportAll(folder, dds)),
				folder = folder
			};
		});
		b.Register("tx.save", async (JsonObject a) =>
		{
			string path = Bridge.Str(a, "path");
			TextureDoc d = Doc;
			if (path != null || d.ArchiveEntry == null || archive == null)
			{
				await Task.Run(() =>
				{
					d.Save(path);
				});
			}
			else
			{
				RpfFileEntry old = d.ArchiveEntry;
				await Task.Run(() =>
				{
					archive.EnsureBackup();
					CloudRpf.Guarded(archive.Path, d.SaveToArchive);
				});
				int num = archive.Ytds.IndexOf(old);
				if (num >= 0 && d.ArchiveEntry != null)
				{
					archive.Ytds[num] = d.ArchiveEntry;
				}
			}
			return Info();
		});
	}

	private static DomeMesh SkyModel()
	{
		TextureDoc textureDoc = Doc;
		string path = textureDoc.Path;
		(string, DomeMesh)? tuple = sky;
		if (tuple.HasValue)
		{
			(string, DomeMesh) valueOrDefault = tuple.GetValueOrDefault();
			if (valueOrDefault.Item1 == path)
			{
				return valueOrDefault.Item2;
			}
		}
		DomeMesh domeMesh;
		string stem;
		RpfFileEntry found;
		if (textureDoc.OwnModel != null)
		{
			domeMesh = DomeMesh.FromDrawable(textureDoc.OwnModel, Path.GetFileName(textureDoc.Path));
		}
		else
		{
			stem = Path.GetFileNameWithoutExtension(textureDoc.ArchiveEntry?.Name ?? textureDoc.Path).ToLowerInvariant();
			found = null;
			if (archive != null)
			{
				Look(archive.Root);
			}
			if (found == null)
			{
				throw new InvalidOperationException("There's no cloud model to show this on: it isn't a model itself and there's no model for it beside it in the archive (" + stem + "_a.ydr or the like).");
			}
			domeMesh = DomeMesh.Load(found);
		}
		sky = (path, domeMesh);
		return domeMesh;
		void Look(RpfFile rpf)
		{
			foreach (RpfEntry item in rpf.AllEntries ?? new List<RpfEntry>())
			{
				if (found == null && item is RpfFileEntry rpfFileEntry && rpfFileEntry.NameLower.EndsWith(".ydr") && (rpfFileEntry.NameLower == stem + ".ydr" || rpfFileEntry.NameLower.StartsWith(stem + "_")))
				{
					found = rpfFileEntry;
				}
			}
			foreach (RpfFile item2 in rpf.Children ?? new List<RpfFile>())
			{
				if (found == null)
				{
					Look(item2);
				}
			}
		}
	}

	private static string Req(JsonObject a, string key)
	{
		return Bridge.Str(a, key) ?? throw new ArgumentException("Missing " + key);
	}

	private static JsonObject Info()
	{
		JsonObject value = ((archive == null) ? null : new JsonObject
		{
			["path"] = archive.Path,
			["backup"] = archive.BackupPath,
			["entries"] = new JsonArray(((IEnumerable<RpfFileEntry>)archive.Ytds).Select((Func<RpfFileEntry, JsonNode>)((RpfFileEntry e) => new JsonObject
			{
				["entry"] = e.Path,
				["display"] = archive.Display(e),
				["size"] = e.GetFileSize()
			})).ToArray())
		});
		if (doc == null)
		{
			return new JsonObject
			{
				["ok"] = true,
				["open"] = archive != null,
				["archive"] = value,
				["textures"] = new JsonArray()
			};
		}
		TextureDoc d = doc;
		return new JsonObject
		{
			["ok"] = true,
			["open"] = true,
			["archive"] = value,
			["entry"] = d.ArchiveEntry?.Path,
			["path"] = ((d.ArchiveEntry == null) ? d.Path : archive?.Path),
			["name"] = ((d.ArchiveEntry != null) ? d.ArchiveEntry.Name : Path.GetFileName(d.Path)),
			["dirty"] = d.Dirty,
			["textures"] = new JsonArray(((IEnumerable<Texture>)d.Textures).Select((Func<Texture, JsonNode>)((Texture t) => new JsonObject
			{
				["name"] = t.Name,
				["width"] = t.Width,
				["height"] = t.Height,
				["levels"] = t.Levels,
				["format"] = TextureDoc.FormatName(t.Format),
				["bytes"] = (t.Data?.FullData?.Length).GetValueOrDefault(),
				["replaced"] = d.IsReplaced(t.Name),
				["warning"] = TextureDoc.Warning(t),
				["normal"] = TextureDoc.IsNormalName(t.Name),
				["normalFor"] = d.NormalFor(t.Name),
				["version"] = t.GetHashCode()
			})).ToArray())
		};
	}
}
