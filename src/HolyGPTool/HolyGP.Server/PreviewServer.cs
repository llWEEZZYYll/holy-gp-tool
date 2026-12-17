using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Text.RegularExpressions.Generated;
using System.Threading.Tasks;

namespace HolyGP.Server;

internal sealed partial class PreviewServer
{
	public const string Resource = "holy_gp_preview";

	private const string VersionsUrl = "https://changelogs-live.fivem.net/api/changelog/versions/win32/server";

	private const string ArtifactHost = "https://runtime.fivem.net/";

	private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("HolyGPTool.serverkey.v1");

	private static readonly byte[] BfxEntropy = Encoding.UTF8.GetBytes("HolyBFXTool.serverkey.v1");

	private readonly Action changed;

	private readonly object gate = new object();

	private readonly List<string> lines = new List<string>();

	private Process? process;

	private string state = "stopped";

	private string message = "";

	private string? player;

	private string? lastResult;

	private string? key;

	private string? downloadState;

	private double downloadProgress;

	private string downloadMessage = "";

	private int port = 30145;

	private DateTime lastPush = DateTime.MinValue;

	private static readonly Assembly Asm = typeof(PreviewServer).Assembly;

	private static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

	public static string Root => Path.Combine(Local, "HolyGP", "server");

	private static string ArtifactDir => Path.Combine(Root, "artifact");

	private static string DataDir => Path.Combine(Root, "data");

	private static string ResourceDir => Path.Combine(DataDir, "resources", "holy_gp_preview");

	private static string KeyFile => Path.Combine(Root, "key.bin");

	private static string BfxRoot => Path.Combine(Local, "HolyBFX", "server");

	public string? ServerExe
	{
		get
		{
			string text = Path.Combine(ArtifactDir, "FXServer.exe");
			if (File.Exists(text))
			{
				return text;
			}
			try
			{
				string text2 = JsonNode.Parse(File.ReadAllText(Path.Combine(BfxRoot, "settings.json")))?["ServerExe"]?.GetValue<string>();
				if (text2 != null && File.Exists(text2))
				{
					return text2;
				}
			}
			catch
			{
			}
			string text3 = Path.Combine(BfxRoot, "artifact", "FXServer.exe");
			if (!File.Exists(text3))
			{
				return null;
			}
			return text3;
		}
	}

	public bool HasKey
	{
		get
		{
			if (!File.Exists(KeyFile))
			{
				return File.Exists(Path.Combine(BfxRoot, "key.bin"));
			}
			return true;
		}
	}

	private bool IsUp
	{
		get
		{
			Process process = this.process;
			if (process != null)
			{
				return !process.HasExited;
			}
			return false;
		}
	}

	public PreviewServer(Action changed)
	{
		this.changed = changed;
	}

