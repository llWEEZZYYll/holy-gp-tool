using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace HolyGP;

internal static class LicenceServer
{
	public sealed record Reply(bool Allowed, string Code, string Reason, JsonObject Body);

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(15L)
	};

	private static readonly Regex KeyShape = new Regex("^[0-9A-F]{4}(-[0-9A-F]{4}){4}$", RegexOptions.Compiled);

	private static string? hwid;

	public static bool On => "https://server-production-00f9.up.railway.app".Length > 0;

	private static string Version
	{
		get
		{
			Version version = typeof(LicenceServer).Assembly.GetName().Version;
			if ((object)version == null)
			{
				return "0.0.0";
			}
			return $"{version.Major}.{version.Minor}.{version.Build}";
		}
	}

	public static string Tidy(string? key)
	{
		return (key ?? "").Trim().ToUpperInvariant();
	}

	public static bool IsServerKey(string? key)
	{
		return KeyShape.IsMatch(Tidy(key));
	}

	private static async Task<Reply> Post(string path, JsonObject body)
	{
		body["product"] = "gp";
		body["appVersion"] = Version;
		using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, "https://server-production-00f9.up.railway.app".TrimEnd('/') + path)
		{
			Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
		};
		req.Headers.UserAgent.ParseAdd("HolyGPTool/" + Version);
		using HttpResponseMessage res = await Http.SendAsync(req);
		JsonObject json = null;
		try
		{
			json = JsonNode.Parse(await res.Content.ReadAsStringAsync())?.AsObject();
		}
		catch
		{
		}
		if (json == null || res.StatusCode >= HttpStatusCode.InternalServerError)
		{
			throw new HttpRequestException("The key server said " + (int)res.StatusCode);
		}
		if (res.IsSuccessStatusCode && (json["ok"]?.GetValue<bool>() ?? false))
		{
			return new Reply(Allowed: true, "", "", json);
		}
		return new Reply(Allowed: false, json["code"]?.GetValue<string>() ?? "ERROR", json["error"]?.GetValue<string>() ?? "The key server refused that.", json);
	}

	public static Task<Reply> Verify(string key, string discordToken)
	{
		return Post("/api/license/verify", new JsonObject
		{
			["key"] = key,
			["hwid"] = Hwid(),
			["discordAccessToken"] = discordToken
		});
	}

	public static Task<Reply> Use(string key, string feature, bool count)
	{
		return Post("/api/license/use", new JsonObject
		{
			["key"] = key,
			["hwid"] = Hwid(),
			["feature"] = feature,
			["count"] = count
		});
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool GetVolumeInformation(string root, StringBuilder? name, int nameSize, out uint serial, out uint maxLen, out uint flags, StringBuilder? fs, int fsSize);

	public static string Hwid()
	{
		if (hwid != null)
		{
			return hwid;
		}
		List<string> list = new List<string>();
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("SOFTWARE\\Microsoft\\Cryptography");
			list.Add((registryKey2?.GetValue("MachineGuid") as string) ?? "");
			using RegistryKey registryKey3 = registryKey.OpenSubKey("HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0");
			list.Add((registryKey3?.GetValue("ProcessorNameString") as string) ?? "");
		}
		catch
		{
		}
		try
		{
			if (GetVolumeInformation(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\", null, 0, out var serial, out var _, out var _, null, 0))
			{
				list.Add(serial.ToString("x8"));
			}
		}
		catch
		{
		}
		if (list.All((string p) => p.Length == 0))
		{
			list.Add(Environment.MachineName);
		}
		return hwid = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("HolyGP|" + string.Join("|", list)))).ToLowerInvariant();
	}

	public static Keys.TierInfo TierFor(string? serverTier)
	{
		return serverTier switch
		{
			"angel" => Keys.Info(Keys.Tier.Angel), 
			"angel_plus" => Keys.Info(Keys.Tier.AngelPlus), 
			"seraph" => Keys.Info(Keys.Tier.Seraph), 
			"god" => Keys.Info(Keys.Tier.God), 
			_ => Keys.Info(Keys.Tier.Holy), 
		};
	}
}
