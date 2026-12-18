using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using System.Windows.Forms;
using HolyGP.Clouds;
using HolyGP.Server;
using HolyGP.Textures;
using HolyGP.Timecycle;
using Microsoft.Web.WebView2.Core;

namespace HolyGP;

internal sealed class Bridge
{
	private readonly Form owner;

	private readonly CoreWebView2 core;

	private readonly string? startupPath;

	private readonly License license;

	private readonly Updater updater;

	private readonly PreviewServer preview;

	private readonly Dictionary<string, Func<JsonObject, Task<object?>>> ops = new Dictionary<string, Func<JsonObject, Task<object>>>();

	public static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private static readonly Dictionary<string, string> Filters = new Dictionary<string, string>
	{
		["timecycle"] = "Timecycle XML (*.xml)|*.xml|All files (*.*)|*.*",
		["xml"] = "XML files (*.xml)|*.xml|All files (*.*)|*.*",
		["rpf"] = "RPF archives (*.rpf)|*.rpf|All files (*.*)|*.*",
		["ytd"] = "Texture dictionaries (*.ytd)|*.ytd|All files (*.*)|*.*",
		["ytdrpf"] = "Textures, models or archives (*.ytd;*.ydr;*.ydd;*.yft;*.rpf)|*.ytd;*.ydr;*.ydd;*.yft;*.rpf|Texture dictionaries (*.ytd)|*.ytd|Models (*.ydr;*.ydd;*.yft)|*.ydr;*.ydd;*.yft|Archives (*.rpf)|*.rpf|All files (*.*)|*.*",
		["texture"] = "Images and DDS (*.png;*.jpg;*.dds)|*.png;*.jpg;*.jpeg;*.bmp;*.dds|All files (*.*)|*.*",
		["image"] = "Images (*.png;*.dds;*.jpg)|*.png;*.dds;*.jpg;*.jpeg|All files (*.*)|*.*",
		["dds"] = "DDS texture (*.dds)|*.dds|All files (*.*)|*.*",
		["png"] = "PNG image (*.png)|*.png|All files (*.*)|*.*",
		["zip"] = "Zip file (*.zip)|*.zip",
		["rpfmulti"] = "RPF archives (*.rpf)|*.rpf"
	};

