// Tend3r: installer, launcher and self-updater for the Tend3r app suite (Windows, per user, no admin).
//
//   Tend3r-Setup.exe            -> setup window (install / reinstall / uninstall)
//   Tend3r.exe --open <id>      -> open an app at once, then sync with the feed in the background
//   Tend3r.exe --url tend3r://open/<id>  -> the same, from a link in one of the apps (tend3r:// is registered for this user)
//   Tend3r.exe --sync           -> silent sync (runs at Windows sign-in)
//   Tend3r.exe /quiet           -> silent install       Tend3r.exe /uninstall [/quiet] -> remove
//   Tend3r.exe --selftest       -> exit 0 if this build starts and can read its resources
//   Tend3r Suite 2.0: one setup file and one release for everyone. The old pilot channel is retired:
//   every PC reads apps.json (PCs installed from the old pilot file move over by themselves).
//
// The feed is apps.json (see README). Shortcuts, icons and this program itself follow it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

static class Tend3r
{
    public const string Name = "Tend3r";
    public const string Version = "2.5.0";
    public const string DefaultFeed = "https://raw.githubusercontent.com/OWNER/tend3r/main/apps.json";
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Tend3r";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ProtoKey = @"Software\Classes\tend3r";   // tend3r:// links, this user only

    // ---------- paths ----------
    static string Local { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
    public static string Dir { get { return Path.Combine(Local, "Programs", Name); } }
    static string IconDir { get { return Path.Combine(Dir, "icons"); } }
    public static string Exe { get { return Path.Combine(Dir, "Tend3r.exe"); } }
    static string PrevExe { get { return Path.Combine(Dir, "Tend3r.prev.exe"); } }
    static string CacheFile { get { return Path.Combine(Dir, "apps.json"); } }
    static string StateFile { get { return Path.Combine(Dir, "state.txt"); } }
    static string Manifest { get { return Path.Combine(Dir, "installed-files.txt"); } }
    static string LogFile { get { return Path.Combine(Dir, "tend3r.log"); } }
    static string StartDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), Name); } }
    static string DesktopDir { get { return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } }
    static string ClaudeExe { get { return Path.Combine(Local, "AnthropicClaude", "claude.exe"); } }
    static string ClaudeDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude"); } }
    static string ClaudeApps { get { return Path.Combine(ClaudeDir, "artifact-apps-installed-win32.json"); } }

    public static bool IsInstalled() { using (var k = Registry.CurrentUser.OpenSubKey(UninstallKey)) return k != null && File.Exists(Exe); }

    [DllImport("shell32.dll")] static extern void SHChangeNotify(int e, int f, IntPtr a, IntPtr b);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    static void RefreshShell() { try { SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); } catch { } }

    public static void Log(string msg)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            if (File.Exists(LogFile) && new FileInfo(LogFile).Length > 200000) File.Delete(LogFile);
            File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + "\r\n");
        }
        catch { }
    }

    // ---------- state (key=value lines) ----------
    static Dictionary<string, string> LoadState()
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try { foreach (var l in File.ReadAllLines(StateFile)) { int i = l.IndexOf('='); if (i > 0) d[l.Substring(0, i)] = l.Substring(i + 1); } } catch { }
        return d;
    }
    static void SaveState(Dictionary<string, string> d) { File.WriteAllLines(StateFile, d.Select(kv => kv.Key + "=" + kv.Value)); }
    static string Get(Dictionary<string, string> d, string k, string def) { string v; return d.TryGetValue(k, out v) && v != "" ? v : def; }

    // ---------- channel ----------
    // Pilot PCs read apps.pilot.json next to apps.json, so a release can be tried before everyone gets it.
    public static bool IsPilot(Dictionary<string, string> st) { return false; } // one release for everyone since Suite 2.0
    public static bool IsPilot() { return IsPilot(LoadState()); }
    static string PilotUrl(string feed)
    {
        int i = feed.LastIndexOf("apps.json", StringComparison.OrdinalIgnoreCase);
        return i >= 0 && i == feed.Length - 9 ? feed.Substring(0, i) + "apps.pilot.json" : feed;
    }
    public static bool SetupIsPilot(string[] args)
    {
        return false; // retired: every setup file installs the same release
    }
    static void SetChannel(string channel)
    {
        Directory.CreateDirectory(Dir);
        var st = LoadState(); st["channel"] = channel; st.Remove("checked"); SaveState(st);
        Log("channel set to " + channel);
    }

    // ---------- feed ----------
    public class App { public string Id, Name, Url, Uuid, Icon, IconSha; }
    public class Feed
    {
        public int Version; public string WhatsNew = "", LauncherVersion = "", LauncherUrl = "", LauncherSha = "";
        public List<App> Apps = new List<App>();
    }

    static string S(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : ""; }

    public static Feed ParseFeed(string json)
    {
        var root = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
        var f = new Feed { Version = Convert.ToInt32(root["version"]), WhatsNew = S(root, "whatsNew") };
        object l;
        if (root.TryGetValue("launcher", out l) && l is Dictionary<string, object>)
        {
            var ld = (Dictionary<string, object>)l;
            f.LauncherVersion = S(ld, "version"); f.LauncherUrl = S(ld, "url"); f.LauncherSha = S(ld, "sha256").ToLowerInvariant();
        }
        foreach (var o in (object[])root["apps"])
        {
            var a = (Dictionary<string, object>)o;
            var app = new App { Id = S(a, "id"), Name = S(a, "name"), Url = S(a, "url"), Uuid = S(a, "uuid"), Icon = S(a, "icon"), IconSha = S(a, "iconSha256").ToLowerInvariant() };
            if (app.Id == "" || app.Name == "" || !app.Url.StartsWith("https://claude.ai/", StringComparison.OrdinalIgnoreCase)) continue;
            if (app.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
            f.Apps.Add(app);
        }
        if (f.Apps.Count == 0) throw new Exception("feed lists no apps");
        return f;
    }

    static string Res(string name)
    {
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
    }
    static byte[] ResBytes(string name)
    {
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        { if (s == null) return null; var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }
    }

    public static Feed CachedFeed()
    {
        try { if (File.Exists(CacheFile)) return ParseFeed(File.ReadAllText(CacheFile)); } catch { }
        return ParseFeed(Res("apps.json"));
    }

    class Web : WebClient
    {
        protected override WebRequest GetWebRequest(Uri u)
        {
            var r = base.GetWebRequest(u); r.Timeout = 15000;
            var h = r as HttpWebRequest; if (h != null) { h.ReadWriteTimeout = 15000; h.UserAgent = "Tend3r/" + Version; }
            return r;
        }
    }
    // raw.githubusercontent.com is blocked or flaky on some networks; GitHub's API serves the same file.
    static readonly System.Text.RegularExpressions.Regex RawGh =
        new System.Text.RegularExpressions.Regex(@"^https://raw\.githubusercontent\.com/([^/]+)/([^/]+)/([^/]+)/(.+)$");

    static byte[] Download(string url)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        try
        {
            using (var w = new Web()) return w.DownloadData(url + (url.StartsWith("http") ? (url.Contains("?") ? "&" : "?") + "t=" + DateTime.UtcNow.Ticks : ""));
        }
        catch (Exception first)
        {
            var m = RawGh.Match(url);
            if (!m.Success) throw;
            string api = "https://api.github.com/repos/" + m.Groups[1].Value + "/" + m.Groups[2].Value + "/contents/" + m.Groups[4].Value + "?ref=" + m.Groups[3].Value;
            try
            {
                using (var w = new Web())
                {
                    w.Headers[HttpRequestHeader.Accept] = "application/vnd.github.raw";
                    return w.DownloadData(api);
                }
            }
            catch (Exception second) { throw new Exception(first.Message + " / API: " + second.Message); }
        }
    }
    static string Resolve(string feedUrl, string rel)
    {
        if (rel.StartsWith("http://") || rel.StartsWith("https://") || rel.StartsWith("file:")) return rel;
        return new Uri(new Uri(feedUrl), rel).ToString();
    }
    static string Sha(byte[] b) { using (var h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(b)).Replace("-", "").ToLowerInvariant(); }

    // ---------- Claude desktop ----------
    static Dictionary<string, string> ClaudeInstalls()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (!File.Exists(ClaudeExe) || !File.Exists(ClaudeApps)) return map;
            var root = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(ClaudeApps)) as Dictionary<string, object>;
            object apps; if (root == null || !root.TryGetValue("apps", out apps) || !(apps is object[])) return map;
            foreach (var o in (object[])apps)
            {
                var a = o as Dictionary<string, object>;
                string uuid = S(a, "artifactUuid"), id = S(a, "installId");
                if (uuid != "" && id != "") map[uuid] = id;
            }
        }
        catch { }
        return map;
    }

    public static void Open(string id)
    {
        var feed = CachedFeed();
        var app = feed.Apps.FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (app == null)
        {
            MessageBox.Show("This app is no longer part of Tend3r. Its shortcut will be removed.", Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        string inst;
        bool dry = Environment.GetEnvironmentVariable("TEND3R_DRYRUN") == "1";
        if (ClaudeInstalls().TryGetValue(app.Uuid, out inst))
        {
            if (dry) { Log("would open " + app.Id + " in Claude desktop (" + inst + ")"); return; }
            Process.Start(new ProcessStartInfo(ClaudeExe, "--artifact-app=" + inst) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(ClaudeExe) });
        }
        else if (dry) Log("would open " + app.Id + " in the browser: " + app.Url);
        else
            Process.Start(new ProcessStartInfo(app.Url) { UseShellExecute = true });
    }

    // ---------- guided install into Claude desktop ----------
    // Claude desktop installs an artifact as a desktop app only from its own Install button, so Tend3r cannot do it
    // silently (and never edits Claude's app list). It can open the app inside Claude desktop, so the person makes one click.
    public static List<App> MissingInClaude()
    {
        var list = new List<App>();
        try
        {
            if (!File.Exists(ClaudeExe)) return list;
            var have = ClaudeInstalls();
            foreach (var a in CachedFeed().Apps) if (!have.ContainsKey(a.Uuid)) list.Add(a);
        }
        catch { }
        return list;
    }
    public static string ClaudeLink(App a)
    {
        // https://claude.ai/artifact/<id> becomes claude://claude.ai/artifact/<id>; only that fixed shape is ever used.
        string u = a.Url ?? "";
        const string p = "https://claude.ai/artifact/";
        if (!u.StartsWith(p, StringComparison.Ordinal)) return "";
        string id = u.Substring(p.Length);
        if (id.Length == 0 || id.Length > 40 || id.Any(c => !char.IsLetterOrDigit(c))) return "";
        return "claude://claude.ai/artifact/" + id;
    }
    // Opens the next app that is not yet in Claude desktop. Returns its name, or "" when none is left.
    public static string OpenNextForInstall()
    {
        RepairClaudeIcons();   // an app installed since the last press gets its own icon now
        var missing = MissingInClaude();
        if (missing.Count == 0) return "";
        var app = missing[0];
        string link = ClaudeLink(app);
        if (link == "") { Process.Start(new ProcessStartInfo(app.Url) { UseShellExecute = true }); return app.Name; }
        if (Environment.GetEnvironmentVariable("TEND3R_DRYRUN") == "1") { Log("would open " + link + " in Claude desktop to install " + app.Id); return app.Name; }
        Log("opening " + app.Id + " in Claude desktop so it can be installed");
        Process.Start(new ProcessStartInfo(ClaudeExe, "\"" + link + "\"") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(ClaudeExe) });
        return app.Name;
    }
    public static string MissingNames() { return string.Join(", ", MissingInClaude().Select(a => a.Name)); }

    // ---------- tend3r:// links ----------
    // A page link tend3r://open/fish3r opens the installed Fish3r. Only an app id is ever taken from the link.
    public static string UrlAppId(string url)
    {
        if (string.IsNullOrEmpty(url)) return "";
        string u = url.Trim().Trim('"');
        if (!u.StartsWith("tend3r:", StringComparison.OrdinalIgnoreCase)) return "";
        u = u.Substring(7).TrimStart('/');
        int cut = u.IndexOfAny(new[] { '?', '#' }); if (cut >= 0) u = u.Substring(0, cut);
        var parts = u.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
        string id = parts.Length >= 2 && parts[0].Equals("open", StringComparison.OrdinalIgnoreCase) ? parts[1] : parts.Length == 1 ? parts[0] : "";
        id = id.ToLowerInvariant();
        if (id.Length == 0 || id.Length > 40 || id.Any(c => !((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-'))) return "";
        return id;
    }
    static void RegisterLinks()
    {
        try
        {
            using (var k = Registry.CurrentUser.CreateSubKey(ProtoKey)) { k.SetValue("", "URL:Tend3r"); k.SetValue("URL Protocol", ""); }
            using (var k = Registry.CurrentUser.CreateSubKey(ProtoKey + @"\DefaultIcon")) k.SetValue("", "\"" + Exe + "\",0");
            using (var k = Registry.CurrentUser.CreateSubKey(ProtoKey + @"\shell\open\command")) k.SetValue("", "\"" + Exe + "\" --url \"%1\"");
        }
        catch (Exception ex) { Log("could not register tend3r:// links: " + ex.Message); }
    }

    // ---------- shortcuts ----------
    static dynamic Shell() { return Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); }

    static string IconPath(App a)
    {
        string sha = a.IconSha.Length >= 8 ? a.IconSha.Substring(0, 8) : "x";
        return Path.Combine(IconDir, a.Id + "-" + sha + ".ico");
    }

    static void SaveLnk(string lnk, App a)
    {
        var sc = Shell().CreateShortcut(lnk);
        sc.TargetPath = Exe; sc.Arguments = "--open " + a.Id; sc.WorkingDirectory = Dir;
        sc.IconLocation = IconPath(a) + ",0"; sc.Description = a.Name + " (Tend3r)";
        sc.Save();
    }

    // Claude desktop sometimes keeps a generic picture for an installed app instead of the app's own icon.
    // For the Tend3r apps only, put Tend3r's icon in that one file (after saving the original to Tend3r's own folder).
    static string IconBackupDir { get { return Path.Combine(Dir, "claude-icon-backup"); } }
    static void FixClaudeIcons(Feed feed, Dictionary<string, string> claude)
    {
        try
        {
            string iconsDir = Path.Combine(ClaudeDir, "artifact-apps", "icons");
            if (!Directory.Exists(iconsDir)) return;
            foreach (var a in feed.Apps)
            {
                string inst;
                if (!claude.TryGetValue(a.Uuid, out inst)) continue;
                if (inst.Length == 0 || inst.Any(c => !char.IsLetterOrDigit(c))) continue;   // only a plain id becomes part of a path
                string target = Path.Combine(iconsDir, inst + ".ico"), ours = IconPath(a);
                if (!File.Exists(target) || !File.Exists(ours)) continue;
                var want = File.ReadAllBytes(ours);
                if (Sha(File.ReadAllBytes(target)) == Sha(want)) continue;
                Directory.CreateDirectory(IconBackupDir);
                string bak = Path.Combine(IconBackupDir, inst + ".ico");
                if (!File.Exists(bak)) File.Copy(target, bak);
                File.WriteAllBytes(target, want);
                Log("set the " + a.Name + " icon in Claude desktop");
            }
        }
        catch (Exception ex) { Log("could not set Claude desktop icons: " + ex.Message); }
    }
    public static void RepairClaudeIcons() { try { FixClaudeIcons(CachedFeed(), ClaudeInstalls()); } catch { } }
    static void RestoreClaudeIcons()
    {
        try
        {
            string iconsDir = Path.Combine(ClaudeDir, "artifact-apps", "icons");
            if (!Directory.Exists(IconBackupDir) || !Directory.Exists(iconsDir)) return;
            foreach (var f in Directory.GetFiles(IconBackupDir, "*.ico"))
            {
                string t = Path.Combine(iconsDir, Path.GetFileName(f));
                if (File.Exists(t)) File.Copy(f, t, true);
            }
        }
        catch { }
    }

    static void ApplyShortcuts(Feed feed, bool desktopIcons)
    {
        var claude = ClaudeInstalls();
        FixClaudeIcons(feed, claude);
        var oldLines = File.Exists(Manifest) ? File.ReadAllLines(Manifest).ToList() : new List<string>();
        var oldRebrand = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var l in oldLines.Where(x => x.StartsWith("REBRAND|"))) { var p = l.Split('|'); if (p.Length == 3) oldRebrand[p[1]] = p[2]; }
        var keep = new List<string>();
        var rebrand = new List<string>();
        Directory.CreateDirectory(StartDir);

        for (int i = 0; i < feed.Apps.Count; i++)
        {
            var a = feed.Apps[i];
            string s = Path.Combine(StartDir, a.Name + ".lnk"); SaveLnk(s, a); keep.Add(s);
            bool main = i == 0;
            if (!main && !desktopIcons) continue;
            string inst;
            if (!main && claude.TryGetValue(a.Uuid, out inst))
            {
                // Claude desktop already made a desktop shortcut for this app: give it our icon rather than adding a twin.
                bool found = false;
                foreach (var f in Directory.GetFiles(DesktopDir, "*.lnk"))
                {
                    try
                    {
                        var sc = Shell().CreateShortcut(f);
                        if (((string)sc.Arguments).IndexOf(inst, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        string cur = (string)sc.IconLocation, orig;
                        if (!oldRebrand.TryGetValue(f, out orig))
                            orig = cur.StartsWith(Dir, StringComparison.OrdinalIgnoreCase) ? Path.Combine(ClaudeDir, "artifact-apps", "icons", inst + ".ico") + ",0" : cur;
                        rebrand.Add("REBRAND|" + f + "|" + orig);
                        string want = IconPath(a) + ",0";
                        if (!string.Equals(cur, want, StringComparison.OrdinalIgnoreCase)) { sc.IconLocation = want; sc.Save(); }
                        found = true;
                    }
                    catch { }
                }
                if (found) continue;
            }
            string d = Path.Combine(DesktopDir, a.Name + ".lnk"); SaveLnk(d, a); keep.Add(d);
        }

        // Remove what we made before and no longer want; restore Claude shortcuts we no longer rebrand.
        var keepSet = new HashSet<string>(keep, StringComparer.OrdinalIgnoreCase);
        var rebrandSet = new HashSet<string>(rebrand.Select(r => r.Split('|')[1]), StringComparer.OrdinalIgnoreCase);
        foreach (var l in oldLines)
        {
            try
            {
                if (l.StartsWith("REBRAND|"))
                {
                    var p = l.Split('|');
                    if (p.Length == 3 && !rebrandSet.Contains(p[1]) && File.Exists(p[1])) { var sc = Shell().CreateShortcut(p[1]); sc.IconLocation = p[2]; sc.Save(); }
                }
                else if (!keepSet.Contains(l) && File.Exists(l)) File.Delete(l);
            }
            catch { }
        }
        File.WriteAllLines(Manifest, keep.Concat(rebrand));

        // Drop icons nothing points at any more.
        var used = new HashSet<string>(feed.Apps.Select(IconPath), StringComparer.OrdinalIgnoreCase);
        foreach (var f in Directory.GetFiles(IconDir, "*.ico")) if (!used.Contains(f)) try { File.Delete(f); } catch { }
        RefreshShell();
    }

    static void RemoveAllShortcuts()
    {
        if (!File.Exists(Manifest)) return;
        foreach (var l in File.ReadAllLines(Manifest))
        {
            try
            {
                if (l.StartsWith("REBRAND|"))
                {
                    var p = l.Split('|');
                    if (p.Length == 3 && File.Exists(p[1])) { var sc = Shell().CreateShortcut(p[1]); sc.IconLocation = p[2]; sc.Save(); }
                }
                else if (File.Exists(l)) File.Delete(l);
            }
            catch { }
        }
    }

    // ---------- icons ----------
    static void EnsureIcons(Feed feed, string feedUrl)
    {
        Directory.CreateDirectory(IconDir);
        foreach (var a in feed.Apps)
        {
            string path = IconPath(a);
            if (File.Exists(path)) continue;
            byte[] b = ResBytes(Path.GetFileName(a.Icon));
            if (b == null || (a.IconSha != "" && Sha(b) != a.IconSha))
            {
                if (feedUrl == null) throw new Exception("icon " + a.Icon + " not available offline");
                b = Download(Resolve(feedUrl, a.Icon));
                if (a.IconSha != "" && Sha(b) != a.IconSha) throw new Exception("icon " + a.Icon + " failed its checksum");
            }
            File.WriteAllBytes(path, b);
        }
    }

    // ---------- launcher self-update ----------
    static void UpdateLauncher(Feed feed, string feedUrl)
    {
        Version want, have = new Version(Version);
        if (feed.LauncherUrl == "" || feed.LauncherSha == "" || !System.Version.TryParse(feed.LauncherVersion, out want) || want <= have) return;
        byte[] b = Download(Resolve(feedUrl, feed.LauncherUrl));
        if (Sha(b) != feed.LauncherSha) { Log("launcher " + want + " rejected: checksum mismatch"); return; }
        string tmp = Path.Combine(Dir, "Tend3r.new.exe");
        File.WriteAllBytes(tmp, b);
        bool ok = false;
        try
        {
            var p = Process.Start(new ProcessStartInfo(tmp, "--selftest") { UseShellExecute = false, CreateNoWindow = true });
            ok = p.WaitForExit(20000) && p.ExitCode == 0;
            if (!ok) try { p.Kill(); } catch { }
        }
        catch { }
        if (!ok) { Log("launcher " + want + " rejected: self-test failed"); try { File.Delete(tmp); } catch { } return; }
        // A running exe can be renamed but not overwritten: move current aside as the last good version.
        try { if (File.Exists(PrevExe)) File.Delete(PrevExe); } catch { try { File.Move(PrevExe, Path.Combine(Dir, "Tend3r.old-" + DateTime.Now.Ticks + ".exe")); } catch { } }
        File.Move(Exe, PrevExe);
        try { File.Move(tmp, Exe); }
        catch { File.Move(PrevExe, Exe); throw; }
        Log("launcher updated " + have + " -> " + want);
    }

    static void CleanupOld()
    {
        try { foreach (var f in Directory.GetFiles(Dir, "Tend3r.old-*.exe")) try { File.Delete(f); } catch { } } catch { }
        try { var v1 = Path.Combine(Dir, "Tend3r-Setup.exe"); if (File.Exists(v1)) File.Delete(v1); } catch { }
        try { foreach (var f in Directory.GetFiles(Dir, "*.ico")) File.Delete(f); } catch { } // v1 kept icons in the top folder
    }

    // ---------- sync ----------
    // Returns the what's-new text to show, or null.
    public static string Sync(bool firstRun, bool force = false)
    {
        using (var m = new Mutex(false, "Local\\Tend3rSync"))
        {
            if (!m.WaitOne(firstRun ? 30000 : 0)) return null;
            try
            {
                CleanupOld();
                var st = LoadState();
                string stableUrl = Get(st, "feed", DefaultFeed);
                string feedUrl = IsPilot(st) ? PilotUrl(stableUrl) : stableUrl;
                bool desktop = Get(st, "desktop", "1") == "1";
                // Check the feed at most every 10 minutes (GitHub's free API limit is shared by everyone on one office connection).
                long last; long.TryParse(Get(st, "checked", "0"), out last);
                if (!firstRun && !force && DateTime.UtcNow.Ticks - last < TimeSpan.FromMinutes(10).Ticks) return null;
                Feed feed; string text = null;
                try { text = Encoding.UTF8.GetString(Download(feedUrl)); feed = ParseFeed(text); st["checked"] = DateTime.UtcNow.Ticks.ToString(); SaveState(st); }
                catch (Exception ex)
                {
                    feed = null; text = null;
                    if (feedUrl != stableUrl)
                    {
                        // No usable pilot list: follow the normal one.
                        Log("pilot list unavailable (" + ex.Message + "); using the normal list");
                        try { text = Encoding.UTF8.GetString(Download(stableUrl)); feed = ParseFeed(text); feedUrl = stableUrl; st["checked"] = DateTime.UtcNow.Ticks.ToString(); SaveState(st); }
                        catch (Exception ex2) { Log("feed unavailable (" + ex2.Message + "); using cached list"); }
                    }
                    else Log("feed unavailable (" + ex.Message + "); using cached list");
                    if (feed == null) { feed = CachedFeed(); feedUrl = null; text = null; }
                }
                EnsureIcons(feed, feedUrl);
                ApplyShortcuts(feed, desktop);
                if (IsInstalled()) RegisterLinks();   // existing installs pick up tend3r:// links after the self-update
                if (text != null) File.WriteAllText(CacheFile, text, Encoding.UTF8);
                if (feedUrl != null) try { UpdateLauncher(feed, feedUrl); } catch (Exception ex) { Log("launcher update failed: " + ex.Message); }

                int seen; int.TryParse(Get(st, "seen", "0"), out seen);
                string note = null;
                if (!firstRun && feed.Version > seen && feed.WhatsNew != "") note = feed.WhatsNew;
                if (feed.Version > seen) { st["seen"] = feed.Version.ToString(); SaveState(st); }
                return note;
            }
            finally { m.ReleaseMutex(); }
        }
    }

    public static void Notify(string text)
    {
        using (var ni = new NotifyIcon())
        {
            try { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("tend3r.ico")) ni.Icon = new Icon(s); } catch { ni.Icon = SystemIcons.Information; }
            ni.Text = Name; ni.Visible = true;
            ni.ShowBalloonTip(8000, "Tend3r updated", text, ToolTipIcon.None);
            var until = DateTime.Now.AddSeconds(9);
            while (DateTime.Now < until) { Application.DoEvents(); Thread.Sleep(100); }
            ni.Visible = false;
        }
    }

    // ---------- install / uninstall ----------
    public static string Install(bool desktopIcons, string feedOverride, bool pilot = false)
    {
        Directory.CreateDirectory(Dir); Directory.CreateDirectory(IconDir);
        string me = Assembly.GetExecutingAssembly().Location;
        if (!string.Equals(Path.GetFullPath(me), Path.GetFullPath(Exe), StringComparison.OrdinalIgnoreCase))
        {
            if (File.Exists(Exe)) { try { if (File.Exists(PrevExe)) File.Delete(PrevExe); } catch { } try { File.Move(Exe, PrevExe); } catch { } }
            File.Copy(me, Exe, true);
        }
        var st = LoadState();
        st["desktop"] = desktopIcons ? "1" : "0";
        st.Remove("seen"); st.Remove("checked"); // a (re)install starts fresh
        if (!string.IsNullOrEmpty(feedOverride)) st["feed"] = feedOverride;
        st.Remove("channel"); // one release for everyone
        if (!File.Exists(CacheFile)) File.WriteAllText(CacheFile, Res("apps.json"), Encoding.UTF8);
        SaveState(st);

        Sync(true);

        using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) k.SetValue(Name, "\"" + Exe + "\" --sync");
        RegisterLinks();
        using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            k.SetValue("DisplayName", Name);
            k.SetValue("DisplayVersion", Version);
            k.SetValue("Publisher", "Valence");
            k.SetValue("DisplayIcon", Exe + ",0");
            k.SetValue("InstallLocation", Dir);
            k.SetValue("UninstallString", "\"" + Exe + "\" /uninstall");
            k.SetValue("QuietUninstallString", "\"" + Exe + "\" /uninstall /quiet");
            k.SetValue("NoModify", 1, RegistryValueKind.DWord);
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            k.SetValue("EstimatedSize", 600, RegistryValueKind.DWord);
        }
        var claude = ClaudeInstalls();
        var feed = CachedFeed();
        int n = feed.Apps.Count(a => claude.ContainsKey(a.Uuid));
        Log("installed " + Version + (IsPilot() ? " (pilot)" : ""));
        if (n == feed.Apps.Count) return "All " + n + " apps open in Claude desktop.";
        return n + " of " + feed.Apps.Count + " apps open in Claude desktop so far.";
    }

    public static void Uninstall()
    {
        RestoreClaudeIcons();
        RemoveAllShortcuts();
        try { if (Directory.Exists(StartDir)) Directory.Delete(StartDir, true); } catch { }
        try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (k != null) k.DeleteValue(Name, false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(ProtoKey, false); } catch { }
        RefreshShell();
        Process.Start(new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 >nul & rmdir /s /q \"" + Dir + "\"")
        { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetTempPath() });
    }

    public static bool Has(string[] args, params string[] names) { return args.Any(a => names.Any(n => a.Equals(n, StringComparison.OrdinalIgnoreCase))); }
    static string After(string[] args, string name) { int i = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase)); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

    [STAThread]
    static int Main(string[] args)
    {
        bool quiet = Has(args, "/quiet", "/s", "--quiet");
        try
        {
            if (Has(args, "--selftest"))
            {
                ParseFeed(Res("apps.json"));
                if (UrlAppId("tend3r://open/fish3r/") != "fish3r" || UrlAppId("tend3r:open/Draft3r#pack=1") != "draft3r" || UrlAppId("tend3r://fish3r") != "fish3r"
                    || UrlAppId("tend3r://open/../x") != "" || UrlAppId("https://claude.ai/x") != "" || UrlAppId("tend3r://open/a b") != "") return 3;
                return ResBytes("tend3r.ico") != null ? 0 : 2;
            }
            if (Has(args, "--url"))
            {
                string id = UrlAppId(After(args, "--url"));
                if (id == "") { Log("ignored link: " + (After(args, "--url") ?? "")); return 0; }
                try { Open(id); } catch (Exception ex) { Log("open failed: " + ex.Message); }
                string note = null;
                try { note = Sync(false); } catch (Exception ex) { Log("sync failed: " + ex.Message); }
                if (note != null) Notify(note);
                return 0;
            }
            if (Has(args, "--open"))
            {
                try { Open(After(args, "--open") ?? ""); } catch (Exception ex) { Log("open failed: " + ex.Message); }
                string note = null;
                try { note = Sync(false); } catch (Exception ex) { Log("sync failed: " + ex.Message); }
                if (note != null) Notify(note);
                return 0;
            }
            if (Has(args, "--sync"))
            {
                string note = null;
                try { note = Sync(false, Has(args, "--now")); } catch (Exception ex) { Log("sync failed: " + ex.Message); }
                if (note != null) Notify(note);
                return 0;
            }
            if (Has(args, "--desktop"))
            {
                string nxt = OpenNextForInstall();
                if (!quiet)
                    MessageBox.Show(nxt == "" ? "All Tend3r apps are already installed in Claude desktop."
                        : "Opened " + nxt + " in Claude desktop. Click Install there, then run this again for the next one.\n\nStill to add: " + MissingNames() + ".",
                        Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            string ch = After(args, "--channel");
            if (ch != null)
            {
                ch = ch.ToLowerInvariant();
                if (ch != "pilot" && ch != "stable") throw new Exception("--channel must be pilot or stable");
                SetChannel("stable");
                try { Sync(false, true); } catch (Exception ex) { Log("sync failed: " + ex.Message); }
                if (!quiet) MessageBox.Show("Tend3r now has one release for everyone, so there is nothing to switch.", Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            if (quiet)
            {
                if (Has(args, "/uninstall")) Uninstall(); else Install(!Has(args, "--no-desktop"), After(args, "--feed"), SetupIsPilot(args));
                return 0;
            }
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (Has(args, "/uninstall"))
            {
                if (MessageBox.Show("Remove Tend3r and its shortcuts from this PC?\n\nYour work in the apps is stored online and is not affected.",
                        "Uninstall Tend3r", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    Uninstall();
                    MessageBox.Show("Tend3r has been removed.", Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return 0;
            }
            Application.Run(new SetupForm(After(args, "--feed"), Tend3r.SetupIsPilot(args)));
            return 0;
        }
        catch (Exception ex)
        {
            Log("error: " + ex);
            if (!quiet) MessageBox.Show("Something went wrong:\n\n" + ex.Message, "Tend3r", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}

class SetupForm : Form
{
    readonly CheckBox desktop = new CheckBox();
    readonly Button main = new Button(), remove = new Button();
    readonly Label status = new Label();
    readonly string feedOverride;
    readonly bool pilot;
    bool done;
    float k = 1f;
    Point P(int x, int y) { return new Point((int)(x * k), (int)(y * k)); }
    Size Z(int w, int h) { return new Size((int)(w * k), (int)(h * k)); }
    static readonly Color Navy = Color.FromArgb(15, 42, 69);

    public SetupForm(string feed, bool pilotCopy)
    {
        feedOverride = feed; pilot = pilotCopy;
        Text = "Tend3r Suite Setup";
        Font = new Font("Segoe UI", 10f);
        AutoScaleMode = AutoScaleMode.None;
        using (var g = CreateGraphics()) k = g.DpiX / 96f;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = Z(520, 356);
        BackColor = Color.White;
        var asm = Assembly.GetExecutingAssembly();
        using (var s = asm.GetManifestResourceStream("tend3r.ico")) Icon = new Icon(s);

        var logo = new PictureBox { Location = P(28, 28), Size = Z(96, 96), SizeMode = PictureBoxSizeMode.Zoom };
        logo.Image = Image.FromStream(asm.GetManifestResourceStream("logo.png"));
        var title = new Label { Text = "Tend3r Suite", Font = new Font("Segoe UI Semibold", 22f), ForeColor = Navy, Location = P(144, 30), AutoSize = true };
        var names = string.Join(", ", Tend3r.CachedFeed().Apps.Select(a => a.Name));
        var sub = new Label
        {
            Text = "Adds the Tend3r apps to your Start menu and desktop, and keeps them up to date by itself:\n" + names + ".",
            Location = P(146, 76), Size = Z(360, 72), ForeColor = Color.FromArgb(60, 72, 84)
        };
        desktop.Text = "Put an icon for every app on my desktop"; desktop.Checked = true;
        desktop.Location = P(146, 160); desktop.AutoSize = true;

        status.Location = P(146, 192); status.Size = Z(360, 92); status.ForeColor = Color.FromArgb(60, 72, 84);
        status.Text = "No admin rights needed. Afterwards, sign in to Claude with your Valence account to use the apps.";

        main.Size = Z(150, 40); main.Location = P(352, 292);
        main.FlatStyle = FlatStyle.Flat; main.BackColor = Navy; main.ForeColor = Color.White; main.FlatAppearance.BorderSize = 0;
        main.Font = new Font("Segoe UI Semibold", 10.5f);
        main.Click += OnMain;

        remove.Text = "Uninstall"; remove.Size = Z(110, 40); remove.Location = P(232, 292);
        remove.FlatStyle = FlatStyle.Flat; remove.Click += OnRemove;

        bool installed = Tend3r.IsInstalled();
        main.Text = installed ? "Reinstall" : "Install";
        remove.Visible = installed;
        if (installed) status.Text = "Tend3r is already installed and updates itself. Reinstall only if something looks wrong.";

        Controls.AddRange(new Control[] { logo, title, sub, desktop, status, main, remove });
        AcceptButton = main;
    }

    void OnMain(object s, EventArgs e)
    {
        if (guided)
        {
            string opened = Tend3r.OpenNextForInstall();
            ShowGuidedStatus(opened);
            return;
        }
        if (done)
        {
            Close(); return;
        }
        main.Enabled = false; remove.Enabled = false; Cursor = Cursors.WaitCursor;
        try
        {
            string note = Tend3r.Install(desktop.Checked, feedOverride, pilot);
            status.Text = "Installed. Tend3r is opening: sign in to Claude with your Valence account if asked. " + note;
            try { Tend3r.Open(Tend3r.CachedFeed().Apps[0].Id); } catch { }
            main.Text = "Close"; done = true;
            remove.Visible = false; desktop.Enabled = false;
            if (Tend3r.MissingInClaude().Count > 0) StartGuided();
        }
        catch (Exception ex) { Tend3r.Log("install failed: " + ex); status.Text = "Install failed: " + ex.Message; }
        finally { main.Enabled = true; Cursor = Cursors.Default; }
    }

    bool guided;
    void StartGuided()
    {
        guided = true;
        main.Size = Z(230, 40); main.Location = P(272, 292);
        main.Text = "Add " + Tend3r.MissingInClaude().Count + " to Claude desktop";
        remove.Text = "Close"; remove.Visible = true; remove.Enabled = true; remove.Location = P(152, 292); remove.Size = Z(110, 40);
        remove.Click -= OnRemove; remove.Click += (a, b) => Close();
        status.Text = "Installed. To open every app in Claude desktop, press the button: each app opens in Claude, and you click Install there. Still to add: " + Tend3r.MissingNames() + ".";
    }
    void ShowGuidedStatus(string opened)
    {
        Tend3r.RepairClaudeIcons();
        int left = Tend3r.MissingInClaude().Count;
        if (opened == "" || left == 0)
        {
            status.Text = "All apps now open in Claude desktop.";
            main.Text = "Close"; guided = false; done = true; remove.Visible = false;
            return;
        }
        main.Text = "Add next to Claude desktop";
        status.Text = "Opened " + opened + " in Claude: click Install there, then press the button again. Still to add: " + Tend3r.MissingNames() + ".";
    }

    void OnRemove(object s, EventArgs e)
    {
        if (MessageBox.Show(this, "Remove Tend3r and its shortcuts from this PC?\n\nYour work in the apps is stored online and is not affected.",
                "Uninstall Tend3r", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        Tend3r.Uninstall();
        MessageBox.Show(this, "Tend3r has been removed.", "Tend3r", MessageBoxButtons.OK, MessageBoxIcon.Information);
        Close();
    }
}
