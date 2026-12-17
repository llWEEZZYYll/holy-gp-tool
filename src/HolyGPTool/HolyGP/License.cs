using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace HolyGP;

internal sealed class License
{
	public enum State
	{
		LoggedOut,
		Waiting,
		Checking,
		Licensed,
		NotInServer,
		NoRole,
		Expired,
		Error
	}

	public sealed record User(string Id, string Username, string? Avatar);

	public sealed record Holding(Keys.TierInfo Tier, DateTime? ExpiresUtc, string Source, bool Server = false);

	private sealed record Session(string Token, DateTime ExpiresUtc, DateTime VerifiedUtc, string? UserId = null, string? Tier = null, DateTime? KeyExpiresUtc = null, bool OnServer = false)
	{
		private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("HolyGPTool.session.v1");

		public void Save()
		{
			Directory.CreateDirectory(StoreDir);
			byte[] userData = JsonSerializer.SerializeToUtf8Bytes(this);
			File.WriteAllBytes(SessionFile, ProtectedData.Protect(userData, Entropy, DataProtectionScope.CurrentUser));
		}

		public static Session? Load()
		{
			try
			{
				if (!File.Exists(SessionFile))
				{
					return null;
				}
				return JsonSerializer.Deserialize<Session>(ProtectedData.Unprotect(File.ReadAllBytes(SessionFile), Entropy, DataProtectionScope.CurrentUser));
			}
			catch
			{
				return null;
			}
		}

