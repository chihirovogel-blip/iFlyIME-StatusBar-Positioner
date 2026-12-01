using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Xml;
using Microsoft.Win32;

namespace IFlyImePositioner
{
    public sealed class MonitorInfo
    {
        public Rectangle Bounds { get; set; }
        public Rectangle WorkingArea { get; set; }
        public float Dpi { get; set; }
        public double Scale { get; set; }
        public int EstimatedBarWidth { get; set; }
        public int EstimatedBarHeight { get; set; }
    }

    public static class Win32Helper
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        private const uint ATTACH_PARENT_PROCESS = 0xFFFFFFFFu;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref int lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(uint dwProcessId);

        public static void TryAttachParentConsole()
        {
            try
            {
                if (!Console.IsOutputRedirected)
                {
                    AttachConsole(ATTACH_PARENT_PROCESS);
                }
            }
            catch
            {
            }
        }

        public static MonitorInfo GetPrimaryMonitorInfo()
        {
            Screen primary = Screen.PrimaryScreen;
            float dpi = 96f;
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    if (g.DpiX > 0f)
                    {
                        dpi = g.DpiX;
                    }
                }
            }
            catch
            {
                dpi = 96f;
            }

            double scale = dpi / 96.0;
            MonitorInfo info = new MonitorInfo();
            info.Bounds = primary.Bounds;
            info.WorkingArea = primary.WorkingArea;
            info.Dpi = dpi;
            info.Scale = scale;
            info.EstimatedBarWidth = Math.Max(100, (int)Math.Round(146.0 * scale));
            info.EstimatedBarHeight = Math.Max(20, (int)Math.Round(29.0 * scale));
            return info;
        }

        public static bool TryCaptureLiveStatusBar(out Rectangle rect, out string detail)
        {
            Rectangle fallbackRect = Rectangle.Empty;
            string fallbackDetail = null;
            Rectangle bestRect = Rectangle.Empty;
            string bestDetail = null;
            int currentPid = Process.GetCurrentProcess().Id;

            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!IsWindowVisible(hWnd))
                {
                    return true;
                }

                RECT r;
                if (!GetWindowRect(hWnd, out r))
                {
                    return true;
                }

                int w = r.Right - r.Left;
                int h = r.Bottom - r.Top;
                if (w < 80 || w > 600 || h < 16 || h > 100)
                {
                    return true;
                }

                int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
                bool isTopMost = (exStyle & WS_EX_TOPMOST) != 0;
                if (!isTopMost)
                {
                    return true;
                }

                uint pid;
                GetWindowThreadProcessId(hWnd, out pid);
                if (pid == 0 || pid == (uint)currentPid)
                {
                    return true;
                }

                string procName = GetProcessNameById(pid);
                StringBuilder cls = new StringBuilder(256);
                GetClassName(hWnd, cls, cls.Capacity);
                StringBuilder txt = new StringBuilder(256);
                GetWindowText(hWnd, txt, txt.Capacity);

                string className = cls.ToString();
                string windowText = txt.ToString();

                if (string.Equals(procName, "iFlyInput", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(procName, "iFlyPlatform", StringComparison.OrdinalIgnoreCase))
                {
                    bestRect = new Rectangle(r.Left, r.Top, w, h);
                    bestDetail = string.Format("PID={0} ({1}), Class={2}", pid, procName, className);
                    return false;
                }

                bool classHint =
                    className.IndexOf("Status", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    className.IndexOf("BaseGUI", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    className.IndexOf("iFly", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    windowText.IndexOf("讯飞", StringComparison.OrdinalIgnoreCase) >= 0;

                if (classHint && fallbackRect.IsEmpty && w <= 450 && h <= 80)
                {
                    fallbackRect = new Rectangle(r.Left, r.Top, w, h);
                    fallbackDetail = string.Format("PID={0} ({1}), Class={2}", pid, procName, className);
                }

                return true;
            }, IntPtr.Zero);

            if (!bestRect.IsEmpty)
            {
                rect = bestRect;
                detail = bestDetail;
                return true;
            }
            if (!fallbackRect.IsEmpty)
            {
                rect = fallbackRect;
                detail = fallbackDetail;
                return true;
            }

            rect = Rectangle.Empty;
            detail = "未检测到可见的讯飞输入法悬浮状态栏窗口（请先切出中文输入法状态栏后再试）。";
            return false;
        }

        public static bool IsIFlyInputRunning()
        {
            Process[] procs = Process.GetProcessesByName("iFlyInput");
            return procs != null && procs.Length > 0;
        }

        public static string FindIFlyInputExe(string dataDir)
        {
            Process[] procs = Process.GetProcessesByName("iFlyInput");
            for (int i = 0; i < procs.Length; i++)
            {
                string p = GetProcessPathById((uint)procs[i].Id);
                if (!string.IsNullOrEmpty(p) && File.Exists(p))
                {
                    return p;
                }
            }

            string[] xmlCandidates = new string[]
            {
                string.IsNullOrEmpty(dataDir) ? string.Empty : Path.Combine(dataDir, "iflyImeCfg.xml"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "iFly Info Tek\\iFlyIME\\iflyImeCfg.xml")
            };

            for (int i = 0; i < xmlCandidates.Length; i++)
            {
                string xmlPath = xmlCandidates[i];
                if (string.IsNullOrEmpty(xmlPath) || !File.Exists(xmlPath))
                {
                    continue;
                }
                string installDir = ReadInstallPathFromXml(xmlPath);
                if (!string.IsNullOrEmpty(installDir))
                {
                    string candidate = Path.Combine(installDir, "iFlyInput.exe");
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("iFlyInput");
                        if (val != null)
                        {
                            string cmd = val.ToString().Trim();
                            string exe = ExtractExePath(cmd);
                            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                            {
                                return exe;
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            return null;
        }

        public static bool RestartIFlyInput(string dataDir, out string message)
        {
            string exePath = FindIFlyInputExe(dataDir);
            if (string.IsNullOrEmpty(exePath))
            {
                message = "未找到 iFlyInput.exe 安装路径，请手动重启输入法或注销重登生效。";
                return false;
            }

            try
            {
                Process[] procs = Process.GetProcessesByName("iFlyInput");
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        procs[i].Kill();
                        procs[i].WaitForExit(3000);
                    }
                    catch
                    {
                    }
                }

                Thread.Sleep(800);

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exePath;
                psi.Arguments = "/start";
                psi.WorkingDirectory = Path.GetDirectoryName(exePath);
                psi.UseShellExecute = false;
                Process.Start(psi);

                Thread.Sleep(1200);
                Process[] running = Process.GetProcessesByName("iFlyInput");
                if (running != null && running.Length > 0)
                {
                    message = string.Format("已重启 iFlyInput.exe (PID={0})。", running[0].Id);
                    return true;
                }

                message = "已启动 iFlyInput.exe，等待输入法激活。";
                return true;
            }
            catch (Exception ex)
            {
                message = "重启 iFlyInput.exe 失败：" + ex.Message;
                return false;
            }
        }

        private static string ReadInstallPathFromXml(string xmlPath)
        {
            try
            {
                XmlDocument doc = new XmlDocument();
                doc.Load(xmlPath);
                XmlNode node = doc.SelectSingleNode("/config/installPath_ver2");
                if (node != null && !string.IsNullOrEmpty(node.InnerText))
                {
                    return node.InnerText.Trim();
                }
            }
            catch
            {
            }
            return null;
        }

        private static string ExtractExePath(string cmd)
        {
            if (string.IsNullOrEmpty(cmd))
            {
                return null;
            }
            if (cmd.StartsWith("\"", StringComparison.Ordinal))
            {
                int end = cmd.IndexOf('"', 1);
                if (end > 1)
                {
                    return cmd.Substring(1, end - 1);
                }
            }
            int exeIdx = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx > 0)
            {
                return cmd.Substring(0, exeIdx + 4).Trim();
            }
            return cmd;
        }

        private static string GetProcessPathById(uint pid)
        {
            IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hProc == IntPtr.Zero)
            {
                return null;
            }
            try
            {
                StringBuilder sb = new StringBuilder(1024);
                int size = sb.Capacity;
                if (QueryFullProcessImageName(hProc, 0, sb, ref size))
                {
                    return sb.ToString();
                }
            }
            finally
            {
                CloseHandle(hProc);
            }
            return null;
        }

        private static string GetProcessNameById(uint pid)
        {
            string path = GetProcessPathById(pid);
            if (!string.IsNullOrEmpty(path))
            {
                return Path.GetFileNameWithoutExtension(path);
            }
            try
            {
                Process p = Process.GetProcessById((int)pid);
                return p.ProcessName;
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
