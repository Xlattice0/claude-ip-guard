using System;
using System.Collections.Generic;
using System.Media;
using System.Threading;
using System.Threading.Tasks;

namespace ClaudeIPGuard
{
    public class EmergencyAlertEventArgs : EventArgs
    {
        public string Reason { get; set; }
        public string BaselineDescription { get; set; }
        public string ObservedDescription { get; set; }
        public int KilledProcessCount { get; set; }
        public DateTime Timestamp { get; set; }
    }

    public class GuardCoordinator : IDisposable
    {
        private readonly object _stateLock = new object();
        private GuardConfig _config;
        private GuardState _state = GuardState.Stopped;
        private ProbeResult _lastProbe;

        // Baseline locked when arming
        private string _lockedIp = "";
        private string _lockedCountry = "";
        private bool _requireLocalProxyAlive = false;
        private string _lockedProxyHost = "";
        private int _lockedProxyPort = 0;
        private bool _requireTunAlive = false;

        private Timer _localFastTimer;
        private CancellationTokenSource _remoteLoopCts;
        private int _localCheckBusy = 0;
        private int _probeBusy = 0;

        private readonly List<GuardLogEntry> _logs;

        public event EventHandler StateOrTelemetryChanged;
        public event EventHandler<EmergencyAlertEventArgs> EmergencyTripped;
        public event EventHandler LogsChanged;

        public GuardCoordinator()
        {
            _config = StorageManager.LoadConfig();
            _logs = StorageManager.LoadLogs();
            _localFastTimer = new Timer(OnLocalFastTick, null, 300, 250);
        }

        public GuardConfig Config
        {
            get { lock (_stateLock) { return _config.Clone(); } }
        }

        public GuardState State
        {
            get { lock (_stateLock) { return _state; } }
        }

        public ProbeResult LastProbe
        {
            get { lock (_stateLock) { return _lastProbe; } }
        }

        public string LockedBaselineText
        {
            get
            {
                lock (_stateLock)
                {
                    if (_state == GuardState.Stopped)
                    {
                        return FormatExpectedTarget(_config);
                    }
                    return FormatActiveBaseline(_config, _lockedIp, _lockedCountry);
                }
            }
        }

        public List<GuardLogEntry> GetLogsSnapshot()
        {
            lock (_logs)
            {
                return new List<GuardLogEntry>(_logs);
            }
        }

        public void ClearLogs()
        {
            lock (_logs)
            {
                _logs.Clear();
                StorageManager.SaveLogs(_logs);
            }
            RaiseLogsChanged();
        }

        public void UpdateConfig(GuardConfig newConfig)
        {
            if (newConfig == null) return;
            GuardConfig clean = newConfig.Clone();
            lock (_stateLock)
            {
                _config = clean;
                if (_state != GuardState.Stopped && clean.SourceMode == IpSourceMode.ManualTarget)
                {
                    _lockedIp = clean.TargetIp;
                    _lockedCountry = clean.TargetCountry;
                }
            }
            StorageManager.SaveConfig(clean);
            RaiseStateChanged();
        }

        public void ApplyConfirmedAutoProbe(ProbeResult confirmed)
        {
            if (confirmed == null || !confirmed.Success || string.IsNullOrEmpty(confirmed.Ip))
            {
                return;
            }

            GuardConfig cfg = this.Config;
            cfg.SourceMode = IpSourceMode.AutoProxy;
            cfg.TargetIp = confirmed.Ip;
            cfg.TargetCountry = confirmed.Country ?? "";

            LocalProxyEndpoint ep = ProxyProbeEngine.ResolveEffectiveEndpoint(cfg);
            List<string> tuns = ProxyProbeEngine.GetActiveTunAdapterNames();
            bool wasActive = false;

            lock (_stateLock)
            {
                _config = cfg;
                _lastProbe = confirmed;
                wasActive = (_state != GuardState.Stopped);
                if (wasActive)
                {
                    _lockedIp = confirmed.Ip;
                    _lockedCountry = confirmed.Country ?? "";
                    _requireLocalProxyAlive = ep.IsEnabled;
                    _lockedProxyHost = ep.IsEnabled ? ep.Host : "";
                    _lockedProxyPort = ep.IsEnabled ? ep.Port : 0;
                    _requireTunAlive = (!ep.IsEnabled && tuns.Count > 0);
                    _state = GuardState.ArmedSafe;
                }
            }

            StorageManager.SaveConfig(cfg);
            if (wasActive)
            {
                AddLog("INFO", "已重新检测并更新代理基准 IP", "新锁定出口: " + confirmed.FormattedIpAndLoc);
            }
            RaiseStateChanged();
        }

