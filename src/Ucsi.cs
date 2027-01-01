using System; using System.Collections.Generic; using System.Diagnostics; using System.Runtime.InteropServices; using System.Text; using System.Threading;
using Microsoft.Win32; using Microsoft.Win32.SafeHandles;
using D = System.Collections.Generic.Dictionary<string, object>;
// Direkter Zugriff auf die UCSI-Testschnittstelle von Windows. Protokolldetails nach dbhq-uk/portmark (MIT).
static class U {
  [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] static extern int CM_Get_Device_Interface_ListW(ref Guid g, string id, byte[] buf, int len, int flags);
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFileW(string n, uint a, uint s, IntPtr sec, uint disp, uint fl, IntPtr t);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] i, int il, byte[] o, int ol, out int n, IntPtr ov);
  public static StringBuilder Log = new StringBuilder(); static DateTime pause; static SafeFileHandle h;
  static int lastError, features;
  static string inventory = "";
  static Dictionary<ulong, string> logs = new Dictionary<ulong, string>();
  static Dictionary<ulong, KeyValuePair<string, D>> cache = new Dictionary<ulong, KeyValuePair<string, D>>();
  public static void Reset() { cache.Clear(); pause = DateTime.MinValue; }
  static bool Enabled() {
    foreach (var id in Devices()) if (1.Equals(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Enum\" + id + @"\Device Parameters", "TestInterfaceEnabled", null))) return true;
    return false;
  }
  public static bool NeedsSetup() { return Devices().Count > 0 && !Enabled(); }
  static uint U32(byte[] b, int i) { return BitConverter.ToUInt32(b, i); }
  static byte[] Block(ulong ctl) {
    var input = new byte[48]; BitConverter.GetBytes(ctl).CopyTo(input, 8);
    for (int t = 0; t < 12; t++) {
      var o = new byte[48]; int n;
      if (DeviceIoControl(h, (4627u << 16) | (0x406u << 2), input, 48, o, 48, out n, IntPtr.Zero)) return o;
      int err = Marshal.GetLastWin32Error(); lastError = err;
      if (err != 22) { if (err == 121) pause = DateTime.Now.AddSeconds(60); Log.AppendLine("Fehler " + err); return null; }
      Thread.Sleep(150);
    }
    return null;
  }
  static byte[] Cmd(ulong ctl) {
    Thread.Sleep(200);
    var o = Block(ctl); uint cci = 0;
    for (int i = 0; o != null; i++) { cci = U32(o, 4); if ((cci & (1u << 28)) == 0 || cci >> 31 != 0 || i >= 50) break; Thread.Sleep(10); o = Block(0); }
    int len = (int)(cci >> 8 & 0xFF); var d = new byte[0];
    if (o != null && (cci & 0x42000000) == 0 && len <= 16) { d = new byte[len]; Array.Copy(o, 16, d, 0, len); }
    Log.AppendFormat("{0:X16} CCI={1:X8} {2}\r\n", ctl, cci, BitConverter.ToString(d));
    return d;
  }
  static List<string> Devices() {
    var list = new List<string>();
    using (var acpi = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\ACPI"))
      foreach (var a in acpi.GetSubKeyNames()) using (var k = acpi.OpenSubKey(a))
        foreach (var i in k.GetSubKeyNames()) using (var d = k.OpenSubKey(i))
          if (string.Equals(d.GetValue("ClassGUID") as string, "{e6f1aa1c-7f3b-4473-b2e8-c97d8ac71d53}", StringComparison.OrdinalIgnoreCase)) list.Add(@"ACPI\" + a + @"\" + i);
    return list;
  }
  public static string Enable(bool on) {
    var devs = Devices(); if (devs.Count == 0) return "Kein UCSI-Controller gefunden.";
    bool ok = true;
    foreach (var id in devs) using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + id + @"\Device Parameters", true)) {
      if (k == null) { ok = false; continue; }
      if (on) k.SetValue("TestInterfaceEnabled", 1, RegistryValueKind.DWord); else k.DeleteValue("TestInterfaceEnabled", false);
      using (var p = Process.Start(new ProcessStartInfo("pnputil.exe", "/restart-device \"" + id + "\"") { UseShellExecute = false, CreateNoWindow = true })) { p.WaitForExit(); ok &= p.ExitCode == 0; }
    }
    return ok ? "Fertig." : "Bitte den PC neu starten.";
  }
  public static object[] Read(out string msg) {
    Log.Length = 0; msg = ""; var ports = new List<object>();
    if (DateTime.Now < pause) { msg = "Controller antwortet nicht · Pause"; return ports.ToArray(); }
    var g = new Guid("0d3bc324-0125-4e95-b25a-7b393333ea9a"); var buf = new byte[8192];
    CM_Get_Device_Interface_ListW(ref g, null, buf, buf.Length / 2, 0);
    var path = Encoding.Unicode.GetString(buf).Split(new[] { '\0' })[0];
    Log.AppendLine("Controller: " + string.Join(", ", Devices().ToArray()) + "\r\nSchnittstelle: " + path);
    if (path == "") { msg = Devices().Count == 0 ? "Dieser PC gibt keine USB-C-Daten heraus" : Enabled() ? "Aktiv, aber Schnittstelle fehlt · PC neu starten" : "Im Menü: Auslesen aktivieren"; return ports.ToArray(); }
    using (h = CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero)) {
      if (h.IsInvalid) { msg = "Zugriff fehlgeschlagen (" + Marshal.GetLastWin32Error() + ")"; return ports.ToArray(); }
      var cap = Cmd(6);
      if (cap.Length >= 16) caps = cap;
      features = cap.Length > 7 ? cap[5] | cap[6] << 8 | cap[7] << 16 : 0;
      // Beim Start einmal alle Anschlüsse abfragen, auch leere
      if (inventory == "") {
        int st = Log.Length;
        for (ulong c = 1; cap.Length > 4 && c <= (ulong)(cap[4] & 0x7F); c++) Cmd(0x07 | c << 16);
        inventory = Log.ToString(st, Log.Length - st);
      } else Log.Append(inventory);
      for (ulong c = 1; cap.Length > 4 && c <= (ulong)(cap[4] & 0x7F); c++) ports.Add(Port(c));
    }
    if (ports.Count == 0) msg = "Controller antwortet nicht (Fehler " + lastError + ")";
    return Map(ports, Usb.Jacks(Log));
  }
  public static string[] Interfaces(string guid) {
    var g = new Guid(guid); var buf = new byte[16384]; CM_Get_Device_Interface_ListW(ref g, null, buf, buf.Length / 2, 0);
    return Encoding.Unicode.GetString(buf).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
  }
  public static SafeFileHandle Open(string path) { return CreateFileW(path, 0xC0000000, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero); }
  public static bool Io(SafeFileHandle f, uint code, byte[] buf) { int n; return DeviceIoControl(f, code, buf, buf.Length, buf, buf.Length, out n, IntPtr.Zero); }
  [DllImport("powrprof.dll")] static extern uint CallNtPowerInformation(int level, IntPtr i, int il, byte[] o, int ol);
  public static double? Battery() {
    var b = new byte[32]; if (CallNtPowerInformation(5, IntPtr.Zero, 0, b, 32) != 0 || b[2] == 0) return null;
    int r = BitConverter.ToInt32(b, 16); return r > 0 && r < 500000 ? r / 1000.0 : (double?)null;
  }
  static bool single; static byte[] caps = new byte[0];
  public static void Rescan() { cache.Clear(); home = -1; single = true; }
  public static string ControllerText(bool de) {
    if (caps.Length < 16) return "–";
    Func<int, string> ver = i => caps[i + 1].ToString("X") + "." + (caps[i] >> 4).ToString("X");
    Func<int, string> has = bit => (features & bit) != 0 ? (de ? "ja" : "yes") : (de ? "nein" : "no");
    return (de ? "Anschlüsse: " : "Connectors: ") + (caps[4] & 0x7F) + "\r\nPower Delivery: " + ver(12) + "\r\nUSB Type-C: " + ver(14)
      + (de ? "\r\nKabeldaten: " : "\r\nCable details: ") + has(0x20) + (de ? "\r\nLadeprofile: " : "\r\nCharger profiles: ") + has(0x10) + (de ? "\r\nKabel-Chip (E-Marker): " : "\r\nCable chip (e-marker): ") + has(0x100);
  }
  public static string BatteryText(bool de) {
    var b = new byte[32]; if (CallNtPowerInformation(5, IntPtr.Zero, 0, b, 32) != 0 || b[1] == 0) return de ? "Kein Akku" : "No battery";
    int max = BitConverter.ToInt32(b, 8), rem = BitConverter.ToInt32(b, 12), rate = BitConverter.ToInt32(b, 16);
    return (de ? "Ladestand: " : "Charge: ") + (max > 0 ? (rem * 100L / max) + " %" : "–") + (de ? "\r\nAkku-Leistung: " : "\r\nBattery power: ") + (rate != int.MinValue ? (rate / 1000.0).ToString("0.#") + " W" : "–")
      + (de ? "\r\nVolle Kapazität: " : "\r\nFull capacity: ") + (max / 1000.0).ToString("0.#") + " Wh";
  }
  static int home = -1; static Dictionary<int, D> seen = new Dictionary<int, D>(); static DateTime liveSince; static DateTime[] since = new DateTime[0]; static bool[] had = new bool[0];
  // Controller-Daten der Buchse zuordnen, die zur gleichen Zeit ein Datengerät bekommen hat, und dort behalten
  static object[] Map(List<object> ucsi, List<string> jacks) {
    if (jacks.Count < 2) return ucsi.ToArray();
    int n = jacks.Count, fresh = -1; var now = DateTime.Now; bool first = since.Length != n;
    if (first) { since = new DateTime[n]; had = new bool[n]; home = -1; }
    D live = null; foreach (D d in ucsi) if (true.Equals(d["connected"])) live = d;
    for (int i = 0; i < n; i++) { bool on = jacks[i] != null; if (on && !had[i]) { since[i] = now; fresh = i; } had[i] = on; }
    if (live == null) { home = -1; liveSince = DateTime.MinValue; }
    else {
      if (liveSince == DateTime.MinValue) liveSince = now;
      if (home >= 0 && !had[home] && fresh >= 0) home = fresh;
      if (home < 0 && !(first && "PC wird geladen".Equals(live["role"]))) {
        int hit = -1, count = 0;
        for (int i = 0; i < n; i++) if (had[i] && Math.Abs((since[i] - liveSince).TotalSeconds) < 8) { hit = i; count++; }
        if (count == 1) home = hit;
      }
      if (home < 0 && single && !"PC wird geladen".Equals(live["role"]) && Array.FindAll(had, v => v).Length == 1) home = Array.IndexOf(had, true);
      single = false;
    }
    var res = new object[n + 1];
    for (int i = 0; i < n; i++) {
      var d = i == home ? new D(live) : new D { { "connected", false } };
      if (i == home) seen[i] = live; else if (jacks[i] == null) seen.Remove(i);
      if (jacks[i] != null) {
        var j = jacks[i].Split(new[] { '|' }, 3); d["speed"] = j[0]; d["name"] = j[2];
        if (i != home) {
          d["connected"] = true; d["partner"] = "Gerät"; d["dataOnly"] = true; D old; int ma;
          if (seen.TryGetValue(i, out old) && old.ContainsKey("watt")) { d["watt"] = old["watt"]; d["src"] = "old"; }
          else if (int.TryParse(j[1], out ma) && ma > 0) { d["watt"] = ma * 5 / 1000.0; d["src"] = "req"; }
        }
      }
      res[i] = d;
    }
    var x = live != null && home < 0 ? new D(live) : new D { { "connected", false } }; x["unknown"] = true; res[n] = x;
    return res;
  }
  static D Port(ulong c) {
    var p = new D(); var s = Cmd(0x12 | c << 16); KeyValuePair<string, D> last;
    if (s.Length < 3 && cache.TryGetValue(c, out last)) return last.Value;
    bool on = s.Length >= 3 && (s[2] & 8) != 0; p["connected"] = on; if (!on) { cache.Remove(c); return p; }
    var sig = BitConverter.ToString(s, 2); KeyValuePair<string, D> old;
    if (cache.TryGetValue(c, out old) && old.Key == sig) { Log.Append(logs[c]); return old.Value; }
    int start = Log.Length;
    p["pdMsg"] = (features & 0x100) != 0;
    p["role"] = (s[2] & 16) != 0 ? "PC liefert Strom" : "PC wird geladen";
    p["mode"] = new[] { "–", "USB Standard", "BC 1.2", "Power Delivery", "USB-C 1,5 A", "USB-C 3 A", "–", "–" }[s[2] & 7];
    p["partner"] = new[] { "–", "Netzteil / Host", "Gerät", "nur Kabel", "Gerät (aktives Kabel)", "Debug-Zubehör", "Audio-Zubehör", "–" }[s.Length > 3 ? s[3] >> 5 : 0];
    var cc = Cmd(0x07 | c << 16);
    if (cc.Length > 0) {
      var can = new List<string>(); if ((cc[0] & 32) != 0) can.Add("USB 2"); if ((cc[0] & 64) != 0) can.Add("USB 3"); if ((cc[0] & 128) != 0) can.Add("DisplayPort/Alt");
      p["portCan"] = string.Join(" · ", can.ToArray());
    }
    var cab = new D(); p["cable"] = cab;
    var k = Cmd(0x11 | c << 16);
    if (k.Length >= 3) {
      int raw = k[0] | k[1] << 8;
      if (k.Length > 3) cab["type"] = (k[3] & 2) != 0 ? "aktiv" : "passiv";
      if (k[2] > 0) { cab["currentCapabilityMilliamps"] = k[2] * 50; cab["maxWattsAt20Volts"] = (int)k[2]; }
      if (raw >> 2 > 0) cab["speed"] = new D { { "display", (raw >> 2) + " " + new[] { "bit/s", "kbit/s", "Mbit/s", "Gbit/s" }[raw & 3] } };
    }
    var b = new List<byte>();
    while ((features & 0x100) != 0 && (s[2] & 7) == 3 && b.Count < 24) {
      int n = Math.Min(16, 24 - b.Count);
      var r = Cmd(0x15 | c << 16 | 2UL << 23 | (ulong)b.Count << 26 | (ulong)n << 34 | 4UL << 42);
      b.AddRange(r); if (r.Length < n) break;
    }
    if (b.Count >= 20) {
      var a = b.ToArray(); uint type = U32(a, 4) >> 27 & 7, v = U32(a, 16); int sp = (int)(v & 7), cur = (int)(v >> 5 & 3);
      if ((U32(a, 0) >> 6 & 3) == 1 && (type == 3 || type == 4)) {
        var vdo = new D { { "maxVbusVolts", new[] { 20, 30, 40, 50 }[v >> 9 & 3] }, { "eprCapable", (v >> 17 & 1) == 1 } };
        if (cur == 1 || cur == 2) vdo["maxCurrentMilliamps"] = cur == 1 ? 3000 : 5000;
        if (sp <= 4) {
          vdo["highestSpeed"] = new D { { "meaning", new[] { "USB 2.0", "USB 3.2 Gen 1", "USB 3.2 Gen 2", "USB4 (Gen 3)", "USB4 2.0 (Gen 4)" }[sp] } };
          if (!cab.ContainsKey("speed")) cab["speed"] = new D { { "display", new[] { "480 Mbit/s", "5 Gbit/s", "10–20 Gbit/s", "40 Gbit/s", "80 Gbit/s" }[sp] } };
        }
        p["identity"] = new D { { "cable", new D { { "passiveCable", vdo }, { "certStatXid", U32(a, 8).ToString() } } } };
      }
    }
    for (ulong o = 0; (features & 4) != 0 && o < 8; o++) {
      var r = Cmd(0x0C | 2UL << 16 | c << 24 | o << 32);
      if (r.Length < 2 || (r[0] | r[1]) == 0) break;
      if ((r[0] | r[1] << 8) == 0x8087) { p["tb"] = true; break; }
    }
    uint rdo = s.Length >= 8 ? U32(s, 4) : 0; int pos = (int)(rdo >> 28), pm = s[2] & 7;
    if (pm == 3 && pos > 0) {
      uint amp = (rdo >> 10 & 0x3FF) * 10, volt = pos == 1 ? 5000u : 0;
      if (pos > 1) {
        ulong src = 0x10 | c << 16 | ((s[2] & 16) != 0 ? 0UL : 1UL) << 23 | 1UL << 34;
        var all = new List<byte>(Cmd(src | 3UL << 32));
        if (all.Count == 16) all.AddRange(Cmd(src | 4UL << 24 | 2UL << 32));
        var q = all.ToArray(); int at = (pos - 1) * 4;
        if (q.Length >= at + 4 && U32(q, at) >> 30 == 0) volt = (U32(q, at) >> 10 & 0x3FF) * 50;
      }
      p["live"] = (volt > 0 ? volt / 1000 + " V · " : "") + (amp / 1000.0).ToString("0.#") + " A";
      if (volt > 0) p["watt"] = volt * (double)amp / 1e6;
    } else if (pm == 4 || pm == 5) { p["live"] = pm == 4 ? "5 V · 1,5 A" : "5 V · 3 A"; p["watt"] = pm == 4 ? 7.5 : 15.0; }
    logs[c] = Log.ToString(start, Log.Length - start);
    if (DateTime.Now >= pause) cache[c] = new KeyValuePair<string, D>(sig, p);
    return p;
  }
}