		public static void Delete()
		{
			try
			{
				File.Delete(SessionFile);
			}
			catch
			{
			}
		}
	}

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(15L)
	};

	private static readonly TimeSpan OfflineGrace = TimeSpan.FromDays(3);

	private static readonly TimeSpan Recheck = TimeSpan.FromMinutes(30L);

	private readonly Action changed;

	private readonly object gate = new object();

	private State state;

	private User? user;

	private string message = "";

	private bool offline;

	private Session? session;

	private HttpListener? listener;

	private string? pendingState;

	private Timer? timer;

	private Holding? held;

	private int serverD10;

	private int serverImage;

	private static TimeSpan clockOff = TimeSpan.Zero;

	private const string CallbackPage = "<!doctype html><meta charset=\"utf-8\"><title>Holy GP Tool</title>\n<body style=\"background:#0c090c;color:#f3e6ee;font:16px Segoe UI,sans-serif;display:grid;place-items:center;height:100vh;margin:0\">\n<div id=\"m\">Logging you in&hellip;</div>\n<script>\n  const p = new URLSearchParams(location.hash.slice(1));\n  const q = new URLSearchParams(location.search);\n  const body = new URLSearchParams({\n    access_token: p.get(\"access_token\") || \"\", expires_in: p.get(\"expires_in\") || \"\",\n    state: p.get(\"state\") || q.get(\"state\") || \"\", error: q.get(\"error\") || p.get(\"error\") || \"\"\n  });\n  fetch(\"/token\", { method: \"POST\", body }).then(r => r.text()).then(t => {\n    document.getElementById(\"m\").textContent = t;\n    history.replaceState(null, \"\", \"/callback\");\n  });\n</script>";

	private static string StoreDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HolyGP");

	private static string SessionFile => Path.Combine(StoreDir, "session.bin");

	public bool IsLicensed
	{
		get
		{
			bool flag;
			lock (gate)
			{
				if (state != State.Licensed)
				{
					return false;
				}
				DateTime? dateTime = held?.ExpiresUtc;
				int num;
				if (dateTime.HasValue)
				{
					DateTime valueOrDefault = dateTime.GetValueOrDefault();
					num = ((valueOrDefault <= Now) ? 1 : 0);
				}
				else
				{
					num = 0;
				}
				flag = (byte)num != 0;
			}
			if (flag)
			{
				RefreshAsync();
				return false;
			}
			return true;
		}
	}

	public static DateTime Now => DateTime.UtcNow + clockOff;

	public string? UserId
	{
		get
		{
			lock (gate)
			{
				return user?.Id;
			}
		}
	}

	public License(Action changed)
	{
		this.changed = changed;
	}

	public void Use(string feature, bool count = true)
	{
		Holding holding;
		string text;
		lock (gate)
		{
			holding = held;
			text = user?.Id;
		}
		if (holding == null || text == null)
		{
			throw new InvalidOperationException("Log in with Discord to use the tool.");
		}
		if (holding.Server)
		{
			string text2 = UseOnServer(feature, count);
			if (text2 == null)
			{
				throw new InvalidOperationException("Couldn't reach the key server to count today's use. Connect to the internet and try again.");
			}
			if (text2.Length != 0)
			{
				throw new InvalidOperationException(text2);
			}
			if (count)
			{
				changed();
			}
		}
		else
		{
			if (holding.Tier.Daily >= 0)
			{
				throw new InvalidOperationException(holding.Tier.Name + " has daily limits, which only a key can carry. Enter a key.");
			}
			if (count)
			{
				changed();
			}
		}
	}

	private string? UseOnServer(string feature, bool count)
	{
		string key = LicenceServer.Tidy(Keys.LoadSaved());
		if (!LicenceServer.IsServerKey(key))
		{
			return null;
		}
		LicenceServer.Reply result;
		try
		{
			result = Task.Run(() => LicenceServer.Use(key, feature, count)).GetAwaiter().GetResult();
		}
		catch (Exception ex) when ((ex is HttpRequestException || ex is TaskCanceledException) ? true : false)
		{
			return null;
		}
		int? num = result.Body["used"]?.GetValue<int>();
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			lock (gate)
			{
				if (feature == "d10")
				{
					serverD10 = valueOrDefault;
				}
				else
				{
					serverImage = valueOrDefault;
				}
			}
		}
		if (result.Allowed)
		{
			return "";
		}
		if (result.Code == "DAILY_LIMIT")
		{
			Holding holding;
			lock (gate)
			{
				holding = held;
			}
			string value = ((feature == "d10") ? "D10 packs" : "picture packs (Sky from a photo and the Cloud builder)");
			return $"You've used today's {holding?.Tier.Daily} {value} on {holding?.Tier.Name}. They come back at midnight UTC" + (((object)holding != null && holding.Tier.Tier == Keys.Tier.God) ? "." : " — a higher tier gives more a day.");
		}
		RefreshAsync();
		return result.Reason;
	}

	private static string Explain(LicenceServer.Reply r)
	{
		return r.Code switch
		{
			"LICENSE_EXPIRED" => "Your key has run out. Enter a new key to carry on.", 
			"HWID_MISMATCH" => "That key is already in use on another PC. Ask for it to be moved (a HWID reset) if you've changed PC.", 
			"DISCORD_MISMATCH" => "That key belongs to a different Discord account. Log in with the account it was issued to.", 
			"DISCORD_AUTH" => "Your Discord login ran out. Log in with Discord again.", 
			"NOT_FOUND" => "That key wasn't found. Check it was copied whole.", 
			_ => r.Reason, 
		};
	}

	private async Task<string?> EnterServerKey(string text)
	{
		string key = LicenceServer.Tidy(text);
		if (!LicenceServer.IsServerKey(key))
		{
			return "That isn't a key — keys look like XXXX-XXXX-XXXX-XXXX-XXXX.";
		}
		string text2 = session?.Token;
		if (text2 == null)
		{
			return "Log in with Discord first — a key belongs to one Discord account.";
		}
		try
		{
			LicenceServer.Reply reply = await LicenceServer.Verify(key, text2);
			if (!reply.Allowed)
			{
				return Explain(reply);
			}
		}
		catch (Exception ex) when ((ex is HttpRequestException || ex is TaskCanceledException) ? true : false)
		{
			return "Couldn't reach the key server. Check your connection and try again.";
		}
		Keys.Save(key);
		await RefreshAsync();
		return null;
	}

	private async Task<(Holding? Holding, string? Refused)> FromServer(string discordToken)
	{
		string key = LicenceServer.Tidy(Keys.LoadSaved());
		if (!LicenceServer.On || !LicenceServer.IsServerKey(key))
		{
			return (Holding: null, Refused: null);
		}
		LicenceServer.Reply reply = await LicenceServer.Verify(key, discordToken);
		if (!reply.Allowed)
		{
			return (Holding: null, Refused: (reply.Code == "HWID_MISMATCH") ? "Your key is locked to a different PC. Ask for it to be moved (a HWID reset), then enter it again." : Explain(reply));
		}
		JsonObject jsonObject = reply.Body["license"] as JsonObject;
		DateTime? dateTime = jsonObject?["serverTime"]?.GetValue<DateTime>();
		if (dateTime.HasValue)
		{
			clockOff = dateTime.GetValueOrDefault().ToUniversalTime() - DateTime.UtcNow;
		}
		JsonObject jsonObject2 = jsonObject?["usage"] as JsonObject;
		lock (gate)
		{
			serverD10 = (jsonObject2?["d10"]?.GetValue<int>()).GetValueOrDefault();
			serverImage = (jsonObject2?["image"]?.GetValue<int>()).GetValueOrDefault();
		}
		DateTime? expiresUtc = jsonObject?["expiresAt"]?.GetValue<DateTime?>()?.ToUniversalTime();
		return (Holding: new Holding(LicenceServer.TierFor(jsonObject?["tier"]?.GetValue<string>()), expiresUtc, "key", Server: true), Refused: null);
	}

	public async Task<string?> EnterKey(string text)
	{
		string text2;
		lock (gate)
		{
			text2 = user?.Id;
		}
		if (text2 == null)
		{
			return "Log in with Discord first — a key belongs to one Discord account.";
		}
		return await EnterServerKey(text);
	}

	public object Snapshot()
	{
		lock (gate)
		{
			return new
			{
				state = state switch
				{
					State.LoggedOut => "loggedOut", 
					State.Waiting => "waiting", 
					State.Checking => "checking", 
					State.Licensed => "licensed", 
					State.NotInServer => "notInServer", 
					State.NoRole => "noRole", 
					State.Expired => "expired", 
					_ => "error", 
				},
				user = ((user == null) ? null : new
				{
					id = user.Id,
					username = user.Username,
					avatar = user.Avatar
				}),
				keys = true,
				tier = ((held == null) ? null : new
				{
					id = held.Tier.Id,
					name = held.Tier.Name,
					source = held.Source,
					expires = held.ExpiresUtc?.ToString("o"),
					daily = held.Tier.Daily,
					used = ((user == null) ? null : new
					{
						d10 = serverD10,
						image = serverImage
					})
				}),
				message = message,
				offline = offline,
				canBuy = ("".Length > 0)
			};
		}
	}

	private void Set(State s, string msg = "", bool isOffline = false)
	{
		lock (gate)
		{
			state = s;
			message = msg;
			offline = isOffline;
		}
		changed();
	}

	public void Start()
	{
		session = Session.Load();
		if (session == null)
		{
			Set(State.LoggedOut);
			return;
		}
		RefreshAsync();
		timer = new Timer((object? _) =>
		{
			_ = RefreshAsync();
		}, null, Recheck, Recheck);
	}

	public void BeginLogin()
	{
		CancelLogin();
		pendingState = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
		try
		{
			listener = new HttpListener();
			listener.Prefixes.Add($"http://127.0.0.1:{53682}/");
			listener.Start();
		}
		catch (Exception ex)
		{
			Set(State.Error, $"Couldn't listen on port {53682} for the Discord reply: {ex.Message}");
			return;
		}
		ListenAsync(listener, pendingState);
		string stringToEscape = (("".Length > 0) ? "identify guilds.members.read" : "identify");
		Shell.OpenUrl("https://discord.com/oauth2/authorize?client_id=1553712568110153858&response_type=token&redirect_uri=" + Uri.EscapeDataString(AppConfig.RedirectUri) + "&scope=" + Uri.EscapeDataString(stringToEscape) + "&state=" + pendingState + "&prompt=none");
		Set(State.Waiting, "Finish logging in in your browser.");
		HttpListener mine = listener;
		Task.Delay(TimeSpan.FromMinutes(5L)).ContinueWith((Task _) =>
		{
			if (listener == mine && state == State.Waiting)
			{
				CancelLogin();
				Set(State.LoggedOut, "Login timed out. Try again.");
			}
		});
	}

	public void CancelLogin()
	{
		HttpListener httpListener = listener;
		listener = null;
		try
		{
			httpListener?.Stop();
			httpListener?.Close();
		}
		catch
		{
		}
		if (state == State.Waiting)
		{
			Set((!(session == null)) ? state : State.LoggedOut);
		}
	}

	private async Task ListenAsync(HttpListener l, string expectedState)
	{
		while (l.IsListening)
		{
			HttpListenerContext ctx;
			try
			{
				ctx = await l.GetContextAsync();
			}
			catch
			{
				break;
			}
			string text = ctx.Request.Url?.AbsolutePath ?? "";
			if (text == "/callback" && ctx.Request.HttpMethod == "GET")
			{
				await Reply(ctx, 200, "text/html", "<!doctype html><meta charset=\"utf-8\"><title>Holy GP Tool</title>\n<body style=\"background:#0c090c;color:#f3e6ee;font:16px Segoe UI,sans-serif;display:grid;place-items:center;height:100vh;margin:0\">\n<div id=\"m\">Logging you in&hellip;</div>\n<script>\n  const p = new URLSearchParams(location.hash.slice(1));\n  const q = new URLSearchParams(location.search);\n  const body = new URLSearchParams({\n    access_token: p.get(\"access_token\") || \"\", expires_in: p.get(\"expires_in\") || \"\",\n    state: p.get(\"state\") || q.get(\"state\") || \"\", error: q.get(\"error\") || p.get(\"error\") || \"\"\n  });\n  fetch(\"/token\", { method: \"POST\", body }).then(r => r.text()).then(t => {\n    document.getElementById(\"m\").textContent = t;\n    history.replaceState(null, \"\", \"/callback\");\n  });\n</script>");
				continue;
			}
			if (!(text == "/token") || !(ctx.Request.HttpMethod == "POST"))
			{
				await Reply(ctx, 404, "text/plain", "Not found");
				continue;
			}
			using StreamReader reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
			NameValueCollection nameValueCollection = HttpUtility.ParseQueryString(await reader.ReadToEndAsync());
			if (!(nameValueCollection["state"] != expectedState))
			{
				string text2 = nameValueCollection["access_token"] ?? "";
				if (text2.Length == 0)
				{
					await Reply(ctx, 200, "text/plain", "Login was cancelled. You can close this tab.");
					CancelLogin();
					Set(State.LoggedOut, "Login was cancelled.");
					break;
				}
				int.TryParse(nameValueCollection["expires_in"], out var result);
				session = new Session(text2, DateTime.UtcNow.AddSeconds((result > 0) ? result : 604800), DateTime.MinValue);
				await Reply(ctx, 200, "text/plain", "You're logged in. You can close this tab and go back to Holy GP Tool.");
				CancelLogin();
				await RefreshAsync();
				if (timer == null)
				{
					timer = new Timer((object? _) =>
					{
						_ = RefreshAsync();
					}, null, Recheck, Recheck);
				}
				break;
			}
			await Reply(ctx, 400, "text/plain", "This login link is out of date. Go back to Holy GP Tool and click Log in again.");
		}
	}

	private static async Task Reply(HttpListenerContext ctx, int status, string type, string body)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(body);
		ctx.Response.StatusCode = status;
		ctx.Response.ContentType = type + "; charset=utf-8";
		ctx.Response.ContentLength64 = bytes.Length;
		await ctx.Response.OutputStream.WriteAsync(bytes);
		ctx.Response.Close();
	}

	public async Task RefreshAsync()
	{
		Session s = session;
		if (s == null)
		{
			Set(State.LoggedOut);
			return;
		}
		if (s.ExpiresUtc <= DateTime.UtcNow)
		{
			Logout("Your Discord login expired. Log in again.");
			return;
		}
		if (state != State.Licensed)
		{
			Set(State.Checking, "Checking your licence…");
		}
		try
		{
			(HttpStatusCode, JsonObject) tuple = await Get("users/@me", s.Token);
			if (tuple.Item1 == HttpStatusCode.Unauthorized)
			{
				Logout("Discord signed you out. Log in again.");
				return;
			}
			if (tuple.Item2 == null)
			{
				int item = (int)tuple.Item1;
				throw new HttpRequestException("Discord said " + item);
			}
			JsonObject item2 = tuple.Item2;
			string id = item2["id"].GetValue<string>();
			string text = item2["avatar"]?.GetValue<string>();
			lock (gate)
			{
				user = new User(id, item2["global_name"]?.GetValue<string>() ?? item2["username"].GetValue<string>(), (text != null) ? $"https://cdn.discordapp.com/avatars/{id}/{text}.png?size=64" : null);
			}
			Holding holding = null;
			string ranOut = null;
			if (LicenceServer.On)
			{
				(holding, ranOut) = await FromServer(s.Token);
			}
			Keys.TierInfo roleTier = Keys.Find("");
			if (holding == null || (roleTier != null && (int)roleTier.Tier > (int)holding.Tier.Tier))
			{
				bool hasRole = false;
				if ("".Length > 0 && roleTier != null)
				{
					(HttpStatusCode, JsonObject) tuple3 = await Get("users/@me/guilds//member", s.Token);
					if (tuple3.Item1 != HttpStatusCode.NotFound && tuple3.Item1 != HttpStatusCode.Forbidden)
					{
						if (tuple3.Item2 == null)
						{
							int item = (int)tuple3.Item1;
							throw new HttpRequestException("Discord said " + item);
						}
						IEnumerable<string> source = tuple3.Item2["roles"]?.AsArray().Select((JsonNode r) => r.GetValue<string>()) ?? Array.Empty<string>();
						hasRole = "".Length == 0 || source.Contains("");
					}
				}
				else if ("".Length == 0 && roleTier != null)
				{
					hasRole = true;
				}
				if (!hasRole && holding == null)
				{
					lock (gate)
					{
						held = null;
					}
					session = s with
					{
						UserId = id,
						Tier = null
					};
					session.Save();
					Set(State.NoRole, ranOut ?? "This Discord account doesn't have a key yet. Enter the key you were given.");
					return;
				}
				if (hasRole)
				{
					holding = new Holding(roleTier, null, "role");
				}
			}
			lock (gate)
			{
				held = holding;
			}
			session = s with
			{
				VerifiedUtc = DateTime.UtcNow,
				UserId = id,
				Tier = ((holding.Source == "role" || holding.Server) ? holding.Tier.Id : null),
				KeyExpiresUtc = (holding.Server ? holding.ExpiresUtc : ((DateTime?)null)),
				OnServer = holding.Server
			};
			session.Save();
			Set(State.Licensed);
		}
		catch (Exception ex) when ((ex is HttpRequestException || ex is TaskCanceledException) ? true : false)
		{
			Holding holding2 = null;
			if (s.Tier != null)
			{
				Keys.TierInfo tierInfo = Keys.Find(s.Tier);
				if ((object)tierInfo != null && s.VerifiedUtc != DateTime.MinValue && DateTime.UtcNow - s.VerifiedUtc < OfflineGrace)
				{
					DateTime? keyExpiresUtc = s.KeyExpiresUtc;
					if (keyExpiresUtc.HasValue)
					{
						DateTime valueOrDefault = keyExpiresUtc.GetValueOrDefault();
						if (valueOrDefault <= DateTime.UtcNow)
						{
							goto IL_0751;
						}
					}
					holding2 = (s.OnServer ? new Holding(tierInfo, s.KeyExpiresUtc, "key", Server: true) : new Holding(tierInfo, null, "role"));
				}
			}
			goto IL_0751;
			IL_0751:
			if (holding2 != null)
			{
				lock (gate)
				{
					held = holding2;
					if ((object)user == null)
					{
						user = ((s.UserId != null) ? new User(s.UserId, "Offline", null) : null);
					}
				}
				Set(State.Licensed, "Offline — using your last licence check.", isOffline: true);
			}
			else
			{
				Set(State.Expired, "Couldn't reach Discord or the key server to check your licence. Connect to the internet and try again.");
			}
		}
	}

	private static async Task<(HttpStatusCode status, JsonObject? body)> Get(string path, string token)
	{
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, "https://discord.com/api/v10/" + path);
		req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
		req.Headers.UserAgent.ParseAdd("HolyGPTool/1.0");
		using HttpResponseMessage res = await Http.SendAsync(req);
		DateTimeOffset? date = res.Headers.Date;
		if (date.HasValue)
		{
			clockOff = date.GetValueOrDefault().UtcDateTime - DateTime.UtcNow;
		}
		if (!res.IsSuccessStatusCode)
		{
			return (status: res.StatusCode, body: null);
		}
		HttpStatusCode statusCode = res.StatusCode;
		return (status: statusCode, body: JsonNode.Parse(await res.Content.ReadAsStringAsync())?.AsObject());
	}

	public void Logout(string msg = "")
	{
		session = null;
		Session.Delete();
		lock (gate)
		{
			user = null;
			held = null;
		}
		Set(State.LoggedOut, msg);
	}
}