        public async Task<ProbeResult> RefreshProbeOnceAsync()
        {
            GuardConfig cfg = this.Config;
            ProbeResult res = await ProxyProbeEngine.ProbeClaudeExitAsync(cfg, 3500).ConfigureAwait(false);
            lock (_stateLock)
            {
                _lastProbe = res;
            }
            RaiseStateChanged();
            return res;
        }

        public async Task<Tuple<bool, string>> ArmGuardAsync(bool allowHighRiskRegion)
        {
            GuardConfig cfg = this.Config;
            ProbeResult initial = await ProxyProbeEngine.ProbeClaudeExitAsync(cfg, 4000).ConfigureAwait(false);
            lock (_stateLock)
            {
                _lastProbe = initial;
            }

            if (!initial.Success)
            {
                RaiseStateChanged();
                return Tuple.Create(false, "无法开启守护：当前 Claude 线路探测失败（" + initial.ErrorMessage + "）。请先检查代理是否已正常连接。");
            }

            string targetIp = cfg.TargetIp;
            string targetCountry = cfg.TargetCountry;

            if (cfg.SourceMode == IpSourceMode.AutoProxy)
            {
                if (!allowHighRiskRegion && IpMatcher.IsHighRiskRegionForClaude(initial.Country))
                {
                    RaiseStateChanged();
                    return Tuple.Create(false, "RISK_REGION:" + initial.FormattedIpAndLoc);
                }

                targetIp = initial.Ip;
                targetCountry = initial.Country;
                cfg.TargetIp = targetIp;
                cfg.TargetCountry = targetCountry;
                StorageManager.SaveConfig(cfg);
            }
            else
            {
                string mismatchReason;
                if (!IpMatcher.Evaluate(cfg.Strictness, targetIp, targetCountry, initial, out mismatchReason))
                {
                    RaiseStateChanged();
                    return Tuple.Create(false, "当前出口与你设置的目标不匹配，为防止误杀已拒绝启动：\n" + mismatchReason);
                }
            }

            LocalProxyEndpoint ep = ProxyProbeEngine.ResolveEffectiveEndpoint(cfg);
            List<string> tuns = ProxyProbeEngine.GetActiveTunAdapterNames();

            StopRemoteLoop();
            CancellationTokenSource cts = new CancellationTokenSource();

            lock (_stateLock)
            {
                _config = cfg;
                _lockedIp = targetIp;
                _lockedCountry = targetCountry;
                _requireLocalProxyAlive = ep.IsEnabled;
                _lockedProxyHost = ep.IsEnabled ? ep.Host : "";
                _lockedProxyPort = ep.IsEnabled ? ep.Port : 0;
                _requireTunAlive = (!ep.IsEnabled && tuns.Count > 0);
                _state = GuardState.ArmedSafe;
                _remoteLoopCts = cts;
            }

            AddLog("INFO", "已开启实时 IP 守护",
                string.Format("锁定基准: {0} | 线路: {1}", FormatActiveBaseline(cfg, targetIp, targetCountry), initial.RouteDescription));

            RaiseStateChanged();
            Task unusedBgLoop = Task.Run(() => RemotePollLoopAsync(cts.Token));
            return Tuple.Create(true, "实时守护已启动");
        }

        public void StopGuard(string reasonNote)
        {
            StopRemoteLoop();
            bool wasActive = false;
            lock (_stateLock)
            {
                wasActive = (_state != GuardState.Stopped);
                _state = GuardState.Stopped;
                _requireLocalProxyAlive = false;
                _requireTunAlive = false;
            }
            if (wasActive)
            {
                AddLog("INFO", "已停止 IP 守护", reasonNote ?? "用户手动停止");
            }
            RaiseStateChanged();
        }

