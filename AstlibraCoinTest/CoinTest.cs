// AstLibra coin and Force finder, for testing. Compares three of your saves with the running game to find where it
// keeps coins and Force, then (only if you say yes) adds some to see if the change sticks. Never writes to save files.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AstCoins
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

        // Where the save file keeps them: coins, then six kinds of Force in a row.
        static readonly int[] Where = { 0x7394, 0x73B4, 0x73B8, 0x73BC, 0x73C0, 0x73C4, 0x73C8 };
        static readonly string[] What = { "Coins", "Force 1", "Force 2", "Force 3", "Force 4", "Force 5", "Force 6" };
        static IntPtr h; static long mod; static int modSize; static StreamWriter log;

        static void Say(string s, ConsoleColor c)
        {
            Console.ForegroundColor = c; Console.WriteLine(s); Console.ResetColor();
            log.WriteLine(DateTime.Now.ToString("HH:mm:ss") + "  " + s); log.Flush();
        }
        static void Say(string s) { Say(s, ConsoleColor.Gray); }
        static string Ask(string q)
        {
            Console.ForegroundColor = ConsoleColor.White; Console.Write(q + " "); Console.ResetColor();
            string a = Console.ReadLine(); if (a == null) throw new EndOfStreamException();
            log.WriteLine(DateTime.Now.ToString("HH:mm:ss") + "  " + q + "  ANSWER: " + a); log.Flush(); return a.Trim();
        }
        static int At(byte[] b, int i) { return BitConverter.ToInt32(b, i); }
        static byte[] Everything()
        {
            byte[] all = new byte[modSize];
            for (int o = 0; o < modSize; o += 4096)
            {
                byte[] part = new byte[Math.Min(4096, modSize - o)]; IntPtr g;
                if (ReadProcessMemory(h, new IntPtr(mod + o), part, new IntPtr(part.Length), out g)) Buffer.BlockCopy(part, 0, all, o, part.Length);
            }
            return all;
        }
        static string saves; static DateTime lastSave = DateTime.MinValue;
        static int[] Newest()
        {
            string best = null; DateTime t = DateTime.MinValue;
            foreach (string f in Directory.GetFiles(saves, "SAVE_*.DAT"))
            {
                if (new FileInfo(f).Length != 29940) continue;
                DateTime w = File.GetLastWriteTimeUtc(f); if (w > t) { t = w; best = f; }
            }
            if (best == null) throw new Exception("No save files found in " + saves);
            if (t <= lastSave) return null;
            byte[] b;
            using (FileStream s = new FileStream(best, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { b = new byte[29940]; int got = 0, n; while (got < b.Length && (n = s.Read(b, got, b.Length - got)) > 0) got += n; }
            lastSave = t;
            int[] v = new int[7]; string text = "";
            for (int i = 0; i < 7; i++) { v[i] = At(b, Where[i]); text += (i == 0 ? "" : ", ") + What[i] + " " + v[i]; }
            Say(Path.GetFileName(best) + ": " + text); return v;
        }

        public static void Run(string here, string saveFolder, string proc, long exeSize)
        {
            saves = saveFolder;
            log = new StreamWriter(Path.Combine(here, "coin_log_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt"), false, new UTF8Encoding(false));
            try { Inner(proc, exeSize); }
            catch (EndOfStreamException) { }
            finally { if (h != IntPtr.Zero) CloseHandle(h); h = IntPtr.Zero; log.Dispose(); }
        }

        static void Inner(string proc, long exeSize)
        {
            Say("AstLibra coin and Force finder. Use a throwaway save.", ConsoleColor.Cyan);
            Process[] ps = Process.GetProcessesByName(proc);
            if (ps.Length == 0) { Say("AstLibra isn't running. Load your test save first.", ConsoleColor.Red); return; }
            long len = new FileInfo(ps[0].MainModule.FileName).Length;
            if (len != exeSize) { Say("Different game version (" + len + " bytes). Stopping.", ConsoleColor.Red); return; }
            mod = ps[0].MainModule.BaseAddress.ToInt64(); modSize = ps[0].MainModule.ModuleMemorySize;
            h = OpenProcess(0x0400 | 0x0010 | 0x0020 | 0x0008, false, ps[0].Id);
            if (h == IntPtr.Zero) { Say("Windows refused access to the game.", ConsoleColor.Red); return; }

            List<int>[] hits = new List<int>[7]; int[] v = null, seen = new int[7]; int[] last = new int[7];
            for (int round = 1; round <= 3; round++)
            {
                Ask(round == 1 ? "Step 1 of 3: save in the game, then press Enter here." : "Step " + round + " of 3: defeat a few enemies, pick up the coins and Force, save again, then press Enter.");
                while ((v = Newest()) == null) Ask("There's no new save yet. Save in the game, then press Enter.");
                Thread.Sleep(300);
                byte[] all = Everything(); string text = "";
                for (int i = 0; i < 7; i++)
                {
                    if (hits[i] == null) { if (v[i] == 0) continue; hits[i] = new List<int>(); for (int o = 0; o + 4 <= modSize; o += 4) if (At(all, o) == v[i]) hits[i].Add(o); }
                    else { List<int> keep = new List<int>(); foreach (int o in hits[i]) if (At(all, o) == v[i]) keep.Add(o); hits[i] = keep; }
                    if (round > 1 && v[i] != last[i]) seen[i]++;
                    text += " " + What[i] + ": " + hits[i].Count + ".";
                }
                last = v; Say("Places that match:" + text);
            }
            for (int i = 0; i < 7; i++)
            {
                if (hits[i] == null || hits[i].Count == 0 || hits[i].Count > 60) continue;
                string s = ""; foreach (int o in hits[i]) s += " 0x" + o.ToString("X"); Say(What[i] + " is at:" + s, ConsoleColor.Green);
            }
            Try(0, 1000, hits, seen);
            for (int i = 1; i < 7; i++) if (hits[i] != null && seen[i] > 0 && hits[i].Count > 0 && hits[i].Count <= 60) { Try(i, 100, hits, seen); break; }
            Say("Finished. Please send the coin_log file.", ConsoleColor.Cyan);
        }

        static void Try(int i, int more, List<int>[] hits, int[] seen)
        {
            if (hits[i] == null || hits[i].Count == 0 || hits[i].Count > 60 || seen[i] == 0) { Say(What[i] + ": not sure enough where it is, so I didn't change it.", ConsoleColor.Yellow); return; }
            if (!Ask("Add " + more + " to " + What[i] + " to see if it sticks? (y = yes)").ToLower().StartsWith("y")) return;
            byte[] four = new byte[4]; IntPtr n;
            ReadProcessMemory(h, new IntPtr(mod + hits[i][0]), four, new IntPtr(4), out n); int was = At(four, 0), want = was + more;
            foreach (int o in hits[i]) WriteProcessMemory(h, new IntPtr(mod + o), BitConverter.GetBytes(want), new IntPtr(4), out n);
            Thread.Sleep(2000); string s = "";
            foreach (int o in hits[i]) { ReadProcessMemory(h, new IntPtr(mod + o), four, new IntPtr(4), out n); s += " " + At(four, 0); }
            Say(What[i] + ": changed " + was + " to " + want + ". Two seconds later:" + s);
            Ask(i == 0 ? "Did the coins on screen go up by 1000? (y/n)" : "Open the Grow screen. Did one kind of Force go up by 100, and which color? (type it)");
        }
    }
}
