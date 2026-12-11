using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using Microsoft.Win32;

namespace ClaudeIPGuard
{
    public enum IpSourceMode
    {
        AutoProxy = 0,
        ManualTarget = 1
    }

    public enum ProxyAccessMode
    {
        AutoSystemOrTun = 0,
        CustomLocalProxy = 1
    }

    public enum MatchStrictness
    {
        ExactIp = 0,
        Subnet24 = 1,
        CountryLock = 2
    }

    public enum GuardState
    {
        Stopped = 0,
        ArmedSafe = 1,
        TrippedLocked = 2
    }

    [DataContract]
    public class GuardConfig
    {
        [DataMember(Order = 1)]
        public int SourceModeValue { get; set; }

        [DataMember(Order = 2)]
        public int ProxyModeValue { get; set; }

        [DataMember(Order = 3)]
        public string CustomProxyAddress { get; set; }

        [DataMember(Order = 4)]
        public string TargetIp { get; set; }

        [DataMember(Order = 5)]
        public string TargetCountry { get; set; }

        [DataMember(Order = 6)]
        public int StrictnessValue { get; set; }

        [DataMember(Order = 7)]
        public int PollIntervalSeconds { get; set; }

        [DataMember(Order = 8)]
        public int MaxTimeoutRetries { get; set; }

        [DataMember(Order = 9)]
        public bool ShowTopMostPopup { get; set; }

        [DataMember(Order = 10)]
        public bool PlayAlertSound { get; set; }

        [DataMember(Order = 11)]
        public bool MinimizeToTrayOnClose { get; set; }

        [DataMember(Order = 12)]
        public bool AutoStartOnBoot { get; set; }

        [DataMember(Order = 13)]
        public bool AutoArmOnStartup { get; set; }

        [DataMember(Order = 14)]
        public bool EnableMoeTheme { get; set; }

        [DataMember(Order = 15)]
        public bool EnableSplashAnimation { get; set; }

        [DataMember(Order = 16)]
        public int ConfigVersion { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            EnableMoeTheme = true;
            EnableSplashAnimation = true;
        }

        public IpSourceMode SourceMode
        {
            get { return (IpSourceMode)SourceModeValue; }
            set { SourceModeValue = (int)value; }
        }

        public ProxyAccessMode ProxyMode
        {
            get { return (ProxyAccessMode)ProxyModeValue; }
            set { ProxyModeValue = (int)value; }
        }

        public MatchStrictness Strictness
        {
            get { return (MatchStrictness)StrictnessValue; }
            set { StrictnessValue = (int)value; }
        }

        public GuardConfig()
        {
            SourceMode = IpSourceMode.AutoProxy;
            ProxyMode = ProxyAccessMode.AutoSystemOrTun;
            CustomProxyAddress = "127.0.0.1:10808";
            TargetIp = "";
            TargetCountry = "US";
            Strictness = MatchStrictness.ExactIp;
            PollIntervalSeconds = 3;
            MaxTimeoutRetries = 1;
            ShowTopMostPopup = true;
            PlayAlertSound = true;
            MinimizeToTrayOnClose = true;
            AutoStartOnBoot = false;
            AutoArmOnStartup = false;
            EnableMoeTheme = true;
            EnableSplashAnimation = true;
            ConfigVersion = 2;
        }

        public GuardConfig Clone()
        {
            GuardConfig copy = new GuardConfig();
            copy.SourceModeValue = this.SourceModeValue;
            copy.ProxyModeValue = this.ProxyModeValue;
            copy.CustomProxyAddress = this.CustomProxyAddress ?? "";
            copy.TargetIp = (this.TargetIp ?? "").Trim();
            copy.TargetCountry = (this.TargetCountry ?? "").Trim().ToUpperInvariant();
            copy.StrictnessValue = this.StrictnessValue;
            copy.PollIntervalSeconds = Math.Max(1, Math.Min(30, this.PollIntervalSeconds));
            copy.MaxTimeoutRetries = Math.Max(0, Math.Min(3, this.MaxTimeoutRetries));
            copy.ShowTopMostPopup = this.ShowTopMostPopup;
            copy.PlayAlertSound = this.PlayAlertSound;
            copy.MinimizeToTrayOnClose = this.MinimizeToTrayOnClose;
            copy.AutoStartOnBoot = this.AutoStartOnBoot;
            copy.AutoArmOnStartup = this.AutoArmOnStartup;
            copy.EnableMoeTheme = this.EnableMoeTheme;
            copy.EnableSplashAnimation = this.EnableSplashAnimation;
            copy.ConfigVersion = this.ConfigVersion;
            return copy;
        }
    }

    [DataContract]
    public class GuardLogEntry
    {
        [DataMember(Order = 1)]
        public string TimeText { get; set; }

        [DataMember(Order = 2)]
        public string Level { get; set; } // KILL, LOCK, RECOVER, INFO, WARN

        [DataMember(Order = 3)]
        public string Summary { get; set; }

        [DataMember(Order = 4)]
        public string Detail { get; set; }

        public string DisplayLine
        {
            get
            {
                if (string.IsNullOrEmpty(Detail))
                {
                    return string.Format("[{0}] [{1}] {2}", TimeText, GetLevelTag(Level), Summary);
                }
                return string.Format("[{0}] [{1}] {2} — {3}", TimeText, GetLevelTag(Level), Summary, Detail);
            }
        }

