using System;
using System.Collections;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;

namespace WizardChess.Voice
{
    /// <summary>
    /// Finds the laptop's Whisper server (voice-proxy.py) without a configured IP.
    ///
    /// Tried in this order, first answer wins:
    ///   1. 127.0.0.1:tunnelPort - 'adb reverse' from start-voice.sh (USB or wireless adb).
    ///      Passes any laptop firewall.
    ///   2. The sender of the UDP beacon "WIZCHESS-VOICE 1 &lt;port&gt;" that voice-proxy.py
    ///      broadcasts to port 8012 every second. Follows DHCP changes on its own.
    ///   3. The last address that worked (PlayerPrefs), in case broadcasts are filtered.
    /// Every candidate is confirmed with GET /v1/models before it is used.
    /// </summary>
    public sealed class VoiceServerFinder : IDisposable
    {
        public const int BeaconPort = 8012;
        private const string Magic = "WIZCHESS-VOICE";
        private const string LastServerKey = "voice.lastServer";

        private readonly int _tunnelPort;
        private readonly object _lock = new object();
        private UdpClient _udp;
        private Thread _thread;
        private volatile bool _running;
        private string _beaconBase;
        private DateTime _beaconAt = DateTime.MinValue;

        public string TunnelBase => $"http://127.0.0.1:{_tunnelPort}";

        public VoiceServerFinder(int tunnelPort)
        {
            _tunnelPort = tunnelPort;
        }

        /// <summary>Starts listening for beacons in the background.</summary>
        public void Start()
        {
            try
            {
                _udp = new UdpClient();
                _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _udp.Client.Bind(new IPEndPoint(IPAddress.Any, BeaconPort));
                _running = true;
                _thread = new Thread(Listen) { IsBackground = true, Name = "VoiceBeacon" };
                _thread.Start();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Voice] Beacon listener failed on udp/{BeaconPort}: {e.Message}");
            }
        }

        private void Listen()
        {
            var from = new IPEndPoint(IPAddress.Any, 0);
            while (_running)
            {
                try
                {
                    byte[] data = _udp.Receive(ref from);
                    string[] parts = Encoding.ASCII.GetString(data).Trim().Split(' ');
                    if (parts.Length >= 3 && parts[0] == Magic && int.TryParse(parts[2], out int port))
                    {
                        lock (_lock)
                        {
                            _beaconBase = $"http://{from.Address}:{port}";
                            _beaconAt = DateTime.UtcNow;
                        }
                    }
                }
                catch (ObjectDisposedException) { break; }
                catch (SocketException) { if (!_running) break; }
            }
        }

        /// <summary>The address from the latest beacon, if one arrived within maxAgeSec.</summary>
        public bool TryGetBeacon(float maxAgeSec, out string baseUrl)
        {
            lock (_lock)
            {
                baseUrl = _beaconBase;
                return baseUrl != null && (DateTime.UtcNow - _beaconAt).TotalSeconds <= maxAgeSec;
            }
        }

        /// <summary>
        /// Looks for a server; calls done(baseUrl, how), or done(null, null) if none answers.
        /// beaconWaitSec is how long to wait for a first beacon when none has arrived yet.
        /// </summary>
        public IEnumerator Resolve(float beaconWaitSec, Action<string, string> done)
        {
            bool ok = false;
            yield return Probe(TunnelBase, r => ok = r);
            if (ok) { done(TunnelBase, "adb tunnel"); yield break; }

            float until = Time.realtimeSinceStartup + beaconWaitSec;
            string beacon;
            while (!TryGetBeacon(5f, out beacon) && Time.realtimeSinceStartup < until)
                yield return null;

            if (TryGetBeacon(5f, out beacon))
            {
                yield return Probe(beacon, r => ok = r);
                if (ok)
                {
                    PlayerPrefs.SetString(LastServerKey, beacon);
                    PlayerPrefs.Save();
                    done(beacon, "WLAN beacon");
                    yield break;
                }
                Debug.LogWarning($"[Voice] Beacon from {beacon}, but no answer - laptop firewall? " +
                                 "Run tools/allow-voice-firewall.ps1 once.");
            }

            string last = PlayerPrefs.GetString(LastServerKey, "");
            if (last.Length > 0 && last != beacon)
            {
                yield return Probe(last, r => ok = r);
                if (ok) { done(last, "last known address"); yield break; }
            }

            done(null, null);
        }

        /// <summary>True if baseUrl answers GET /v1/models within timeoutSec.</summary>
        public static IEnumerator Probe(string baseUrl, Action<bool> result, int timeoutSec = 2)
        {
            using (UnityWebRequest request = UnityWebRequest.Get(baseUrl + "/v1/models"))
            {
                request.timeout = timeoutSec;
                yield return request.SendWebRequest();
                result(request.result == UnityWebRequest.Result.Success);
            }
        }

        public void Dispose()
        {
            _running = false;
            try { _udp?.Close(); } catch (Exception) { }
            _udp = null;
        }
    }
}
