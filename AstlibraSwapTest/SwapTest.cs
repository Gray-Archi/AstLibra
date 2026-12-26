// AstLibra swap test. Unlike the watcher, this one DOES write to the running game:
//   - item counts and the "item discovered" list
//   - one unused item slot (id 399), used as the "items received so far" counter
// It never touches save files. C# 5, so stock Windows PowerShell can compile it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AstSwap
{
    public static class Program
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadProcessMemory(IntPtr h, IntPtr addr, byte[] buf, IntPtr size, out IntPtr n);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteProcessMemory(IntPtr h, IntPtr addr, byte[] buf, IntPtr size, out IntPtr n);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);

        // Offsets from the start of the live data (save file offset + padding found by the watcher)
        const int ITEMS = 0x12CC, ITEM_MAX = 0x142, COUNTER = 399;
        const int FLAG_SHIFT = 12, SEEN = 0x220C + 12, SAVES = 0x27D8 + 24;
        const int LO = 0x12CC, HI = 0x2900;                  // the block we read each time

        class Check { public string Name; public int Flag, GiveId; public string GiveName; }
        static Check[] checks = {
            new Check { Name = "Chest: copper keys", Flag = 0x1F54, GiveId = 0x10, GiveName = "Egg" },
            new Check { Name = "Chest: Magical Crystal", Flag = 0x1F53, GiveId = 0x0F, GiveName = "Bread" },
            new Check { Name = "Shiny: Pekkochira Drops", Flag = 0x21F1, GiveId = 0x24, GiveName = "Chocolate" } };

        static IntPtr h; static long live; static StreamWriter log;
        static void Say(string s, ConsoleColor c)
        {
            string l = DateTime.Now.ToString("HH:mm:ss.fff") + "  " + s;
            Console.ForegroundColor = c; Console.WriteLine(l); Console.ResetColor(); log.WriteLine(l); log.Flush();
        }
        static void Say(string s) { Say(s, ConsoleColor.Gray); }
        static byte[] Block()
        {
            byte[] b = new byte[HI - LO]; IntPtr n;
            return ReadProcessMemory(h, new IntPtr(live + LO), b, new IntPtr(b.Length), out n) && n.ToInt64() == b.Length ? b : null;
        }
        static int Int(byte[] b, int off) { return BitConverter.ToInt32(b, off - LO); }
        static int Count(byte[] b, int id) { return Int(b, ITEMS + id * 4); }
        static bool Put(int off, byte[] v)
        {
            IntPtr n; bool ok = WriteProcessMemory(h, new IntPtr(live + off), v, new IntPtr(v.Length), out n);
            if (!ok) Say("Write failed, error " + Marshal.GetLastWin32Error(), ConsoleColor.Red);
            return ok;
        }
        static void SetCount(int id, int v) { Put(ITEMS + id * 4, BitConverter.GetBytes(v)); }

        public static void Run(string here, string proc, long rva, long exeSize)
        {
            log = new StreamWriter(Path.Combine(here, "swap_log_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt"), false, new UTF8Encoding(false));
            try { Inner(here, proc, rva, exeSize); }
            finally { if (h != IntPtr.Zero) CloseHandle(h); h = IntPtr.Zero; log.Dispose(); }
        }

        static void Inner(string here, string proc, long rva, long exeSize)
        {
            Say("AstLibra swap test, version 1. This one changes items in the running game.", ConsoleColor.Cyan);
            Process[] ps = Process.GetProcessesByName(proc);
            if (ps.Length == 0) { Say("AstLibra isn't running. Load your test save first.", ConsoleColor.Red); return; }
            Process game = ps[0];
            long len = new FileInfo(game.MainModule.FileName).Length;
            if (len != exeSize) { Say("This is a different version of the game (" + len + " bytes), so the locations may be wrong. Stopping.", ConsoleColor.Red); return; }
            h = OpenProcess(0x0400 | 0x0010 | 0x0020 | 0x0008, false, game.Id);   // query, read, write
            if (h == IntPtr.Zero) { Say("Windows refused access (error " + Marshal.GetLastWin32Error() + ").", ConsoleColor.Red); return; }
            live = game.MainModule.BaseAddress.ToInt64() + rva;

            byte[] was = Block();
            if (was == null) { Say("Couldn't read the game.", ConsoleColor.Red); return; }
            int owned = 0;
            for (int i = 0; i < ITEM_MAX; i++) { int c = Count(was, i); if (c < 0 || c > 9999) { Say("Item data doesn't look right. Stopping without changing anything.", ConsoleColor.Red); return; } if (c > 0) owned++; }
            if (owned == 0) { Say("No items found. Load your test save first, then run this again.", ConsoleColor.Red); return; }

            // Stand-in for the Archipelago server: the ordered list of items this player has been sent.
            string listPath = Path.Combine(here, "pretend_server.txt");
            List<Check> sent = new List<Check>();
            if (File.Exists(listPath)) foreach (string l in File.ReadAllLines(listPath)) foreach (Check c in checks) if (c.Name == l.Trim()) sent.Add(c);
            Say("Ready. The pretend server has sent " + sent.Count + " item(s). This save has received " + Count(was, COUNTER) + ".", ConsoleColor.Cyan);
            Say("RUNNING. Go open the chest. Press Ctrl+C or close this window to stop.", ConsoleColor.Cyan);

            // recent item gains and check flags, so the two can be matched even if they land a moment apart
            List<KeyValuePair<DateTime, int[]>> gains = new List<KeyValuePair<DateTime, int[]>>();
            DateTime takeUntil = DateTime.MinValue; bool taken = true; Check open = null;
            DateTime behindSince = DateTime.MaxValue;
            while (true)
            {
                Thread.Sleep(15);
                if (game.HasExited) { Say("The game closed. Stopping."); return; }
                byte[] now = Block(); if (now == null) continue;
                DateTime t = DateTime.UtcNow;
                bool loaded = Int(now, SAVES) != Int(was, SAVES);         // a save or load happened in this step
                if (loaded) { gains.Clear(); taken = true; }

                if (!loaded)
                    for (int i = 0; i < ITEM_MAX; i++)
                    {
                        int d = Count(now, i) - Count(was, i);
                        if (d > 0) gains.Add(new KeyValuePair<DateTime, int[]>(t, new int[] { i, d, was[SEEN + i - LO] }));
                    }
                gains.RemoveAll(delegate(KeyValuePair<DateTime, int[]> g) { return (t - g.Key).TotalMilliseconds > 400; });

                foreach (Check c in checks)
                {
                    int f = c.Flag + FLAG_SHIFT - LO;
                    if (was[f] == 0 && now[f] == 1 && !loaded)
                    {
                        Say("CHECK    " + c.Name + (sent.Contains(c) ? "  (already sent before)" : ""), ConsoleColor.Yellow);
                        if (!sent.Contains(c)) { sent.Add(c); File.AppendAllText(listPath, c.Name + Environment.NewLine); }
                        open = c; taken = false; takeUntil = t.AddMilliseconds(1500);
                    }
                    else if (was[f] == 1 && now[f] == 0) Say("ROLLBACK " + c.Name + " is closed again (death or load)", ConsoleColor.DarkYellow);
                }
                if (Count(now, COUNTER) != Count(was, COUNTER)) Say("COUNTER  this save has now received " + Count(now, COUNTER), ConsoleColor.DarkGray);

                if (!taken && gains.Count > 0)
                {
                    foreach (KeyValuePair<DateTime, int[]> g in gains)
                    {
                        int id = g.Value[0], back = Math.Max(0, Count(now, id) - g.Value[1]);
                        SetCount(id, back); if (g.Value[2] == 0) Put(SEEN + id, new byte[] { 0 });
                        Say("TOOK     the chest's own item back: item " + id + " x" + g.Value[1], ConsoleColor.Magenta);
                    }
                    gains.Clear(); taken = true; now = Block() ?? now;
                }
                else if (!taken && t > takeUntil) { Say("PROBLEM  no item turned up for " + open.Name, ConsoleColor.Red); taken = true; }

                // If this save has received fewer items than the server sent, give the rest. Wait a second first
                // so we never write while the game is in the middle of loading.
                int have = Count(now, COUNTER);
                if (have >= 0 && have < sent.Count && taken)
                {
                    if (behindSince == DateTime.MaxValue) behindSince = t;
                    if ((t - behindSince).TotalMilliseconds > 1000)
                    {
                        Check c = sent[have]; int n = Count(now, c.GiveId) + 1;
                        SetCount(c.GiveId, n); Put(SEEN + c.GiveId, new byte[] { 1 }); SetCount(COUNTER, have + 1);
                        Say("GAVE     item " + (have + 1) + " of " + sent.Count + ": " + c.GiveName + " (you now have " + n + ")", ConsoleColor.Green);
                        behindSince = DateTime.MaxValue; now = Block() ?? now;
                    }
                }
                else behindSince = DateTime.MaxValue;
                was = now;
            }
        }
    }
}
