using UnityEngine;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System;
using UnityChess;

public class Multiplayer : MonoBehaviour
{
    public PlayerJoined playerJoined;
    public ColorPicker color_picker;
    private TcpListener listener;      // only used by host
    private TcpClient client;          // host or guest will fill this
    private NetworkStream stream;      // for both sending and receiving

    private int listenPort;            // host listens here
    private int targetPort;            // guest connects here

    bool is_host;
    public bool has_joined = false;
    public bool has_confirmed_selection = false;
    public bool other_confirmed_selection = false;
    string target_ip;

    GameManager game_manager;

    void Start()
    {
        game_manager = GetComponent<GameManager>();
    }

    void OnApplicationQuit()
    {
        StopTcp();
    }

    // -------------------------------
    // START TCP
    // -------------------------------
    void StartTcp(int targetPort, int receivePort)
    {
        this.listenPort = receivePort;
        this.targetPort = targetPort;

        if (is_host)
        {
            listener = new TcpListener(IPAddress.Any, listenPort);
            listener.Start();
            Debug.LogWarning("TCP Host started, waiting for connection on port: " + listenPort);
        }
        else
        {
            Debug.LogWarning("TCP Guest prepared, will connect to host at: " + target_ip + ":" + targetPort);
        }
    }
    public void StartAsHost(int targetPort, int receivePort)
    {
        is_host = true;
        StartTcp(targetPort, receivePort);
    }

    public void StartAsGuest(int targetPort, int receivePort, string host_ip)
    {
        is_host = false;
        target_ip = host_ip;
        StartTcp(targetPort, receivePort);
        TryConnectAsGuest();
    }

    void TryConnectAsGuest()
    {
        try
        {
            client = new TcpClient();
            client.Connect(target_ip, targetPort);

            stream = client.GetStream();
            // SendTcpMessage("guest_start");

            has_joined = true;
            Debug.LogWarning("TCP Guest connected and sent guest_start");
            playerJoined.show_text();
        }
        catch (Exception e)
        {
            Debug.LogError("Guest connection failed: " + e);
        }
    }
    public void StopTcp()
    {
        try { stream?.Close(); } catch { }
        try { client?.Close(); } catch { }
        try { listener?.Stop(); } catch { }

        Debug.LogWarning("TCP stopped.");
    }

    public void SendTcpMessage(string msg)
    {
        if (stream == null)
        {
            Debug.LogError("TCP stream unavailable. Connection not established.");
            return;
        }

        try
        {
            byte[] data = Encoding.ASCII.GetBytes(msg + "\n");
            stream.Write(data, 0, data.Length);

            Debug.LogWarning("Sent: \"" + msg + "\"");
        }
        catch (Exception e)
        {
            Debug.LogError("SendTcpMessage Error: " + e);
        }
    }

    void Update()
    {
        // try to decide who is host and who is guest by using udp


        // HOST: Accept connection if not yet connected
        if (is_host && client == null && listener.Pending())
        {
            client = listener.AcceptTcpClient();
            stream = client.GetStream();
            
            has_joined = true;
            Debug.LogWarning("TCP Host accepted connection");
            playerJoined.show_text();
        }

        if (stream == null || !stream.DataAvailable)
            return;

        // Read incoming message
        try
        {
            byte[] recvBuffer = new byte[1024];   // TCP receive buffer

            int read = stream.Read(recvBuffer, 0, recvBuffer.Length);
            if (read > 0)
            {
                string incoming = Encoding.ASCII.GetString(recvBuffer, 0, read).Trim();
                HandleIncoming(incoming);
            }
        }
        catch (Exception e)
        {
            Debug.LogError("TCP read error: " + e);
        }
    }

    void HandleIncoming(string msg)
    {
        Debug.LogWarning("Received TCP -> " + msg);
        Debug.Assert(has_joined);

        if (!(has_confirmed_selection && other_confirmed_selection))
        {
            if (msg.Equals("confirm"))
            {
                // other player confirms his selection (is a valid configuration)
                Debug.LogWarning("Remote confirm");
                Debug.Assert(!other_confirmed_selection);
                other_confirmed_selection = true;
            } else
            {
                string[] parts = msg.Split(' ');
                int house_idx = int.Parse(parts[0]);
                bool side_idx = bool.Parse(parts[1]);

                color_picker.SelectHouse(house_idx, side_idx, false);
            }
        } else
        {
            handle_moves(msg);
        }
    }
    void handle_moves(string msg)
    {
        string[] firstParts = msg.Split(';');

        string[] left = firstParts[0].Trim().Split(' ');
        string[] right = firstParts[1].Trim().Split(' ');

        int file_from = int.Parse(left[0]);
        int rank_from = int.Parse(left[1]);
        int file_to = int.Parse(right[0]);
        int rank_to = int.Parse(right[1]);

        Square from = new Square(file_from, rank_from);
        Square to = new Square(file_to, rank_to);

        Game game = game_manager.chessGame;
        game.BoardTimeline.TryGetCurrent(out Board board);

        Debug.Assert(board != null);

        if (!game_manager.TryGetPiece(from, out ChessPiece piece))
        {
            Debug.LogError("Failed to get piece");
        }

        bool success = piece.SetSquare(to);
        Debug.Assert(success);

        game_manager.audio_manager.play_slide();

        var snap = piece.GetComponent<SnapToBoardOnRelease>();
        if (snap != null)
            snap.MoveToSquareInstant(to);

        game_manager.SwitchSide();
        game_manager.ShowGameState();
    }

    public void send_house_update(int house_idx, bool side)
    {
        if (has_joined) {
            SendTcpMessage(house_idx + " " + side);
        }
    }

    public void house_confirm()
    {
        // either single or multiplayer
        Debug.LogWarning("Confirm locally");
        has_confirmed_selection = true;

        if (!has_joined) {
            Debug.LogWarning("Confirm locally single player");
            other_confirmed_selection = true;
        } else
        {
            SendTcpMessage("confirm");
        }
    }
    public void send_move(Square from, Square to)
    {
        if (has_joined)
        {
            SendTcpMessage(from.File + " " + from.Rank + ";" + to.File + " " + to.Rank);
        }
        else
        {
            Debug.LogWarning("No other player joined");
        }
    }
}
