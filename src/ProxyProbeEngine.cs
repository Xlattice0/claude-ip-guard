using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace ClaudeIPGuard
{
    public static class IpMatcher
    {
        public static bool Evaluate(
            MatchStrictness strictness,
            string targetIpOrCidr,
            string targetCountry,
            ProbeResult probe,
            out string reason)
        {
            reason = "";
            if (probe == null || !probe.Success || string.IsNullOrEmpty(probe.Ip))
            {
                reason = probe != null && !string.IsNullOrEmpty(probe.ErrorMessage)
                    ? "出口 IP 探测失败: " + probe.ErrorMessage
                    : "出口 IP 探测失败";
                return false;
            }

            string currentIp = probe.Ip.Trim();
            string currentCountry = (probe.Country ?? "").Trim().ToUpperInvariant();
            string expectedIp = (targetIpOrCidr ?? "").Trim();
            string expectedCountry = (targetCountry ?? "").Trim().ToUpperInvariant();

            if (strictness == MatchStrictness.ExactIp)
            {
                if (string.IsNullOrEmpty(expectedIp))
                {
                    reason = "未设置目标基准 IP";
                    return false;
                }
                // Strip CIDR suffix if user accidentally entered /32 in exact mode
                int slashIdx = expectedIp.IndexOf('/');
                string pureExpected = slashIdx > 0 ? expectedIp.Substring(0, slashIdx).Trim() : expectedIp;

                IPAddress ipA;
                IPAddress ipB;
                bool equal;
                if (IPAddress.TryParse(pureExpected, out ipA) && IPAddress.TryParse(currentIp, out ipB))
                {
                    equal = ipA.Equals(ipB);
                }
                else
                {
                    equal = string.Equals(pureExpected, currentIp, StringComparison.OrdinalIgnoreCase);
                }

                if (!equal)
                {
                    reason = string.Format("出口 IP 发生变动（目标: {0}，当前: {1} [{2}]）",
                        pureExpected, currentIp, string.IsNullOrEmpty(currentCountry) ? "?" : currentCountry);
                    return false;
                }
                return true;
            }

            if (strictness == MatchStrictness.Subnet24)
            {
                if (string.IsNullOrEmpty(expectedIp))
                {
                    reason = "未设置目标网段基准 IP";
                    return false;
                }

                int prefixLen = 24;
                string baseIpStr = expectedIp;
                int slash = expectedIp.IndexOf('/');
                if (slash > 0)
                {
                    baseIpStr = expectedIp.Substring(0, slash).Trim();
                    int parsedPrefix;
                    if (int.TryParse(expectedIp.Substring(slash + 1).Trim(), out parsedPrefix))
                    {
                        prefixLen = parsedPrefix;
                    }
                }

                IPAddress baseAddr;
                IPAddress currAddr;
                if (!IPAddress.TryParse(baseIpStr, out baseAddr) || !IPAddress.TryParse(currentIp, out currAddr))
                {
                    reason = string.Format("IP 格式无法解析进行网段比对（目标: {0}，当前: {1}）", expectedIp, currentIp);
                    return false;
                }

                if (baseAddr.AddressFamily != currAddr.AddressFamily)
                {
                    reason = string.Format("IP 协议簇跳变（目标: {0}，当前: {1}）", baseIpStr, currentIp);
                    return false;
                }

                if (baseAddr.AddressFamily == AddressFamily.InterNetworkV6 && slash < 0)
                {
                    prefixLen = 64;
                }

                if (!IsInSameSubnet(baseAddr, currAddr, prefixLen))
                {
                    reason = string.Format("出口 IP 跨出目标网段 {0}/{1}（当前: {2} [{3}]）",
                        baseIpStr, prefixLen, currentIp, string.IsNullOrEmpty(currentCountry) ? "?" : currentCountry);
                    return false;
                }
                return true;
            }

            if (strictness == MatchStrictness.CountryLock)
            {
                if (string.IsNullOrEmpty(expectedCountry))
                {
                    reason = "未设置锁定的目标国家/地区代码";
                    return false;
                }
                if (string.IsNullOrEmpty(currentCountry))
                {
                    reason = string.Format("无法识别当前 IP ({0}) 的所属国家/地区", currentIp);
                    return false;
                }

                string[] allowed = expectedCountry.Split(new char[] { ',', ';', ' ', '|' }, StringSplitOptions.RemoveEmptyEntries);
                bool matched = false;
                for (int i = 0; i < allowed.Length; i++)
                {
                    if (string.Equals(allowed[i].Trim(), currentCountry, StringComparison.OrdinalIgnoreCase))
                    {
                        matched = true;
                        break;
                    }
                }

                if (!matched)
                {
                    reason = string.Format("出口国家/地区跳变（锁定: {0}，当前: {1} [{2}]）",
                        expectedCountry, currentCountry, currentIp);
                    return false;
                }
                return true;
            }

            return true;
        }

        public static bool IsInSameSubnet(IPAddress addr1, IPAddress addr2, int prefixLength)
        {
            byte[] b1 = addr1.GetAddressBytes();
            byte[] b2 = addr2.GetAddressBytes();
            if (b1.Length != b2.Length) return false;

            int maxBits = b1.Length * 8;
            if (prefixLength <= 0) return true;
            if (prefixLength > maxBits) prefixLength = maxBits;

            int fullBytes = prefixLength / 8;
            int remainingBits = prefixLength % 8;

            for (int i = 0; i < fullBytes; i++)
            {
                if (b1[i] != b2[i]) return false;
            }

            if (remainingBits > 0)
            {
                int mask = (byte)(0xFF << (8 - remainingBits));
                if ((b1[fullBytes] & mask) != (b2[fullBytes] & mask))
                {
                    return false;
                }
            }

            return true;
        }

        public static bool IsHighRiskRegionForClaude(string countryCode)
        {
            if (string.IsNullOrEmpty(countryCode)) return false;
            string c = countryCode.Trim().ToUpperInvariant();
            return c == "CN" || c == "HK" || c == "MO" || c == "RU" || c == "BY" || c == "KP" || c == "IR";
        }
    }

    public static class ProxyProbeEngine
    {
        private const string InternetSettingsKey = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
        private static readonly string[] TraceHosts = new string[] { "claude.ai", "www.anthropic.com" };
        private static string _cachedWorkingProtocol = ""; // "http" or "socks5"
        private static string _cachedEndpointKey = "";

        static ProxyProbeEngine()
        {
            // Enable TLS 1.2 and TLS 1.3 (0x3000 = 12288) on Windows 10/11
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            }
            catch
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            }
            ServicePointManager.Expect100Continue = false;
        }

        public static LocalProxyEndpoint ReadSystemProxy()
        {
            LocalProxyEndpoint ep = new LocalProxyEndpoint();
            ep.IsEnabled = false;
            ep.ProtocolHint = "auto";

            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(InternetSettingsKey, false))
                {
                    if (key == null) return ep;
                    object enableObj = key.GetValue("ProxyEnable");
                    int enabled = 0;
                    if (enableObj != null)
                    {
                        int.TryParse(enableObj.ToString(), out enabled);
                    }
                    object serverObj = key.GetValue("ProxyServer");
                    string rawServer = serverObj != null ? serverObj.ToString().Trim() : "";
                    ep.RawSetting = rawServer;

                    if (enabled != 1 || string.IsNullOrEmpty(rawServer))
                    {
                        return ep;
                    }

                    return ParseProxyString(rawServer);
                }
            }
            catch
            {
                return ep;
            }
        }

        public static LocalProxyEndpoint ParseProxyString(string raw)
        {
            LocalProxyEndpoint ep = new LocalProxyEndpoint();
            ep.RawSetting = raw ?? "";
            if (string.IsNullOrWhiteSpace(raw))
            {
                ep.IsEnabled = false;
                return ep;
            }

            string trimmed = raw.Trim();

            // Format like: http=127.0.0.1:10809;https=127.0.0.1:10809;socks=127.0.0.1:10808
            if (trimmed.IndexOf('=') >= 0)
            {
                string[] parts = trimmed.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                string httpsVal = null;
                string httpVal = null;
                string socksVal = null;

                for (int i = 0; i < parts.Length; i++)
                {
                    string p = parts[i].Trim();
                    int eq = p.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = p.Substring(0, eq).Trim().ToLowerInvariant();
                    string v = p.Substring(eq + 1).Trim();
                    if (k == "https") httpsVal = v;
                    else if (k == "http") httpVal = v;
                    else if (k == "socks" || k == "socks5") socksVal = v;
                }

                if (!string.IsNullOrEmpty(httpsVal))
                {
                    return ParseSingleEndpoint(httpsVal, "http");
                }
                if (!string.IsNullOrEmpty(httpVal))
                {
                    return ParseSingleEndpoint(httpVal, "http");
                }
                if (!string.IsNullOrEmpty(socksVal))
                {
                    return ParseSingleEndpoint(socksVal, "socks5");
                }
            }

            return ParseSingleEndpoint(trimmed, "auto");
        }

        private static LocalProxyEndpoint ParseSingleEndpoint(string text, string defaultProto)
        {
            LocalProxyEndpoint ep = new LocalProxyEndpoint();
            ep.RawSetting = text;
            string work = text.Trim();
            string proto = defaultProto;

            if (work.StartsWith("socks5://", StringComparison.OrdinalIgnoreCase) ||
                work.StartsWith("socks://", StringComparison.OrdinalIgnoreCase))
            {
                proto = "socks5";
                int idx = work.IndexOf("://");
                work = work.Substring(idx + 3);
            }
            else if (work.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                     work.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                proto = "http";
                int idx = work.IndexOf("://");
                work = work.Substring(idx + 3);
            }

            int slash = work.IndexOf('/');
            if (slash >= 0) work = work.Substring(0, slash);

            int colon = work.LastIndexOf(':');
            if (colon > 0 && colon < work.Length - 1)
            {
                string host = work.Substring(0, colon).Trim();
                int port;
                if (int.TryParse(work.Substring(colon + 1).Trim(), out port) && port > 0 && port <= 65535)
                {
                    ep.IsEnabled = true;
                    ep.Host = host;
                    ep.Port = port;
                    ep.ProtocolHint = proto;
                    return ep;
                }
            }

            ep.IsEnabled = false;
            return ep;
        }

        public static LocalProxyEndpoint ResolveEffectiveEndpoint(GuardConfig config)
        {
            if (config != null && config.ProxyMode == ProxyAccessMode.CustomLocalProxy)
            {
                return ParseProxyString(config.CustomProxyAddress);
            }
            return ReadSystemProxy();
        }

        public static List<string> GetActiveTunAdapterNames()
        {
            List<string> result = new List<string>();
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                for (int i = 0; i < nics.Length; i++)
                {
                    NetworkInterface nic = nics[i];
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                    string combined = ((nic.Name ?? "") + " " + (nic.Description ?? "")).ToLowerInvariant();
                    if (combined.Contains("wintun") ||
                        combined.Contains("mihomo") ||
                        combined.Contains("clash") ||
                        combined.Contains("sing-box") ||
                        combined.Contains("tun") ||
                        combined.Contains("wireguard") ||
                        combined.Contains("tap-windows") ||
                        combined.Contains("nekoray") ||
                        combined.Contains("v2ray"))
                    {
                        result.Add(nic.Name);
                    }
                }
            }
            catch
            {
            }
            return result;
        }

        public static bool CheckLocalPortAlive(string host, int port, int timeoutMs)
        {
            if (string.IsNullOrEmpty(host) || port <= 0) return false;
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect(host, port, null, null);
                    bool signaled = ar.AsyncWaitHandle.WaitOne(timeoutMs);
                    if (!signaled)
                    {
                        return false;
                    }
                    client.EndConnect(ar);
                    return client.Connected;
                }
            }
            catch
            {
                return false;
            }
        }

        public static Task<ProbeResult> ProbeClaudeExitAsync(GuardConfig config, int timeoutMs)
        {
            return Task.Run(delegate
            {
                return ProbeClaudeExitSync(config, timeoutMs);
            });
        }

        public static ProbeResult ProbeClaudeExitSync(GuardConfig config, int timeoutMs)
        {
            LocalProxyEndpoint ep = ResolveEffectiveEndpoint(config);

            if (config != null && config.ProxyMode == ProxyAccessMode.CustomLocalProxy && !ep.IsEnabled)
            {
                return new ProbeResult
                {
                    Success = false,
                    ErrorMessage = "自定义本地代理地址格式无效（示例: 127.0.0.1:10808）",
                    Timestamp = DateTime.Now
                };
            }

            // Fast fail if local proxy port is closed
            if (ep.IsEnabled)
            {
                if (!CheckLocalPortAlive(ep.Host, ep.Port, 450))
                {
                    return new ProbeResult
                    {
                        Success = false,
                        RouteDescription = ep.DisplayText,
                        ErrorMessage = string.Format("本地代理端口 {0}:{1} 未开启或无响应", ep.Host, ep.Port),
                        Timestamp = DateTime.Now
                    };
                }
            }

            string lastErr = "连接超时";
            for (int h = 0; h < TraceHosts.Length; h++)
            {
                string traceHost = TraceHosts[h];
                ProbeResult res = ProbeSingleHost(traceHost, ep, timeoutMs);
                if (res.Success)
                {
                    return res;
                }
                lastErr = res.ErrorMessage;
                // Only fall back to secondary Anthropic Cloudflare host if primary failed
                // while local proxy port is still alive
                if (ep.IsEnabled && !CheckLocalPortAlive(ep.Host, ep.Port, 300))
                {
                    break;
                }
            }

            return new ProbeResult
            {
                Success = false,
                RouteDescription = ep.DisplayText,
                ErrorMessage = lastErr,
                Timestamp = DateTime.Now
            };
        }

        private static ProbeResult ProbeSingleHost(string targetHost, LocalProxyEndpoint ep, int timeoutMs)
        {
            if (!ep.IsEnabled)
            {
                List<string> tuns = GetActiveTunAdapterNames();
                string routeDesc = tuns.Count > 0
                    ? "TUN 虚拟网卡 (" + tuns[0] + ")"
                    : "直连网络（未开系统代理）";
                return ProbeViaHttpProxyOrDirect(targetHost, null, routeDesc, timeoutMs);
            }

            string epKey = ep.Host + ":" + ep.Port;
            if (ep.ProtocolHint == "http")
            {
                return ProbeViaHttpProxyOrDirect(
                    targetHost,
                    new WebProxy(string.Format("http://{0}:{1}", ep.Host, ep.Port)),
                    string.Format("HTTP 代理 {0}:{1}", ep.Host, ep.Port),
                    timeoutMs);
            }

            if (ep.ProtocolHint == "socks5")
            {
                return ProbeViaSocks5(targetHost, ep.Host, ep.Port, timeoutMs);
            }

            // Auto protocol detection (most mixed ports like v2rayN 10808 & Clash 7890 support both HTTP & SOCKS5;
            // older v2rayN 10808 may be SOCKS5-only)
            bool trySocksFirst = (_cachedEndpointKey == epKey && _cachedWorkingProtocol == "socks5");

            if (trySocksFirst)
            {
                ProbeResult sRes = ProbeViaSocks5(targetHost, ep.Host, ep.Port, timeoutMs);
                if (sRes.Success) return sRes;

                ProbeResult hRes = ProbeViaHttpProxyOrDirect(
                    targetHost,
                    new WebProxy(string.Format("http://{0}:{1}", ep.Host, ep.Port)),
                    string.Format("HTTP 代理 {0}:{1}", ep.Host, ep.Port),
                    timeoutMs);
                if (hRes.Success)
                {
                    _cachedEndpointKey = epKey;
                    _cachedWorkingProtocol = "http";
                }
                return hRes;
            }
            else
            {
                ProbeResult hRes = ProbeViaHttpProxyOrDirect(
                    targetHost,
                    new WebProxy(string.Format("http://{0}:{1}", ep.Host, ep.Port)),
                    string.Format("系统代理 {0}:{1}", ep.Host, ep.Port),
                    timeoutMs);
                if (hRes.Success)
                {
                    _cachedEndpointKey = epKey;
                    _cachedWorkingProtocol = "http";
                    return hRes;
                }

                // Try SOCKS5 fallback if HTTP proxy handshake failed quickly (e.g. SOCKS-only port)
                ProbeResult sRes = ProbeViaSocks5(targetHost, ep.Host, ep.Port, timeoutMs);
                if (sRes.Success)
                {
                    _cachedEndpointKey = epKey;
                    _cachedWorkingProtocol = "socks5";
                    return sRes;
                }
                return hRes;
            }
        }

        private static ProbeResult ProbeViaHttpProxyOrDirect(
            string targetHost,
            IWebProxy proxy,
            string routeDesc,
            int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                string url = "https://" + targetHost + "/cdn-cgi/trace";
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Proxy = proxy; // null means direct (bypassing system proxy explicitly)
                req.KeepAlive = false; // Critical: force fresh tunnel to detect silent node switching!
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64)";
                req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream stream = resp.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8))
                {
                    string body = reader.ReadToEnd();
                    sw.Stop();
                    return ParseTraceBody(body, (int)sw.ElapsedMilliseconds, routeDesc);
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                return new ProbeResult
                {
                    Success = false,
                    RouteDescription = routeDesc,
                    LatencyMs = (int)sw.ElapsedMilliseconds,
                    ErrorMessage = SimplifyError(ex),
                    Timestamp = DateTime.Now
                };
            }
        }

        private static ProbeResult ProbeViaSocks5(string targetHost, string proxyHost, int proxyPort, int timeoutMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            string routeDesc = string.Format("SOCKS5 代理 {0}:{1}", proxyHost, proxyPort);
            try
            {
                using (TcpClient tcp = new TcpClient())
                {
                    tcp.ReceiveTimeout = timeoutMs;
                    tcp.SendTimeout = timeoutMs;

                    IAsyncResult ar = tcp.BeginConnect(proxyHost, proxyPort, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(timeoutMs))
                    {
                        throw new TimeoutException("代理端口连接超时");
                    }
                    tcp.EndConnect(ar);

                    NetworkStream ns = tcp.GetStream();
                    ns.ReadTimeout = timeoutMs;
                    ns.WriteTimeout = timeoutMs;

                    // 1. SOCKS5 greeting (no auth)
                    byte[] greeting = new byte[] { 0x05, 0x01, 0x00 };
                    ns.Write(greeting, 0, greeting.Length);

                    byte[] greetResp = ReadExact(ns, 2);
                    if (greetResp[0] != 0x05 || greetResp[1] != 0x00)
                    {
                        throw new IOException("SOCKS5 握手协议不匹配");
                    }

                    // 2. SOCKS5 CONNECT via Domain Name (ATYP = 0x03) to avoid local DNS leak
                    byte[] hostBytes = Encoding.ASCII.GetBytes(targetHost);
                    byte[] connReq = new byte[4 + 1 + hostBytes.Length + 2];
                    connReq[0] = 0x05;
                    connReq[1] = 0x01; // CONNECT
                    connReq[2] = 0x00;
                    connReq[3] = 0x03; // Domain name
                    connReq[4] = (byte)hostBytes.Length;
                    Buffer.BlockCopy(hostBytes, 0, connReq, 5, hostBytes.Length);
                    connReq[5 + hostBytes.Length] = 0x01; // Port 443 high byte (443 = 0x01BB)
                    connReq[6 + hostBytes.Length] = 0xBB; // Port 443 low byte
                    ns.Write(connReq, 0, connReq.Length);

                    byte[] connHead = ReadExact(ns, 4);
                    if (connHead[1] != 0x00)
                    {
                        throw new IOException("SOCKS5 远端隧道建立失败 (错误码 " + connHead[1] + ")");
                    }

                    int addrType = connHead[3];
                    if (addrType == 0x01) ReadExact(ns, 4 + 2);
                    else if (addrType == 0x04) ReadExact(ns, 16 + 2);
                    else if (addrType == 0x03)
                    {
                        int len = ReadExact(ns, 1)[0];
                        ReadExact(ns, len + 2);
                    }

                    // 3. TLS handshake + HTTP GET /cdn-cgi/trace
                    using (SslStream ssl = new SslStream(ns, false))
                    {
                        SslProtocols tlsProto = SslProtocols.Tls12 | (SslProtocols)12288;
                        try
                        {
                            ssl.AuthenticateAsClient(targetHost, null, tlsProto, false);
                        }
                        catch
                        {
                            ssl.AuthenticateAsClient(targetHost, null, SslProtocols.Tls12, false);
                        }

                        string httpReq =
                            "GET /cdn-cgi/trace HTTP/1.1\r\n" +
                            "Host: " + targetHost + "\r\n" +
                            "User-Agent: Mozilla/5.0\r\n" +
                            "Accept: */*\r\n" +
                            "Connection: close\r\n\r\n";
                        byte[] reqBytes = Encoding.ASCII.GetBytes(httpReq);
                        ssl.Write(reqBytes, 0, reqBytes.Length);
                        ssl.Flush();

                        using (StreamReader sr = new StreamReader(ssl, Encoding.UTF8))
                        {
                            string rawResp = sr.ReadToEnd();
                            sw.Stop();
                            int bodyIdx = rawResp.IndexOf("\r\n\r\n");
                            string body = bodyIdx >= 0 ? rawResp.Substring(bodyIdx + 4) : rawResp;
                            return ParseTraceBody(body, (int)sw.ElapsedMilliseconds, routeDesc);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                return new ProbeResult
                {
                    Success = false,
                    RouteDescription = routeDesc,
                    LatencyMs = (int)sw.ElapsedMilliseconds,
                    ErrorMessage = SimplifyError(ex),
                    Timestamp = DateTime.Now
                };
            }
        }

        private static byte[] ReadExact(Stream stream, int count)
        {
            byte[] buf = new byte[count];
            int offset = 0;
            while (offset < count)
            {
                int read = stream.Read(buf, offset, count - offset);
                if (read <= 0) throw new EndOfStreamException("代理连接意外断开");
                offset += read;
            }
            return buf;
        }

        private static ProbeResult ParseTraceBody(string body, int latencyMs, string routeDesc)
        {
            if (string.IsNullOrEmpty(body))
            {
                return new ProbeResult
                {
                    Success = false,
                    LatencyMs = latencyMs,
                    RouteDescription = routeDesc,
                    ErrorMessage = "探测返回空响应",
                    Timestamp = DateTime.Now
                };
            }

            string ip = null;
            string loc = null;
            string colo = null;

            string[] lines = body.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line.Substring(0, eq).Trim();
                string v = line.Substring(eq + 1).Trim();
                if (k == "ip") ip = v;
                else if (k == "loc") loc = v.ToUpperInvariant();
                else if (k == "colo") colo = v.ToUpperInvariant();
            }

            if (string.IsNullOrEmpty(ip))
            {
                return new ProbeResult
                {
                    Success = false,
                    LatencyMs = latencyMs,
                    RouteDescription = routeDesc,
                    ErrorMessage = "未能从探测结果解析出口 IP",
                    Timestamp = DateTime.Now
                };
            }

            return new ProbeResult
            {
                Success = true,
                Ip = ip,
                Country = loc ?? "",
                Colo = colo ?? "",
                LatencyMs = latencyMs,
                RouteDescription = routeDesc,
                Timestamp = DateTime.Now
            };
        }

        private static string SimplifyError(Exception ex)
        {
            if (ex == null) return "未知网络错误";
            WebException wex = ex as WebException;
            if (wex != null)
            {
                if (wex.Status == WebExceptionStatus.Timeout) return "网络请求超时";
                if (wex.Status == WebExceptionStatus.ConnectFailure) return "代理端口或节点无法连接";
                if (wex.Status == WebExceptionStatus.NameResolutionFailure) return "DNS 解析失败";
                if (wex.Status == WebExceptionStatus.SecureChannelFailure) return "TLS 安全握手失败";
            }
            if (ex is TimeoutException) return "连接超时";
            string msg = ex.Message ?? "网络异常";
            if (msg.Length > 60) msg = msg.Substring(0, 60) + "...";
            return msg;
        }
    }
}
