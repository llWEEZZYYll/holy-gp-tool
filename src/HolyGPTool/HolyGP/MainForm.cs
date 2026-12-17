using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace HolyGP;

internal sealed class MainForm : Form
{
	private const string Origin = "https://holy.app/";

	private readonly WebView2 web = new WebView2
	{
		Dock = DockStyle.Fill,
		DefaultBackgroundColor = Color.FromArgb(12, 9, 12)
	};

	private readonly string? startupPath;

	private Bridge? bridge;

	private static readonly Assembly Asm = typeof(MainForm).Assembly;

	public MainForm(string? startupPath)
	{
		this.startupPath = startupPath;
		Text = "Holy GP Tool";
		BackColor = Color.FromArgb(12, 9, 12);
		MinimumSize = new Size(1000, 640);
		Size = new Size(1440, 900);
		StartPosition = FormStartPosition.CenterScreen;
		try
		{
			Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
		}
		catch
		{
		}
		Controls.Add(web);
		Load += async (object? _, EventArgs _) =>
		{
			await StartAsync();
		};
	}

	private async Task StartAsync()
	{
		string userDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HolyGP", "WebView2");
		CoreWebView2Environment env;
		try
		{
			env = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
			await web.EnsureCoreWebView2Async(env);
		}
		catch (Exception ex)
		{
			MessageBox.Show(this, "Holy GP Tool needs the Microsoft Edge WebView2 Runtime.\n\nInstall it from https://go.microsoft.com/fwlink/p/?LinkId=2124703 and start the tool again.\n\n" + ex.Message, "Holy GP Tool", MessageBoxButtons.OK, MessageBoxIcon.Hand);
			Close();
			return;
		}
		CoreWebView2 coreWebView = web.CoreWebView2;
		coreWebView.Settings.AreDevToolsEnabled = false;
		coreWebView.Settings.AreDefaultContextMenusEnabled = false;
		coreWebView.Settings.IsStatusBarEnabled = false;
		coreWebView.Settings.AreBrowserAcceleratorKeysEnabled = false;
		coreWebView.AddWebResourceRequestedFilter("https://holy.app/*", CoreWebView2WebResourceContext.All);
		coreWebView.WebResourceRequested += (object? _, CoreWebView2WebResourceRequestedEventArgs e) =>
		{
			ServeEmbedded(env, e);
		};
		coreWebView.NewWindowRequested += (object? _, CoreWebView2NewWindowRequestedEventArgs e) =>
		{
			e.Handled = true;
			Shell.OpenUrl(e.Uri);
		};
		coreWebView.NavigationStarting += (object? _, CoreWebView2NavigationStartingEventArgs e) =>
		{
			if (!e.Uri.StartsWith("https://holy.app/", StringComparison.OrdinalIgnoreCase))
			{
				e.Cancel = true;
				Shell.OpenUrl(e.Uri);
			}
		};
		bridge = new Bridge(this, coreWebView, startupPath);
		coreWebView.WebMessageReceived += (object? _, CoreWebView2WebMessageReceivedEventArgs e) =>
		{
			bridge.OnMessage(e);
		};
		coreWebView.Navigate("https://holy.app/index.html");
	}

	private static void ServeEmbedded(CoreWebView2Environment env, CoreWebView2WebResourceRequestedEventArgs e)
	{
		string text = new Uri(e.Request.Uri).AbsolutePath.TrimStart('/');
		if (text.Length == 0)
		{
			text = "index.html";
		}
		Stream manifestResourceStream = Asm.GetManifestResourceStream("www/" + text.Replace('\\', '/'));
		if (manifestResourceStream == null)
		{
			e.Response = env.CreateWebResourceResponse(null, 404, "Not Found", "");
			return;
		}
		e.Response = env.CreateWebResourceResponse(manifestResourceStream, 200, "OK", "Content-Type: " + Path.GetExtension(text).ToLowerInvariant() switch
		{
			".html" => "text/html; charset=utf-8", 
			".css" => "text/css; charset=utf-8", 
			".js" => "text/javascript; charset=utf-8", 
			".png" => "image/png", 
			".svg" => "image/svg+xml", 
			".webp" => "image/webp", 
			".json" => "application/json", 
			_ => "application/octet-stream", 
		} + "\r\nCache-Control: no-store");
	}
}
