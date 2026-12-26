// AstLibra check watcher. Read-only, unless it is started with a multiplier: then it also writes proficiency, materials, coins and Force.
// Written for C# 5 so stock Windows PowerShell can compile it.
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
        public const uint QUERY = 0x0400, READ = 0x0010;
        public const uint WRITE = 0x0020 | 0x0008;          // only requested for the multiplier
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
        public static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buf, IntPtr size, out IntPtr written);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr VirtualQueryEx(IntPtr h, IntPtr addr, out MBI mbi, IntPtr len);
        [DllImport("kernel32.dll")]
        public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")]
        public static extern IntPtr GetStdHandle(int which);
        [DllImport("kernel32.dll")]
        public static extern bool GetConsoleMode(IntPtr h, out uint mode);
        [DllImport("kernel32.dll")]
        public static extern bool SetConsoleMode(IntPtr h, uint mode);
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

        static int multiplier = 1;

        public static void Run(string here, string saveFolder, string procName, int mastery)
        {
            multiplier = Math.Max(1, Math.Min(20, mastery));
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
            Say("AstLibra watcher, version 7 (" + (multiplier > 1 ? "everything x" + multiplier : "read-only") + ")   " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), ConsoleColor.Cyan);
            if (IntPtr.Size != 8) { Say("This needs 64-bit Windows PowerShell.", ConsoleColor.Red); return; }
            LoadItems(Path.Combine(here, "items.csv")); LoadEquipment(Path.Combine(here, "equipment.csv"));
            LoadNames(here);

            Process[] ps = Process.GetProcessesByName(procName);
            if (ps.Length == 0) { Say("AstLibra isn't running. Start the game, load your save, then run this again.", ConsoleColor.Red); return; }
            Process game = ps[0];
            handle = Native.OpenProcess(Native.QUERY | Native.READ | (multiplier > 1 ? Native.WRITE : 0), false, game.Id);
            if (handle == IntPtr.Zero)
            {
                Say("Windows refused access to the game (error " + Marshal.GetLastWin32Error() + ").", ConsoleColor.Red);
                Say("If the game runs as administrator, right-click Start Watcher.bat and choose Run as administrator.");
                return;
            }

            // Clicking in a console window normally freezes the program until a key is pressed, and Ctrl+C ends it.
            try
            {
                IntPtr input = Native.GetStdHandle(-10); uint mode;
                if (Native.GetConsoleMode(input, out mode)) Native.SetConsoleMode(input, (mode & ~0x0040u) | 0x0080u);
                Console.TreatControlCAsInput = true;
            }
            catch (IOException) { }

            string file = NewestSave(saveFolder); saves = saveFolder;
            Copy known = KnownPlace(game);
            if (known != null)
            {
                Say("Found the game's live data.", ConsoleColor.Green);
                if (file != null) StartGrow(game, ReadShared(file));
                Say("");
                Say("WATCHING. Go play. To add a note, click here, type it and press Enter.", ConsoleColor.Cyan);
                Say("To stop, close this window. The log is saved as it goes.");
                Say("");
                Watch(game, new List<Copy>(new Copy[] { known }));
                return;
            }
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
            Say("To stop, close this window. The log is saved as it goes.");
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

        // ---------- the version of the game this was made for ----------
        // Where everything is was worked out by comparing saves with the running game, so no searching is needed.
        const long LIVE = 0x1BD2944;
        static Copy KnownPlace(Process game)
        {
            purse = new FileInfo(game.MainModule.FileName).Length == ExeSize;
            if (!purse) { Say("This is a different version of the game, so its data has to be searched for.", ConsoleColor.Yellow); return null; }
            Copy c = new Copy(); c.Base = game.MainModule.BaseAddress.ToInt64() + LIVE; c.From = BODY_FROM; c.To = 0x36C0; c.What = "live game data";
            c.Map = new int[c.To - c.From];
            for (int i = 0; i < c.Map.Length; i++) { int o = c.From + i; c.Map[i] = o < 0x1F50 ? 0 : o < 0x2728 ? 12 : 24; }
            bool told = false;
            while (!game.HasExited)
            {
                byte[] b = new byte[c.To - c.From]; bool any = false;
                if (Grab(c, b)) for (int o = ITEMS; o < ITEMS + ITEM_N * 4; o += 4) if (I32(b, o - c.From) > 0) any = true;
                if (any) return c;
                if (!told) Say("Waiting for you to load a save...", ConsoleColor.Yellow);
                told = true; Thread.Sleep(500);
            }
            return null;
        }

        // ---------- Growth Tree ----------
        // The save keeps one bit per spot on the tree, 200 across. Try to find the same map in the running game.
        const int GROW = 0x36CC, ROW = 25, ROWS = 620;
        static string saves; static byte[] growSave; static long growAt; static int growStep, growPitch; static bool growTurned; static bool[] growLast;
        static DateTime growCheck = DateTime.MaxValue;
        static bool Spot(byte[] save, int x, int y) { return x >= 0 && x < ROW * 8 && y >= 0 && y < ROWS && (save[GROW + y * ROW + x / 8] >> (7 - x % 8) & 1) == 1; }
        static void StartGrow(Process game, byte[] save)
        {
            growSave = save;
            int size = game.MainModule.ModuleMemorySize; long mod = game.MainModule.BaseAddress.ToInt64();
            byte[] img = new byte[size];
            for (int o = 0; o < size; o += 4096)
            {
                byte[] part = new byte[Math.Min(4096, size - o)];
                if (Read(mod + o, part, part.Length)) Buffer.BlockCopy(part, 0, img, o, part.Length);
            }
            List<int[]> set = new List<int[]>(); int bx = 0, by = 0, best = 0;
            for (int y = 0; y < ROWS; y++) for (int x = 0; x < ROW * 8; x++) if (Spot(save, x, y)) set.Add(new int[] { x, y });
            if (set.Count < 40) { Say("Growth Tree: not enough bought yet to find it, so it is checked each time you save.", ConsoleColor.DarkGray); return; }
            // Both ways round: along a row, or down a column, whichever 32 spots in a line are busiest.
            foreach (bool turned in new bool[] { false, true })
            {
                best = 0;
                foreach (int[] p in set)
                {
                    int n = 0, gaps = 0; for (int i = 0; i < 32; i++) if (Spot(save, p[0] + (turned ? 0 : i), p[1] + (turned ? i : 0))) n++; else gaps++;
                    if (gaps >= 6 && n > best) { best = n; bx = p[0]; by = p[1]; }
                }
                if (best < 8) continue;
                foreach (int step in new int[] { 1, 2, 4 })
                    for (int a = 0; a + 32 * step < size; a += step == 1 ? 1 : step)
                    {
                        if (img[a] == 0) continue;
                        int k = 0; while (k < 32 && (img[a + k * step] != 0) == Spot(save, bx + (turned ? 0 : k), by + (turned ? k : 0))) k++;
                        if (k < 32) continue;
                        for (int pitch = 100; pitch <= 1000; pitch++)
                        {
                            long start = a - (long)(turned ? by : bx) * step - (long)(turned ? bx : by) * pitch * step; int good = 0, bad = 0;
                            foreach (int[] p in set)
                            {
                                long q = start + ((long)(turned ? p[1] : p[0]) + (long)(turned ? p[0] : p[1]) * pitch) * step;
                                if (q >= 0 && q < size && img[(int)q] != 0) good++; else if (++bad > set.Count / 50) break;
                            }
                            if (bad > set.Count / 50) continue;
                            growAt = mod + start; growStep = step; growPitch = pitch; growTurned = turned; growLast = GrowNow();
                            int lit = 0; if (growLast != null) foreach (bool b in growLast) if (b) lit++;
                            if (growLast == null || lit > set.Count + 60) { growLast = null; continue; }     // full of something else
                            Say("Growth Tree: found at program + 0x" + start.ToString("X") + ", step " + step + ", pitch " + pitch + (turned ? ", turned" : "") + ", " + lit + " of " + set.Count + " spots.", ConsoleColor.Green);
                            return;
                        }
                    }
            }
            Say("Growth Tree: " + set.Count + " spots in your save. It is checked each time you save.", ConsoleColor.DarkGray);
        }
        static bool[] GrowNow()
        {
            int lines = growTurned ? ROW * 8 : ROWS, across = growTurned ? ROWS : ROW * 8;
            byte[] raw = new byte[across * growStep]; bool[] v = new bool[ROW * 8 * ROWS];
            for (int l = 0; l < lines; l++)
            {
                if (!Read(growAt + (long)l * growPitch * growStep, raw, raw.Length)) return null;
                for (int i = 0; i < across; i++) if (raw[i * growStep] != 0) v[growTurned ? i * ROW * 8 + l : l * ROW * 8 + i] = true;
            }
            return v;
        }
        static int growTick;
        static void WatchGrow()
        {
            if (growSave == null) return;
            if (growLast != null && ++growTick % 3 == 0)
            {
                bool[] v = GrowNow(); if (v == null) return;
                List<string> s = new List<string>();
                for (int i = 0; i < v.Length; i++) if (v[i] != growLast[i]) s.Add((v[i] ? "+" : "-") + (i % (ROW * 8)) + "," + (i / (ROW * 8)));
                growLast = v; TellGrow(s, "");
            }
            if (DateTime.Now < growCheck) return;
            growCheck = DateTime.MaxValue;
            string f = NewestSave(saves); if (f == null) return;
            byte[] now = ReadShared(f); if (now.Length != SAVE_LEN) return;
            List<string> t = new List<string>();
            for (int y = 0; y < ROWS; y++) for (int x = 0; x < ROW * 8; x++) if (Spot(now, x, y) != Spot(growSave, x, y)) t.Add((Spot(now, x, y) ? "+" : "-") + x + "," + y);
            growSave = now; if (growLast == null) TellGrow(t, " since your last save");
        }
        static void TellGrow(List<string> s, string when)
        {
            if (s.Count > 0) Say(Now() + "  GROW" + when + " " + (s.Count <= 40 ? string.Join(" ", s.ToArray()) : s.Count + " spots changed: a save was probably loaded."), ConsoleColor.DarkGreen);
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
            purse = new FileInfo(game.MainModule.FileName).Length == ExeSize;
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
            foreach (Copy c in copies) if (c.Map != null) lastPurse = Purse(c);
            bool keys = true;
            while (true)
            {
                if (game.HasExited) { Say(Now() + "  The game closed. Stopping."); return; }
                foreach (Copy c in copies)
                {
                    byte[] now = new byte[c.Last.Length];
                    if (!Grab(c, now)) continue;
                    Compare(c, now, copies.Count > 1);
                    if (multiplier > 1 && c.Map != null) Boost(c, now);
                    c.Last = now;
                }
                WatchGrow();
                if (keys) { try { Notes(); } catch (InvalidOperationException) { keys = false; } }
                Thread.Sleep(150);
            }
        }

        // ---------- multiplier ----------
        const int PROF = 0x28B4, PROF_END = 0x2BA4;
        static readonly int[] Backups = { 4000, 8000, 12000, 16000 };   // the game undoes a change to just one copy
        static List<int> boosted = new List<int>(); static bool boostWarned;
        // Coins and Force are kept outside the block with everything else; these are measured from its start.
        public static long ExeSize = 13041152; static bool purse;
        const long COINS = 0xAF08E0 - 0x1BD2944, FORCE = 0x1BD2938 - 0x1BD2944;
        static int[] lastPurse;
        static readonly int[][] Materials = { new int[] {43,48}, new int[] {56,57}, new int[] {59,60}, new int[] {113,119}, new int[] {121,124},
            new int[] {134,134}, new int[] {145,149}, new int[] {156,164}, new int[] {219,219}, new int[] {222,222}, new int[] {224,225},
            new int[] {227,245}, new int[] {247,248},
            new int[] {10,10}, new int[] {16,16}, new int[] {18,18}, new int[] {29,35}, new int[] {38,40}, new int[] {125,125}, new int[] {130,130},
            new int[] {135,135}, new int[] {172,172}, new int[] {193,193}, new int[] {223,223}, new int[] {319,319},   // food
            new int[] {100,100}, new int[] {175,178} };   // Refining Kit, and what chest keys are made of
        // Everyday things that only make the log longer, unless something else happens at the same moment.
        static readonly List<int> Dull = new List<int>(new int[] { 11, 12, 28, 61, 62, 63, 69, 70, 71, 72, 73, 87, 88, 89, 90, 91, 92, 93, 179, 180, 250, 253, 256 });
        static bool Everyday(int id)
        {
            foreach (int[] m in Materials) if (id >= m[0] && id <= m[1]) return true;
            return Dull.Contains(id);
        }
        static readonly string[] Summons = { "Fire Dragon", "Soaring Bird", "", "", "", "Heavenly Mountain", "Stone Shield", "", "", "", "Cold Bullet", "", "", "", "",
            "Thunder Spear", "", "", "", "", "Wind Tiger", "", "", "", "", "Moonlight", "", "", "", "" };
        static int[] Purse(Copy c)
        {
            byte[] a = new byte[4], f = new byte[24];
            if (!purse || !Read(c.Base + COINS, a, 4) || !Read(c.Base + FORCE, f, 24)) return null;
            int[] v = new int[7]; v[0] = I32(a, 0); for (int i = 0; i < 6; i++) v[i + 1] = I32(f, i * 4); return v;
        }
        static void Put(long addr, int value) { IntPtr n; Native.WriteProcessMemory(handle, new IntPtr(addr), BitConverter.GetBytes(value), new IntPtr(4), out n); }
        static int More(int amount, int gain, int most) { return Math.Max(amount, (int)Math.Min((long)most, amount + (long)gain * (multiplier - 1))); }

        static void Boost(Copy c, byte[] now)
        {
            int[] had = lastPurse, have = Purse(c); lastPurse = have;
            if (I32(now, 0x27D8 - c.From) != I32(c.Last, 0x27D8 - c.From)) return;      // saved, or loaded a save
            for (int o = 0x2730; o < PROF; o += 4) if (I32(now, o - c.From) < I32(c.Last, o - c.From)) return;   // died: these only go up
            BoostDrops(c, now, had, have);
            BoostMastery(c, now);
        }

        static void BoostDrops(Copy c, byte[] now, int[] had, int[] have)
        {
            if (had != null && have != null)
                for (int i = 1; i < 7; i++) if (have[i] > had[i]) { have[i] = More(have[i], have[i] - had[i], 99999); Put(c.Base + FORCE + (i - 1) * 4, have[i]); First("Force"); }
            // Something used up at the same moment means a trade: buying, selling or crafting.
            if (had != null && have != null && have[0] < had[0]) return;
            for (int o = 0x96C; o < 0xDA4; o += 4) if (I32(now, o - c.From) < I32(c.Last, o - c.From)) return;
            for (int o = ITEMS; o < ITEMS + ITEM_N * 4; o += 4) if (I32(now, o - c.From) < I32(c.Last, o - c.From)) return;
            if (had != null && have != null && have[0] > had[0]) { have[0] = More(have[0], have[0] - had[0], 9999999); Put(c.Base + COINS, have[0]); First("coins"); }
            foreach (int[] m in Materials)
                for (int id = m[0]; id <= m[1]; id++)
                {
                    int at = ITEMS + id * 4 - c.From, isn = I32(now, at), gain = isn - I32(c.Last, at);
                    if (gain <= 0) continue;
                    isn = More(isn, gain, 999); Put(c.Base + ITEMS + id * 4 + c.Map[at], isn);
                    Buffer.BlockCopy(BitConverter.GetBytes(isn), 0, now, at, 4); First("materials");
                }
        }
        static List<string> firsts = new List<string>();
        static void First(string what)
        {
            if (firsts.Contains(what)) return;
            firsts.Add(what); Say(Now() + "  x" + multiplier + " is working for " + what, ConsoleColor.DarkGray);
        }

        static void BoostMastery(Copy c, byte[] now)
        {
            List<int> gains = new List<int>();
            for (int o = PROF; o < PROF_END; o += 4)
            {
                int was = I32(c.Last, o - c.From), isn = I32(now, o - c.From);
                if (isn >= 0 && isn < was) return;                                      // went back: a save was loaded
                if (was >= 0 && isn > was) gains.Add(o);
            }
            if (gains.Count == 0 || gains.Count > 3) return;                            // one weapon, shield and armor at most
            long start = c.Base + PROF + c.Map[PROF - c.From]; int size = PROF_END - PROF;
            byte[] main = new byte[size], copy = new byte[size]; bool same = false;
            for (int t = 0; t < 5 && !same; t++)
            {
                same = Read(start, main, size);
                foreach (int b in Backups) same = same && Read(start + b, copy, size) && Convert.ToBase64String(main) == Convert.ToBase64String(copy);
            }
            if (!same)
            {
                if (!boostWarned) Say(Now() + "  The mastery multiplier couldn't be applied to that kill.", ConsoleColor.DarkYellow);
                boostWarned = true; return;
            }
            foreach (int o in gains)
            {
                int was = I32(c.Last, o - c.From), isn = I32(now, o - c.From); IntPtr n;
                byte[] v = BitConverter.GetBytes(was + (isn - was) * multiplier);
                Native.WriteProcessMemory(handle, new IntPtr(start + o - PROF), v, new IntPtr(4), out n);
                foreach (int b in Backups) Native.WriteProcessMemory(handle, new IntPtr(start + o - PROF + b), v, new IntPtr(4), out n);
                Buffer.BlockCopy(v, 0, now, o - c.From, 4);
                if (!boosted.Contains(o)) { boosted.Add(o); Say(Now() + "  Mastery x" + multiplier + " is working for " + GearName(o) + ": " + was + " -> " + (was + (isn - was) * multiplier), ConsoleColor.DarkGray); }
            }
        }
        static string GearName(int o)
        {
            return o < 0x2A44 ? EquipName("weapon", (o - 0x28B4) / 4) : o < 0x2B0C ? EquipName("shield", (o - 0x2A44) / 4) : EquipName("armor", (o - 0x2B0C) / 4);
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

            found.Clear(); collect = c.Map != null; bool collect0 = collect; dull = true;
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
            if (found.Count > 0 && !(collect0 && dull)) Say(pre + string.Join("  |  ", found.ToArray()), found.Count > 1 ? ConsoleColor.Yellow : ConsoleColor.Green);
        }
        static List<string> found = new List<string>(); static bool collect, dull;
        static void Add(string pre, string text, ConsoleColor color) { if (!text.StartsWith("ITEM ") && !text.StartsWith("first time")) dull = false; if (collect) found.Add(text); else Say(pre + text, color); }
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
            if (o == 0x1FD6) return;                             // Growth Tree keys in hand
            if (In(o, 0x1074, 0x10EC)) { string n = Summons[(o - 0x1074) / 4]; Add(pre, "SUMMON " + (now == 0 ? "lost " : "learned ") + (n == "" ? "number " + (o - 0x1074) / 4 : n), ConsoleColor.Magenta); return; }
            if (In(o, 0x788, 0x794)) { Add(pre, "FREE SKILL " + (now == 0 ? "off" : KaronName(now)), ConsoleColor.Gray); return; }
            if (In(o, FLAGS, FLAGS_END)) { if (!Often(o, tag, 6)) Add(pre, "FLAG " + at + " " + change, ConsoleColor.Yellow); return; }
            if (In(o, ITEMS, ITEMS + ITEM_N * 4)) { int id = (o - ITEMS) / 4; if (!Everyday(id)) dull = false; Add(pre, "ITEM " + sign + ItemName(id) + " (id " + id + ")", ConsoleColor.Green); return; }
            if (In(o, 0x220C, 0x220C + ITEM_N)) { if (now == 1 && !Everyday(o - 0x220C)) Add(pre, "first time: " + ItemName(o - 0x220C), ConsoleColor.Gray); return; }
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
            if (o == 0x27D8) { growCheck = DateTime.Now.AddSeconds(2); Add(pre, "SAVED or LOADED (save number " + now + ")", ConsoleColor.DarkGray); return; }

            // Known bookkeeping: recent items, Libra, position, records, kill counts, arena scores
            if (In(o, 0x794, 0x96C) || In(o, 0x116C, 0x1180) || In(o, 0xDA4, 0xDD4) || In(o, 0x1BD0, 0x1EB0) || In(o, 0x2700, 0x28B4) || In(o, 0x2D00, 0x2E20)) return;
            // Anything unknown: only when it moves away from zero, and only the first time for each spot.
            if (was == 0 && !Often(o, tag, 1)) Add(pre, "new value " + at + " " + change, ConsoleColor.DarkGray);
        }
    }
}
