// AstLibra reward test. Gives one of each kind of reward, asks what you see, and can take them back.
// Writes only to the running game: skill and equipment slots, item counts, gold. Never to save files.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace AstReward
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

        const int KARON = 0x608, WEAPON = 0x96C, SHIELD = 0xAFC, ARMOR = 0xBC4, ACCESSORY = 0xC64, ITEM = 0x12CC, SEEN = 0x220C + 12;
        static IntPtr h; static long mod, live; static int modSize; static StreamWriter log;
        static Dictionary<int, string> itemNames = new Dictionary<int, string>();
        static Dictionary<string, string> equip = new Dictionary<string, string>();
        static List<KeyValuePair<long, byte[]>> undo = new List<KeyValuePair<long, byte[]>>();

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
        static byte[] Read(long a, int n)
        {
            byte[] b = new byte[n]; IntPtr g;
            if (!ReadProcessMemory(h, new IntPtr(a), b, new IntPtr(n), out g)) throw new Exception("Lost the connection to the game.");
            return b;
        }
        static int Int(long a) { return BitConverter.ToInt32(Read(a, 4), 0); }
        static void Write(long a, byte[] v)
        {
            undo.Add(new KeyValuePair<long, byte[]>(a, Read(a, v.Length))); IntPtr g;
            if (!WriteProcessMemory(h, new IntPtr(a), v, new IntPtr(v.Length), out g)) throw new Exception("Couldn't write to the game, error " + Marshal.GetLastWin32Error());
        }
        static void SetInt(long a, int v) { Write(a, BitConverter.GetBytes(v)); }
        static void TakeBack()
        {
            for (int i = undo.Count - 1; i >= 0; i--) { IntPtr g; WriteProcessMemory(h, new IntPtr(undo[i].Key), undo[i].Value, new IntPtr(undo[i].Value.Length), out g); }
            undo.Clear(); crystals = false;
        }
        static string Name(string kind, int id) { string n; return kind + " " + id + (equip.TryGetValue(kind + id, out n) ? " (" + n + ")" : ""); }
        static string ItemName(int id) { string n; return itemNames.TryGetValue(id, out n) && !n.StartsWith("unk_") ? n : "item " + id + " (name unknown)"; }
        static void GiveItem(int id, int n) { SetInt(live + ITEM + id * 4, Int(live + ITEM + id * 4) + n); Write(live + SEEN + id, new byte[] { 1 }); }
        static void GiveEquip(int table, int id) { SetInt(live + table + id * 4, Int(live + table + id * 4) + 1); }

        public static void Run(string here, string proc, long rva, long exeSize)
        {
            log = new StreamWriter(Path.Combine(here, "reward_log_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt"), false, new UTF8Encoding(false));
            try { Inner(here, proc, rva, exeSize); }
            catch (EndOfStreamException) { }
            finally { if (h != IntPtr.Zero) CloseHandle(h); h = IntPtr.Zero; log.Dispose(); }
        }

        static void Inner(string here, string proc, long rva, long exeSize)
        {
            Say("AstLibra reward test, version 5. Use a throwaway save: this changes the running game.", ConsoleColor.Cyan);
            foreach (string l in File.ReadAllLines(Path.Combine(here, "items.csv"))) { int c = l.IndexOf(','); if (l.StartsWith("0x") && c > 2) itemNames[Convert.ToInt32(l.Substring(2, c - 2), 16)] = l.Substring(c + 1).Trim(); }
            foreach (string l in File.ReadAllLines(Path.Combine(here, "equipment.csv"))) { string[] p = l.Split(new char[] { ',' }, 3); if (p.Length == 3) equip[p[0] + p[1]] = p[2].Trim(); }
            Process[] ps = Process.GetProcessesByName(proc);
            if (ps.Length == 0) { Say("AstLibra isn't running. Load your test save first.", ConsoleColor.Red); return; }
            long len = new FileInfo(ps[0].MainModule.FileName).Length;
            if (len != exeSize) { Say("Different game version (" + len + " bytes). Stopping.", ConsoleColor.Red); return; }
            mod = ps[0].MainModule.BaseAddress.ToInt64(); modSize = ps[0].MainModule.ModuleMemorySize; live = mod + rva;
            h = OpenProcess(0x0400 | 0x0010 | 0x0020 | 0x0008, false, ps[0].Id);
            if (h == IntPtr.Zero) { Say("Windows refused access to the game.", ConsoleColor.Red); return; }
            if (Int(live + WEAPON + 4) < 1 && Int(live + ITEM + 9 * 4) < 1) { Say("No save seems to be loaded. Load your test save first.", ConsoleColor.Red); return; }

            Crystals();
            while (true)
            {
                Say("");
                Say("  1 = Match Karon skill names (pick a round)", ConsoleColor.Cyan);
                Say("  2 = Give something by number", ConsoleColor.Cyan);
                Say("  3 = Take back everything given so far", ConsoleColor.Cyan);
                Say("  4 = Quit", ConsoleColor.Cyan);
                string a = Ask("Choose 1-4:");
                if (a == "1") Karon();
                else if (a == "2") ByNumber();
                else if (a == "3") { int n = undo.Count; TakeBack(); Say("Took back " + n + " change(s)."); }
                else if (a == "4") return;
            }
        }

        // Karon skills cost Magical Crystals to equip, so make sure there are enough to try them.
        static bool crystals;
        static void Crystals()
        {
            if (crystals) return;
            GiveItem(0x6D, 20); crystals = true;
            Say("GAVE 20 Magical Crystals, so you can equip Karon skills (you now have " + Int(live + ITEM + 0x6D * 4) + ")", ConsoleColor.Green);
        }

        static void Karon()
        {
            int from = 1, to = 5, pick;
            if (int.TryParse(Ask("Which round, 1 to 5? (Enter = all of them)"), out pick) && pick >= 1 && pick <= 5) from = to = pick;
            Say("Don't save the game, and don't switch any skills on or off, until this is finished.", ConsoleColor.Yellow);
            int mark = undo.Count, power = 1;
            for (int round = 1; round <= 5; round++, power *= 3)
            {
                if (round < from || round > to) continue;
                for (int i = 0; i < 96; i++) SetInt(live + KARON + i * 4, i / power % 3);   // missing, off or on
                Say("ROUND " + round + " of 5 is ready", ConsoleColor.Green);
                Ask("Close and reopen the KARON screen, take the screenshots you need, then press Enter.");
            }
            for (int i = undo.Count - 1; i >= mark; i--) { IntPtr g; WriteProcessMemory(h, new IntPtr(undo[i].Key), undo[i].Value, new IntPtr(undo[i].Value.Length), out g); }
            undo.RemoveRange(mark, undo.Count - mark);
            Say("Finished. Your skills are back to how they were.", ConsoleColor.Cyan);
        }

        static void ByNumber()
        {
            string k = Ask("What kind? k = Karon skill, w = weapon, s = shield, a = armor, c = accessory, i = item:").ToLower(); int id;
            if (!int.TryParse(Ask("Which number?"), out id) || id < 0) { Say("That's not a number."); return; }
            if (k == "k" && id < 96) { Crystals(); SetInt(live + KARON + id * 4, 1); Say("GAVE Karon slot " + id, ConsoleColor.Green); }
            else if (k == "w" && id < 100) { GiveEquip(WEAPON, id); Say("GAVE " + Name("weapon", id), ConsoleColor.Green); }
            else if (k == "s" && id < 50) { GiveEquip(SHIELD, id); Say("GAVE " + Name("shield", id), ConsoleColor.Green); }
            else if (k == "a" && id < 40) { GiveEquip(ARMOR, id); Say("GAVE " + Name("armor", id), ConsoleColor.Green); }
            else if (k == "c" && id < 80) { GiveEquip(ACCESSORY, id); Say("GAVE accessory " + id, ConsoleColor.Green); }
            else if (k == "i" && id < 0x142) { GiveItem(id, 1); Say("GAVE " + ItemName(id), ConsoleColor.Green); }
            else { Say("That number is out of range."); return; }
            Ask("What do you see in the game?");
        }
    }
}
