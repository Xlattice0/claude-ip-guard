using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace ClaudeIPGuard
{
    public class KillReport
    {
        public int KilledCount { get; set; }
        public List<string> KilledProcessSummaries { get; set; }

        public KillReport()
        {
            KilledProcessSummaries = new List<string>();
        }
    }

    public static class ClaudeProcessGuard
    {
        private static readonly int SelfPid = Process.GetCurrentProcess().Id;

        private static readonly string[] TargetProcessNames = new string[]
        {
            "claude",
            "cowork-svc",
            "claude-ssh-broker",
            "claude-ssh-proxy",
            "claude-ssh-askpass"
        };

        private static string _cachedStoreAppId = null;

        public static int CountRunningClaudeProcesses()
        {
            int count = 0;
            try
            {
                Process[] procs = Process.GetProcessesByName("claude");
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        if (procs[i].Id != SelfPid && !procs[i].HasExited)
                        {
                            count++;
                        }
                    }
                    catch
                    {
                        count++;
                    }
                    finally
                    {
                        procs[i].Dispose();
                    }
                }
            }
            catch
            {
            }
            return count;
        }

        public static KillReport ForceKillClaude()
        {
            KillReport report = new KillReport();
            HashSet<int> killedPids = new HashSet<int>();

            // Step 1: Immediate Win32 TerminateProcess via Process.Kill() (< 2ms latency)
            for (int n = 0; n < TargetProcessNames.Length; n++)
            {
                string procName = TargetProcessNames[n];
                Process[] procs = null;
                try
                {
                    procs = Process.GetProcessesByName(procName);
                }
                catch
                {
                    continue;
                }

                for (int i = 0; i < procs.Length; i++)
                {
                    Process p = procs[i];
                    try
                    {
                        int pid = p.Id;
                        if (pid == SelfPid || killedPids.Contains(pid)) continue;
                        p.Kill();
                        killedPids.Add(pid);
                        report.KilledProcessSummaries.Add(string.Format("{0}.exe (PID {1})", procName, pid));
                    }
                    catch
                    {
                    }
                    finally
                    {
                        p.Dispose();
                    }
                }
            }

            // Also check chrome-native-host.exe ONLY if its path belongs to Claude
            try
            {
                Process[] nativeHosts = Process.GetProcessesByName("chrome-native-host");
                for (int i = 0; i < nativeHosts.Length; i++)
                {
                    Process p = nativeHosts[i];
                    try
                    {
                        int pid = p.Id;
                        if (pid == SelfPid || killedPids.Contains(pid)) continue;
                        string path = "";
                        try
                        {
                            if (p.MainModule != null) path = p.MainModule.FileName ?? "";
                        }
                        catch
                        {
                        }
                        if (path.IndexOf("Claude", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            p.Kill();
                            killedPids.Add(pid);
                            report.KilledProcessSummaries.Add(string.Format("chrome-native-host.exe (PID {0})", pid));
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        p.Dispose();
                    }
                }
            }
            catch
            {
            }

            // Step 2: Reap any lingering child tree via taskkill /F /T if any Claude process was present or still remains
            if (killedPids.Count > 0 || CountRunningClaudeProcesses() > 0)
            {
                RunTaskKillTree("claude.exe");
                RunTaskKillTree("cowork-svc.exe");
            }

            report.KilledCount = killedPids.Count;
            return report;
        }

        private static void RunTaskKillTree(string imageName)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "taskkill.exe";
                psi.Arguments = "/F /T /IM " + imageName;
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process proc = Process.Start(psi))
                {
                    if (proc != null)
                    {
                        proc.WaitForExit(800);
                    }
                }
            }
            catch
            {
            }
        }

        public static string DiscoverClaudeLaunchTarget(out bool isStoreApp)
        {
            isStoreApp = false;

            // 1. Check user-specified and traditional desktop installations first
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] exeCandidates = new string[]
            {
                @"D:\App\Claude\claude.exe",
                Path.Combine(localAppData, "AnthropicClaude", "claude.exe"),
                Path.Combine(localAppData, "Programs", "claude", "Claude.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Claude", "Claude.exe")
            };

            for (int i = 0; i < exeCandidates.Length; i++)
            {
                if (File.Exists(exeCandidates[i]))
                {
                    return exeCandidates[i];
                }
            }

            // 2. Check Microsoft Store / MSIX AppModel Repository in Registry
            if (!string.IsNullOrEmpty(_cachedStoreAppId))
            {
                isStoreApp = true;
                return _cachedStoreAppId;
            }

            try
            {
                const string pkgKeyPath = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(pkgKeyPath, false))
                {
                    if (key != null)
                    {
                        string[] subNames = key.GetSubKeyNames();
                        for (int i = 0; i < subNames.Length; i++)
                        {
                            string pkgFullName = subNames[i];
                            if (pkgFullName.StartsWith("Claude_", StringComparison.OrdinalIgnoreCase))
                            {
                                int firstUnderscore = pkgFullName.IndexOf('_');
                                int doubleUnderscore = pkgFullName.LastIndexOf("__", StringComparison.Ordinal);
                                if (firstUnderscore > 0 && doubleUnderscore > firstUnderscore)
                                {
                                    string prefix = pkgFullName.Substring(0, firstUnderscore);
                                    string pubId = pkgFullName.Substring(doubleUnderscore + 2);
                                    _cachedStoreAppId = prefix + "_" + pubId + "!Claude";
                                    isStoreApp = true;
                                    return _cachedStoreAppId;
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            // 3. Fallback known publisher ID for official Anthropic Store package
            string winAppsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps");
            if (Directory.Exists(winAppsDir))
            {
                _cachedStoreAppId = "Claude_pzs8sxrjxfjjc!Claude";
                isStoreApp = true;
                return _cachedStoreAppId;
            }

            return null;
        }

        public static string GetSplashLauncherPath()
        {
            try
            {
                string exeDir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
                string psPath = Path.Combine(exeDir, "splash", "launcher", "launch.ps1");
                if (File.Exists(psPath))
                {
                    return psPath;
                }
            }
            catch
            {
            }
            return null;
        }

        public static bool LaunchClaudeDesktop(bool useSplashAnimation, out string errorMessage)
        {
            errorMessage = "";
            try
            {
                bool isStore;
                string target = DiscoverClaudeLaunchTarget(out isStore);
                if (string.IsNullOrEmpty(target))
                {
                    errorMessage = "未在本机检测到已安装的 Claude 桌面客户端";
                    return false;
                }

                // If splash animation is enabled, play claude-desktop-splash
                string splashPs = useSplashAnimation ? GetSplashLauncherPath() : null;
                if (!string.IsNullOrEmpty(splashPs))
                {
                    try
                    {
                        string launcherDir = Path.GetDirectoryName(splashPs);
                        string cfgJsonPath = Path.Combine(launcherDir, "config.json");
                        string cfgContent = isStore
                            ? "{\"aumid\":\"" + target.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"}"
                            : "{\"exePath\":\"" + target.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"}";
                        File.WriteAllText(cfgJsonPath, cfgContent);

                        ProcessStartInfo splashPsi = new ProcessStartInfo();
                        splashPsi.FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
                        splashPsi.Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + splashPs + "\"";
                        splashPsi.WorkingDirectory = launcherDir;
                        splashPsi.UseShellExecute = false;
                        splashPsi.CreateNoWindow = true;
                        splashPsi.WindowStyle = ProcessWindowStyle.Hidden;
                        Process.Start(splashPsi);
                        return true;
                    }
                    catch
                    {
                        // Fallback cleanly to direct launch if splash launcher fails
                    }
                }

                if (isStore)
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = "explorer.exe";
                    psi.Arguments = "shell:AppsFolder\\" + target;
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    return true;
                }
                else
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = target;
                    psi.WorkingDirectory = Path.GetDirectoryName(target);
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                    return true;
                }
            }
            catch (Exception ex)
            {
                errorMessage = "启动 Claude 失败: " + ex.Message;
                return false;
            }
        }
    }
}
