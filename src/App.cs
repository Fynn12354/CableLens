using System; using System.Collections.Generic; using System.Diagnostics; using System.Drawing; using System.IO;
using System.Runtime.InteropServices; using System.Text; using System.Threading.Tasks; using System.Windows.Forms; using System.Security.Principal;
class App : Form {
  [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  object[] ports = new object[0]; int sel; bool dark, busy; string msg = "Suche USB-C-Anschlüsse …", history = "", lastMsg = ""; bool counted; TextBox box; List<string> was = new List<string>();
  Timer timer = new Timer(); ContextMenuStrip menu = new ContextMenuStrip();
  [STAThread] static void Main(string[] a) {
    SetProcessDPIAware(); Application.EnableVisualStyles();
    if (a.Length > 0 && a[0] != "start") { try { MessageBox.Show(Lang.Tr(U.Enable(a[0] == "enable")), "CableLens"); } catch (Exception x) { MessageBox.Show(x.Message, "CableLens"); } return; }
    if (a.Length == 0 && !Admin()) try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, "start") { Verb = "runas", UseShellExecute = true }); return; } catch {}
    Application.Run(new App());
  }
  static bool Admin() { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
  App() {
    Text = "CableLens"; ClientSize = new Size(S(560), S(440)); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; DoubleBuffered = true;
    var v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
    dark = v is int && (int)v == 0;
    Text = "CableLens"; Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); BuildMenu(); Culture();
    soon.Tick += (s, e) => { soon.Stop(); Read(); };
    paint.Tick += (s, e) => Invalidate();
    Add("CableLens gestartet");
    timer.Interval = 3000; timer.Tick += (s, e) => Read(); timer.Start(); Shown += (s, e) => { Theme(); if (Admin() && U.NeedsSetup()) Setup("enable"); else Read(); };
  }
  int S(int x) { using (var g = Graphics.FromHwnd(IntPtr.Zero)) return (int)(x * g.DpiX / 96); }
  void Theme() { int d = dark ? 1 : 0; try { DwmSetWindowAttribute(Handle, 20, ref d, 4); } catch {} Invalidate(); }
  async void Setup(string arg) {
    if (arg == "enable" && MessageBox.Show(Lang.Tr("Öffnet eine Windows-Schnittstelle zum USB-C-Controller.\nSolange sie aktiv ist, können auch andere Programme darauf zugreifen.\n\nAktivieren?"), Text, MessageBoxButtons.YesNo) != DialogResult.Yes) return;
    if (!Admin()) { try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, arg) { Verb = "runas", UseShellExecute = true }); } catch {} return; }
    while (busy) await Task.Delay(200);
    busy = true; msg = "Controller wird neu gestartet …"; Invalidate();
    try { var result = await Task.Run(() => U.Enable(arg == "enable")); if (result != "Fertig.") MessageBox.Show(Lang.Tr(result), Text); await Task.Delay(3000); U.Reset(); Add(arg == "enable" ? "Auslesen aktiviert" : "Auslesen deaktiviert"); }
    catch (Exception x) { MessageBox.Show(x.Message, Text); }
    busy = false; Read();
  }
  static object G(object o, string path) { foreach (var k in path.Split(new[] { '.' })) { var d = o as Dictionary<string, object>; if (d == null || !d.TryGetValue(k, out o)) return null; } return o; }
  static double? N(object o) { return o == null ? (double?)null : Convert.ToDouble(o); }
  // Einträge nur, wenn sich wirklich etwas ändert
  void Add(string text) {
    var line = DateTime.Now.ToString("HH:mm:ss") + "   " + text + "\r\n"; history += line;
    if (box != null && !box.IsDisposed) box.AppendText(Lang.Tr(line));
  }
  void Track() {
    if (msg != lastMsg && msg != "") Add(msg); lastMsg = msg;
    if (ports.Length > 0 && !counted) { counted = true; Add(Array.FindAll(ports, x => !Is(x, "unknown")).Length + " USB-C-Anschlüsse erkannt"); }
    for (int i = 0; i < ports.Length; i++) {
      var p = ports[i]; string now = "frei";
      if (true.Equals(G(p, "connected"))) {
        var amp = N(G(p, "cable.currentCapabilityMilliamps")) / 1000;
        now = G(p, "partner") + " angeschlossen"; if (G(p, "role") != null) now += " · " + G(p, "role");
        if (G(p, "live") != null) now += " · " + G(p, "live");
        if (amp != null) now += " · Kabel " + amp.Value.ToString("0.#") + " A (laut Controller)";
      }
      if (i >= was.Count) was.Add("frei");
      if (now == was[i]) continue;
      if (was[i] == "frei") sel = i;
      was[i] = now; Add("USB-C Port " + (Is(p, "unknown") ? "?" : (i + 1).ToString()) + ": " + (now == "frei" ? "getrennt" : now));
    }
  }
  bool multi; Timer paint = new Timer { Interval = 1000 };
  void Pace() {
    bool charging = Array.Exists(ports, x => Is(x, "connected") && "PC wird geladen".Equals(G(x, "role")));
    timer.Interval = charging ? 1500 : 3000; paint.Enabled = charging;
    int used = Array.FindAll(ports, x => Is(x, "connected")).Length;
    // Nur nach mehreren Geräten: den übrig gebliebenen Anschluss einmal neu einlesen
    if (used >= 2) multi = true;
    else if (multi) { multi = false; Add("Neu eingelesen"); AfterMulti(); }
  }
  void Window(string title, string text) {
    Color bg = dark ? Color.FromArgb(24, 27, 31) : Color.White, fg = dark ? Color.FromArgb(236, 238, 240) : Color.FromArgb(24, 27, 31);
    var w = new Form { Text = title, Icon = Icon, ClientSize = new Size(S(620), S(240)), BackColor = bg, Padding = new Padding(S(12)) };
    var t = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = bg, ForeColor = fg, Font = new Font("Segoe UI", 10), Text = text };
    w.Controls.Add(t); w.Shown += (s, e) => t.Select(0, 0); w.Show();
  }
  void More(ToolStripItemCollection to) {
    var more = new ToolStripMenuItem(Lang.De ? "Mehr Infos" : "More info"); to.Add(more); var d = more.DropDownItems;
    string dev = Lang.De ? "Verbundene Geräte" : "Connected devices", bat = Lang.De ? "Akku" : "Battery";
    d.Add(dev, null, (s, e) => Window(dev, Usb.Info == "" ? "–" : Usb.Info));
    d.Add(bat, null, (s, e) => Window(bat, U.BatteryText(Lang.De)));
    d.Add("Controller", null, (s, e) => Window("Controller", U.ControllerText(Lang.De)));
  }
  object[] a = new object[0]; List<int> vis = new List<int>(); List<string> wasA = new List<string>();
  string report = "";
  async void AfterMulti() {
    U.Rescan(); Read(); await Task.Delay(3000);
    if (ports.Length > 0 && !Array.Exists(ports, x => G(x, "role") != null) && Array.Exists(ports, x => Is(x, "dataOnly"))) Add("Controller meldet nichts: einmal neu einstecken");
  }
  void TrackA() {
    for (int i = 0; i < a.Length; i++) {
      string now = Is(a[i], "connected") ? G(a[i], "name") + " angeschlossen · " + G(a[i], "speed") : "frei";
      if (i >= wasA.Count) wasA.Add("frei");
      if (now == wasA[i]) continue;
      if (wasA[i] == "frei") sel = ports.Length + i;
      wasA[i] = now; Add("USB-A Port " + (i + 1) + ": " + (now == "frei" ? "getrennt" : now));
    }
  }
  void Reselect() { if (sel < ports.Length && Is(ports[sel], "unknown") && !Is(ports[sel], "connected")) sel = Math.Max(0, Array.FindIndex(ports, x => Is(x, "connected"))); }
  void ShowHistory() {
    if (hist != null && !hist.IsDisposed) { hist.Activate(); return; }
    Color bg = dark ? Color.FromArgb(24, 27, 31) : Color.White, fg = dark ? Color.FromArgb(236, 238, 240) : Color.FromArgb(24, 27, 31);
    var w = hist = new Form { Text = Lang.Tr("Verlauf"), Icon = Icon, ClientSize = new Size(S(620), S(340)) };
    box = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, BackColor = bg, ForeColor = fg, Font = new Font("Segoe UI", 10), Text = Lang.Tr(history) };
    var clear = new Button { Text = Lang.Tr("Leeren"), Dock = DockStyle.Bottom, Height = S(36), FlatStyle = FlatStyle.Flat, BackColor = bg, ForeColor = fg };
    clear.Click += (s, e) => { history = ""; box.Clear(); };
    w.Controls.Add(box); w.Controls.Add(clear);
    w.Shown += (s, e) => { int d = dark ? 1 : 0; try { DwmSetWindowAttribute(w.Handle, 20, ref d, 4); } catch {} clear.Focus(); box.SelectionStart = box.TextLength; box.ScrollToCaret(); };
    w.Show();
  }
  Form hist; Timer soon = new Timer { Interval = 800 };
  // Windows meldet Gerätewechsel: sofort neu lesen statt häufiger abzufragen
  protected override void WndProc(ref Message m) { base.WndProc(ref m); if (m.Msg == 0x219) { soon.Stop(); soon.Start(); } }
  static void Culture() { var c = System.Globalization.CultureInfo.GetCultureInfo(Lang.De ? "de-DE" : "en-US"); System.Globalization.CultureInfo.DefaultThreadCurrentCulture = c; System.Threading.Thread.CurrentThread.CurrentCulture = c; }
  void Item(ToolStripItemCollection to, string text, Action action) { to.Add(Lang.Tr(text), null, (s, e) => action()); }
  void SetLang(bool de) {
    Lang.De = de; Microsoft.Win32.Registry.SetValue(@"HKEY_CURRENT_USER\Software\CableLens", "Lang", de ? "de" : "en");
    Culture(); if (hist != null) hist.Close(); BuildMenu(); Invalidate();
  }
  void BuildMenu() {
    menu.Items.Clear(); var m = menu.Items;
    Item(m, "Hell / Dunkel", () => { dark = !dark; Theme(); });
    var lang = new ToolStripMenuItem(Lang.De ? "Sprache" : "Language"); m.Add(lang);
    Item(lang.DropDownItems, "English", () => SetLang(false)); Item(lang.DropDownItems, "Deutsch", () => SetLang(true));
    Item(m, "Auslesen aktivieren (Admin)", () => Setup("enable"));
    Item(m, "Auslesen deaktivieren (Admin)", () => Setup("disable"));
    Item(m, "Neu einlesen", () => { if (!busy) { U.Reset(); Add("Neu eingelesen"); Read(); } });
    More(m);
    Item(m, "Verlauf", ShowHistory);
    Item(m, "Diagnose kopieren", () => Clipboard.SetText(Environment.OSVersion + "\r\n" + Lang.Tr("Verlauf:\r\n" + history + "\r\nTechnik:\r\n") + report));
  }
  int fails;
  static bool Is(object p, string key) { return true.Equals(G(p, key)); }
  async void Read() {
    if (busy) return; busy = true;
    try {
      var r = await Task.Run(() => { string m; var l = U.Read(out m); return Tuple.Create(l, m); });
      report = U.Log.ToString();
      if (r.Item1.Length == 0 && ports.Length > 0 && ++fails < 3) return;
      fails = 0; ports = r.Item1; msg = r.Item2; a = Usb.A.ToArray();
    } catch (Exception x) { msg = "Lesen fehlgeschlagen"; U.Log.AppendLine(x.ToString()); }
    finally { busy = false; if (sel >= ports.Length + a.Length) sel = 0; Track(); TrackA(); Reselect(); Pace(); Invalidate(); }
  }
  protected override void OnMouseDown(MouseEventArgs e) {
    if (e.X > ClientSize.Width - S(56) && e.Y < S(48)) menu.Show(this, e.Location);
    else if (e.X < S(150)) { int r = (e.Y - S(20)) / S(44); if (r >= 0 && r < vis.Count) { sel = vis[r]; Invalidate(); } }
  }
  protected override void OnPaint(PaintEventArgs e) {
    var g = e.Graphics; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
    Color bg = dark ? Color.FromArgb(24, 27, 31) : Color.White, fg = dark ? Color.FromArgb(236, 238, 240) : Color.FromArgb(24, 27, 31);
    Color dim = Color.FromArgb(128, 136, 146), side = dark ? Color.FromArgb(32, 36, 42) : Color.FromArgb(241, 243, 245), acc = Color.FromArgb(0, 150, 136);
    g.Clear(bg); g.FillRectangle(new SolidBrush(side), 0, 0, S(150), ClientSize.Height);
    Action<string, float, Color, int, int> T = (s, size, c, x, y) => { using (var f = new Font("Segoe UI Variable Display", size)) using (var b = new SolidBrush(c)) g.DrawString(Lang.Tr(s), f, b, S(x), S(y)); };
    T("⋯", 16, dim, 516, 8);
    vis.Clear(); int usbC = 0; g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
    for (int i = 0; i < ports.Length + a.Length; i++) {
      bool isA = i >= ports.Length; object q = isA ? a[i - ports.Length] : ports[i];
      bool on = Is(q, "connected"), unk = Is(q, "unknown"); if (unk && !on) continue;
      if (!isA && !unk) usbC++;
      int y = 20 + vis.Count * 44; vis.Add(i);
      var pen = new Pen(on ? acc : dim, S(2)); var fill = new SolidBrush(on ? acc : dim);
      if (i == sel) g.FillRectangle(new SolidBrush(acc), 0, S(y), S(4), S(34));
      if (isA) { g.DrawRectangle(pen, S(14), S(y + 10), S(28), S(14)); g.FillRectangle(fill, S(18), S(y + 13), S(20), S(4)); }
      else using (var pill = new System.Drawing.Drawing2D.GraphicsPath()) using (var tongue = new Pen(on ? acc : dim, S(3))) {
        pill.AddArc(S(13), S(y + 11), S(11), S(11), 90, 180); pill.AddArc(S(33), S(y + 11), S(11), S(11), 270, 180); pill.CloseFigure();
        g.DrawPath(pen, pill);
        tongue.StartCap = tongue.EndCap = System.Drawing.Drawing2D.LineCap.Round;
        float yc = S(y + 11) + S(11) / 2f; g.DrawLine(tongue, S(21), yc, S(36), yc);
      }
      T(isA ? "USB-A Port " + (i - ports.Length + 1) : unk ? "USB-C Port ?" : "USB-C Port " + (i + 1), 9.5f, on ? fg : dim, 50, y + 8);
    }
    T(usbC + " USB-C · " + a.Length + " USB-A", 8.5f, dim, 12, 416);
    if (sel >= ports.Length && sel - ports.Length < a.Length) {
      var d = a[sel - ports.Length];
      if (!Is(d, "connected")) { T("Gerät anschließen", 18, fg, 174, 60); return; }
      double? ma = N(G(d, "ma"));
      T(ma != null ? (ma.Value * 5 / 1000).ToString("0.#") + " W" : "– W", 38, fg, 168, 20);
      T("vom Gerät maximal angefordert", 9, dim, 176, 92);
      string[,] info = { { "Gerät", G(d, "name") as string }, { "USB-Version", G(d, "ver") as string }, { "Tempo", G(d, "speed") as string },
        { "Dieser Port", G(d, "port") as string }, { "Spannung", "5 V" }, { "Strom", ma != null ? "bis " + ma.Value + " mA" : null }, { "Geräte-ID", G(d, "id") as string } };
      for (int i = 0; i < info.GetLength(0); i++) { int y = 118 + i * 22; T(info[i, 0], 10, dim, 176, y); T(info[i, 1] ?? "–", 10, fg, 300, y); }
      return;
    }
    if (msg == "" && sel >= ports.Length) return;
    if (msg != "") { T(msg, 11, fg, 174, 60); return; }
    var p = ports[sel];
    if (!true.Equals(G(p, "connected"))) { T("Kabel anschließen", 18, fg, 174, 60); T("Gerät oder Netzteil ans andere Ende", 10, dim, 176, 100); return; }
    var id = G(p, "identity.cable"); var vdo = G(id, "passiveCable");
    double? amp = N(G(p, "cable.currentCapabilityMilliamps")) / 1000;
    double? max = N(G(vdo, "maxVbusVolts")) * N(G(vdo, "maxCurrentMilliamps")) / 1000, now = N(G(p, "watt"));
    if (N(G(vdo, "maxVbusVolts")) > 20 && !true.Equals(G(vdo, "eprCapable"))) max = 20 * N(G(vdo, "maxCurrentMilliamps")) / 1000;
    double? bat = now == null && "PC wird geladen".Equals(G(p, "role")) ? U.Battery() : null; now = now ?? bat;
    T(now != null ? now.Value.ToString("0.#") + " W" : "– W", 38, fg, 168, 20);
    string src = G(p, "src") as string;
    T(src == "old" ? "zuletzt vom Controller gemessen" : src == "req" ? "vom Gerät angefordert, kein Messwert" : bat != null ? "in den Akku (laut Windows), nicht die Port-Leistung" : "gerade ausgehandelt · nicht das Kabel-Maximum", 9, dim, 176, 92);
    bool chip = true.Equals(G(p, "pdMsg")); string no = "nicht lesbar"; var xid = G(id, "certStatXid") as string;
    string[,] rows = {
      { "Aushandlung", G(p, "live") as string }, { "Richtung", G(p, "role") as string }, { "Gegenstelle", (G(p, "name") ?? G(p, "partner")) as string },
      { "Ladeart", G(p, "mode") as string }, { "Dieser Port", G(p, "portCan") as string },
      { "Kabel-Strom", amp != null ? amp.Value.ToString("0.#") + " A (laut Controller)" : null },
      { "Kabel-Tempo", G(p, "cable.speed.display") as string }, { "Kabel-Typ", G(p, "cable.type") as string },
      { "Kabel-Watt", max != null ? max.Value.ToString("0") + " W" : no },
      { "Geräte-Tempo", G(p, "speed") as string }, { "USB-Version", (G(vdo, "highestSpeed.meaning") as string) ?? no },
      { "Thunderbolt", true.Equals(G(p, "tb")) ? "vom Chip gemeldet" : chip ? "nicht nachweisbar" : no },
      { "USB-IF-ID", vdo == null ? no : xid == "0" ? "keine" : xid } };
    for (int i = 0; i < rows.GetLength(0); i++) { int y = 118 + i * 22; T(rows[i, 0], 10, dim, 176, y); T(rows[i, 1] ?? "–", 10, fg, 300, y); }
    string note = Is(p, "unknown") ? "Buchse unbekannt: keine Datenverbindung" : Is(p, "dataOnly") ? (Array.FindAll(ports, x => Is(x, "connected")).Length == 1 ? "Controller meldet nichts: einmal neu einstecken" : "Controller meldet Strom nur für einen Anschluss") : chip ? null : "Dieser PC gibt die Chip-Daten des Kabels nicht heraus";
    if (note != null) T(note, 9, dim, 176, 416);
  }
}
