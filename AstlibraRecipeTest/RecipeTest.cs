// AstLibra recipe test. Turns one formula off and on in the running game to learn what the shop looks at.
// Puts everything back at the end. Never touches save files.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AstRecipe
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

        // The five Chapter 1 formulas, in the order the game lists them.
        static readonly string[] Names = { "Red Stone Sword", "Line Shield", "Champion's Armor", "Dragon Cup", "Airgetlam" };
        static readonly int[] Found = { 0x190C, 0x195C, 0x1984, 0x19AC, 0x1934 };       // found table: 0 no, 1 or 2 yes
        static readonly int[] Owned = { 0x96C + 28, 0xAFC + 16, 0xBC4 + 16, 0xC64 + 20, 0x96C + 32 };
        const int LIST = 0x2BD4 + 24;                                                    // second table, which has backup copies
        static readonly int[] Backups = { 0, 4000, 8000, 12000, 16000 };
        static IntPtr h; static long live; static StreamWriter log;

        static void Say(string s, ConsoleColor c)
        {
            Console.ForegroundColor = c; Console.WriteLine(s); Console.ResetColor();
            log.WriteLine(DateTime.Now.ToString("HH:mm:ss") + "  " + s); log.Flush();
        }
        static string Ask(string q)
        {
            Console.ForegroundColor = ConsoleColor.White; Console.Write(q + " "); Console.ResetColor();
            string a = Console.ReadLine(); if (a == null) throw new EndOfStreamException();
            log.WriteLine(DateTime.Now.ToString("HH:mm:ss") + "  " + q + "  ANSWER: " + a); log.Flush(); return a.Trim();
        }
        static int Get(int o) { byte[] b = new byte[4]; IntPtr n; if (!ReadProcessMemory(h, new IntPtr(live + o), b, new IntPtr(4), out n)) throw new Exception("Lost the connection to the game."); return BitConverter.ToInt32(b, 0); }
        static void Set(int o, int v) { IntPtr n; WriteProcessMemory(h, new IntPtr(live + o), BitConverter.GetBytes(v), new IntPtr(4), out n); }
        static void SetList(int i, int v) { foreach (int b in Backups) Set(LIST + i * 4 + b, v); }
        static string State(int i) { string s = "found " + Get(Found[i]) + ", list"; foreach (int b in Backups) s += " " + Get(LIST + i * 4 + b); return s + ", owned " + Get(Owned[i]); }

        public static void Run(string here, string proc, long rva, long exeSize)
        {
            log = new StreamWriter(Path.Combine(here, "recipe_log_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt"), false, new UTF8Encoding(false));
            try { Inner(proc, rva, exeSize); } catch (EndOfStreamException) { }
            finally { if (h != IntPtr.Zero) CloseHandle(h); h = IntPtr.Zero; log.Dispose(); }
        }

        static void Inner(string proc, long rva, long exeSize)
        {
            Say("AstLibra recipe test. Don't save in the game while this runs.", ConsoleColor.Cyan);
            Process[] ps = Process.GetProcessesByName(proc);
            if (ps.Length == 0) { Say("AstLibra isn't running. Load your save first.", ConsoleColor.Red); return; }
            if (new FileInfo(ps[0].MainModule.FileName).Length != exeSize) { Say("Different game version. Stopping.", ConsoleColor.Red); return; }
            live = ps[0].MainModule.BaseAddress.ToInt64() + rva;
            h = OpenProcess(0x0400 | 0x0010 | 0x0020 | 0x0008, false, ps[0].Id);
            if (h == IntPtr.Zero) { Say("Windows refused access to the game.", ConsoleColor.Red); return; }

            // One you know but haven't crafted, and one you have crafted.
            int t = -1, made = -1;
            for (int i = 0; i < 5; i++)
            {
                Say(Names[i] + ": " + State(i), ConsoleColor.Gray);
                if (Get(Found[i]) > 0 && Get(LIST + i * 4) > 0) { if (Get(Owned[i]) == 0) t = i; else made = i; }
            }
            if (t < 0) { Say("This needs a Chapter 1 formula you have found but not crafted yet. Load a save like that.", ConsoleColor.Yellow); return; }
            string name = Names[t]; int found = Get(Found[t]), list = Get(LIST + t * 4), owned = Get(Owned[t]);
            string shop = "Close the shop, open it again and look. ";
            try
            {
                Ask("1. Open the shop that sells gear from formulas. Is " + name + " listed? (y/n)");
                if (made >= 0) Ask("2. You already own " + Names[made] + ". Is it still listed, and could you craft another? (y/n, or describe it)");
                SetList(t, 0); Thread.Sleep(1000); Say("Turned off the list entry: " + State(t), ConsoleColor.Gray);
                Ask("3. " + shop + "Is " + name + " listed? (y/n)");
                SetList(t, list); Set(Found[t], 0); Thread.Sleep(1000); Say("Turned off the found entry instead: " + State(t), ConsoleColor.Gray);
                Ask("4. " + shop + "Is " + name + " listed? (y/n)");
                SetList(t, 0); Thread.Sleep(1000); Say("Turned off both: " + State(t), ConsoleColor.Gray);
                Ask("5. " + shop + "Is " + name + " listed? (y/n)");
                SetList(t, list); Set(Found[t], found); Set(Owned[t], owned + 1); Thread.Sleep(1000); Say("Turned both back on and gave you one: " + State(t), ConsoleColor.Gray);
                Ask("6. " + shop + "Is " + name + " listed, and could you still craft it? (y/n, or describe it)");
            }
            finally { SetList(t, list); Set(Found[t], found); Set(Owned[t], owned); }
            Thread.Sleep(500); Say("Everything is back as it was: " + State(t), ConsoleColor.Green);
            Say("Finished. Please send the recipe_log file.", ConsoleColor.Cyan);
        }
    }
}
