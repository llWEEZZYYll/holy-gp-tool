using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace HolyGP;

internal sealed class Updater
{
	public sealed record Info(Version Version, string Url, long Size, string Sha256, string Notes, bool Required);

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromMinutes(10L)
	};

	private readonly Action changed;

	private readonly object gate = new object();

	private Info? available;

	private string state = "idle";

	private string message = "";

	private double progress;

	private DateTime lastCheck;

	private System.Threading.Timer? timer;

	public static Version Current
	{
		get
		{
			Version version = typeof(Updater).Assembly.GetName().Version ?? new Version(1, 0, 0);
			return new Version(version.Major, version.Minor, Math.Max(0, version.Build));
		}
	}

	private static string Exe => Environment.ProcessPath ?? Application.ExecutablePath;

	public bool Enabled
	{
		get
		{
			if ("https://github.com/llWEEZZYYll/holy-gp-tool/releases/latest/download/update.json".Length > 0)
			{
				return "-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEe0BMJPhVW5/ZMIiYvBhi2I1cOTX6\nkqBQHFHco2uWPkyfgDuDrE/A4R9XeDITzZviJJ3cEJ9DXvfVDWzls1tL0g==\n-----END PUBLIC KEY-----".Contains("BEGIN PUBLIC KEY");
			}
			return false;
		}
	}

	public Updater(Action changed)
	{
		this.changed = changed;
	}

	public object Snapshot()
	{
		lock (gate)
		{
			return new
			{
				ok = true,
				state = (Enabled ? state : "off"),
				current = Current.ToString(3),
				version = available?.Version.ToString(3),
				notes = available?.Notes,
				required = (available?.Required ?? false),
				size = (available?.Size ?? 0),
				progress = progress,
				message = message
			};
		}
	}

	private void Set(string s, string msg = "", double p = 0.0)
	{
		lock (gate)
		{
			state = s;
			message = msg;
			progress = p;
		}
		changed();
	}

	public static void CleanUp()
	{
		string[] leftovers = new string[2]
		{
			Exe + ".old",
			Exe + ".new"
		};
		if (!leftovers.Any(File.Exists))
		{
			return;
		}
		Task.Run(async () =>
		{
			for (int attempt = 0; attempt < 30; attempt++)
			{
				if (!leftovers.Any(File.Exists))
				{
					break;
				}
				string[] array = leftovers;
				foreach (string path in array)
				{
					try
					{
						if (File.Exists(path))
						{
							File.Delete(path);
						}
					}
					catch
					{
					}
				}
				await Task.Delay(1000);
			}
		});
	}

	public void Start()
	{
		if (!Enabled)
		{
			return;
		}
		CheckAsync();
		timer = new System.Threading.Timer((object? _) =>
		{
			if (DateTime.UtcNow - lastCheck > TimeSpan.FromHours(3))
			{
				_ = CheckAsync();
			}
		}, null, TimeSpan.FromMinutes(30L), TimeSpan.FromMinutes(30L));
	}

	public async Task CheckAsync()
	{
		bool flag = !Enabled;
		if (!flag)
		{
			string text = state;
			bool flag2 = ((text == "downloading" || text == "ready") ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return;
		}
		lastCheck = DateTime.UtcNow;
		Set("checking");
		try
		{
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, "https://github.com/llWEEZZYYll/holy-gp-tool/releases/latest/download/update.json");
			req.Headers.UserAgent.ParseAdd("HolyGPTool/" + Current.ToString(3));
			req.Headers.CacheControl = new CacheControlHeaderValue
			{
				NoCache = true
			};
			using HttpResponseMessage res = await Http.SendAsync(req);
			if (res.StatusCode == HttpStatusCode.NotFound)
			{
				Set("idle", "No updates published yet.");
				return;
			}
			res.EnsureSuccessStatusCode();
			JsonObject jsonObject = JsonNode.Parse((await res.Content.ReadAsStringAsync()).TrimStart('\ufeff')).AsObject();
			Version version = Version.Parse(jsonObject["version"].GetValue<string>());
			Info info = new Info(new Version(version.Major, version.Minor, Math.Max(0, version.Build)), jsonObject["file"].GetValue<string>(), jsonObject["size"].GetValue<long>(), jsonObject["sha256"].GetValue<string>().ToLowerInvariant(), jsonObject["notes"]?.GetValue<string>() ?? "", jsonObject["required"]?.GetValue<bool>() ?? false);
			if (!Verify(info, jsonObject["signature"]?.GetValue<string>() ?? ""))
			{
				Set("error", "An update was published but its signature doesn't match — it was ignored.");
				return;
			}
			if (info.Version <= Current)
			{
				lock (gate)
				{
					available = null;
				}
				Set("idle", "You're on the latest version.");
				return;
			}
			lock (gate)
			{
				available = info;
			}
			Set("available");
		}
		catch (Exception ex)
		{
			Set("idle", "Couldn't check for updates: " + ex.Message);
		}
	}

	public static string Payload(string version, string sha256, long size, bool required)
	{
		return $"{version}|{sha256.ToLowerInvariant()}|{size}|{(required ? "required" : "optional")}";
	}

	private static bool Verify(Info i, string signature)
	{
		try
		{
			using ECDsa eCDsa = ECDsa.Create();
			eCDsa.ImportFromPem("-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEe0BMJPhVW5/ZMIiYvBhi2I1cOTX6\nkqBQHFHco2uWPkyfgDuDrE/A4R9XeDITzZviJJ3cEJ9DXvfVDWzls1tL0g==\n-----END PUBLIC KEY-----");
			byte[] bytes = Encoding.UTF8.GetBytes(Payload(i.Version.ToString(3), i.Sha256, i.Size, i.Required));
			return eCDsa.VerifyData(bytes, Convert.FromBase64String(signature), HashAlgorithmName.SHA256);
		}
		catch
		{
			return false;
		}
	}

	public async Task DownloadAndInstallAsync(Form owner)
	{
		Info i;
		lock (gate)
		{
			i = available;
		}
		bool flag = i == null;
		if (!flag)
		{
			string text = state;
			bool flag2 = ((text == "downloading" || text == "ready") ? true : false);
			flag = flag2;
		}
		if (flag)
		{
			return;
		}
		string target = Exe + ".new";
		try
		{
			Set("downloading");
			using (HttpResponseMessage res = await Http.GetAsync(i.Url, HttpCompletionOption.ResponseHeadersRead))
			{
				res.EnsureSuccessStatusCode();
				await using Stream src = await res.Content.ReadAsStreamAsync();
				await using FileStream dst = File.Create(target);
				byte[] buf = new byte[65536];
				long done = 0L;
				DateTime lastReport = DateTime.MinValue;
				while (true)
				{
					int num;
					int n = (num = await src.ReadAsync(buf));
					if (num <= 0)
					{
						break;
					}
					await dst.WriteAsync(buf.AsMemory(0, n));
					done += n;
					if (DateTime.UtcNow - lastReport > TimeSpan.FromMilliseconds(250L))
					{
						lastReport = DateTime.UtcNow;
						Set("downloading", "", (i.Size > 0) ? Math.Min(1.0, (double)done / (double)i.Size) : 0.0);
					}
				}
			}
			FileInfo info = new FileInfo(target);
			string hash;
			await using (FileStream dst = File.OpenRead(target))
			{
				hash = Convert.ToHexString(await SHA256.HashDataAsync(dst)).ToLowerInvariant();
			}
			if (info.Length != i.Size || hash != i.Sha256)
			{
				File.Delete(target);
				Set("error", "The downloaded update didn't match what was published, so it wasn't installed. Try again later.");
				return;
			}
			string text2 = Exe + ".old";
			if (File.Exists(text2))
			{
				File.Delete(text2);
			}
			File.Move(Exe, text2);
			try
			{
				File.Move(target, Exe);
			}
			catch
			{
				File.Move(text2, Exe);
				throw;
			}
			Set("ready", "Restarting…", 1.0);
			Process.Start(new ProcessStartInfo(Exe)
			{
				UseShellExecute = true
			});
			owner.BeginInvoke(() =>
			{
				Application.Exit();
			});
		}
		catch (UnauthorizedAccessException)
		{
			try
			{
				File.Delete(target);
			}
			catch
			{
			}
			Set("error", "Windows didn't allow replacing the exe in this folder. Move Holy GP Tool to your Desktop or Documents and try again.");
		}
		catch (Exception ex2)
		{
			try
			{
				File.Delete(target);
			}
			catch
			{
			}
			Set("error", "Update failed: " + ex2.Message);
		}
	}
}