        public async Task<Tuple<bool, string>> SafeLaunchClaudeAsync()
        {
            GuardState currentState = this.State;
            if (currentState == GuardState.TrippedLocked)
            {
                return Tuple.Create(false, "当前处于【异常熔断封锁】状态！请先修复代理节点等待 IP 恢复正常后再启动 Claude。");
            }

            GuardConfig cfg = this.Config;
            ProbeResult probe = await ProxyProbeEngine.ProbeClaudeExitAsync(cfg, 3500);
            lock (_stateLock)
            {
                _lastProbe = probe;
            }
            RaiseStateChanged();

            if (!probe.Success)
            {
                return Tuple.Create(false, "安全核验未通过：出口探测失败（" + probe.ErrorMessage + "），已阻止启动 Claude。");
            }

            if (IpMatcher.IsHighRiskRegionForClaude(probe.Country))
            {
                return Tuple.Create(false,
                    string.Format("安全核验未通过：当前出口位于高风险受限地区 ({0})，已阻止启动 Claude 以防封号！", probe.FormattedIpAndLoc));
            }

            if (currentState == GuardState.ArmedSafe)
            {
                string mismatch;
                string expIp;
                string expCountry;
                lock (_stateLock)
                {
                    expIp = _lockedIp;
                    expCountry = _lockedCountry;
                }
                if (!IpMatcher.Evaluate(cfg.Strictness, expIp, expCountry, probe, out mismatch))
                {
                    TripAndKill(mismatch, probe.FormattedIpAndLoc);
                    return Tuple.Create(false, "安全核验发现 IP 异常，已触发熔断封锁：\n" + mismatch);
                }
            }
            else if (cfg.SourceMode == IpSourceMode.ManualTarget && !string.IsNullOrEmpty(cfg.TargetIp))
            {
                string mismatch;
                if (!IpMatcher.Evaluate(cfg.Strictness, cfg.TargetIp, cfg.TargetCountry, probe, out mismatch))
                {
                    return Tuple.Create(false, "安全核验未通过：\n" + mismatch);
                }
            }

            string launchErr;
            if (!ClaudeProcessGuard.LaunchClaudeDesktop(cfg.EnableSplashAnimation, out launchErr))
            {
                return Tuple.Create(false, launchErr);
            }

            AddLog("INFO", "安全启动 Claude 客户端", "核验出口通过: " + probe.FormattedIpAndLoc);
            return Tuple.Create(true, "已通过出口 IP 安全核验（" + probe.FormattedIpAndLoc + "），正在启动 Claude！");
        }

        private void OnLocalFastTick(object stateObj)
        {
            if (Interlocked.CompareExchange(ref _localCheckBusy, 1, 0) != 0)
            {
                return;
            }

            try
            {
                GuardState curState;
                GuardConfig cfg;
                bool reqProxy;
                string proxyHost;
                int proxyPort;
                bool reqTun;

                lock (_stateLock)
                {
                    curState = _state;
                    cfg = _config;
                    reqProxy = _requireLocalProxyAlive;
                    proxyHost = _lockedProxyHost;
                    proxyPort = _lockedProxyPort;
                    reqTun = _requireTunAlive;
                }

                if (curState == GuardState.Stopped)
                {
                    return;
                }

                // 1. If TrippedLocked: ruthlessly block/kill any claude.exe respawn within 250ms!
                if (curState == GuardState.TrippedLocked)
                {
                    if (ClaudeProcessGuard.CountRunningClaudeProcesses() > 0)
                    {
                        KillReport rep = ClaudeProcessGuard.ForceKillClaude();
                        if (rep.KilledCount > 0)
                        {
                            AddLog("LOCK", "封锁期间拦截到 Claude 启动，已立即秒杀",
                                string.Format("清理了 {0} 个进程", rep.KilledCount));
                            RaiseStateChanged();
                        }
                    }
                    return;
                }

                // 2. If ArmedSafe: 0ms local proxy switch & port alive check
                if (curState == GuardState.ArmedSafe)
                {
                    if (reqProxy)
                    {
                        if (cfg.ProxyMode == ProxyAccessMode.AutoSystemOrTun)
                        {
                            LocalProxyEndpoint sysEp = ProxyProbeEngine.ReadSystemProxy();
                            if (!sysEp.IsEnabled)
                            {
                                TripAndKill("检测到 Windows 系统代理被关闭（毫秒级本地熔断）", "系统代理已关闭");
                                return;
                            }
                            if (!string.Equals(sysEp.Host, proxyHost, StringComparison.OrdinalIgnoreCase) ||
                                sysEp.Port != proxyPort)
                            {
                                TripAndKill(
                                    string.Format("检测到系统代理地址变更 ({0}:{1} -> {2}:{3})", proxyHost, proxyPort, sysEp.Host, sysEp.Port),
                                    sysEp.DisplayText);
                                return;
                            }
                        }

                        if (!ProxyProbeEngine.CheckLocalPortAlive(proxyHost, proxyPort, 300))
                        {
                            TripAndKill(
                                string.Format("检测到本地代理端口 {0}:{1} 已断开（毫秒级本地熔断）", proxyHost, proxyPort),
                                "本地代理端口断开");
                            return;
                        }
                    }
                    else if (reqTun)
                    {
                        List<string> tuns = ProxyProbeEngine.GetActiveTunAdapterNames();
                        if (tuns.Count == 0)
                        {
                            TripAndKill("检测到 TUN 虚拟代理网卡已断开（毫秒级本地熔断）", "TUN 网卡掉线");
                            return;
                        }
                    }
                }
            }
            catch
            {
            }
            finally
            {
                Interlocked.Exchange(ref _localCheckBusy, 0);
            }
        }

