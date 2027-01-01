using System; using System.Collections.Generic; using System.Text; using Microsoft.Win32.SafeHandles;
using D = System.Collections.Generic.Dictionary<string, object>;
// USB-Buchsen und Geräte über die USB-Hubs von Windows
static class Usb {
  public static string Info = ""; public static List<D> A = new List<D>();
  static readonly string[] Speeds = { "1,5 Mbit/s", "12 Mbit/s", "480 Mbit/s", "5 Gbit/s+" };
  static byte[] Descriptor(SafeFileHandle h, int port, byte type, byte index, int len) {
    var q = new byte[12 + len]; q[0] = (byte)port; q[4] = 0x80; q[5] = 6; q[6] = index; q[7] = type; if (type == 3) { q[8] = 9; q[9] = 4; } q[10] = (byte)len;
    return U.Io(h, 0x220410, q) ? q : null;
  }
  public static List<string> Jacks(StringBuilder log) {
    var jacks = new SortedDictionary<string, string>(StringComparer.Ordinal); var a = new SortedDictionary<string, D>(StringComparer.Ordinal); var info = new StringBuilder();
    foreach (var hub in U.Interfaces("f18a0e88-c30c-11d0-8815-00a0c906bed8"))
      using (var h = U.Open(hub)) {
        var node = new byte[128]; if (h.IsInvalid || !U.Io(h, 0x220408, node)) continue;
        bool root = hub.IndexOf("ROOT_HUB", StringComparison.OrdinalIgnoreCase) >= 0;
        for (int port = 1; port <= node[6]; port++) {
          var p = new byte[1024]; p[0] = (byte)port; if (!U.Io(h, 0x220458, p)) continue;
          var c = new byte[1024]; c[0] = (byte)port;
          bool on = U.Io(h, 0x220448, c) && BitConverter.ToInt32(c, 31) == 1, typeC = (p[8] & 8) != 0, user = (p[8] & 1) != 0;
          int cp = BitConverter.ToUInt16(p, 14);
          string key = Name(hub) + "|" + port.ToString("000");
          if (user || on) log.AppendLine("USB " + key + " typeC=" + typeC + " user=" + user + " on=" + on + " companion=" + cp);
          string name = "USB", id = null, speed = on ? Speeds[c[23] & 3] : null, ver = c[7] + "." + (c[6] >> 4);
          if (on) {
            var q = c[19] != 0 ? Descriptor(h, port, 3, c[19], 255) : null;
            if (q != null && q[12] > 2) name = Encoding.Unicode.GetString(q, 14, q[12] - 2);
            id = BitConverter.ToUInt16(c, 12).ToString("X4") + ":" + BitConverter.ToUInt16(c, 14).ToString("X4");
            if (c[24] == 0) info.AppendLine(name + "  ·  ID " + id + "  ·  USB " + ver + "  ·  " + speed + (typeC ? "  ·  USB-C" : ""));
          }
          int? ma = null; if (on) { var cfg = Descriptor(h, port, 2, 0, 9); if (cfg != null) ma = cfg[20] * (c[23] == 3 ? 8 : 2); }
          if (!typeC && !(user && root)) continue;
          if (cp != 0) {
            var other = Name(Encoding.Unicode.GetString(p, 16, 1000).Split(new[] { '\0' })[0]) + "|" + cp.ToString("000");
            if (string.CompareOrdinal(other, key) < 0) key = other;
          }
          if (typeC) { string old; if (!jacks.TryGetValue(key, out old) || old == null) jacks[key] = on ? speed + "|" + ma + "|" + name : null; continue; }
          D d; if (!a.TryGetValue(key, out d)) a[key] = d = new D { { "connected", false }, { "port", "USB 2.0" } };
          if (cp != 0) d["port"] = "USB 3.x";
          if (!on) continue;
          d["connected"] = true; d["name"] = name; d["speed"] = speed; d["ver"] = "USB " + ver; d["id"] = id;
          if (ma != null) d["ma"] = ma.Value;
        }
      }
    Info = info.ToString(); A = new List<D>(a.Values); return new List<string>(jacks.Values);
  }
  static string Name(string s) { return s.Replace(@"\\?\", "").Replace(@"\??\", "").ToUpperInvariant(); }
}