        public static string GetLevelTag(string level)
        {
            if (level == "KILL") return "紧急强杀";
            if (level == "LOCK") return "封锁拦截";
            if (level == "RECOVER") return "恢复正常";
            if (level == "WARN") return "风险警告";
            return "守护状态";
        }
    }

    public class ProbeResult
    {
        public bool Success { get; set; }
        public string Ip { get; set; }
        public string Country { get; set; }
        public string Colo { get; set; }
        public int LatencyMs { get; set; }
        public string RouteDescription { get; set; }
        public string ErrorMessage { get; set; }
        public DateTime Timestamp { get; set; }

        public string FormattedIpAndLoc
        {
            get
            {
                if (!Success)
                {
                    return "探测失败 (" + (ErrorMessage ?? "未知错误") + ")";
                }
                if (!string.IsNullOrEmpty(Country) && !string.IsNullOrEmpty(Colo))
                {
                    return string.Format("{0} [{1} · {2}]", Ip, Country, Colo);
                }
                if (!string.IsNullOrEmpty(Country))
                {
                    return string.Format("{0} [{1}]", Ip, Country);
                }
                return Ip ?? "";
            }
        }
    }

    public class LocalProxyEndpoint
    {
        public bool IsEnabled { get; set; }
        public string Host { get; set; }
        public int Port { get; set; }
        public string ProtocolHint { get; set; } // "auto", "http", "socks5"
        public string RawSetting { get; set; }

        public string DisplayText
        {
            get
            {
                if (!IsEnabled || string.IsNullOrEmpty(Host) || Port <= 0)
                {
                    return "直连 / TUN 虚拟网卡";
                }
                string proto = string.IsNullOrEmpty(ProtocolHint) || ProtocolHint == "auto"
                    ? "代理"
                    : ProtocolHint.ToUpperInvariant();
                return string.Format("{0} {1}:{2}", proto, Host, Port);
            }
        }
    }

    public static class StorageManager
    {
        private const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "ClaudeIPGuard";
        private static readonly object FileLock = new object();

        public static string DataDirectory
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "ClaudeIPGuard");
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                return dir;
            }
        }

        public static string ConfigPath
        {
            get { return Path.Combine(DataDirectory, "config.json"); }
        }

        public static string LogsPath
        {
            get { return Path.Combine(DataDirectory, "events.json"); }
        }

        public static GuardConfig LoadConfig()
        {
            lock (FileLock)
            {
                try
                {
                    if (File.Exists(ConfigPath))
                    {
                        byte[] bytes = File.ReadAllBytes(ConfigPath);
                        using (MemoryStream ms = new MemoryStream(bytes))
                        {
                            DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(GuardConfig));
                            GuardConfig loaded = ser.ReadObject(ms) as GuardConfig;
                            if (loaded != null)
                            {
                                loaded.AutoStartOnBoot = IsAutoStartEnabled();
                                if (loaded.ConfigVersion < 2)
                                {
                                    loaded.EnableMoeTheme = true;
                                    loaded.EnableSplashAnimation = true;
                                    loaded.ConfigVersion = 2;
                                }
                                return loaded.Clone();
                            }
                        }
                    }
                }
                catch
                {
                }
                GuardConfig def = new GuardConfig();
                def.AutoStartOnBoot = IsAutoStartEnabled();
                return def;
            }
        }

        public static void SaveConfig(GuardConfig config)
        {
            if (config == null) return;
            lock (FileLock)
            {
                try
                {
                    using (MemoryStream ms = new MemoryStream())
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(GuardConfig));
                        ser.WriteObject(ms, config);
                        File.WriteAllBytes(ConfigPath, ms.ToArray());
                    }
                    SetAutoStart(config.AutoStartOnBoot, config.AutoArmOnStartup);
                }
                catch
                {
                }
            }
        }

        public static List<GuardLogEntry> LoadLogs()
        {
            lock (FileLock)
            {
                try
                {
                    if (File.Exists(LogsPath))
                    {
                        byte[] bytes = File.ReadAllBytes(LogsPath);
                        using (MemoryStream ms = new MemoryStream(bytes))
                        {
                            DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(List<GuardLogEntry>));
                            List<GuardLogEntry> list = ser.ReadObject(ms) as List<GuardLogEntry>;
                            if (list != null) return list;
                        }
                    }
                }
                catch
                {
                }
                return new List<GuardLogEntry>();
            }
        }

        public static void SaveLogs(List<GuardLogEntry> logs)
        {
            if (logs == null) return;
            lock (FileLock)
            {
                try
                {
                    List<GuardLogEntry> trimmed = logs;
                    if (trimmed.Count > 200)
                    {
                        trimmed = trimmed.GetRange(0, 200);
                    }
                    using (MemoryStream ms = new MemoryStream())
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(List<GuardLogEntry>));
                        ser.WriteObject(ms, trimmed);
                        File.WriteAllBytes(LogsPath, ms.ToArray());
                    }
                }
                catch
                {
                }
            }
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(RunValueName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetAutoStart(bool enabled, bool autoArm)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, true))
                {
                    if (key == null) return;
                    if (enabled)
                    {
                        string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                        string args = autoArm ? " --minimized --auto-arm" : " --minimized";
                        key.SetValue(RunValueName, "\"" + exePath + "\"" + args);
                    }
                    else
                    {
                        if (key.GetValue(RunValueName) != null)
                        {
                            key.DeleteValue(RunValueName, false);
                        }
                    }
                }
            }
            catch
            {
            }
        }
    }
}
