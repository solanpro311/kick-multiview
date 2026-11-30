// Kick Multiview - single-file Windows app.
// Runs a tiny local web server (http://localhost:8765/) with the multiview page built in,
// proxies only the Kick master playlist (Kick allows it only for its own sites),
// opens the page in Chrome/Edge as an app window and sits in the tray.
// Build: csc /target:winexe /out:KickMultiview.exe /win32icon:icon.ico
//        /resource:..\index.html,index.html /r:System.Web.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll Program.cs
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web;
using System.Windows.Forms;

[assembly: AssemblyTitle("Kick Multiview")]
[assembly: AssemblyProduct("Kick Multiview")]
[assembly: AssemblyDescription("Several Kick streams with chat on one screen")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

static class App
{
    static readonly int Port = PortFromEnv();
    static int PortFromEnv() { int p; return int.TryParse(Environment.GetEnvironmentVariable("KICK_MULTIVIEW_PORT"), out p) ? p : 8765; }
    static readonly string Url = "http://localhost:" + Port + "/";
    const string UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36";
    static byte[] page;
    static HttpListener listener;

    [STAThread]
    static void Main()
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        ServicePointManager.DefaultConnectionLimit = 32;

        bool createdNew;
        using (var mutex = new Mutex(true, "KickMultiview_single_instance", out createdNew))
        {
            if (!createdNew) { OpenBrowser(); return; }   // already running -> just open a window

            page = LoadPage();
            listener = new HttpListener();
            listener.Prefixes.Add(Url);
            try { listener.Start(); }
            catch (Exception e)
            {
                MessageBox.Show("Не удалось запустить на порту " + Port + ".\nВозможно, его занимает другая программа.\n\n" + e.Message,
                                "Kick Multiview", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            listener.BeginGetContext(OnRequest, null);

            Application.EnableVisualStyles();
            var tray = new NotifyIcon();
            tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            tray.Text = "Kick Multiview";
            var menu = new ContextMenuStrip();
            menu.Items.Add("Открыть мультивью", null, delegate { OpenBrowser(); });
            menu.Items.Add("Сбросить вид по умолчанию", null, delegate { OpenBrowser("?reset"); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Выход", null, delegate { tray.Visible = false; Application.Exit(); });
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { OpenBrowser(); };
            tray.Visible = true;
            tray.ShowBalloonTip(4000, "Kick Multiview запущен",
                "Значок в трее справа внизу: двойной клик открывает окно, правый клик → Выход.", ToolTipIcon.Info);

            OpenBrowser();
            Application.Run();
            try { listener.Stop(); } catch { }
        }
    }

    static byte[] LoadPage()
    {
        // index.html next to the exe wins (easy to customise), otherwise the built-in copy
        string local = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "index.html");
        if (File.Exists(local)) return File.ReadAllBytes(local);
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("index.html"))
        using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
    }

    static void OpenBrowser() { OpenBrowser(""); }
    static void OpenBrowser(string suffix)
    {
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] cands = {
            Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(pf86, @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(local, @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"),
            Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe"),
        };
        foreach (var exe in cands)
        {
            if (File.Exists(exe))
            {
                try { Process.Start(exe, "--app=" + Url + suffix + " --start-maximized"); return; } catch { }
            }
        }
        try { Process.Start(Url + suffix); } catch { }
    }

    static void OnRequest(IAsyncResult ar)
    {
        HttpListenerContext ctx;
        try { ctx = listener.EndGetContext(ar); } catch { return; }
        try { listener.BeginGetContext(OnRequest, null); } catch { }
        try { Handle(ctx); }
        catch (Exception e) { try { Send(ctx, 502, Encoding.UTF8.GetBytes(e.Message), "text/plain"); } catch { } }
    }

    static void Handle(HttpListenerContext ctx)
    {
        string path = ctx.Request.Url.AbsolutePath;
        var q = HttpUtility.ParseQueryString(ctx.Request.Url.Query);
        if (path == "/" || path == "/index.html") { Send(ctx, 200, page, "text/html; charset=utf-8"); return; }
        if (path == "/ping") { Send(ctx, 200, Encoding.UTF8.GetBytes("ok"), "text/plain"); return; }
        if (path == "/master")
        {
            Uri u;
            string target = q["u"] ?? "";
            if (!Uri.TryCreate(target, UriKind.Absolute, out u) || u.Scheme != "https" || !u.Host.EndsWith(".live-video.net"))
            { Send(ctx, 400, Encoding.UTF8.GetBytes("bad url"), "text/plain"); return; }
            Send(ctx, 200, Fetch(target, "*/*"), "application/vnd.apple.mpegurl"); return;
        }
        if (path == "/channel")
        {
            string slug = Regex.Replace(q["s"] ?? "", "[^A-Za-z0-9_-]", "");
            Send(ctx, 200, Fetch("https://kick.com/api/v2/channels/" + slug, "application/json"), "application/json"); return;
        }
        Send(ctx, 404, Encoding.UTF8.GetBytes("not found"), "text/plain");
    }

    static byte[] Fetch(string url, string accept)
    {
        using (var wc = new WebClient())
        {
            wc.Headers[HttpRequestHeader.UserAgent] = UA;
            wc.Headers[HttpRequestHeader.Accept] = accept;
            return wc.DownloadData(url);
        }
    }

    static void Send(HttpListenerContext ctx, int code, byte[] body, string type)
    {
        var r = ctx.Response;
        r.StatusCode = code;
        r.ContentType = type;
        r.Headers["Access-Control-Allow-Origin"] = "*";
        r.Headers["Cache-Control"] = "no-store";
        r.ContentLength64 = body.Length;
        r.OutputStream.Write(body, 0, body.Length);
        r.OutputStream.Close();
    }
}