	public async Task DownloadAsync()
	{
		lock (gate)
		{
			string text = downloadState;
			if ((text == "downloading" || text == "unpacking") ? true : false)
			{
				return;
			}
			if (process != null)
			{
				throw new InvalidOperationException("Stop the live preview first.");
			}
			downloadState = "downloading";
			downloadProgress = 0.0;
			downloadMessage = "Asking FiveM for the recommended build…";
		}
		Push(now: true);
		string zip = Path.Combine(Root, "server.zip.part");
		try
		{
			Directory.CreateDirectory(Root);
			using HttpClient http = new HttpClient
			{
				Timeout = TimeSpan.FromMinutes(30L)
			};
			http.DefaultRequestHeaders.UserAgent.ParseAdd("HolyGPTool/1.0");
			using JsonDocument doc = JsonDocument.Parse(await http.GetStringAsync("https://changelogs-live.fivem.net/api/changelog/versions/win32/server"));
			string text2 = doc.RootElement.GetProperty("recommended_download").GetString() ?? "";
			string build = doc.RootElement.GetProperty("recommended").ToString();
			if (!text2.StartsWith("https://runtime.fivem.net/", StringComparison.Ordinal) || !text2.EndsWith("/server.zip", StringComparison.Ordinal))
			{
				throw new InvalidDataException("FiveM's reply didn't hold a download link from runtime.fivem.net.");
			}
			downloadMessage = "Downloading FiveM server build " + build;
			using (HttpResponseMessage res = await http.GetAsync(text2, HttpCompletionOption.ResponseHeadersRead))
			{
				res.EnsureSuccessStatusCode();
				long total = res.Content.Headers.ContentLength.GetValueOrDefault();
				long done = 0L;
				await using Stream from = await res.Content.ReadAsStreamAsync();
				await using FileStream to = File.Create(zip);
				byte[] buffer = new byte[65536];
				while (true)
				{
					int num;
					int n = (num = await from.ReadAsync(buffer));
					if (num <= 0)
					{
						break;
					}
					await to.WriteAsync(buffer.AsMemory(0, n));
					done += n;
					if (done > 2147483648u)
					{
						throw new InvalidDataException("The download is far bigger than a server build should be.");
					}
					downloadProgress = ((total > 0) ? ((double)done / (double)total) : 0.0);
					Push(now: false);
				}
			}
			downloadState = "unpacking";
			downloadMessage = "Unpacking build " + build;
			Push(now: true);
			await Task.Run(() =>
			{
				string text3 = ArtifactDir + ".new";
				if (Directory.Exists(text3))
				{
					Directory.Delete(text3, recursive: true);
				}
				ZipFile.ExtractToDirectory(zip, text3);
				if (!File.Exists(Path.Combine(text3, "FXServer.exe")))
				{
					throw new InvalidDataException("The download didn't contain FXServer.exe.");
				}
				if (Directory.Exists(ArtifactDir))
				{
					Directory.Delete(ArtifactDir, recursive: true);
				}
				Directory.Move(text3, ArtifactDir);
			});
			downloadState = null;
			downloadMessage = "";
		}
		catch (Exception ex)
		{
			downloadState = "failed";
			bool flag = ((ex is HttpRequestException || ex is TaskCanceledException) ? true : false);
			downloadMessage = (flag ? "Couldn't reach FiveM's download server. Check your connection and try again." : ex.Message);
		}
		finally
		{
			try
			{
				File.Delete(zip);
			}
			catch
			{
			}
		}
		Push(now: true);
	}

	[GeneratedRegex("^cfxk_[A-Za-z0-9_]{8,120}$")]
	private static partial Regex KeyShape();

