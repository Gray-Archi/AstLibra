// AstLibra check watcher - READ ONLY. Written for C# 5 so stock Windows PowerShell can compile it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AstWatch
{
    static class Native
    {
        public const uint QUERY = 0x0400, READ = 0x0010;   // no write or "all access" rights requested
        [StructLayout(LayoutKind.Sequential)]
        public struct MBI
        {
            public IntPtr BaseAddress; public IntPtr AllocationBase; public uint AllocationProtect; public uint Pad1;
            public IntPtr RegionSize; public uint State; public uint Protect; public uint Type; public uint Pad2;
        }
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, IntPtr size, out IntPtr read);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr VirtualQueryEx(IntPtr h, IntPtr addr, out MBI mbi, IntPtr len);
        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr h);
    }

    // A piece of the save file. We look for the same bytes in the running game.
    class Table
    {
        public string Name; public int Start, Len;
        public Table(string n, int s, int l) { Name = n; Start = s; Len = l; }
    }

    // One place in memory that matched. Save offset X lives at Base + X for offsets in [From, To).
    class Copy
    {
        public long Base; public int From, To; public string What;
        public byte[] Last; public char Tag; public int[] Map; public string Notes = "";
    }

    public static class Program
    {
        const int SAVE_LEN = 29940;
        const int BODY_FROM = 0x600, BODY_TO = 0x7360;      // the part of the save we watch
        const int FLAGS = 0x1F50, FLAGS_END = 0x220C;
        const int ITEMS = 0x12CC, ITEM_N = 0x142;

        static IntPtr handle;
        static StreamWriter log;
        static Dictionary<int, string> itemNames = new Dictionary<int, string>();
        static Dictionary<int, int> changeCount = new Dictionary<int, int>();
        static StringBuilder typed = new StringBuilder();

        static void Say(string s, ConsoleColor c)
        {
            Console.ForegroundColor = c; Console.WriteLine(s); Console.ResetColor();
            if (log != null) { log.WriteLine(s); log.Flush(); }
        }
        static void Say(string s) { Say(s, ConsoleColor.Gray); }
        static string Now() { return DateTime.Now.ToString("HH:mm:ss"); }

        public static void Run(string here, string saveFolder, string procName)
        {
            string logPath = Path.Combine(here, "watch_log_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt");
            log = new StreamWriter(logPath, false, new UTF8Encoding(false));
            try { Inner(here, saveFolder, procName); }
            finally
            {
                if (handle != IntPtr.Zero) Native.CloseHandle(handle);
                handle = IntPtr.Zero;
                Console.WriteLine(); Console.WriteLine("Log saved as: " + Path.GetFileName(logPath));
                log.Dispose(); log = null;
            }
        }

        static void Inner(string here, string saveFolder, string procName)
        {
            Say("AstLibra watcher, version 4 (read-only)   " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), ConsoleColor.Cyan);
            if (IntPtr.Size != 8) { Say("This needs 64-bit Windows PowerShell.", ConsoleColor.Red); return; }
            LoadItems(Path.Combine(here, "items.csv")); LoadEquipment(Path.Combine(here, "equipment.csv"));
            LoadNames(here);

            Process[] ps = Process.GetProcessesByName(procName);
            if (ps.Length == 0) { Say("AstLibra isn't running. Start the game, load your save, then run this again.", ConsoleColor.Red); return; }
            Process game = ps[0];
            handle = Native.OpenProcess(Native.QUERY | Native.READ, false, game.Id);
            if (handle == IntPtr.Zero)
            {
                Say("Windows refused read access to the game (error " + Marshal.GetLastWin32Error() + ").", ConsoleColor.Red);
                Say("If the game runs as administrator, right-click Start Watcher.bat and choose Run as administrator.");
                return;
            }

            string file = NewestSave(saveFolder);
            if (file == null) { Say("No SAVE_####.DAT file found in " + saveFolder, ConsoleColor.Red); return; }
            byte[] save = ReadShared(file);
            Say("Comparing the game with " + Path.GetFileName(file) + ", saved " + File.GetLastWriteTime(file).ToString("yyyy-MM-dd HH:mm:ss"));
            Say("Searching the game's memory. This can take a minute...");

            List<Copy> copies = LocateLive(game, save);
            if (copies.Count == 0)
            {
                Say("Didn't find the live data in the usual place, so searching everywhere...");
                copies = Locate(save);
            }
            if (copies.Count == 0)
            {
                Say("Couldn't find the save data in memory.", ConsoleColor.Red);
                Say("Save in the game, don't pick anything up, and run this again right away.");
                Say("If it fails twice, send this log anyway. It's still a useful answer.");
                return;
            }
            for (int i = 0; i < copies.Count; i++)
            {
                copies[i].Tag = (char)('A' + i);
                Say("Found copy " + copies[i].Tag + ": " + copies[i].What + " at 0x" + copies[i].Base.ToString("X"), ConsoleColor.Green);
                if (copies[i].Notes != "") Say(copies[i].Notes.TrimEnd('\n'));
            }
            Say("");
            Say("WATCHING. Go play. To add a note, click here, type it and press Enter.", ConsoleColor.Cyan);
            Say("Close this window or press Ctrl+C to stop. The log is saved as it goes.");
            Say("");
            Watch(game, copies);
        }

        // ---------- setup ----------
        static void LoadItems(string path)
        {
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path))
            {
                int c = line.IndexOf(',');
                if (c < 3 || !line.StartsWith("0x")) continue;
                itemNames[Convert.ToInt32(line.Substring(2, c - 2), 16)] = line.Substring(c + 1).Trim();
            }
        }
        static Dictionary<string, string> equipNames = new Dictionary<string, string>();
        static void LoadEquipment(string path)
        {
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path))
            {
                string[] p = line.Split(new char[] { ',' }, 3);
                if (p.Length == 3) equipNames[p[0] + p[1]] = p[2].Trim();
            }
        }
        static Dictionary<int, string> karonNames = new Dictionary<int, string>();
        static List<string[]> arena = new List<string[]>();
        static void LoadNames(string here)
        {
            string k = Path.Combine(here, "karon.csv"), a = Path.Combine(here, "arena.csv");
            if (File.Exists(k)) foreach (string line in File.ReadAllLines(k))
            {
                int c = line.IndexOf(','), id;
                if (c > 0 && int.TryParse(line.Substring(0, c), out id)) karonNames[id] = line.Substring(c + 1).Trim();
            }
            if (File.Exists(a)) foreach (string line in File.ReadAllLines(a)) if (line.Contains("|")) arena.Add(line.Trim().Split('|'));
        }
        static string KaronName(int id) { string n; return karonNames.TryGetValue(id, out n) ? n : "slot " + id; }
        // Which fight each bit stands for is still a guess, so the raw bit number is always shown too.
        static string ArenaText(int cup, int was, int now)
        {
            string s = "";
            for (int b = 0; b < 8; b++)
            {
                if (((was ^ now) >> b & 1) == 0) continue;
                string f = cup < arena.Count && b + 1 < arena[cup].Length ? arena[cup][b + 1] : "?";
                s += (s == "" ? "" : ", ") + ((now >> b & 1) == 1 ? "won" : "undone") + " bit " + b + ", expected: " + f;
            }
            return "ARENA " + (cup < arena.Count ? arena[cup][0] : "cup " + (cup + 1)) + ": " + s;
        }
        static string EquipName(string kind, int id)
        {
            string n;
            return kind + " " + id + (equipNames.TryGetValue(kind + id, out n) ? " (" + n + ")" : "");
        }
        static string ItemName(int id)
        {
            string n;
            if (itemNames.TryGetValue(id, out n) && !n.StartsWith("unk_")) return n;
            return "unknown item " + id;
        }
        static string NewestSave(string folder)
        {
            if (!Directory.Exists(folder)) return null;
            string best = null; DateTime t = DateTime.MinValue;
            foreach (string f in Directory.GetFiles(folder, "SAVE_*.DAT"))
            {
                if (Path.GetFileName(f).ToUpperInvariant().Contains("GAIDEN")) continue;
                if (new FileInfo(f).Length != SAVE_LEN) continue;
                DateTime w = File.GetLastWriteTime(f);
                if (w > t) { t = w; best = f; }
            }
            return best;
        }
        static byte[] ReadShared(string f)
        {
            using (FileStream s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                byte[] b = new byte[s.Length]; int got = 0;
                while (got < b.Length) { int n = s.Read(b, got, b.Length - got); if (n <= 0) break; got += n; }
                return b;
            }
        }

        // ---------- memory search ----------
        static bool Read(long addr, byte[] buf, int len)
        {
            IntPtr got;
            return Native.ReadProcessMemory(handle, new IntPtr(addr), buf, new IntPtr(len), out got) && got.ToInt64() == len;
        }

        // The running game keeps its live data inside ASTLIBRA.exe's own memory, in the same order as the
        // save file but with a few padding bytes added here and there. Find the item counts first, then
        // line up each of the other tables near where it should be.
        static List<Copy> LocateLive(Process game, byte[] save)
        {
            List<Copy> res = new List<Copy>();
            long mod = game.MainModule.BaseAddress.ToInt64(); int size = game.MainModule.ModuleMemorySize;
            Say("Game program: base 0x" + mod.ToString("X") + ", size 0x" + size.ToString("X") + ", file " + new FileInfo(game.MainModule.FileName).Length + " bytes");
            byte[] img = new byte[size];
            IntPtr mbiLen = new IntPtr(Marshal.SizeOf(typeof(Native.MBI)));
            for (long a = mod; a < mod + size; )
            {
                Native.MBI m;
                if (Native.VirtualQueryEx(handle, new IntPtr(a), out m, mbiLen) == IntPtr.Zero) break;
                long end = Math.Min(m.BaseAddress.ToInt64() + m.RegionSize.ToInt64(), mod + size);
                if (end <= a) break;
                if (m.State == 0x1000 && (m.Protect & 0xCC) != 0 && (m.Protect & 0x100) == 0)
                    for (long q = a; q < end; q += 0x100000)
                    {
                        byte[] part = new byte[(int)Math.Min(0x100000, end - q)];
                        if (Read(q, part, part.Length)) Buffer.BlockCopy(part, 0, img, (int)(q - mod), part.Length);
                    }
                a = end;
            }
            List<long> hits = new List<long>();
            Search(save, new Table("item counts", ITEMS, ITEM_N * 4), img, size, 0, size, hits);
            foreach (long b in hits)
            {
                if (b < 0 || b + BODY_TO + 0x200 > size) continue;
                if (Encoding.ASCII.GetString(img, (int)b, 8) == "ALBR_SAV") continue;   // a loaded save file, not live data
                Copy c = new Copy(); c.Base = mod + b; c.From = BODY_FROM; c.To = 0x36C0;
                c.What = "live game data (program + 0x" + b.ToString("X") + ")";
                Table[] parts = {
                    new Table("Karon skills", 0x608, 0x180), new Table("owned equipment", 0x96C, 0x438),
                    new Table("item counts", ITEMS, ITEM_N * 4), new Table("event flags", FLAGS, FLAGS_END - FLAGS),
                    new Table("items discovered", 0x220C, ITEM_N), new Table("weapon mastery", 0x28B4, 0x190),
                    new Table("shield mastery", 0x2A44, 0xC8), new Table("armor mastery", 0x2B0C, 0x98),
                    new Table("formulas", 0x2BA4, 0x11C) };
                c.Map = new int[0x36C0 - BODY_FROM];
                int itemsAt = 2; int[] delta = new int[parts.Length]; bool[] sure = new bool[parts.Length];
                for (int step = 0; step < parts.Length; step++)
                {
                    // work outwards from the item counts: 2,3,4,...,8 then 1,0
                    int k = step <= 6 ? itemsAt + step : 8 - step;
                    int near = k == itemsAt ? 0 : (k > itemsAt ? delta[k - 1] : delta[k + 1]);
                    delta[k] = near;
                    for (int d = 0; d <= 256 && !sure[k]; d++)
                        for (int sg = 1; sg >= -1; sg -= 2)
                        {
                            if (!Same(save, parts[k], img, b + near + sg * d)) continue;
                            delta[k] = near + sg * d; sure[k] = true; break;
                        }
                    c.Notes += "   " + parts[k].Name + ": " + (sure[k] ? "lined up, shift " + delta[k] : "not confirmed, assuming shift " + near) + "\n";
                }
                for (int i = 0; i < c.Map.Length; i++)
                {
                    int o = BODY_FROM + i, k = 0;
                    while (k + 1 < parts.Length && parts[k + 1].Start <= o) k++;
                    c.Map[i] = o >= 0x2728 && o < 0x28B4 ? delta[5] : delta[k];   // battle records sit with the mastery tables
                }
                res.Add(c);
            }
            return res;
        }
        // Exact match of one table at one spot. A table with nothing in it can't be confirmed.
        static bool Same(byte[] save, Table t, byte[] img, long b)
        {
            if (b + t.Start < 0 || b + t.Start + t.Len > img.Length) return false;
            bool any = false;
            for (int i = 0; i < t.Len; i++)
            {
                if (img[b + t.Start + i] != save[t.Start + i]) return false;
                if (save[t.Start + i] != 0) any = true;
            }
            return any;
        }
        static bool Grab(Copy c, byte[] dst)
        {
            if (c.Map == null) return Read(c.Base + c.From, dst, dst.Length);
            byte[] raw = new byte[dst.Length + 0x400];
            if (!Read(c.Base + c.From - 0x200, raw, raw.Length)) return false;
            for (int i = 0; i < dst.Length; i++)
            {
                int q = 0x200 + i + c.Map[i];
                dst[i] = q >= 0 && q < raw.Length ? raw[q] : (byte)0;
            }
            return true;
        }

        static List<Copy> Locate(byte[] save)
        {
            Table[] tables = {
                new Table("event flags", FLAGS, FLAGS_END - FLAGS),
                new Table("item counts", ITEMS, ITEM_N * 4),
                new Table("item discovered list", 0x220C, ITEM_N)
            };
            List<long>[] hits = new List<long>[tables.Length];
            for (int i = 0; i < hits.Length; i++) hits[i] = new List<long>();

            long addr = 0x10000; long scanned = 0;
            IntPtr mbiLen = new IntPtr(Marshal.SizeOf(typeof(Native.MBI)));
            const int CH = 4 * 1024 * 1024, OV = 4096;
            byte[] buf = new byte[CH + OV];
            while (addr < 0x7FFFFFFF0000L)
            {
                Native.MBI m;
                if (Native.VirtualQueryEx(handle, new IntPtr(addr), out m, mbiLen) == IntPtr.Zero) break;
                long rb = m.BaseAddress.ToInt64(), rs = m.RegionSize.ToInt64();
                if (rs <= 0) break;
                bool writable = (m.Protect & 0xCC) != 0 && (m.Protect & 0x100) == 0;
                if (m.State == 0x1000 && writable && m.Type != 0x40000)
                {
                    for (long o = 0; o < rs; o += CH)
                    {
                        int len = (int)Math.Min((long)(CH + OV), rs - o);
                        if (!Read(rb + o, buf, len)) continue;
                        scanned += Math.Min(CH, len);
                        for (int t = 0; t < tables.Length; t++) Search(save, tables[t], buf, len, rb + o, CH, hits[t]);
                    }
                }
                addr = rb + rs;
            }
            Say("Searched " + (scanned / 1048576) + " MB. Matches: flags " + hits[0].Count + ", item counts " + hits[1].Count + ", discovered " + hits[2].Count + ".");

            // Is the whole save laid out in one piece at any of these places?
            List<Copy> res = new List<Copy>(); List<long> seen = new List<long>();
            byte[] body = new byte[BODY_TO - BODY_FROM];
            for (int t = 0; t < tables.Length; t++)
                foreach (long b in hits[t])
                {
                    if (seen.Contains(b)) continue;
                    seen.Add(b);
                    if (!Read(b + BODY_FROM, body, body.Length)) continue;
                    int want = 0, ok = 0;
                    for (int i = 0; i < body.Length; i++)
                        if (save[BODY_FROM + i] != 0) { want++; if (body[i] == save[BODY_FROM + i]) ok++; }
                    if (want > 0 && ok * 100 >= want * 80 && res.Count < 8)
                    {
                        Copy c = new Copy(); c.Base = b; c.From = BODY_FROM; c.To = BODY_TO;
                        c.What = "whole save (" + (ok * 100 / want) + "% match)"; res.Add(c);
                    }
                }
            // Otherwise watch the separate tables on their own.
            for (int t = 0; t < tables.Length; t++)
                foreach (long b in hits[t])
                {
                    bool covered = false;
                    foreach (Copy r in res) if (r.Base == b) covered = true;
                    if (covered || res.Count >= 16) continue;
                    Copy c = new Copy(); c.Base = b; c.From = tables[t].Start; c.To = tables[t].Start + tables[t].Len;
                    c.What = tables[t].Name + " only"; res.Add(c);
                }
            return res;
        }

        // Exact search for one table. Anchored on its first non-zero byte so empty memory never matches.
        static void Search(byte[] save, Table t, byte[] buf, int len, long bufAddr, int limit, List<long> hits)
        {
            int a = -1, nz = 0;
            for (int i = 0; i < t.Len; i++) if (save[t.Start + i] != 0) { nz++; if (a < 0) a = i; }
            if (nz < 3) return;                         // too empty to recognise safely
            byte first = save[t.Start + a];
            int p = a;
            while (hits.Count < 40)
            {
                if (p >= len) return;
                p = Array.IndexOf(buf, first, p, len - p);
                if (p < 0) return;
                int s = p - a;
                p++;
                if (s >= limit || s + t.Len > len) return;
                int k = a;
                while (k < t.Len && buf[s + k] == save[t.Start + k]) k++;
                if (k < t.Len) continue;
                int z = 0;
                while (z < a && buf[s + z] == 0) z++;
                if (z < a) continue;
                hits.Add(bufAddr + s - t.Start);
            }
        }

        // ---------- watching ----------
        static void Watch(Process game, List<Copy> copies)
        {
            foreach (Copy c in copies) { c.Last = new byte[c.To - c.From]; Grab(c, c.Last); }
            bool keys = true;
            while (true)
            {
                if (game.HasExited) { Say(Now() + "  The game closed. Stopping."); return; }
                foreach (Copy c in copies)
                {
                    byte[] now = new byte[c.Last.Length];
                    if (!Grab(c, now)) continue;
                    Compare(c, now, copies.Count > 1);
                    c.Last = now;
                }
                if (keys) { try { Notes(); } catch (InvalidOperationException) { keys = false; } }
                Thread.Sleep(150);
            }
        }

        static void Notes()
        {
            while (Console.KeyAvailable)
            {
                ConsoleKeyInfo k = Console.ReadKey(true);
                if (k.Key == ConsoleKey.Enter)
                {
                    Console.WriteLine();
                    if (typed.Length > 0) Say(Now() + "  NOTE: " + typed.ToString(), ConsoleColor.White);
                    typed.Length = 0;
                }
                else if (k.Key == ConsoleKey.Backspace) { if (typed.Length > 0) { typed.Length--; Console.Write("\b \b"); } }
                else if (k.KeyChar >= ' ') { typed.Append(k.KeyChar); Console.Write(k.KeyChar); }
            }
        }

        static int I32(byte[] b, int i) { return BitConverter.ToInt32(b, i); }
        static bool In(int o, int from, int to) { return o >= from && o < to; }

        static void Compare(Copy c, byte[] now, bool tag)
        {
            // Loading a different save changes nearly everything at once: say so instead of listing it all.
            int diff = 0;
            for (int i = 0; i < now.Length; i++) if (now[i] != c.Last[i]) diff++;
            if (diff == 0) return;
            string pre = Now() + (tag ? " [" + c.Tag + "]" : "") + "  ";
            if (diff > 400) 
            {
                Say(pre + "Large change (" + diff + " bytes): a save was probably loaded.", ConsoleColor.DarkYellow);
                // After a death only a few flags and items roll back, so those are still worth listing.
                List<int> f = new List<int>();
                for (int o = Math.Max(FLAGS, c.From); o < Math.Min(FLAGS_END, c.To); o++) if (now[o - c.From] != c.Last[o - c.From]) f.Add(o);
                if (f.Count <= 25) foreach (int o in f) Report(pre, c.Tag, o, c.Last[o - c.From], now[o - c.From]);
                List<int> it = new List<int>();
                for (int o = ITEMS; o < ITEMS + ITEM_N * 4; o += 4) if (o >= c.From && o + 4 <= c.To && I32(now, o - c.From) != I32(c.Last, o - c.From)) it.Add(o);
                if (it.Count <= 25) foreach (int o in it) Report(pre, c.Tag, o, I32(c.Last, o - c.From), I32(now, o - c.From));
                return;
            }

            found.Clear(); collect = c.Map != null;
            for (int i = 0; i < now.Length; )
            {
                int o = c.From + i;
                bool bytes = In(o, FLAGS, 0x2728);              // this part is stored one byte per value
                if (bytes || i + 4 > now.Length)
                {
                    if (now[i] != c.Last[i]) Report(pre, c.Tag, o, c.Last[i], now[i]);
                    i++;
                }
                else
                {
                    int was = I32(c.Last, i), isn = I32(now, i);
                    if (was != isn) Report(pre, c.Tag, o, was, isn);
                    i += 4;
                }
            }
            collect = false;
            // Things that happen in the same moment belong together, so they go on one line.
            if (found.Count > 0) Say(pre + string.Join("  |  ", found.ToArray()), found.Count > 1 ? ConsoleColor.Yellow : ConsoleColor.Green);
        }
        static List<string> found = new List<string>(); static bool collect;
        static void Add(string pre, string text, ConsoleColor color) { if (collect) found.Add(text); else Say(pre + text, color); }
        static bool Often(int o, char tag, int limit)
        {
            int key = o * 32 + (tag - 'A'), n;
            changeCount.TryGetValue(key, out n); changeCount[key] = ++n;
            return n > limit;
        }

        static void Report(string pre, char tag, int o, int was, int now)
        {
            string change = was + " -> " + now, at = "0x" + o.ToString("X4"); int d = now - was;
            string sign = (d > 0 ? "+" : "") + d + " ";
            if (In(o, 0x203F, 0x2048)) { Add(pre, ArenaText(o - 0x203F, was, now), ConsoleColor.Yellow); return; }
            if (o == 0x20FF) { Add(pre, "GACHA pull " + now, ConsoleColor.Yellow); return; }
            if (In(o, FLAGS, FLAGS_END)) { if (!Often(o, tag, 6)) Add(pre, "FLAG " + at + " " + change, ConsoleColor.Yellow); return; }
            if (In(o, ITEMS, ITEMS + ITEM_N * 4)) { int id = (o - ITEMS) / 4; Add(pre, "ITEM " + sign + ItemName(id) + " (id " + id + ")", ConsoleColor.Green); return; }
            if (In(o, 0x220C, 0x220C + ITEM_N)) { if (now == 1) Add(pre, "first time: " + ItemName(o - 0x220C), ConsoleColor.Gray); return; }
            if (In(o, 0x608, 0x788)) { if (was == 0 || now == 0) Add(pre, "KARON " + (now == 0 ? "lost " : "learned ") + KaronName((o - 0x608) / 4), ConsoleColor.Magenta); return; }
            if (In(o, 0x96C, 0xAFC)) { Add(pre, "EQUIP " + sign + EquipName("weapon", (o - 0x96C) / 4), ConsoleColor.Green); return; }
            if (In(o, 0xAFC, 0xBC4)) { Add(pre, "EQUIP " + sign + EquipName("shield", (o - 0xAFC) / 4), ConsoleColor.Green); return; }
            if (In(o, 0xBC4, 0xC64)) { Add(pre, "EQUIP " + sign + EquipName("armor", (o - 0xBC4) / 4), ConsoleColor.Green); return; }
            if (In(o, 0xC64, 0xDA4)) { Add(pre, "EQUIP " + sign + EquipName("accessory", (o - 0xC64) / 4), ConsoleColor.Green); return; }
            if (In(o, 0x28B4, 0x2BA4))
            {
                if (now != -77) return;                         // ordinary proficiency gain
                Add(pre, "MASTERED " + (o < 0x2A44 ? EquipName("weapon", (o - 0x28B4) / 4) : o < 0x2B0C ? EquipName("shield", (o - 0x2A44) / 4) : EquipName("armor", (o - 0x2B0C) / 4)), ConsoleColor.Magenta);
                return;
            }
            if (In(o, 0x2BD4, 0x2CC0)) { Add(pre, "FORMULA? " + at + " " + change, ConsoleColor.Magenta); return; }
            if (o == 0x27D8) { Add(pre, "SAVED or LOADED (save number " + now + ")", ConsoleColor.DarkGray); return; }

            // Known bookkeeping: recent items, Libra, position, records, kill counts, arena scores
            if (In(o, 0x7DC, 0x96C) || In(o, 0xDA4, 0xDD4) || In(o, 0x1BD0, 0x1EB0) || In(o, 0x2700, 0x28B4) || In(o, 0x2D00, 0x2E20)) return;
            // Anything unknown: only when it moves away from zero, and only the first time for each spot.
            if (was == 0 && !Often(o, tag, 1)) Add(pre, "new value " + at + " " + change, ConsoleColor.DarkGray);
        }
    }
}
