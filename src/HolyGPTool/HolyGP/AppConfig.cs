namespace HolyGP;

internal static class AppConfig
{
	public const string ProductName = "Holy GP Tool";

	public const string DiscordClientId = "1553712568110153858";

	public const int LoginPort = 53682;

	public const string GuildId = "";

	public const string LicenseRoleId = "";

	public const bool KeysEnabled = true;

	public const string RoleTier = "";

	public const string LicenceServerAddress = "https://server-production-00f9.up.railway.app";

	public const string Product = "gp";

	public const string LicenceServerUrl = "https://server-production-00f9.up.railway.app";

	public const string BuyUrl = "";

	public const string UpdateFeedUrl = "https://github.com/llWEEZZYYll/holy-gp-tool/releases/latest/download/update.json";

	public const string UpdatePublicKey = "-----BEGIN PUBLIC KEY-----\nMFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEe0BMJPhVW5/ZMIiYvBhi2I1cOTX6\nkqBQHFHco2uWPkyfgDuDrE/A4R9XeDITzZviJJ3cEJ9DXvfVDWzls1tL0g==\n-----END PUBLIC KEY-----";

	public static string RedirectUri => $"http://127.0.0.1:{53682}/callback";
}
