// AstLibra mastery helper, for testing. Raises the proficiency of gear you own so one more kill masters it.
// The game keeps backup copies of these numbers and undoes a change to just one, so every copy is changed together.
// Writes only to the running game: proficiency numbers, and a piece of gear if you ask for one. Never to save files.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace AstMastery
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

        const int WEAPON = 0x96C, ITEM = 0x12CC, ALMOST = 1000000;
        // name, how many, where the owned counts are, where the proficiency is (24 bytes later than in the save file)
        static readonly string[] Kinds = { "weapon", "shield", "armor" };
        static readonly int[] Counts = { 80, 35, 37 }, Owned = { 0x96C, 0xAFC, 0xBC4 }, Skill = { 0x28B4 + 24, 0x2A44 + 24, 0x2B0C + 24 };
        static IntPtr h; static long mod, live; static int modSize; static StreamWriter log;
        static List<long> copies = new List<long>();   // how far each copy of the table is from the main one; the main one is 0
        static Dictionary<string, string> names = new Dictionary<string, string>();

        static void Say(string s, ConsoleColor c)
        {
            Console.ForegroundColor = c; Console.WriteLine(s); Console.ResetColor();
            log.WriteLine(DateTime.Now.ToString("HH:mm:ss") + "  " + s); log.Flush();
        }
        static int Int(long a)
        {
            byte[] b = new byte[4]; IntPtr g;
            if (!ReadProcessMemory(h, new IntPtr(a), b, new IntPtr(4), out g)) throw new Exception("Lost the connection to the game.");
            return BitConverter.ToInt32(b, 0);
        }
        static void SetInt(long a, int v)
        {
            IntPtr g;
            if (!WriteProcessMemory(h, new IntPtr(a), BitConverter.GetBytes(v), new IntPtr(4), out g)) throw new Exception("Couldn't write to the game, error " + Marshal.GetLastWin32Error());
        }
        static string Name(int kind, int id) { string n; return names.TryGetValue(Kinds[kind] + id, out n) ? n : Kinds[kind] + " " + id; }

        public static void Run(string here, string proc, long rva, long exeSize)
        {
            log = new StreamWriter(Path.Combine(here, "mastery_log_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt"), false, new UTF8Encoding(false));
            try { Inner(here, proc, rva, exeSize); }
            finally { if (h != IntPtr.Zero) CloseHandle(h); h = IntPtr.Zero; log.Dispose(); }
        }

        static void Inner(string here, string proc, long rva, long exeSize)
        {
            Say("AstLibra mastery helper, version 3. Use a throwaway save: this changes the running game.", ConsoleColor.Cyan);
            foreach (string l in File.ReadAllLines(Path.Combine(here, "equipment.csv"))) { string[] p = l.Split(new char[] { ',' }, 3); if (p.Length == 3) names[p[0] + p[1]] = p[2].Trim(); }
            Process[] ps = Process.GetProcessesByName(proc);
            if (ps.Length == 0) { Say("AstLibra isn't running. Load your test save first.", ConsoleColor.Red); return; }
            long len = new FileInfo(ps[0].MainModule.FileName).Length;
            if (len != exeSize) { Say("Different game version (" + len + " bytes). Stopping.", ConsoleColor.Red); return; }
            mod = ps[0].MainModule.BaseAddress.ToInt64(); modSize = ps[0].MainModule.ModuleMemorySize; live = mod + rva;
            h = OpenProcess(0x0400 | 0x0010 | 0x0020 | 0x0008, false, ps[0].Id);
            if (h == IntPtr.Zero) { Say("Windows refused access to the game.", ConsoleColor.Red); return; }
            if (Int(live + WEAPON + 4) < 1 && Int(live + ITEM + 9 * 4) < 1) { Say("No save seems to be loaded. Load your test save first.", ConsoleColor.Red); return; }

            FindCopies();
            while (true)
            {
                Console.WriteLine();
                Console.WriteLine("  Enter = make all the gear you own one kill away from mastered");
                Console.WriteLine("  f     = find the numbers another way (only if Enter doesn't work)");
                Console.WriteLine("  c     = give me a Club");
                Console.WriteLine("  j     = give me the Armor of the Righteous King (teaches Jump Boots)");
                Console.WriteLine("  q     = quit");
                Console.Write("> ");
                string a = Console.ReadLine();
                if (a == null || a.Trim().ToLower() == "q") return;
                a = a.Trim().ToLower();
                if (a == "c") Give(0, 2);
                else if (a == "j") Give(2, 23);
                else if (a == "f") FindByValue();
                else if (a == "") Raise();
            }
        }

        static void Give(int kind, int id)
        {
            long at = live + Owned[kind] + id * 4;
            if (Int(at) > 0) { Say("You already have the " + Name(kind, id) + ".", ConsoleColor.Yellow); return; }
            SetInt(at, 1); Say("GAVE " + Name(kind, id), ConsoleColor.Green);
        }

        // Everything the game keeps in its own memory, with gaps left as zeros.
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
        static int At(byte[] b, long i) { return BitConverter.ToInt32(b, (int)i); }

        // A copy is any other place holding the same battle records and proficiency, in the same order.
        const int FROM = 0x2730 + 24, TO = 0x2BA4 + 24;
        static void FindCopies()
        {
            copies.Clear(); copies.Add(0);
            byte[] all = Everything(); long main = live - mod;
            List<int> used = new List<int>();
            for (int o = FROM; o < TO; o += 4) if (At(all, main + o) != 0) used.Add(o);
            if (used.Count >= 5)
                for (long d = -main - FROM; main + d + TO <= modSize; d += 4)
                {
                    if (d == 0) continue;
                    int bad = 0, limit = used.Count / 10 + 1;
                    for (int i = 0; i < used.Count && bad <= limit; i++) if (At(all, main + d + used[i]) != At(all, main + used[i])) bad++;
                    if (bad > limit) continue;
                    for (int o = FROM; o < TO && bad <= limit; o += 4) if (At(all, main + d + o) != At(all, main + o)) bad++;
                    if (bad <= limit) copies.Add(d);
                }
            string s = ""; for (int i = 1; i < copies.Count; i++) s += " " + copies[i];
            Say("Numbers compared: " + used.Count + ". Backup copies found: " + (copies.Count - 1) + (s == "" ? "" : " (at" + s + ")"), ConsoleColor.Gray);
        }

        static void SetAll(long at, int v) { foreach (long d in copies) SetInt(at + d, v); }
        static string ReadAll(long at) { string s = ""; foreach (long d in copies) s += (s == "" ? "" : ", ") + Int(at + d); return s; }

        static void Raise()
        {
            List<int[]> set = new List<int[]>(); int found = 0;
            for (int k = 0; k < 3; k++)
                for (int id = 1; id <= Counts[k]; id++)
                {
                    if (Int(live + Owned[k] + id * 4) < 1) continue;
                    long at = live + Skill[k] + id * 4; int now = Int(at); found++;
                    if (now < 0) { Say(Name(k, id) + ": already mastered", ConsoleColor.Gray); continue; }
                    Say(Name(k, id) + ": was " + ReadAll(at), ConsoleColor.Gray);
                    SetAll(at, ALMOST); set.Add(new int[] { k, id });
                }
            if (found == 0) { Say("Couldn't find any gear on this save.", ConsoleColor.Yellow); return; }
            System.Threading.Thread.Sleep(2000);
            foreach (int[] g in set)
            {
                long at = live + Skill[g[0]] + g[1] * 4; int now = Int(at); string n = Name(g[0], g[1]);
                if (now < 0) Say(n + ": MASTERED", ConsoleColor.Green);
                else if (now >= ALMOST) Say(n + ": the change stuck. Equip it and defeat one enemy.", ConsoleColor.Green);
                else Say(n + ": the game put it back to " + ReadAll(at) + ".", ConsoleColor.Yellow);
            }
        }

        // The slow way: look for every number that keeps matching the equipped weapon's proficiency as it grows.
        static void FindByValue()
        {
            int id;
            Console.Write("Which weapon number do you have equipped? (Enter = 1, the Tree Branch) ");
            string a = Console.ReadLine(); if (a == null) return;
            if (!int.TryParse(a.Trim(), out id) || id < 1 || id > Counts[0]) id = 1;
            long at = live + Skill[0] + id * 4; List<int> hits = null; int last = -1;
            for (int round = 0; round < 6; round++)
            {
                int v = Int(at);
                if (v < 0) { Say(Name(0, id) + " is already mastered.", ConsoleColor.Yellow); return; }
                if (v == last) { Say("The number hasn't changed yet (" + v + ").", ConsoleColor.Yellow); }
                else
                {
                    byte[] all = Everything(); List<int> next = new List<int>();
                    if (hits == null) { for (int o = 0; o + 4 <= modSize; o += 4) if (At(all, o) == v) next.Add(o); }
                    else foreach (int o in hits) if (At(all, o) == v) next.Add(o);
                    hits = next; last = v; Say("Proficiency " + v + ": " + hits.Count + " matching places", ConsoleColor.Gray);
                    if (round > 0 && hits.Count <= 12) break;
                }
                Console.Write("Defeat one enemy with it, then press Enter here. "); if (Console.ReadLine() == null) return;
            }
            if (hits == null || hits.Count == 0 || hits.Count > 40) { Say("Too many or too few places to be sure, so nothing was changed.", ConsoleColor.Yellow); return; }
            string s = ""; foreach (int o in hits) s += " " + (mod + o - at);
            Say("Places, counted from the main one:" + s, ConsoleColor.Gray);
            foreach (int o in hits) SetInt(mod + o, ALMOST);
            System.Threading.Thread.Sleep(2000);
            int now = Int(at);
            Say(now >= ALMOST ? "The change stuck. Defeat one more enemy." : now < 0 ? "MASTERED" : "The game put it back to " + now + ".", ConsoleColor.Green);
        }
    }
}
