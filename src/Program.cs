using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace IFlyImePositioner
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                Win32Helper.TryAttachParentConsole();
                return RunCli(args);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (MainForm form = new MainForm(KvConfigStore.GetDefaultDataDir()))
            {
                Application.Run(form);
            }
            return 0;
        }

        private static int RunCli(string[] args)
        {
            string dataDir = KvConfigStore.GetDefaultDataDir();
            bool noRestart = false;
            bool saveCapture = false;
            string command = null;
            int posX = 0;
            int posY = 0;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (arg == "--help" || arg == "-h" || arg == "/?")
                {
                    PrintHelp();
                    return 0;
                }
                else if (arg == "--no-restart")
                {
                    noRestart = true;
                }
                else if (arg == "--save")
                {
                    saveCapture = true;
                }
                else if (arg == "--data-dir")
                {
                    if (i + 1 >= args.Length)
                    {
                        Console.Error.WriteLine("Error: --data-dir requires a path argument.");
                        return 1;
                    }
                    dataDir = args[++i];
                }
                else if (arg == "--get" || arg == "--capture" || arg == "--reset" || arg == "--restore" || arg == "--restart")
                {
                    command = arg;
                }
                else if (arg == "--set")
                {
                    if (i + 2 >= args.Length)
                    {
                        Console.Error.WriteLine("Error: --set requires <X> <Y> integer coordinates.");
                        return 1;
                    }
                    if (!int.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out posX) ||
                        !int.TryParse(args[i + 2], NumberStyles.Integer, CultureInfo.InvariantCulture, out posY))
                    {
                        Console.Error.WriteLine("Error: Invalid coordinates for --set.");
                        return 1;
                    }
                    i += 2;
                    command = "--set";
                }
                else
                {
                    Console.Error.WriteLine("Error: Unknown argument: " + arg);
                    PrintHelp();
                    return 1;
                }
            }

            if (string.IsNullOrEmpty(command))
            {
                PrintHelp();
                return 1;
            }

            try
            {
                if (command == "--get")
                {
                    return HandleGet(dataDir);
                }
                if (command == "--set")
                {
                    return HandleSet(dataDir, posX, posY, !noRestart);
                }
                if (command == "--capture")
                {
                    return HandleCapture(dataDir, saveCapture, !noRestart);
                }
                if (command == "--reset")
                {
                    return HandleReset(dataDir, !noRestart);
                }
                if (command == "--restore")
                {
                    return HandleRestore(dataDir, !noRestart);
                }
                if (command == "--restart")
                {
                    string msg;
                    bool ok = Win32Helper.RestartIFlyInput(dataDir, out msg);
                    Console.WriteLine(msg);
                    return ok ? 0 : 1;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Error: " + ex.Message);
                return 1;
            }

            return 0;
        }

        private static int HandleGet(string dataDir)
        {
            MonitorInfo mon = Win32Helper.GetPrimaryMonitorInfo();
            PositionConfig cfg = KvConfigStore.Read(dataDir);
            string exePath = Win32Helper.FindIFlyInputExe(dataDir);

            Console.WriteLine("DataDir: " + cfg.DataDir);
            Console.WriteLine("iFlyInputExe: " + (string.IsNullOrEmpty(exePath) ? "(not found)" : exePath));
            Console.WriteLine("iFlyInputRunning: " + Win32Helper.IsIFlyInputRunning());
            Console.WriteLine(string.Format("ScreenBounds: {0}x{1} (WorkArea: {2}x{3}, Scale: {4:0}%)",
                mon.Bounds.Width, mon.Bounds.Height,
                mon.WorkingArea.Width, mon.WorkingArea.Height,
                mon.Scale * 100.0));
            Console.WriteLine("ConfigExists: " + cfg.FilesExist);
            Console.WriteLine("BackupExists: " + cfg.BackupExists);
            if (cfg.FilesExist)
            {
                Console.WriteLine(string.Format("RecordCount: {0}", cfg.RecordCount));
                Console.WriteLine(string.Format("CRC32: 0x{0:X8}", cfg.Crc32));
                Console.WriteLine("Windows_Left: " + (cfg.HasLeft ? cfg.Left.ToString(CultureInfo.InvariantCulture) : "(default)"));
                Console.WriteLine("Windows_Top: " + (cfg.HasTop ? cfg.Top.ToString(CultureInfo.InvariantCulture) : "(default)"));
            }
            return 0;
        }

        private static int HandleSet(string dataDir, int x, int y, bool restart)
        {
            PositionConfig cfg = KvConfigStore.SetPosition(dataDir, x, y);
            string shmMsg;
            SharedMemoryConfig.TrySyncPosition(x, y, out shmMsg);
            Console.WriteLine(string.Format("Saved Windows_Left={0}, Windows_Top={1} (CRC32=0x{2:X8})", x, y, cfg.Crc32));
            Console.WriteLine(shmMsg);

            if (restart)
            {
                string restartMsg;
                Win32Helper.RestartIFlyInput(dataDir, out restartMsg);
                Console.WriteLine(restartMsg);
            }
            return 0;
        }

        private static int HandleCapture(string dataDir, bool save, bool restart)
        {
            Rectangle rect;
            string detail;
            if (!Win32Helper.TryCaptureLiveStatusBar(out rect, out detail))
            {
                Console.Error.WriteLine(detail);
                return 1;
            }

            Console.WriteLine(string.Format("Captured StatusBar: X={0}, Y={1}, Width={2}, Height={3} ({4})",
                rect.Left, rect.Top, rect.Width, rect.Height, detail));

            if (save)
            {
                return HandleSet(dataDir, rect.Left, rect.Top, restart);
            }
            return 0;
        }

        private static int HandleReset(string dataDir, bool restart)
        {
            PositionConfig cfg = KvConfigStore.ResetToDefault(dataDir);
            string shmMsg;
            SharedMemoryConfig.TrySyncPosition(null, null, out shmMsg);
            Console.WriteLine(string.Format("Reset to built-in default (CRC32=0x{0:X8})", cfg.Crc32));
            Console.WriteLine(shmMsg);

            if (restart)
            {
                string restartMsg;
                Win32Helper.RestartIFlyInput(dataDir, out restartMsg);
                Console.WriteLine(restartMsg);
            }
            return 0;
        }

        private static int HandleRestore(string dataDir, bool restart)
        {
            PositionConfig cfg = KvConfigStore.RestoreBackup(dataDir);
            string shmMsg;
            SharedMemoryConfig.TrySyncFromEntries(cfg.Entries, out shmMsg);
            Console.WriteLine(string.Format("Restored from .bak_pos backup (CRC32=0x{0:X8})", cfg.Crc32));
            Console.WriteLine(shmMsg);

            if (restart)
            {
                string restartMsg;
                Win32Helper.RestartIFlyInput(dataDir, out restartMsg);
                Console.WriteLine(restartMsg);
            }
            return 0;
        }

        private static void PrintHelp()
        {
            Console.WriteLine("iFlyIME-StatusBar-Positioner - Persistent default position tool for iFlytek Input Method");
            Console.WriteLine();
            Console.WriteLine("Usage:");
            Console.WriteLine("  iFlyIME-StatusBar-Positioner.exe                       Launch GUI");
            Console.WriteLine("  iFlyIME-StatusBar-Positioner.exe --get                 Show current config & screen info");
            Console.WriteLine("  iFlyIME-StatusBar-Positioner.exe --set <X> <Y>         Set Windows_Left and Windows_Top");
            Console.WriteLine("  iFlyIME-StatusBar-Positioner.exe --capture [--save]    Capture live status bar coordinates");
            Console.WriteLine("  iFlyIME-StatusBar-Positioner.exe --reset               Remove custom coordinates (use default)");
            Console.WriteLine("  iFlyIME-StatusBar-Positioner.exe --restore             Restore config from .bak_pos backup");
            Console.WriteLine("  iFlyIME-StatusBar-Positioner.exe --restart             Restart iFlyInput.exe");
            Console.WriteLine();
            Console.WriteLine("Options:");
            Console.WriteLine("  --no-restart       Do not restart iFlyInput.exe after modifying config");
            Console.WriteLine("  --data-dir <path>  Override iFlyIME LocalLow config directory");
            Console.WriteLine("  --help, -h         Show this help message");
        }
    }
}