        private async Task RemotePollLoopAsync(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                int intervalSec = 3;
                lock (_stateLock)
                {
                    if (_state == GuardState.Stopped) break;
                    intervalSec = Math.Max(1, _config.PollIntervalSeconds);
                }

                try
                {
                    await Task.Delay(intervalSec * 1000, token);
                }
                catch (TaskCanceledException)
                {
                    break;
                }

                if (token.IsCancellationRequested) break;
                if (Interlocked.CompareExchange(ref _probeBusy, 1, 0) != 0) continue;

                try
                {
                    await ExecuteSingleRemoteCheckAsync(token);
                }
                catch
                {
                }
                finally
                {
                    Interlocked.Exchange(ref _probeBusy, 0);
                }
            }
        }

        private async Task ExecuteSingleRemoteCheckAsync(CancellationToken token)
        {
            GuardConfig cfg;
            GuardState curState;
            string expIp;
            string expCountry;

            lock (_stateLock)
            {
                if (_state == GuardState.Stopped) return;
                cfg = _config.Clone();
                curState = _state;
                expIp = _lockedIp;
                expCountry = _lockedCountry;
            }

            int maxRetries = Math.Max(0, cfg.MaxTimeoutRetries);
            ProbeResult probe = null;

            for (int attempt = 0; attempt <= maxRetries; attempt++)
            {
                if (token.IsCancellationRequested) return;
                int timeoutMs = attempt == 0 ? 2800 : 2200;
                probe = await ProxyProbeEngine.ProbeClaudeExitAsync(cfg, timeoutMs);
                if (probe.Success)
                {
                    break;
                }

                // If local proxy died during probe, break immediately (no retry delay!)
                LocalProxyEndpoint ep = ProxyProbeEngine.ResolveEffectiveEndpoint(cfg);
                if (ep.IsEnabled && !ProxyProbeEngine.CheckLocalPortAlive(ep.Host, ep.Port, 250))
                {
                    break;
                }

                if (attempt < maxRetries)
                {
                    try
                    {
                        await Task.Delay(250, token);
                    }
                    catch (TaskCanceledException)
                    {
                        return;
                    }
                }
            }

            if (token.IsCancellationRequested || probe == null) return;

            lock (_stateLock)
            {
                _lastProbe = probe;
                curState = _state;
            }

            if (curState == GuardState.Stopped) return;

            if (!probe.Success)
            {
                if (curState == GuardState.ArmedSafe)
                {
                    string timeoutReason = maxRetries > 0
                        ? string.Format("出口探测连续 {0} 次失败/超时（{1}）", maxRetries + 1, probe.ErrorMessage)
                        : string.Format("出口探测超时/失败（{0}）", probe.ErrorMessage);
                    TripAndKill(timeoutReason, "连接中断 / 超时");
                }
                else
                {
                    RaiseStateChanged();
                }
                return;
            }

            string mismatchReason;
            bool isMatch = IpMatcher.Evaluate(cfg.Strictness, expIp, expCountry, probe, out mismatchReason);

            // Also confirm local proxy requirement if recovering
            bool localRouteHealthy = true;
            lock (_stateLock)
            {
                if (_requireLocalProxyAlive)
                {
                    LocalProxyEndpoint curEp = ProxyProbeEngine.ResolveEffectiveEndpoint(_config);
                    if (!curEp.IsEnabled || !ProxyProbeEngine.CheckLocalPortAlive(curEp.Host, curEp.Port, 250))
                    {
                        localRouteHealthy = false;
                    }
                }
            }

            if (!isMatch)
            {
                if (curState == GuardState.ArmedSafe)
                {
                    TripAndKill(mismatchReason, probe.FormattedIpAndLoc);
                }
                else
                {
                    RaiseStateChanged();
                }
            }
            else if (localRouteHealthy)
            {
                if (curState == GuardState.TrippedLocked)
                {
                    lock (_stateLock)
                    {
                        if (_state == GuardState.TrippedLocked)
                        {
                            _state = GuardState.ArmedSafe;
                        }
                    }
                    AddLog("RECOVER", "出口 IP 已恢复至目标基准，自动解除封锁",
                        "当前出口: " + probe.FormattedIpAndLoc + "（可点击“安全启动 Claude”重新打开客户端）");
                }
                RaiseStateChanged();
            }
        }

