using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClaudeIPGuard
{
    public static class Program
    {
        private const string MutexName = @"Local\ClaudeIPGuard_SingleInstance_Mutex";
        private const string WakeEventName = @"Local\ClaudeIPGuard_WakeExisting_Event";

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);
        private const int ATTACH_PARENT_PROCESS = -1;

        [STAThread]
        public static int Main(string[] args)
        {
            bool runSelfTest = false;
            bool startMinimized = false;
            bool autoArm = false;
            string previewDir = null;

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = (args[i] ?? "").Trim().ToLowerInvariant();
                    if (a == "--self-test") runSelfTest = true;
                    else if (a == "--minimized") startMinimized = true;
                    else if (a == "--auto-arm") autoArm = true;
                    else if (a == "--render-preview" && i + 1 < args.Length)
                    {
                        previewDir = args[i + 1];
                        i++;
                    }
                }
            }

            if (!string.IsNullOrEmpty(previewDir))
            {
                return RenderPreviewSnapshots(previewDir);
            }

            if (runSelfTest)
            {
                AttachConsole(ATTACH_PARENT_PROCESS);
                return RunCliSelfTest();
            }

            bool createdNew;
            using (Mutex singleMutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    // Signal existing instance to bring its main window up from system tray
                    try
                    {
                        using (EventWaitHandle wakeEvt = EventWaitHandle.OpenExisting(WakeEventName))
                        {
                            wakeEvt.Set();
                        }
                    }
                    catch
                    {
                    }
                    return 0;
                }

                EventWaitHandle wakeHandle = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

                GuardCoordinator coordinator = new GuardCoordinator();
                MainWindow mainWin = new MainWindow(coordinator, startMinimized, autoArm);

                Thread wakeListener = new Thread(delegate()
                {
                    while (true)
                    {
                        try
                        {
                            wakeHandle.WaitOne();
                            if (app.Dispatcher.HasShutdownStarted) break;
                            app.Dispatcher.BeginInvoke(new Action(delegate
                            {
                                mainWin.ShowAndActivateWindow();
                            }));
                        }
                        catch
                        {
                            break;
                        }
                    }
                });
                wakeListener.IsBackground = true;
                wakeListener.Start();

                if (!startMinimized)
                {
                    mainWin.Show();
                }

                app.Run();
                return 0;
            }
        }

        private static int RunCliSelfTest()
        {
            int passed = 0;
            int failed = 0;

            Action<string, bool> check = delegate(string name, bool ok)
            {
                if (ok)
                {
                    passed++;
                    Console.WriteLine("[PASS] " + name);
                }
                else
                {
                    failed++;
                    Console.WriteLine("[FAIL] " + name);
                }
            };

            Console.WriteLine("=== ClaudeIPGuard Automated Self-Test ===");

            // 1. Proxy parser tests
            LocalProxyEndpoint p1 = ProxyProbeEngine.ParseProxyString("127.0.0.1:10808");
            check("Parse mixed proxy 127.0.0.1:10808", p1.IsEnabled && p1.Host == "127.0.0.1" && p1.Port == 10808 && p1.ProtocolHint == "auto");

            LocalProxyEndpoint p2 = ProxyProbeEngine.ParseProxyString("http=127.0.0.1:10809;https=127.0.0.1:7890;socks=127.0.0.1:10808");
            check("Parse multi-protocol system proxy string", p2.IsEnabled && p2.Port == 7890 && p2.ProtocolHint == "http");

            LocalProxyEndpoint p3 = ProxyProbeEngine.ParseProxyString("socks5://127.0.0.1:10808");
            check("Parse socks5:// explicit URI", p3.IsEnabled && p3.Port == 10808 && p3.ProtocolHint == "socks5");

            // 2. IP Matcher tests (Exact, Subnet /24, Country Lock)
            ProbeResult sampleUs = new ProbeResult { Success = true, Ip = "198.51.100.10", Country = "US", Colo = "EWR" };
            ProbeResult sampleSameSub = new ProbeResult { Success = true, Ip = "198.51.100.55", Country = "US", Colo = "EWR" };
            ProbeResult sampleDiffSub = new ProbeResult { Success = true, Ip = "198.51.101.10", Country = "US", Colo = "EWR" };
            ProbeResult sampleCn = new ProbeResult { Success = true, Ip = "203.0.113.5", Country = "CN", Colo = "HKG" };

            string reason;
            check("ExactIp match identical IP", IpMatcher.Evaluate(MatchStrictness.ExactIp, "198.51.100.10", "US", sampleUs, out reason));
            check("ExactIp trip on 1-octet change", !IpMatcher.Evaluate(MatchStrictness.ExactIp, "198.51.100.10", "US", sampleSameSub, out reason));
            check("Subnet24 allow same /24 IP", IpMatcher.Evaluate(MatchStrictness.Subnet24, "198.51.100.10", "US", sampleSameSub, out reason));
            check("Subnet24 trip on cross /24 IP", !IpMatcher.Evaluate(MatchStrictness.Subnet24, "198.51.100.10", "US", sampleDiffSub, out reason));
            check("CountryLock allow US", IpMatcher.Evaluate(MatchStrictness.CountryLock, "", "US", sampleDiffSub, out reason));
            check("CountryLock trip on CN leak", !IpMatcher.Evaluate(MatchStrictness.CountryLock, "", "US", sampleCn, out reason));
            check("High-risk region detector flags CN & HK", IpMatcher.IsHighRiskRegionForClaude("CN") && IpMatcher.IsHighRiskRegionForClaude("HK") && !IpMatcher.IsHighRiskRegionForClaude("US"));

            // 3. Claude Store / Desktop launch discovery
            bool isStore;
            string claudeTarget = ClaudeProcessGuard.DiscoverClaudeLaunchTarget(out isStore);
            check("Discover local Claude Desktop target (" + (claudeTarget ?? "none") + ")", !string.IsNullOrEmpty(claudeTarget));

            // 4. Live System Proxy & claude.ai/cdn-cgi/trace probe test
            LocalProxyEndpoint sysEp = ProxyProbeEngine.ReadSystemProxy();
            Console.WriteLine("[INFO] Active System Proxy: " + sysEp.DisplayText);
            if (sysEp.IsEnabled)
            {
                bool portUp = ProxyProbeEngine.CheckLocalPortAlive(sysEp.Host, sysEp.Port, 400);
                check("Local proxy TCP port fast check (" + sysEp.Host + ":" + sysEp.Port + ")", portUp);
            }
            check("Closed port fast rejection (<400ms)", !ProxyProbeEngine.CheckLocalPortAlive("127.0.0.1", 65431, 250));

            GuardConfig defCfg = new GuardConfig();
            ProbeResult liveProbe = ProxyProbeEngine.ProbeClaudeExitSync(defCfg, 4500);
            Console.WriteLine("[INFO] Live claude.ai exit probe: " + liveProbe.FormattedIpAndLoc + " (" + liveProbe.LatencyMs + " ms)");
            check("Live claude.ai/cdn-cgi/trace probe succeeded", liveProbe.Success && !string.IsNullOrEmpty(liveProbe.Ip));

            // 5. WPF UI visual tree & template smoke test
            bool uiOk = false;
            string uiErr = "";
            try
            {
                GuardCoordinator testCoord = new GuardCoordinator();
                MainWindow testWin = new MainWindow(testCoord, false, false);
                testWin.Left = -10000;
                testWin.Top = -10000;
                testWin.ShowActivated = false;
                testWin.Show();
                testWin.UpdateLayout();

                AlertPopupWindow testPopup = new AlertPopupWindow(testCoord, null);
                testPopup.UpdateAlertContent(new EmergencyAlertEventArgs
                {
                    Reason = "Self-test alert render",
                    BaselineDescription = "198.51.100.10 [US]",
                    ObservedDescription = "203.0.113.5 [CN]",
                    KilledProcessCount = 2,
                    Timestamp = DateTime.Now
                });
                testPopup.Left = -10000;
                testPopup.Top = -10000;
                testPopup.ShowActivated = false;
                testPopup.Show();
                testPopup.UpdateLayout();

                FrameworkElement mainRoot = testWin.Content as FrameworkElement;
                FrameworkElement popupRoot = testPopup.Content as FrameworkElement;
                uiOk = (mainRoot != null && mainRoot.ActualWidth > 0 && popupRoot != null && popupRoot.ActualWidth > 0);
                testPopup.Close();
                testWin.ExitApplicationCompletely();
            }
            catch (Exception ex)
            {
                uiErr = ex.ToString();
            }
            if (!uiOk && !string.IsNullOrEmpty(uiErr))
            {
                Console.WriteLine("[UI_ERROR] " + uiErr);
            }
            check("WPF MainWindow & AlertPopupWindow layout and template render", uiOk);

            Console.WriteLine(string.Format("=== Result: {0} Passed, {1} Failed ===", passed, failed));
            Console.Out.Flush();
            return failed == 0 ? 0 : 1;
        }

        private static int RenderPreviewSnapshots(string outDir)
        {
            try
            {
                if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);

                GuardCoordinator coord = new GuardCoordinator();
                MainWindow win = new MainWindow(coord, false, false);
                win.Left = -10000;
                win.Top = -10000;
                win.ShowActivated = false;
                win.Show();

                // 1. Stopped initial preview
                PumpDispatcher();
                win.UpdateLayout();
                SaveVisualPng(win.Content as FrameworkElement, 392, 504, Path.Combine(outDir, "preview_idle.png"));

                // 2. ArmedSafe (Claude Orange glowing state)
                System.Reflection.FieldInfo stateField = typeof(GuardCoordinator).GetField("_state", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                System.Reflection.FieldInfo probeField = typeof(GuardCoordinator).GetField("_lastProbe", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (probeField != null)
                {
                    probeField.SetValue(coord, new ProbeResult { Success = true, Ip = "198.51.100.10", Country = "US", Colo = "EWR", LatencyMs = 142, RouteDescription = "系统代理 127.0.0.1:10808", Timestamp = DateTime.Now });
                }
                if (stateField != null)
                {
                    stateField.SetValue(coord, GuardState.ArmedSafe);
                }
                System.Reflection.MethodInfo refreshHero = typeof(MainWindow).GetMethod("RefreshHeroAndTelemetry", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (refreshHero != null) refreshHero.Invoke(win, null);
                PumpDispatcher();
                win.UpdateLayout();
                SaveVisualPng(win.Content as FrameworkElement, 392, 504, Path.Combine(outDir, "preview_armed_orange.png"));

                // 2b. Inline Auto-Proxy IP detection expanded preview
                System.Reflection.MethodInfo openEdit = typeof(MainWindow).GetMethod("SetInlineIpEditorOpen", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (openEdit != null)
                {
                    openEdit.Invoke(win, new object[] { true });
                    PumpDispatcher();
                    win.UpdateLayout();
                    SaveVisualPng(win.Content as FrameworkElement, 392, 504, Path.Combine(outDir, "preview_inline_auto.png"));
                    openEdit.Invoke(win, new object[] { false });
                }

                // 3. Settings page preview
                System.Reflection.MethodInfo switchMethod = typeof(MainWindow).GetMethod(
                    "SwitchToPage",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (switchMethod != null)
                {
                    object settingsEnum = Enum.ToObject(switchMethod.GetParameters()[0].ParameterType, 1);
                    switchMethod.Invoke(win, new object[] { settingsEnum });
                    PumpDispatcher();
                    win.UpdateLayout();
                    SaveVisualPng(win.Content as FrameworkElement, 392, 504, Path.Combine(outDir, "preview_settings.png"));
                }

                // 3b. Custom Tray Menu preview
                TrayMenuWindow trayMenu = new TrayMenuWindow(coord, null, null, null, null);
                trayMenu.Left = -10000;
                trayMenu.Top = -10000;
                trayMenu.ShowActivated = false;
                trayMenu.Show();
                PumpDispatcher();
                trayMenu.UpdateLayout();
                SaveVisualPng(trayMenu.Content as FrameworkElement, 248, (int)Math.Ceiling(trayMenu.ActualHeight > 50 ? trayMenu.ActualHeight : 230), Path.Combine(outDir, "preview_tray_menu.png"));
                trayMenu.Close();

                // 4. Alert Popup preview
                AlertPopupWindow popup = new AlertPopupWindow(coord, null);
                popup.UpdateAlertContent(new EmergencyAlertEventArgs
                {
                    Reason = "出口 IP 异常跳变（目标: 198.51.100.10，当前: 203.0.113.5 [CN]）",
                    BaselineDescription = "198.51.100.10 [US]",
                    ObservedDescription = "203.0.113.5 [CN]",
                    KilledProcessCount = 2,
                    Timestamp = DateTime.Now
                });
                popup.Left = -10000;
                popup.Top = -10000;
                popup.ShowActivated = false;
                popup.Show();
                PumpDispatcher();
                popup.UpdateLayout();
                FrameworkElement popRoot = popup.Content as FrameworkElement;
                SaveVisualPng(popRoot, 400, (int)Math.Ceiling(popup.ActualHeight > 50 ? popup.ActualHeight : 290), Path.Combine(outDir, "preview_alert.png"));

                popup.Close();
                coord.StopGuard("Preview finished");
                win.ExitApplicationCompletely();
                return 0;
            }
            catch
            {
                return 1;
            }
        }

        private static void PumpDispatcher()
        {
            System.Windows.Threading.DispatcherFrame frame = new System.Windows.Threading.DispatcherFrame();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
                System.Windows.Threading.DispatcherPriority.ContextIdle,
                new Action(delegate { frame.Continue = false; }));
            System.Windows.Threading.Dispatcher.PushFrame(frame);
        }

        private static void SaveVisualPng(FrameworkElement visual, int width, int height, string filePath)
        {
            if (visual == null) return;
            Size size = new Size(width, height);
            visual.Measure(size);
            visual.Arrange(new Rect(size));
            visual.UpdateLayout();

            RenderTargetBitmap rtb = new RenderTargetBitmap(width * 2, height * 2, 192, 192, PixelFormats.Pbgra32);
            rtb.Render(visual);

            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (FileStream fs = new FileStream(filePath, FileMode.Create, FileAccess.Write))
            {
                enc.Save(fs);
            }
        }
    }
}
