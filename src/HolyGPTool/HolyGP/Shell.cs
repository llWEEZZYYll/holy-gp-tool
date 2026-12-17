using System;
using System.Diagnostics;

namespace HolyGP;

internal static class Shell
{
	public static void OpenUrl(string url)
	{
		if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
		{
			return;
		}
		try
		{
			Process.Start(new ProcessStartInfo(url)
			{
				UseShellExecute = true
			});
		}
		catch
		{
		}
	}
}
