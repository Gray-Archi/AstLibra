// AstLibra equipped test. Finds out what the game does when a weapon in use, or Magical Crystals in use, are taken away.
// It changes the running game only when asked to, puts everything back at the end, and never writes to save files.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AstEquipped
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

        const int KARON = 0x608, WEAPON = 0x96C, CRYSTALS = 0x12CC + 109 * 4;
        static IntPtr h; static long mod, live; static int modSize; static StreamWriter log;
        static readonly Dictionary<int, string> weapons = new Dictionary<int, string>();

        static void Say(string s, ConsoleColor c)
        {
            Console.ForegroundColor = c; Console.WriteLine(s); Console.ResetColor();
            log.WriteLine(DateTime.Now.ToString("HH:mm:ss") + "  " + s); log.Flush();
        }
        static void Say(string s) { Say(s, ConsoleColor.Gray); }
        static string Ask(string q)
        {
            Console.WriteLine(); Console.ForegroundColor = ConsoleColor.White; Console.Write(q + " "); Console.ResetColor();
            string a = Console.ReadLine(); if (a == null) throw new EndOfStreamException();
            log.WriteLine(DateTime.Now.ToString("HH:mm:ss") + "  " + q + "  ANSWER: " + a); log.Flush(); return a.Trim();
        }
        static int Get(int offset)
        {
            byte[] b = new byte[4]; IntPtr n;
            if (!ReadProcessMemory(h, new IntPtr(live + offset), b, new IntPtr(4), out n)) throw new Exception("Lost the connection to the game.");
            return BitConverter.ToInt32(b, 0);
        }
        static void Set(int offset, int v)
        {
            IntPtr n;
            if (!WriteProcessMemory(h, new IntPtr(live + offset), BitConverter.GetBytes(v), new IntPtr(4), out n)) throw new Exception("Lost the connection to the game.");
        }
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
        static string Skills()
        {
            string s = ""; for (int i = 0; i < 96; i++) if (Get(KARON + i * 4) == 2) s += " " + i;
            return "Crystals " + Get(CRYSTALS) + ", skills switched on:" + s;
        }

        public static void Run(string here, string proc, long exeSize) { Run(here, proc, exeSize, 0x1BD2944); }
        public static void Run(string here, string proc, long exeSize, long start)
        {
            log = new StreamWriter(Path.Combine(here, "equipped_log_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt"), false, new UTF8Encoding(false));
            try
            {
                foreach (string line in File.ReadAllLines(Path.Combine(here, "weapons.csv")))
                { string[] p = line.Split(new char[] { ',' }, 2); weapons[int.Parse(p[0])] = p[1]; }
                Inner(proc, exeSize, start);
            }
            catch (EndOfStreamException) { }
            catch (Exception e) { Say("Stopped: " + e.Message, ConsoleColor.Red); }
            finally { if (h != IntPtr.Zero) CloseHandle(h); h = IntPtr.Zero; log.Dispose(); }
        }

        static void Inner(string proc, long exeSize, long start)
        {
            Say("AstLibra equipped test. Use a throwaway save. Everything is put back at the end.", ConsoleColor.Cyan);
            Process[] ps = Process.GetProcessesByName(proc);
            if (ps.Length == 0) { Say("AstLibra isn't running. Load your test save first.", ConsoleColor.Red); return; }
            long len = new FileInfo(ps[0].MainModule.FileName).Length;
            if (len != exeSize) { Say("Different game version (" + len + " bytes). Stopping.", ConsoleColor.Red); return; }
            mod = ps[0].MainModule.BaseAddress.ToInt64(); modSize = ps[0].MainModule.ModuleMemorySize; live = mod + start;
            h = OpenProcess(0x0400 | 0x0010 | 0x0020 | 0x0008, false, ps[0].Id);
            if (h == IntPtr.Zero) { Say("Windows refused access to the game.", ConsoleColor.Red); return; }
            Weapon();
            Crystals();
            Say("Finished, everything is back. Please send the equipped_log file.", ConsoleColor.Cyan);
        }

        static void Weapon()
        {
            Say("PART 1: a weapon you are holding", ConsoleColor.Cyan);
            List<int> own = new List<int>();
            for (int i = 2; i < 100; i++) if (Get(WEAPON + i * 4) > 0) own.Add(i);
            if (Get(WEAPON + 4) < 1 || own.Count == 0) { Say("This needs a save with the Tree Branch and one other weapon. Skipping to part 2.", ConsoleColor.Yellow); return; }
            Ask("Equip the Tree Branch, close the menu, then press Enter here.");
            byte[] first = Everything();
            foreach (int i in own) Console.WriteLine("  " + i + " = " + Name(i));
            Ask("Now equip any weapon from this list, close the menu, then press Enter here.");
            int id; while (!int.TryParse(Ask("Type the number of the weapon you equipped:"), out id) || !own.Contains(id)) { }
            byte[] second = Everything(); string at = ""; int found = 0;
            for (int o = 0; o + 4 <= modSize; o += 4)
                if (BitConverter.ToInt32(first, o) == 1 && BitConverter.ToInt32(second, o) == id && found++ < 40) at += " 0x" + o.ToString("X");
            Say("Holding " + Name(id) + ". Places that follow the equipped weapon: " + found + "." + at);

            int spot = WEAPON + id * 4, was = Get(spot);
            try
            {
                Set(spot, 0);
                Say("Took away the " + Name(id) + ".", ConsoleColor.Yellow);
                Ask("Attack a few times. What happens? (still works / other weapon / nothing / crash)");
                Ask("Walk into another area. Are you still holding it, and does it still work?");
                Ask("Open the equipment menu. What does it show for your weapon?");
                Ask("Equip the Tree Branch, then try to go back to the " + Name(id) + ". Can you?");
                Say("Weapon count is now " + Get(spot) + ".");
            }
            finally { Set(spot, was); }
            Say("The " + Name(id) + " is back.", ConsoleColor.Green);
        }

        static void Crystals()
        {
            Say("PART 2: Magical Crystals you are using", ConsoleColor.Cyan);
            Ask("Switch on at least two Karon skills with crystals (Dash can be one), close the menu, then press Enter here.");
            int was = Get(CRYSTALS); Say(Skills());
            if (was < 2) { Say("This needs a save with at least 2 crystals.", ConsoleColor.Yellow); return; }
            try
            {
                Set(CRYSTALS, 1);
                Say("You now have 1 Magical Crystal, which is fewer than you are using.", ConsoleColor.Yellow);
                Ask("Do your skills still work? (try Dash)");
                Ask("Walk into another area. Do they still work?");
                Ask("Open the Karon menu. Which skills are on, and what does it show for your crystals?");
                Say(Skills());
                Ask("Switch one skill off, then try to switch it on again. What happens?");
                Say(Skills());
            }
            finally { Set(CRYSTALS, was); }
            Say("Your " + was + " crystals are back.", ConsoleColor.Green);
        }

        static string Name(int id) { string s; return weapons.TryGetValue(id, out s) ? s : "weapon " + id; }
    }
}
