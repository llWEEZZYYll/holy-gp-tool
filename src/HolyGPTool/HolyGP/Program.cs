using System;
using System.Linq;
using System.Windows.Forms;

namespace HolyGP;

internal static class Program
{
	[STAThread]
	private static void Main(string[] args)
	{
		ApplicationConfiguration.Initialize();
		if (args.Any(a => a.Equals("--no-snow", StringComparison.OrdinalIgnoreCase)))
		{
			NoSnowNow();
			return;
		}
		if (args.Any(a => a.Equals("--purple", StringComparison.OrdinalIgnoreCase)))
		{
			PurpleNow();
			return;
		}
		Updater.CleanUp();
		Application.Run(new MainForm(args.FirstOrDefault()));
	}

	/// <summary>"Make Purple.bat": turns FiveM's timecycle purple in one go and says what it did.</summary>
	private static void PurpleNow()
	{
		const string title = "Holy GP Tool - Purple sky";
		if (!WaitForFiveM(title)) return;
		try
		{
			var r = HolyGP.Timecycle.PurpleSky.PurpleFiveM(null);
			var lines = new System.Collections.Generic.List<string>();
			if (r.CopiedGame) lines.Add("The game's timecycle was added to FiveM (citizen\\common\\data\\timecycle).");
			if (r.Files.Count > 0) lines.Add($"Made purple: {r.Files.Count} timecycle file(s) in FiveM's citizen folder.");
			foreach (string m in r.InMods) lines.Add("Made purple in mods\\" + m);
			if (r.Note != null) lines.Add(r.Note);
			if (r.Changed == 0 && r.Note == null) lines.Add("Nothing needed changing - it's already purple.");
			lines.Add("");
			lines.Add("Every changed file was backed up first. Start FiveM to see it.");
			MessageBox.Show(string.Join(Environment.NewLine, lines), title, MessageBoxButtons.OK, r.Note != null ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
		}
		catch (Exception ex)
		{
			MessageBox.Show("Couldn't make it purple: " + ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
		}
	}

	private static bool WaitForFiveM(string title)
	{
		while (System.Diagnostics.Process.GetProcesses().Any(p => p.ProcessName.StartsWith("FiveM", StringComparison.OrdinalIgnoreCase)))
		{
			if (MessageBox.Show("FiveM is still open. Close FiveM completely, then press Retry.", title, MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning) != DialogResult.Retry) return false;
		}
		return true;
	}

	/// <summary>"Remove Snow.bat": takes all the snow out of FiveM in one go and says what it did.</summary>
	private static void NoSnowNow()
	{
		const string title = "Holy GP Tool - Remove snow";
		if (!WaitForFiveM(title)) return;
		try
		{
			var r = HolyGP.Timecycle.PurpleSky.NoSnowFiveM(null);
			var lines = new System.Collections.Generic.List<string>();
			if (r.Weathers > 0) lines.Add($"Snow taken out of {r.Weathers} weather(s) (XMAS too).");
			if (r.CopiedGameList) lines.Add("The game's weather list was added to FiveM for it.");
			foreach (string p in r.Pictures) lines.Add("Snowflakes made invisible in mods\\" + p);
			if (r.Added != null) lines.Add("Invisible snowflakes added: " + System.IO.Path.GetFileName(r.Added));
			if (r.Effects.Count > 0) lines.Add("Snow effects made see-through.");
			if (r.Note != null) lines.Add(r.Note);
			if (lines.Count == 0) lines.Add("No snow found to take out.");
			lines.Add("");
			lines.Add("Every changed file was backed up first. Start FiveM to see it.");
			MessageBox.Show(string.Join(Environment.NewLine, lines), title, MessageBoxButtons.OK, r.Note != null ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
		}
		catch (Exception ex)
		{
			MessageBox.Show("Couldn't remove the snow: " + ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
		}
	}
}