	private string? ReadKey()
	{
		(string, byte[])[] array = new (string, byte[])[2]
		{
			(KeyFile, Entropy),
			(Path.Combine(BfxRoot, "key.bin"), BfxEntropy)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (path, optionalEntropy) = array[i];
			try
			{
				if (File.Exists(path))
				{
					return key = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path), optionalEntropy, DataProtectionScope.CurrentUser));
				}
			}
			catch
			{
			}
		}
		return null;
	}

	public void SetKey(string value)
	{
		value = value.Trim().Trim('"');
		if (!KeyShape().IsMatch(value))
		{
			throw new ArgumentException("That doesn't look like a FiveM server key. They start with cfxk_ - copy the whole key from portal.cfx.re.");
		}
		Directory.CreateDirectory(Root);
		File.WriteAllBytes(KeyFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(value), Entropy, DataProtectionScope.CurrentUser));
		key = value;
		Push(now: true);
	}

	private static void WriteKit()
	{
		Directory.CreateDirectory(ResourceDir);
		foreach (string item in from n in Asm.GetManifestResourceNames()
			where n.StartsWith("kit/", StringComparison.Ordinal)
			select n)
		{
			using Stream stream = Asm.GetManifestResourceStream(item);
			using FileStream destination = File.Create(Path.Combine(ResourceDir, item.Substring("kit/".Length)));
			stream.CopyTo(destination);
		}
	}

	private static bool PortFree(int p)
	{
		try
		{
			TcpListener tcpListener = new TcpListener(IPAddress.Loopback, p);
			tcpListener.Start();
			tcpListener.Stop();
			return true;
		}
		catch
		{
			return false;
		}
	}

	public void Start()
	{
		lock (gate)
		{
			if (IsUp)
			{
				return;
			}
			string text = ServerExe ?? throw new InvalidOperationException("Get FiveM's server files first.");
			string text2 = ReadKey() ?? throw new InvalidOperationException("Save your FiveM server key first.");
			port = Enumerable.Range(30145, 20).FirstOrDefault(PortFree);
			if (port == 0)
			{
				throw new InvalidOperationException("No free port between 30145 and 30164 for the live preview.");
			}
			WriteKit();
			string path = Path.Combine(DataDir, "server.cfg");
			InlineArray12<string> buffer = default;
			buffer[0] = "# Written by Holy GP Tool each time live preview starts. The licence key is not in here.";
			buffer[1] = $"endpoint_add_tcp \"127.0.0.1:{port}\"";
			buffer[2] = $"endpoint_add_udp \"127.0.0.1:{port}\"";
			buffer[3] = "sv_hostname \"Holy GP live preview\"";
			buffer[4] = "sets sv_projectName \"Holy GP live preview\"";
			buffer[5] = "sets sv_projectDesc \"Local graphics pack preview\"";
			buffer[6] = "sv_maxclients 2";
			buffer[7] = "sv_lan true";
			buffer[8] = "sv_master1 \"\"";
			buffer[9] = "set onesync on";
			buffer[10] = "ensure holy_gp_preview";
			buffer[11] = "";
			File.WriteAllText(path, string.Join("\r\n", (ReadOnlySpan<string?>)buffer));
			lines.Clear();
			player = null;
			message = "";
			lastResult = null;
			ProcessStartInfo processStartInfo = new ProcessStartInfo(text)
			{
				WorkingDirectory = DataDir,
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardInput = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				StandardOutputEncoding = Encoding.UTF8,
				StandardErrorEncoding = Encoding.UTF8
			};
			string[] array = new string[8]
			{
				"+set",
				"citizen_dir",
				Path.Combine(Path.GetDirectoryName(text), "citizen"),
				"+set",
				"sv_licenseKey",
				text2,
				"+exec",
				"server.cfg"
			};
			foreach (string item in array)
			{
				processStartInfo.ArgumentList.Add(item);
			}
			Process p = new Process
			{
				StartInfo = processStartInfo,
				EnableRaisingEvents = true
			};
			p.OutputDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				if (e.Data != null)
				{
					Line(e.Data);
				}
			};
			p.ErrorDataReceived += (object _, DataReceivedEventArgs e) =>
			{
				if (e.Data != null)
				{
					Line(e.Data);
				}
			};
			p.Exited += (object? _, EventArgs _) =>
			{
				lock (gate)
				{
					if (process != p)
					{
						return;
					}
					process = null;
					if (state != "failed")
					{
						state = "stopped";
						if (message.Length == 0)
						{
							message = "The live preview server stopped.";
						}
					}
					player = null;
				}
				Push(now: true);
			};
			try
			{
				p.Start();
			}
			catch (Exception ex)
			{
				throw new InvalidOperationException("FXServer.exe couldn't be started: " + ex.Message);
			}
			process = p;
			state = "starting";
			message = "Starting…";
			p.BeginOutputReadLine();
			p.BeginErrorReadLine();
		}
		Say($"[Holy] Live preview server starting on 127.0.0.1:{port} (this PC only).");
		Push(now: true);
	}

	public void Stop()
	{
		Process process;
		lock (gate)
		{
			process = this.process;
			this.process = null;
			state = "stopped";
			message = "";
			player = null;
		}
		if (process != null)
		{
			try
			{
				if (!process.HasExited)
				{
					process.Kill(entireProcessTree: true);
				}
			}
			catch
			{
			}
			Say("[Holy] Live preview stopped.");
		}
		Push(now: true);
	}

	public void Join()
	{
		if (!IsUp)
		{
			throw new InvalidOperationException("Start the live preview first.");
		}
		try
		{
			Process.Start(new ProcessStartInfo("explorer.exe", $"\"fivem://connect/127.0.0.1:{port}\"")
			{
				UseShellExecute = false
			});
		}
		catch
		{
			throw new InvalidOperationException($"Couldn't open FiveM. Start it yourself, press F8 and type: connect 127.0.0.1:{port}");
		}
	}

	private void Console(string command)
	{
		try
		{
			process?.StandardInput.WriteLine(command);
			process?.StandardInput.Flush();
		}
		catch
		{
		}
	}

	public void Send(Dictionary<string, double> vars, string label, double hour, string? weather, double strength)
	{
		if (!IsUp)
		{
			throw new InvalidOperationException("Start the live preview first, and join it in FiveM.");
		}
		JsonObject jsonObject = new JsonObject
		{
			["label"] = label,
			["time"] = $"{(int)hour % 24:00}:{(int)Math.Round(hour % 1.0 * 60.0):00}",
			["strength"] = Math.Clamp(strength, 0.0, 1.0),
			["vars"] = new JsonObject(vars.Select((KeyValuePair<string, double> kv) =>
			{
				string text2 = kv.Key;
				InlineArray2<JsonNode> buffer = default;
				buffer[0] = kv.Value;
				buffer[1] = kv.Value;
				return KeyValuePair.Create(text2, (JsonNode)new JsonArray(buffer));
			}))
		};
		WriteKit();
		string text = Path.Combine(ResourceDir, "preview.json");
		File.WriteAllText(text + ".tmp", jsonObject.ToJsonString());
		File.Move(text + ".tmp", text, overwrite: true);
		lock (gate)
		{
			lastResult = null;
		}
		Console("holygp_time " + hour.ToString("0.##", CultureInfo.InvariantCulture));
		if (weather != null && weather.Length > 0)
		{
			if (Regex.IsMatch(weather, "^[A-Z_]{2,32}$"))
			{
				Console("holygp_weather " + weather);
			}
		}
		Console("holygp_preview");
		Say($"[Holy] Sent {label} at {jsonObject["time"]} ({vars.Count} settings).");
	}

	public void Clear()
	{
		if (IsUp)
		{
			lock (gate)
			{
				lastResult = null;
			}
			Console("holygp_clear");
			Say("[Holy] Live preview cleared: the installed pack shows again.");
		}
	}

	[GeneratedRegex("\\x1B\\[[0-9;]*[A-Za-z]")]
	private static partial Regex Ansi();

	private void Line(string raw)
	{
		string text = Ansi().Replace(raw, "").TrimEnd();
		string text2 = key;
		if (text2 != null && text2.Length > 0)
		{
			text = text.Replace(key, "cfxk_…");
		}
		if (text.Length == 0)
		{
			return;
		}
		lock (gate)
		{
			string text3 = text.ToLowerInvariant();
			if (text3.Contains("server license key authentication succeeded") || text3.Contains("authenticated with cfx.re"))
			{
				state = "running";
				message = "Up. Join it in FiveM.";
			}
			else if (text3.Contains("could not authenticate server license key") || text3.Contains("invalid license key") || text3.Contains("license key is invalid"))
			{
				state = "failed";
				message = "FiveM refused the server key. Check it at portal.cfx.re and save it again.";
			}
			else if (text3.Contains("[holygp] joined "))
			{
				player = text.Substring(text3.IndexOf("[holygp] joined ", StringComparison.Ordinal) + 16).Trim();
				state = "running";
				message = player + " is in the preview.";
			}
			else if (text3.Contains("[holygp] left"))
			{
				player = null;
				if (state == "running")
				{
					message = "Up. Nobody is in the preview.";
				}
			}
			else if (text3.Contains("[holygp] preview applied") || text3.Contains("[holygp] preview failed"))
			{
				lastResult = text.Substring(text3.IndexOf("[holygp] preview", StringComparison.Ordinal) + 9).Trim();
			}
		}
		Say(text);
	}

	private void Say(string text, bool now = true)
	{
		lock (gate)
		{
			lines.Add((text.Length > 400) ? (text.Substring(0, 400) + "…") : text);
			if (lines.Count > 300)
			{
				lines.RemoveRange(0, lines.Count - 300);
			}
		}
		Push(now);
	}

	private void Push(bool now)
	{
		if (now || !((DateTime.UtcNow - lastPush).TotalMilliseconds < 200.0))
		{
			lastPush = DateTime.UtcNow;
			changed();
		}
	}

	public object Snapshot()
	{
		lock (gate)
		{
			string serverExe = ServerExe;
			bool fromBfx = serverExe?.StartsWith(BfxRoot, StringComparison.OrdinalIgnoreCase) ?? false;
			bool hasKey = HasKey;
			string text;
			if (IsUp)
			{
				text = state;
			}
			else
			{
				text = ((state == "failed") ? "failed" : "stopped");
			}
			return new
			{
				ok = true,
				serverExe = serverExe,
				fromBfx = fromBfx,
				hasKey = hasKey,
				state = text,
				message = message,
				player = player,
				port = port,
				lastResult = lastResult,
				address = $"127.0.0.1:{port}",
				download = downloadState,
				downloadProgress = downloadProgress,
				downloadMessage = downloadMessage,
				lines = lines.TakeLast(120).ToArray()
			};
		}
	}
}