	public Bridge(Form owner, CoreWebView2 core, string? startupPath)
	{
		Bridge bridge = this;
		this.owner = owner;
		this.core = core;
		this.startupPath = startupPath;
		license = new License(() =>
		{
			bridge.Push("license", bridge.license.Snapshot());
		});
		preview = new PreviewServer(() =>
		{
			bridge.Push("live", bridge.preview.Snapshot());
		});
		owner.FormClosed += (object? _, FormClosedEventArgs _) =>
		{
			bridge.preview.Stop();
		};
		updater = new Updater(() =>
		{
			bridge.Push("update", bridge.updater.Snapshot());
		});
		ops["app.update.state"] = (JsonObject _) => Task.FromResult(bridge.updater.Snapshot());
		ops["app.update.check"] = async (JsonObject _) =>
		{
			await bridge.updater.CheckAsync();
			return bridge.updater.Snapshot();
		};
		ops["app.update.install"] = (JsonObject a) =>
		{
			bridge.updater.DownloadAndInstallAsync(owner);
			return Ok();
		};
		ops["app.info"] = (JsonObject _) => Task.FromResult((object)new
		{
			ok = true,
			product = "Holy GP Tool",
			version = (typeof(Bridge).Assembly.GetName().Version?.ToString(3) ?? "1.0.0"),
			buyUrl = ""
		});
		ops["app.log"] = (JsonObject a) =>
		{
			Note(Str(a, "text") ?? "");
			return Ok();
		};
		ops["license.state"] = (JsonObject _) => Task.FromResult((object)new
		{
			ok = true,
			license = bridge.license.Snapshot()
		});
		ops["license.login"] = (JsonObject _) =>
		{
			bridge.license.BeginLogin();
			return Ok();
		};
		ops["license.cancel"] = (JsonObject _) =>
		{
			bridge.license.CancelLogin();
			return Ok();
		};
		ops["license.logout"] = (JsonObject _) =>
		{
			bridge.license.Logout();
			return Ok();
		};
		ops["license.refresh"] = async (JsonObject _) =>
		{
			await bridge.license.RefreshAsync();
			return new
			{
				ok = true
			};
		};
		ops["license.key"] = async (JsonObject a) =>
		{
			string text = await bridge.license.EnterKey(Str(a, "key") ?? "");
			return (text == null) ? ((object)new
			{
				ok = true,
				license = bridge.license.Snapshot()
			}) : ((object)new
			{
				ok = false,
				error = text
			});
		};
		ops["quota.use"] = (JsonObject a) =>
		{
			bridge.license.Use(Str(a, "feature") ?? "image");
			return Ok();
		};
		ops["quota.check"] = (JsonObject a) =>
		{
			bridge.license.Use(Str(a, "feature") ?? "image", count: false);
			return Ok();
		};
		ops["license.buy"] = (JsonObject _) =>
		{
			if ("".Length > 0)
			{
				Shell.OpenUrl("");
			}
			return Ok();
		};
		ops["host.startupPath"] = (JsonObject _) => Task.FromResult((object)new
		{
			ok = true,
			path = startupPath
		});
		ops["host.setTitle"] = (JsonObject a) =>
		{
			owner.Text = Str(a, "title") ?? "Holy GP Tool";
			return Ok();
		};
		ops["host.confirm"] = (JsonObject a) => Task.FromResult((object)new
		{
			ok = true,
			yes = (MessageBox.Show(owner, Str(a, "message") ?? "", "Holy GP Tool", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
		});
		ops["host.openDialog"] = (JsonObject a) => Task.FromResult(bridge.OpenDialog(Str(a, "filter"), Str(a, "title")));
		ops["host.saveDialog"] = (JsonObject a) => Task.FromResult(bridge.SaveDialog(Str(a, "filter"), Str(a, "path")));
		ops["host.folderDialog"] = (JsonObject a) =>
		{
			FolderBrowserDialog folderBrowserDialog = new FolderBrowserDialog
			{
				Description = (Str(a, "title") ?? "Choose a folder"),
				UseDescriptionForTitle = true
			};
			try
			{
				return Task.FromResult((folderBrowserDialog.ShowDialog(owner) == DialogResult.OK) ? ((object)new
				{
					ok = true,
					path = folderBrowserDialog.SelectedPath
				}) : ((object)new
				{
					ok = true,
					cancelled = true
				}));
			}
			finally
			{
				((IDisposable)(object)folderBrowserDialog)?.Dispose();
			}
		};
		ops["host.fivemMods"] = (JsonObject _) =>
		{
			string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FiveM", "FiveM.app", "mods");
			string[] files = (Directory.Exists(text) ? Directory.GetFiles(text, "*.rpf").OrderBy((string f) => f, StringComparer.OrdinalIgnoreCase).ToArray() : Array.Empty<string>());
			return Task.FromResult((object)new
			{
				ok = true,
				folder = text,
				files = files
			});
		};
		ops["host.openFolder"] = (JsonObject a) =>
		{
			string text = Str(a, "path");
			if (text != null && Directory.Exists(text))
			{
				Process.Start("explorer.exe", "\"" + text + "\"");
			}
			return Ok();
		};
		TimecycleOps.Register(this);
		TextureOps.Register(this);
		CloudOps.Register(this);
		ops["pack.findGta"] = (JsonObject a) =>
		{
			string text = Str(a, "folder");
			string path = ((text == null) ? GameDefaults.FindGta() : (GameDefaults.IsGta(text) ? text : null));
			return Task.FromResult((object)new
			{
				ok = true,
				path = path
			});
		};
		ops["pack.new"] = async (JsonObject a) =>
		{
			string folder = Str(a, "folder") ?? throw new ArgumentException("No folder given.");
			string name = Str(a, "name") ?? throw new ArgumentException("No name given.");
			string mode = Str(a, "mode") ?? "cycle";
			bool same = a["sameLook"]?.GetValue<bool>() ?? false;
			string gta = Str(a, "gta") ?? GameDefaults.FindGta() ?? throw new DirectoryNotFoundException("Couldn't find GTA V on this PC. Pick its folder (the one with GTA5.exe in it).");
			NewPack.Result result = await Task.Run(() => NewPack.Create(folder, name, mode, same, gta));
			return new
			{
				ok = true,
				pack = result.Pack,
				citizen = result.Citizen,
				first = result.First,
				files = result.Files
			};
		};
		ops["opt.scan"] = async (JsonObject a) =>
		{
			string folder = Str(a, "folder") ?? Optimise.FiveMData();
			return (folder == null) ? new
			{
				ok = true,
				none = true
			} : (await Task.Run(() => Optimise.Scan(folder)));
		};
		ops["opt.apply"] = async (JsonObject a) =>
		{
			string folder = Str(a, "folder") ?? throw new ArgumentException("No folder given.");
			Optimise.Options o = new Optimise.Options(On("water"), On("grass"), On("occlusion"), On("modifiers"), On("clouds"));
			string gta = Str(a, "gta") ?? GameDefaults.FindGta();
			return await Task.Run(() => Optimise.Apply(folder, gta, o));
			bool On(string k)
			{
				return a[k]?.GetValue<bool>() ?? false;
			}
		};
		ops["opt.waterBack"] = async (JsonObject a) => await Task.Run(() => Optimise.WaterBack(Str(a, "folder") ?? throw new ArgumentException("No folder given.")));
		ops["opt.restore"] = async (JsonObject a) =>
		{
			string folder = Str(a, "folder") ?? throw new ArgumentException("No folder given.");
			return await Task.Run(() => Optimise.Restore(folder));
		};
		ops["d10.list"] = async (JsonObject a) =>
		{
			string folder = Str(a, "folder") ?? D10.DefaultFolder();
			string folder2 = folder;
			return new
			{
				ok = true,
				folder = folder2,
				packs = await Task.Run(() => D10.List(folder))
			};
		};
		ops["d10.new"] = async (JsonObject a) =>
		{
			string folder = Str(a, "folder") ?? throw new ArgumentException("No folder given.");
			string name = Str(a, "name") ?? throw new ArgumentException("No name given.");
			string gta = Str(a, "gta") ?? GameDefaults.FindGta() ?? throw new DirectoryNotFoundException("Couldn't find GTA V on this PC. Pick its folder (the one with GTA5.exe in it).");
			bridge.license.Use("d10", count: false);
			NewPack.Result result = await Task.Run(() => D10.Create(folder, name, gta));
			bridge.license.Use("d10");
			return new
			{
				ok = true,
				pack = result.Pack,
				citizen = result.Citizen,
				first = result.First,
				files = result.Files
			};
		};
		ops["d10.mark"] = (JsonObject a) =>
		{
			D10.Mark(Str(a, "pack") ?? throw new ArgumentException("No pack given."), Str(a, "look") ?? "", Str(a, "seed") ?? "", Str(a, "swatch"));
			return Ok();
		};
		ops["crpf.list"] = async (JsonObject a) =>
		{
			string path = Str(a, "path") ?? throw new ArgumentException("No archive given.");
			List<CloudRpf.Item> source = await Task.Run(() => CloudRpf.List(path));
			return new
			{
				ok = true,
				path = path,
				items = source.Select((CloudRpf.Item i) => new
				{
					entry = i.Entry,
					display = i.Display,
					name = i.Name,
					size = i.Size,
					kind = i.Kind
				})
			};
		};
		ops["crpf.check"] = async (JsonObject a) =>
		{
			string path = Str(a, "path") ?? throw new ArgumentException("No archive given.");
			return await Task.Run(() => CloudCheck.Pictures(path));
		};
		ops["crpf.take"] = async (JsonObject a) =>
		{
			string source = Str(a, "source") ?? throw new ArgumentException("No archive given.");
			string target = Str(a, "target") ?? throw new ArgumentException("No pack archive given.");
			List<string> entries = a["entries"]?.AsArray().Select((JsonNode x) => x.GetValue<string>()).ToList() ?? new List<string>();
			return await Task.Run(() => CloudRpf.Take(source, entries, target));
		};
		ops["cbuild.material"] = async (JsonObject a) => await Task.Run(() => CloudBuild.Material(Str(a, "base") ?? throw new ArgumentException("No cloud archive given.")));
		ops["cbuild.make"] = async (JsonObject a) =>
		{
			string source = Str(a, "base") ?? throw new ArgumentException("No cloud archive to build on.");
			string name = Str(a, "name") ?? throw new ArgumentException("No name given.");
			string text = Str(a, "image") ?? throw new ArgumentException("No picture given.");
			int num = text.IndexOf(',');
			byte[] image = Convert.FromBase64String((num >= 0) ? text.Substring(num + 1) : text);
			int w = a["width"]?.GetValue<int>() ?? 2048;
			int h = a["height"]?.GetValue<int>() ?? 1024;
			double relief = (a["relief"]?.GetValue<double>() ?? 40.0) / 100.0;
			bool dds = a["dds"]?.GetValue<bool>() ?? false;
			string dest = CloudRpf.LibraryDir(bridge.license.UserId);
			bridge.license.Use("image", count: false);
			string text2 = Str(a, "reliefImage");
			object obj;
			if (text2 != null)
			{
				int num2 = text2.IndexOf(',');
				obj = Convert.FromBase64String((num2 >= 0) ? text2.Substring(num2 + 1) : text2);
			}
			else
			{
				obj = null;
			}
			byte[] reliefImage = (byte[])obj;
			bool square = a["square"]?.GetValue<bool>() ?? false;
			bool fine = a["fine"]?.GetValue<bool>() ?? false;
			CloudBuild.Made made = await Task.Run(() => CloudBuild.Build(source, image, name, dest, w, h, relief, dds, reliefImage, square, fine));
			bridge.license.Use("image");
			return new
			{
				ok = true,
				path = made.Archive,
				ytd = made.Ytd,
				picture = made.Picture,
				normal = made.Normal,
				width = made.Width,
				height = made.Height,
				dds = made.DdsFolder,
				square = made.Square,
				copies = made.Copies,
				reach = made.Reach
			};
		};
		ops["cbuild.photoInfo"] = async (JsonObject a) =>
		{
			string path = Str(a, "path") ?? throw new ArgumentException("No archive given.");
			return await Task.Run(() => PhotoLayer.Info(path));
		};
		ops["cbuild.photoBases"] = async (JsonObject _) =>
		{
			string account = bridge.license.UserId;
			return new
			{
				ok = true,
				bases = await Task.Run(() => PhotoLayer.Bases(CloudRpf.LibraryDir(account)))
			};
		};
		ops["cbuild.photoMake"] = async (JsonObject a) =>
		{
			string source = Str(a, "base") ?? throw new ArgumentException("No archive with a picture layer to build on.");
			string name = Str(a, "name") ?? throw new ArgumentException("No name given.");
			string text = Str(a, "image") ?? throw new ArgumentException("No picture given.");
			int num = text.IndexOf(',');
			byte[] image = Convert.FromBase64String((num >= 0) ? text.Substring(num + 1) : text);
			string with = Str(a, "with");
			string dest = CloudRpf.LibraryDir(bridge.license.UserId);
			bridge.license.Use("image", count: false);
			object result = await Task.Run(() => PhotoLayer.Make(source, image, name, dest, string.IsNullOrEmpty(with) ? null : with));
			bridge.license.Use("image");
			return result;
		};
		ops["crpf.export"] = async (JsonObject a) =>
		{
			string source = Str(a, "source") ?? throw new ArgumentException("No archive given.");
			string folder = Str(a, "folder") ?? throw new ArgumentException("No folder given.");
			List<string> entries = a["entries"]?.AsArray().Select((JsonNode x) => x.GetValue<string>()).ToList() ?? new List<string>();
			return await Task.Run(() => CloudRpf.Export(source, entries, folder));
		};
		ops["crpf.replace"] = async (JsonObject a) =>
		{
			string source = Str(a, "source") ?? throw new ArgumentException("No archive given.");
			string pack = Str(a, "pack") ?? throw new ArgumentException("No pack given.");
			List<string> entries = a["entries"]?.AsArray().Select((JsonNode x) => x.GetValue<string>()).ToList() ?? new List<string>();
			string gta = Str(a, "gta") ?? GameDefaults.FindGta();
			return await Task.Run(() => CloudRpf.Replace(source, entries, pack, gta));
		};
		ops["crpf.gameLight"] = async (JsonObject a) =>
		{
			string pack = Str(a, "pack") ?? throw new ArgumentException("No pack given.");
			string gta = Str(a, "gta") ?? GameDefaults.FindGta();
			string hold = Str(a, "hold");
			bool night = a["night"]?.GetValue<bool>() ?? true;
			bool? stars = a["stars"]?.GetValue<bool>();
			return await Task.Run(() => CloudRpf.GameLight(pack, gta, hold, night, stars));
		};
		ops["crpf.variant"] = async (JsonObject a) =>
		{
			string path = Str(a, "path") ?? throw new ArgumentException("No archive given.");
			string kind = Str(a, "kind") ?? throw new ArgumentException("No kind of sky given.");
			double? amount = a["amount"]?.GetValue<double>();
			string with = Str(a, "with");
			string dest = CloudRpf.LibraryDir(bridge.license.UserId);
			return await Task.Run(() => CloudVariants.Make(path, kind, amount, with, dest));
		};
		ops["crpf.starsByDay"] = async (JsonObject a) =>
		{
			string pack = Str(a, "pack") ?? throw new ArgumentException("No pack given.");
			if (a["on"] == null)
			{
				return new
				{
					ok = true,
					on = StarsByDay.IsOn(pack)
				};
			}
			bool on = a["on"].GetValue<bool>();
			return await Task.Run(() => StarsByDay.Set(pack, on));
		};
		ops["crpf.gameClouds"] = async (JsonObject a) =>
		{
			string pack = Str(a, "pack") ?? throw new ArgumentException("No pack given.");
			string gta = Str(a, "gta") ?? GameDefaults.FindGta() ?? throw new DirectoryNotFoundException("Couldn't find GTA V on this PC. Pick its folder (the one with GTA5.exe in it).");
			List<string> models = a["models"]?.AsArray().Select((JsonNode x) => x.GetValue<string>()).ToList();
			return await Task.Run(() => CloudRpf.UseGameClouds(pack, gta, models));
		};
		ops["crpf.library"] = async (JsonObject _) =>
		{
			string account = bridge.license.UserId;
			string folder = CloudRpf.LibraryDir(account);
			return new
			{
				ok = true,
				folder = folder,
				archives = await Task.Run(() => CloudRpf.Library(account))
			};
		};
		ops["crpf.keep"] = async (JsonObject a) =>
		{
			string path = Str(a, "path") ?? throw new ArgumentException("No archive given.");
			string account = bridge.license.UserId;
			return new
			{
				ok = true,
				path = await Task.Run(() => CloudRpf.AddToLibrary(path, account))
			};
		};
		ops["crpf.forget"] = async (JsonObject a) =>
		{
			string path = Str(a, "path") ?? throw new ArgumentException("No archive given.");
			string account = bridge.license.UserId;
			await Task.Run(() =>
			{
				CloudRpf.Forget(path, account);
			});
			return new
			{
				ok = true
			};
		};
		ops["crpf.target"] = (JsonObject a) =>
		{
			string text = (Str(a, "folder") ?? throw new ArgumentException("No folder given.")).TrimEnd(new char[2] { '\\', '/' });
			while (true)
			{
				bool flag = text.Length > 3;
				if (flag)
				{
					bool flag2;
					switch (Path.GetFileName(text).ToLowerInvariant())
					{
					case "data":
					case "common":
					case "citizen":
					case "mods":
						flag2 = true;
						break;
					default:
						flag2 = false;
						break;
					}
					flag = flag2;
				}
				if (!flag)
				{
					break;
				}
				text = Path.GetDirectoryName(text);
			}
			var (target, exists) = CloudRpf.PackArchive(text);
			return Task.FromResult((object)new
			{
				ok = true,
				pack = text,
				target = target,
				exists = exists
			});
		};
		ops["pack.type"] = async (JsonObject a) =>
		{
			string path = Str(a, "path") ?? throw new ArgumentException("No timecycle given.");
			return await Task.Run(() => PackMode.Info(path));
		};
		ops["pack.setType"] = async (JsonObject a) =>
		{
			string path = Str(a, "path") ?? throw new ArgumentException("No timecycle given.");
			string type = Str(a, "type") ?? throw new ArgumentException("No type given.");
			bool sun = a["sun"]?.GetValue<bool>() ?? false;
			bool? still = a["clouds"]?.GetValue<bool>();
			string gta = Str(a, "gta") ?? GameDefaults.FindGta();
			return await Task.Run(() => PackMode.Set(path, type, sun, gta, still));
		};
		ops["pack.makeDayNight"] = async (JsonObject a) =>
		{
			string path = Str(a, "path") ?? throw new ArgumentException("No timecycle given.");
			double strength = a["strength"]?.GetValue<double>() ?? 1.0;
			bool night = a["night"]?.GetValue<bool>() ?? false;
			return await Task.Run(() => DayNight.Make(path, Str(a, "gta"), strength, night));
		};
		ops["tc.purpleSky"] = async (JsonObject a) => await Task.Run(() => PurpleSky.ApplyPack(Str(a, "path") ?? throw new ArgumentException("No timecycle given."),
			new PurpleSky.Options((a["strength"]?.GetValue<double>() ?? 100.0) / 100.0, a["night"]?.GetValue<double>() ?? 1.0, (a["light"]?.GetValue<double>() ?? 65.0) / 100.0, a["noSnow"]?.GetValue<bool>() ?? true, Str(a, "gta"), Str(a, "palette") ?? "purple")));
		ops["tc.paletteFiveM"] = async (JsonObject a) => await Task.Run(() => (object)new { ok = true, result = PurpleSky.PurpleFiveM(Str(a, "gta"), new PurpleSky.Options(Palette: Str(a, "palette") ?? "purple")) });
		ops["tc.noSnow"] = async (JsonObject a) => await Task.Run(() => (object)new { ok = true, snow = PurpleSky.NoSnow(Str(a, "path") ?? throw new ArgumentException("No timecycle given."), Str(a, "gta")) });
		ops["snow.remove"] = async (JsonObject a) => await Task.Run(() => Snow.Remove(Str(a, "path") ?? throw new ArgumentException("No timecycle given.")));
		ops["snow.info"] = (JsonObject a) => Task.FromResult(Snow.Info(Str(a, "path") ?? throw new ArgumentException("No timecycle given.")));
		ops["snow.apply"] = async (JsonObject a) =>
		{
			string path = Str(a, "path") ?? throw new ArgumentException("No timecycle given.");
			string gta = Str(a, "gta") ?? GameDefaults.FindGta() ?? throw new DirectoryNotFoundException("Couldn't find GTA V on this PC. Pick its folder (the one with GTA5.exe in it).");
			double[] rgb = (from x in a["rgb"].AsArray()
				select x.GetValue<double>()).ToArray();
			Snow.Options o = new Snow.Options(rgb, a["opacity"]?.GetValue<double>() ?? 0.7, a["size"]?.GetValue<double>() ?? 1.0, a["amount"]?.GetValue<double>() ?? 0.3, a["density"]?.GetValue<double>() ?? 1.0, a["fall"]?.GetValue<double>() ?? 1.0, a["spin"]?.GetValue<double>() ?? 1.0, a["drift"]?.GetValue<double>() ?? 1.0, a["far"]?.GetValue<double>() ?? 1.0);
			return await Task.Run(() => Snow.Apply(path, gta, o));
		};
		ops["snow.flakesInfo"] = async (JsonObject a) => await Task.Run(() => SnowFlakes.Info(Str(a, "source") ?? throw new ArgumentException("No archive given.")));
		ops["snow.flakes"] = async (JsonObject a) =>
		{
			string source = Str(a, "source") ?? throw new ArgumentException("No snow pack given.");
			string pack = Str(a, "pack") ?? throw new ArgumentException("No pack given.");
			string gta = Str(a, "gta") ?? GameDefaults.FindGta() ?? throw new DirectoryNotFoundException("Couldn't find GTA V on this PC. Pick its folder (the one with GTA5.exe in it).");
			return await Task.Run(() => SnowFlakes.Use(source, pack, gta));
		};
		ops["snow.flakesPicture"] = async (JsonObject a) =>
		{
			List<byte[]> images = ((a["images"] is JsonArray source) ? source.Select((JsonNode x) => Png(x.GetValue<string>())).ToList() : new List<byte[]>(1) { Png(Str(a, "image") ?? throw new ArgumentException("No picture given.")) });
			string pack = Str(a, "pack") ?? throw new ArgumentException("No pack given.");
			string gta = Str(a, "gta") ?? GameDefaults.FindGta() ?? throw new DirectoryNotFoundException("Couldn't find GTA V on this PC. Pick its folder (the one with GTA5.exe in it).");
			bool colourable = a["colourable"]?.GetValue<bool>() ?? true;
			return await Task.Run(() => SnowFlakes.UsePictures(images, pack, gta, colourable));
			static byte[] Png(string data)
			{
				int num = data.IndexOf(',');
				return Convert.FromBase64String((num >= 0) ? data.Substring(num + 1) : data);
			}
		};
		ops["snow.export"] = async (JsonObject a) =>
		{
			string pack = Str(a, "pack") ?? throw new ArgumentException("No pack given.");
			string path = Str(a, "path") ?? throw new ArgumentException("No zip given.");
			return await Task.Run(() => SnowFlakes.Export(pack, path, Str(a, "name") ?? "holy_snow"));
		};
		ops["sky.moon"] = async (JsonObject a) =>
		{
			string text = Str(a, "image") ?? throw new ArgumentException("No picture given.");
			string pack = Str(a, "pack") ?? throw new ArgumentException("No pack given.");
			string gta = Str(a, "gta") ?? GameDefaults.FindGta() ?? throw new DirectoryNotFoundException("Couldn't find GTA V on this PC. Pick its folder (the one with GTA5.exe in it).");
			int num = text.IndexOf(',');
			byte[] png = Convert.FromBase64String((num >= 0) ? text.Substring(num + 1) : text);
			return await Task.Run(() => SkyMoon.UsePicture(png, pack, gta));
		};
		ops["sky.moonGame"] = async (JsonObject a) =>
		{
			string pack = Str(a, "pack") ?? throw new ArgumentException("No pack given.");
			string gta = Str(a, "gta") ?? GameDefaults.FindGta() ?? throw new DirectoryNotFoundException("Couldn't find GTA V on this PC. Pick its folder (the one with GTA5.exe in it).");
			return await Task.Run(() => SkyMoon.Remove(pack, gta));
		};
		ops["sky.moonLook"] = async (JsonObject a) =>
		{
			string pack = Str(a, "pack") ?? throw new ArgumentException("No pack given.");
			return await Task.Run(() => SkyMoon.Look(pack, a["size"]?.GetValue<double>() ?? 1.0, a["bright"]?.GetValue<double>() ?? 1.0, a["own"]?.GetValue<bool>() ?? false, a["hideDay"]?.GetValue<bool>() ?? false));
		};
		ops["snow.flakesRemove"] = async (JsonObject a) => await Task.Run(() => SnowFlakes.Remove(Str(a, "pack") ?? throw new ArgumentException("No pack given.")));
		ops["rain.info"] = (JsonObject a) => Task.FromResult(Rain.Info(Str(a, "path") ?? throw new ArgumentException("No timecycle given.")));
		ops["rain.apply"] = async (JsonObject a) =>
		{
			string path = Str(a, "path") ?? throw new ArgumentException("No timecycle given.");
			string gta = Str(a, "gta") ?? GameDefaults.FindGta() ?? throw new DirectoryNotFoundException("Couldn't find GTA V on this PC. Pick its folder (the one with GTA5.exe in it).");
			double[] rgb = (from x in a["rgb"].AsArray()
				select x.GetValue<double>()).ToArray();
			Rain.Options o = new Rain.Options(rgb, a["opacity"]?.GetValue<double>() ?? 0.4, a["strength"]?.GetValue<double>() ?? 0.7, a["size"]?.GetValue<double>() ?? 1.0);
			bool reset = a["reset"]?.GetValue<bool>() ?? false;
			return await Task.Run(() => Rain.Apply(path, gta, o, reset));
		};
		ops["rain.mode"] = async (JsonObject a) =>
		{
			string path = Str(a, "path") ?? throw new ArgumentException("No timecycle given.");
			string gta = Str(a, "gta") ?? GameDefaults.FindGta() ?? throw new DirectoryNotFoundException("Couldn't find GTA V on this PC. Pick its folder (the one with GTA5.exe in it).");
			string mode = Str(a, "mode") ?? "game";
			double amount = a["amount"]?.GetValue<double>() ?? 0.6;
			return await Task.Run(() => Rain.SetMode(path, gta, mode, amount));
		};
		ops["lightning.info"] = (JsonObject a) => Task.FromResult(Lightning.Info(Str(a, "path") ?? throw new ArgumentException("No timecycle given.")));
		ops["lightning.apply"] = async (JsonObject a) =>
		{
			string path = Str(a, "path") ?? throw new ArgumentException("No timecycle given.");
			string gta = Str(a, "gta") ?? GameDefaults.FindGta() ?? throw new DirectoryNotFoundException("Couldn't find GTA V on this PC. Pick its folder (the one with GTA5.exe in it).");
			Lightning.Options o = new Lightning.Options(a["on"]?.GetValue<bool>() ?? true, a["chance"]?.GetValue<double>() ?? 2200.0, (from x in a["rgb"].AsArray()
				select x.GetValue<double>()).ToArray(), a["bolt"]?.GetValue<double>() ?? 300.0, a["flash"]?.GetValue<double>() ?? 100.0, a["shake"]?.GetValue<double>() ?? 0.1, a["screenFlash"]?.GetValue<bool>() ?? true);
			return await Task.Run(() => Lightning.Apply(path, gta, o));
		};
		ops["cx.lockTime"] = async (JsonObject a) =>
		{
			string path = Str(a, "path") ?? throw new ArgumentException("No timecycle given.");
			double hour = (a["hour"] ?? throw new ArgumentException("No time given.")).GetValue<double>();
			string gta = Str(a, "gta") ?? GameDefaults.FindGta();
			return await Task.Run(() => CloudLock.Lock(path, hour, gta));
		};
		ops["pack.name"] = async (JsonObject a) => await Task.Run(() => PackName.Info(Str(a, "folder") ?? throw new ArgumentException("No folder given.")));
		ops["pack.rename"] = async (JsonObject a) =>
		{
			string folder = Str(a, "folder") ?? throw new ArgumentException("No folder given.");
			string name = Str(a, "name") ?? throw new ArgumentException("No name given.");
			return await Task.Run(() => PackName.Rename(folder, name));
		};
		ops["pack.scan"] = async (JsonObject a) =>
		{
			string folder = Str(a, "folder") ?? throw new ArgumentException("No folder given.");
			List<string> rpfs = a["rpfs"]?.AsArray().Select((JsonNode x) => x.GetValue<string>()).ToList() ?? new List<string>();
			PackExport.Plan plan = await Task.Run(() => PackExport.Scan(folder, rpfs));
			return new
			{
				ok = true,
				citizen = plan.Citizen,
				files = plan.Files.Count,
				bytes = plan.Files.Sum((PackExport.Item f) => f.Size),
				leftOutFiles = plan.LeftOutFiles,
				leftOutBytes = plan.LeftOutBytes,
				junkFiles = plan.JunkFiles,
				junkBytes = plan.JunkBytes,
				biggest = from f in plan.Files.OrderByDescending((PackExport.Item f) => f.Size).Take(6)
					select new
					{
						path = f.ZipPath,
						size = f.Size
					},
				clouds = plan.Clouds.Select(Path.GetFileName)
			};
		};
		ops["pack.export"] = async (JsonObject a) =>
		{
			string folder = Str(a, "folder") ?? throw new ArgumentException("No folder given.");
			string zip = Str(a, "zip") ?? throw new ArgumentException("No zip path given.");
			List<string> rpfs = a["rpfs"]?.AsArray().Select((JsonNode x) => x.GetValue<string>()).ToList() ?? new List<string>();
			long size = await Task.Run(() => PackExport.Export(PackExport.Scan(folder, rpfs), zip));
			return new
			{
				ok = true,
				zip = zip,
				size = size
			};
		};
		ops["host.openFiles"] = (JsonObject a) =>
		{
			OpenFileDialog openFileDialog = new OpenFileDialog
			{
				Filter = Filters.GetValueOrDefault(Str(a, "filter") ?? "", Filters["xml"]),
				Title = (Str(a, "title") ?? "Open"),
				Multiselect = true
			};
			try
			{
				return Task.FromResult((openFileDialog.ShowDialog(owner) == DialogResult.OK) ? ((object)new
				{
					ok = true,
					paths = openFileDialog.FileNames
				}) : ((object)new
				{
					ok = true,
					cancelled = true
				}));
			}
			finally
			{
				((IDisposable)(object)openFileDialog)?.Dispose();
			}
		};
		ops["host.showFile"] = (JsonObject a) =>
		{
			string text = Str(a, "path");
			if (text != null && File.Exists(text))
			{
				Process.Start("explorer.exe", "/select,\"" + text + "\"");
			}
			return Ok();
		};
		ops["meteors.check"] = async (JsonObject a) => await Task.Run(() => Meteors.Check(Str(a, "path") ?? throw new ArgumentException("No RPF given.")));
		ops["meteors.installed"] = async (JsonObject _) => await Task.Run((Func<object>)(() => new
		{
			ok = true,
			path = Meteors.Installed()
		}));
		ops["meteors.make"] = async (JsonObject a) => await Task.Run(() => Meteors.Make(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "dest") ?? throw new ArgumentException("Nowhere to save given."), Picture(Str(a, "image"))));
		ops["meteors.install"] = async (JsonObject a) => await Task.Run(() => Meteors.Install(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "name") ?? "holy_shootingstars", Picture(Str(a, "image"))));
		ops["ufos.make"] = async (JsonObject a) => await Task.Run(() => Ufos.Make(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "dest") ?? throw new ArgumentException("Nowhere to save given."), Picture(Str(a, "image")), Str(a, "main") is string m1 ? Picture(m1) : null));
		ops["ufos.install"] = async (JsonObject a) => await Task.Run(() => Ufos.Install(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "name") ?? "holy_ufos", Picture(Str(a, "image")), Str(a, "main") is string m2 ? Picture(m2) : null));
		ops["ufo3d.make"] = async (JsonObject a) => await Task.Run(() => Ufo3D.Make(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "dest") ?? throw new ArgumentException("Nowhere to save given."), Picture(Str(a, "image")), Picture(Str(a, "blank")), Ufo3D.Read(a)));
		ops["ufo3d.install"] = async (JsonObject a) => await Task.Run(() => Ufo3D.Install(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "name") ?? "holy_ufos", Picture(Str(a, "image")), Picture(Str(a, "blank")), Ufo3D.Read(a)));
		ops["dragon.make"] = async (JsonObject a) => await Task.Run(() => DragonScene.Make(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "dest") ?? throw new ArgumentException("Nowhere to save given."), Picture(Str(a, "image")), Picture(Str(a, "blank")), DragonScene.Read(a)));
		ops["dragon.preview"] = async (JsonObject a) => await Task.Run(() => DragonScene.Preview(DragonScene.Read(a)));
		ops["dragon.install"] = async (JsonObject a) => await Task.Run(() => DragonScene.Install(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "name") ?? "holy_dragon", Picture(Str(a, "image")), Picture(Str(a, "blank")), DragonScene.Read(a)));
		ops["genjutsu.make"] = async (JsonObject a) => await Task.Run(() => GenjutsuScene.Make(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "dest") ?? throw new ArgumentException("Nowhere to save given."), Picture(Str(a, "image")), Picture(Str(a, "blank")), GenjutsuScene.Read(a)));
		ops["genjutsu.preview"] = async (JsonObject a) => await Task.Run(() => GenjutsuScene.Preview(GenjutsuScene.Read(a)));
		ops["genjutsu.install"] = async (JsonObject a) => await Task.Run(() => GenjutsuScene.Install(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "name") ?? "holy_genjutsu", Picture(Str(a, "image")), Picture(Str(a, "blank")), GenjutsuScene.Read(a)));
		ops["fireworks.make"] = async (JsonObject a) => await Task.Run(() => Fireworks.Make(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "dest") ?? throw new ArgumentException("Nowhere to save given."), Picture(Str(a, "image")), Str(a, "spots") ?? "two"));
		ops["fireworks.install"] = async (JsonObject a) => await Task.Run(() => Fireworks.Install(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "name") ?? "holy_fireworks", Picture(Str(a, "image")), Str(a, "spots") ?? "two"));
		ops["blocks.preview"] = async (JsonObject a) => await Task.Run(() => BlockClouds.Preview(BlockClouds.Read(a)));
		ops["blocks.make"] = async (JsonObject a) => await Task.Run(() => BlockClouds.Make(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "dest") ?? throw new ArgumentException("Nowhere to save given."), Picture(Str(a, "image")), BlockClouds.Read(a)));
		ops["blocks.install"] = async (JsonObject a) => await Task.Run(() => BlockClouds.Install(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "name") ?? "holy_blockclouds", Picture(Str(a, "image")), BlockClouds.Read(a)));
		ops["aurora.pictures"] = async (JsonObject a) => await Task.Run(() => Aurora.Pictures(Str(a, "path") ?? throw new ArgumentException("No RPF given.")));
		ops["aurora.make"] = async (JsonObject a) => await Task.Run(() => Aurora.Make(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "dest") ?? throw new ArgumentException("Nowhere to save given."), Look(a)));
		ops["aurora.install"] = async (JsonObject a) => await Task.Run(() => Aurora.Install(Str(a, "src") ?? throw new ArgumentException("No RPF given."), Str(a, "name") ?? "holy_aurora", Look(a)));
		ops["live.state"] = (JsonObject _) => Task.FromResult(bridge.preview.Snapshot());
		ops["live.start"] = (JsonObject _) =>
		{
			bridge.preview.Start();
			return Task.FromResult(bridge.preview.Snapshot());
		};
		ops["live.stop"] = (JsonObject _) =>
		{
			bridge.preview.Stop();
			return Task.FromResult(bridge.preview.Snapshot());
		};
		ops["live.join"] = (JsonObject _) =>
		{
			bridge.preview.Join();
			return Ok();
		};
		ops["live.download"] = (JsonObject a) =>
		{
			bridge.preview.DownloadAsync();
			return Ok();
		};
		ops["live.setKey"] = (JsonObject a) =>
		{
			bridge.preview.SetKey(Str(a, "key") ?? "");
			return Task.FromResult(bridge.preview.Snapshot());
		};
		ops["live.clear"] = (JsonObject _) =>
		{
			bridge.preview.Clear();
			return Ok();
		};
		ops["live.send"] = (JsonObject a) =>
		{
			TimecycleDoc timecycleDoc = TimecycleOps.Open ?? throw new InvalidOperationException("Open a timecycle first.");
			string text = Str(a, "cycle") ?? throw new ArgumentException("No weather given.");
			TimecycleDoc.Region region = timecycleDoc.ReadRegion(text, Str(a, "region") ?? "*");
			int num = Math.Clamp(a["time"]?.GetValue<int>() ?? 0, 0, timecycleDoc.Keyframes - 1);
			Dictionary<string, double> dictionary = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
			foreach (TimecycleDoc.Variable variable in region.Variables)
			{
				if (variable.Values.Length != 0)
				{
					dictionary[variable.Name] = variable.Values[Math.Min(num, variable.Values.Length - 1)];
				}
			}
			double hour = TimeLock.Hours(timecycleDoc.Keyframes)[num];
			string label = Path.GetFileName(timecycleDoc.Path ?? "timecycle") + " " + text;
			PreviewServer previewServer = bridge.preview;
			JsonNode? jsonNode = a["weather"];
			previewServer.Send(dictionary, label, hour, (jsonNode != null && !jsonNode.GetValue<bool>()) ? null : text, a["strength"]?.GetValue<double>() ?? 1.0);
			return Task.FromResult((object)new
			{
				ok = true,
				settings = dictionary.Count,
				hour = hour
			});
		};
		license.Start();
		updater.Start();
		static Aurora.Look Look(JsonObject a)
		{
			JsonObject l = (a["look"] as JsonObject) ?? throw new ArgumentException("No colours given.");
			return new Aurora.Look(l["mode"]?.GetValue<string>() ?? "one", C("a"), C("b"), l["bright"]?.GetValue<double>() ?? 1.0);
			double[] C(string k)
			{
				return ((l[k] as JsonArray) ?? throw new ArgumentException("No colour " + k)).Select((JsonNode x) => x.GetValue<double>()).ToArray();
			}
		}
		static byte[] Picture(string? data)
		{
			string text = data ?? throw new ArgumentException("No picture given.");
			int num = text.IndexOf(',');
			return Convert.FromBase64String((num >= 0) ? text.Substring(num + 1) : text);
		}
	}

	public static Task<object?> Ok()
	{
		return Task.FromResult((object)new
		{
			ok = true
		});
	}

	public static object Fail(string error)
	{
		return new
		{
			ok = false,
			error = error
		};
	}

	public static string? Str(JsonObject a, string key)
	{
		return a[key]?.GetValue<string>();
	}

	public void Register(string op, Func<JsonObject, Task<object?>> handler)
	{
		ops[op] = handler;
	}

	public async void OnMessage(CoreWebView2WebMessageReceivedEventArgs e)
	{
		long id = 0L;
		object res;
		try
		{
			string text = e.TryGetWebMessageAsString();
			if (text == "holy-drop")
			{
				Dropped(e);
				return;
			}
			JsonObject jsonObject = JsonNode.Parse(text).AsObject();
			id = jsonObject["id"].GetValue<long>();
			JsonObject jsonObject2 = jsonObject["req"].AsObject();
			string value = jsonObject2["op"].GetValue<string>();
			if (ops.TryGetValue(value, out Func<JsonObject, Task<object>> value2))
			{
				res = ((value.StartsWith("license.") || value.StartsWith("app.") || !(value != "host.startupPath") || license.IsLicensed) ? (await value2(jsonObject2)) : Fail("Log in with Discord to use the tool."));
			}
			else
			{
				res = Fail("Unknown request: " + value);
			}
		}
		catch (Exception ex)
		{
			res = Fail(ex.Message);
		}
		Send(new { id, res });
	}

	public static void Note(string text)
	{
		try
		{
			string text2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HolyGP", "log.txt");
			Directory.CreateDirectory(Path.GetDirectoryName(text2));
			if (File.Exists(text2) && new FileInfo(text2).Length > 524288)
			{
				File.Delete(text2);
			}
			File.AppendAllText(text2, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}\r\n");
		}
		catch
		{
		}
	}

	private void Dropped(CoreWebView2WebMessageReceivedEventArgs e)
	{
		List<string> list = new List<string>();
		int num = 0;
		try
		{
			foreach (object additionalObject in e.AdditionalObjects)
			{
				num++;
				if (additionalObject is CoreWebView2File coreWebView2File && !string.IsNullOrEmpty(coreWebView2File.Path))
				{
					list.Add(coreWebView2File.Path);
				}
			}
		}
		catch (Exception ex)
		{
			Note("drop: couldn't read the dropped files: " + ex.Message);
		}
		Note($"drop: {num} item(s), {list.Count} path(s): {string.Join(" | ", list)}");
		if (list.Count > 0 && license.IsLicensed)
		{
			Push("drop", new
			{
				paths = list
			});
		}
	}

	public void Push(string name, object payload)
	{
		owner.BeginInvoke(() =>
		{
			Send(new JsonObject
			{
				["event"] = name,
				["data"] = JsonSerializer.SerializeToNode(payload, Json)
			});
		});
	}

	private void Send(object message)
	{
		try
		{
			core.PostWebMessageAsString(JsonSerializer.Serialize(message, Json));
		}
		catch
		{
		}
	}

	private object OpenDialog(string? filter, string? title)
	{
		OpenFileDialog openFileDialog = new OpenFileDialog
		{
			Filter = Filters.GetValueOrDefault(filter ?? "", Filters["xml"]),
			Title = (title ?? "Open")
		};
		try
		{
			return (openFileDialog.ShowDialog(owner) == DialogResult.OK) ? ((object)new
			{
				ok = true,
				path = openFileDialog.FileName
			}) : ((object)new
			{
				ok = true,
				cancelled = true
			});
		}
		finally
		{
			((IDisposable)(object)openFileDialog)?.Dispose();
		}
	}

	private object SaveDialog(string? filter, string? path)
	{
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			Filter = Filters.GetValueOrDefault(filter ?? "", Filters["xml"]),
			FileName = ((path != null) ? Path.GetFileName(path) : ""),
			InitialDirectory = ((path != null) ? Path.GetDirectoryName(path) : null),
			OverwritePrompt = true
		};
		try
		{
			return (saveFileDialog.ShowDialog(owner) == DialogResult.OK) ? ((object)new
			{
				ok = true,
				path = saveFileDialog.FileName
			}) : ((object)new
			{
				ok = true,
				cancelled = true
			});
		}
		finally
		{
			((IDisposable)(object)saveFileDialog)?.Dispose();
		}
	}
}