        public void TripAndKill(string reason, string observedDesc)
        {
            string baselineDesc;
            bool playSound;
            bool alreadyTripped = false;

            lock (_stateLock)
            {
                if (_state == GuardState.Stopped) return;
                alreadyTripped = (_state == GuardState.TrippedLocked);
                _state = GuardState.TrippedLocked;
                baselineDesc = FormatActiveBaseline(_config, _lockedIp, _lockedCountry);
                playSound = _config.PlayAlertSound;
            }

            KillReport killRep = ClaudeProcessGuard.ForceKillClaude();

            if (!alreadyTripped)
            {
                string killNote = killRep.KilledCount > 0
                    ? string.Format("已强杀 {0} 个 Claude 进程 | 当前观测: {1}", killRep.KilledCount, observedDesc)
                    : string.Format("触发时 Claude 未在运行，已进入防误开封锁状态 | 当前观测: {0}", observedDesc);

                AddLog("KILL", reason, killNote);

                if (playSound)
                {
                    try
                    {
                        SystemSounds.Hand.Play();
                    }
                    catch
                    {
                    }
                }

                EventHandler<EmergencyAlertEventArgs> handler = EmergencyTripped;
                if (handler != null)
                {
                    handler(this, new EmergencyAlertEventArgs
                    {
                        Reason = reason,
                        BaselineDescription = baselineDesc,
                        ObservedDescription = observedDesc,
                        KilledProcessCount = killRep.KilledCount,
                        Timestamp = DateTime.Now
                    });
                }
            }

            RaiseStateChanged();
        }

        private static string FormatExpectedTarget(GuardConfig cfg)
        {
            if (cfg == null) return "未配置";
            if (cfg.SourceMode == IpSourceMode.AutoProxy && string.IsNullOrEmpty(cfg.TargetIp))
            {
                return "开启守护时自动采样锁定";
            }
            return FormatActiveBaseline(cfg, cfg.TargetIp, cfg.TargetCountry);
        }

        private static string FormatActiveBaseline(GuardConfig cfg, string ip, string country)
        {
            if (cfg == null) return ip ?? "";
            if (cfg.Strictness == MatchStrictness.CountryLock)
            {
                string c = string.IsNullOrEmpty(country) ? (cfg.TargetCountry ?? "?") : country;
                return "锁定国家/地区: " + c;
            }
            if (cfg.Strictness == MatchStrictness.Subnet24)
            {
                if (string.IsNullOrEmpty(ip)) return "未设置网段";
                return ip.IndexOf('/') > 0 ? ("网段 " + ip) : ("网段 " + ip + "/24");
            }
            if (string.IsNullOrEmpty(ip)) return "待采样锁定";
            return !string.IsNullOrEmpty(country)
                ? string.Format("{0} [{1}] (精确单 IP)", ip, country)
                : (ip + " (精确单 IP)");
        }

        public void AddLog(string level, string summary, string detail)
        {
            GuardLogEntry entry = new GuardLogEntry
            {
                TimeText = DateTime.Now.ToString("MM-dd HH:mm:ss"),
                Level = level,
                Summary = summary,
                Detail = detail
            };

            lock (_logs)
            {
                _logs.Insert(0, entry);
                if (_logs.Count > 200)
                {
                    _logs.RemoveRange(200, _logs.Count - 200);
                }
                StorageManager.SaveLogs(_logs);
            }
            RaiseLogsChanged();
        }

        private void StopRemoteLoop()
        {
            CancellationTokenSource old = null;
            lock (_stateLock)
            {
                old = _remoteLoopCts;
                _remoteLoopCts = null;
            }
            if (old != null)
            {
                try { old.Cancel(); } catch { }
            }
        }

        private void RaiseStateChanged()
        {
            EventHandler h = StateOrTelemetryChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void RaiseLogsChanged()
        {
            EventHandler h = LogsChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        public void Dispose()
        {
            StopRemoteLoop();
            if (_localFastTimer != null)
            {
                _localFastTimer.Dispose();
                _localFastTimer = null;
            }
        }
    }
}
