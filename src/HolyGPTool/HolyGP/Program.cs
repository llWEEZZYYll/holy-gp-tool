using System;
using System.Linq;
using System.Windows.Forms;

namespace HolyGP;

internal static class Program
{
	[STAThread]
	private static void Main(string[] args)
	{
		Updater.CleanUp();
		ApplicationConfiguration.Initialize();
		Application.Run(new MainForm(args.FirstOrDefault()));
	}
}
