using System.Net.Sockets;
using System.Net;
using System.Text;
using System.Threading;
using UnityEngine;

public class MultiplayerSession : MonoBehaviour
{
    [Tooltip("Off by default: single player vs. the engine. Tick to re-enable peer discovery.")]
    public bool enable_multiplayer = false;

    public int host_port = 7777;
    public int guest_port = 8888;

    bool first_time = true;
    public Multiplayer multiplayer;

    public void on_host_pressed()
    {
        //multiplayer.StartAsHost(guest_port, host_port);
    }

    public void on_join_pressed()
    {
        // currently only with parallelsync
        // multiplayer.StartAsGuest(host_port, guest_port, Multiplayer.get_ip());
    }

    void Update()
    {
        if (!enable_multiplayer) return;

        if (decided && !tcp_started)
        {
            Debug.Assert(isHost ^ isGuest);
            if (isHost)
            {
                multiplayer.StartAsHost(guest_port, host_port);
            }
            if (isGuest)
            {
                multiplayer.StartAsGuest(host_port, guest_port, hostIP);
            }

            tcp_started = true;
        }
    }

    const int DISCOVERY_PORT = 6666;

    UdpClient udp;
    IPEndPoint remote;

    Thread thread;

    int m_priority;
    bool decided = false;
    bool tcp_started = false;
    bool isHost = false;
    bool isGuest = false;
    string hostIP;
    string ownIP;

    void Start()
    {
        if (!enable_multiplayer)
        {
            Debug.Log("[MultiplayerSession] Parked: no discovery, no TCP. Single player vs. the engine.");
            return;
        }

        StartDiscovery();
    }

    void OnApplicationQuit()
    {
        try { udp?.Close(); } catch { }
        try { thread?.Abort(); } catch { }
    }

    public void StartDiscovery()
    {
        // Generate random election ID
        m_priority = Random.Range(1, 1000000);
        Debug.Log("My priority : " + m_priority);

        // Setup UDP
        udp = new UdpClient();
        udp.EnableBroadcast = true;
        udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, DISCOVERY_PORT));

        ownIP = GetLocalIPv4();
        Debug.LogError(ownIP);

        remote = new IPEndPoint(IPAddress.Any, 0);

        // Start listening
        thread = new Thread(ListenLoop);
        thread.IsBackground = true;
        thread.Start();

        // Broadcast discovery message
        Broadcast("DISCOVER_REQUEST|" + m_priority);

        // Timeout fallback
        Invoke(nameof(BecomeHostIfUndecided), 1.0f);
    }

    public static string GetLocalIPv4()
    {
        try
        {
            using (UdpClient client = new UdpClient(AddressFamily.InterNetwork))
            {
                // Connect to a dummy external address (no packets sent)
                client.Connect("8.8.8.8", 53);

                // Now the local endpoint will contain the real local IP
                IPEndPoint localEP = (IPEndPoint)client.Client.LocalEndPoint;

                return localEP.Address.ToString();
            }
        }
        catch
        {
            return "0.0.0.0";
        }
    }

    void Broadcast(string msg)
    {
        byte[] data = Encoding.ASCII.GetBytes(msg);
        udp.Send(data, data.Length, new IPEndPoint(IPAddress.Broadcast, DISCOVERY_PORT));
    }

    void HostReply()
    {
        byte[] send_data = Encoding.ASCII.GetBytes("HOST_HERE");
        udp.Send(send_data, send_data.Length, new IPEndPoint(IPAddress.Broadcast, DISCOVERY_PORT));
    }

    void ListenLoop()
    {
        while (true)
        {
            try
            {
                byte[] data = udp.Receive(ref remote);
                string msg = Encoding.ASCII.GetString(data);

                Debug.LogWarning(isHost + " " + isGuest + ": " + msg + " from " + remote.Address.ToString() + " to " + ownIP);

                if (remote.Address.ToString().Equals(ownIP))
                    continue;
                
                if (msg.Equals("HOST_HERE"))
                {
                    Debug.Assert(!decided);
                    BecomeGuest(remote.Address.ToString());
                }

                string[] parts = msg.Split('|');
                if (parts.Length < 2)
                    continue;

                if (parts[0] == "DISCOVER_REQUEST")
                {
                    int theirPriority;
                    if (!int.TryParse(parts[1], out theirPriority))
                        continue;

                    if (!decided)
                    {
                        if (theirPriority < m_priority)
                        {
                            Debug.LogError("Become guest due to prio");
                            BecomeGuest(remote.Address.ToString());
                        }
                        else if (theirPriority > m_priority)
                        {
                            Debug.LogError("Become host due to prio");
                            BecomeHost();
                            HostReply();
                        }
                        else
                        {
                            // Rare tie: adjust and continue
                            m_priority = m_priority + 1;
                        }
                    } else if (isHost)
                    {
                        HostReply();
                    }
                }
            }
            catch
            {
                // ignore network errors
            }
        }
    }

    void BecomeHostIfUndecided()
    {
        if (!decided)
        {
            Debug.LogError("Become host due to undecided");
            BecomeHost();
        }
    }

    void BecomeHost()
    {
        if (decided) return;
        decided = true;
        Debug.Assert(!isGuest);

        isHost = true;
        Debug.LogWarning("I AM HOST (priority: " + m_priority + ")");
    }

    void BecomeGuest(string ip)
    {
        if (decided) return;
        decided = true;
        Debug.Assert(!isHost);

        isGuest = true;
        hostIP = ip;
        Debug.LogWarning("I AM GUEST -> Host IP = " + hostIP);
    }
}