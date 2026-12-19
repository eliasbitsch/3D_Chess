using System.Threading;
using UnityEngine;
using UnityChess;
using UnityChess.AI;

/// <summary>
/// Lets SimpleChessAI play one side. Drop this on the same GameObject as GameManager.
/// The search runs on a worker thread so the headset does not drop frames while thinking.
/// </summary>
public class ChessAIController : MonoBehaviour
{
    [Header("Engine")]
    public bool engineEnabled = true;
    public Side engineSide = Side.Black;

    [Tooltip("Upper bound for the search. The time budget usually stops it earlier.")]
    [Range(1, 6)] public int maxSearchDepth = 4;

    [Tooltip("How long the engine may think, in milliseconds. On a Quest this usually buys depth 3.")]
    [Range(200, 8000)] public int timeBudgetMs = 2500;

    [Tooltip("Pause before the engine moves, so its turn is readable in VR.")]
    public float delayBeforeMoving = 0.6f;

    [Header("References (found automatically if left empty)")]
    public GameManager gameManager;
    public Multiplayer multiplayer;

    private Thread searchThread;
    private readonly object resultLock = new object();
    private Movement searchResult;
    private volatile bool searchRunning;
    private volatile bool resultReady;
    private float earliestMoveTime;
    private int lastSearchedPly = int.MinValue;
    private Game lastSearchedGame;
    // Position the running/finished search belongs to. A reset (hold B) swaps in a new
    // Game and a hand move can change the ply while the worker thinks; a result for any
    // other position must be thrown away, not played.
    private Game searchGame;
    private int searchPly;

    private void Awake()
    {
        if (gameManager == null) gameManager = GetComponent<GameManager>();
        if (gameManager == null) gameManager = FindObjectOfType<GameManager>();

        if (multiplayer == null) multiplayer = GetComponent<Multiplayer>();
        if (multiplayer == null) multiplayer = FindObjectOfType<Multiplayer>();
    }

    private void Update()
    {
        if (!engineEnabled || gameManager == null || gameManager.chessGame == null) return;

        // A connected human opponent always wins over the engine.
        if (multiplayer != null && multiplayer.has_joined) return;

        // Wait for the house selection to be confirmed, same gate the board uses to become grabbable.
        if (multiplayer != null && !(multiplayer.has_confirmed_selection && multiplayer.other_confirmed_selection)) return;

        Game game = gameManager.chessGame;
        int ply = game.HalfMoveTimeline.HeadIndex;

        if (TryTakeResult(out Movement move))
        {
            if (Time.time < earliestMoveTime) return;
            if (ResultStillValid(searchGame, searchPly, game, ply, gameManager.SideToMove() == engineSide))
            {
                ApplyMove(move);
            }
            else
            {
                Debug.Log("[ChessAI] Position changed while thinking (reset or hand move) - result dropped.");
                lastSearchedGame = null;   // allow a fresh search of the current position
            }
            return;
        }

        if (searchRunning) return;
        if (gameManager.SideToMove() != engineSide) return;

        // Search each position exactly once. Without this the engine would restart the
        // search every frame once the game is over and no move comes back. The Game is part
        // of the key: after a reset the ply numbers start over and would otherwise collide.
        if (game == lastSearchedGame && ply == lastSearchedPly) return;
        lastSearchedGame = game;
        lastSearchedPly = ply;

        StartSearch(game, ply);
    }

    /// <summary>A finished search may be played only on the position it was started for: same Game
    /// (a reset swaps it), same ply (a hand move changes it), and still the engine's turn.</summary>
    internal static bool ResultStillValid(Game searchGame, int searchPly, Game game, int ply, bool enginesTurn) =>
        searchGame != null && ReferenceEquals(searchGame, game) && searchPly == ply && enginesTurn;

    private void StartSearch(Game game, int ply)
    {
        if (!game.BoardTimeline.TryGetCurrent(out Board board)) return;
        if (!game.ConditionsTimeline.TryGetCurrent(out GameConditions conditions)) return;

        searchGame = game;
        searchPly = ply;

        // Deep copy so the worker thread never touches state the main thread may mutate.
        Board boardCopy = new Board(board);
        int depth = maxSearchDepth;
        int budget = timeBudgetMs;

        searchRunning = true;
        resultReady = false;
        earliestMoveTime = Time.time + delayBeforeMoving;

        searchThread = new Thread(() =>
        {
            Movement best = null;
            try
            {
                best = SimpleChessAI.FindBestMove(boardCopy, conditions, depth, budget);
            }
            catch (System.Exception exception)
            {
                Debug.LogError("[ChessAI] Search failed: " + exception);
            }

            lock (resultLock)
            {
                searchResult = best;
                resultReady = true;
                searchRunning = false;
            }
        });

        searchThread.IsBackground = true;
        searchThread.Start();
    }

    private bool TryTakeResult(out Movement move)
    {
        move = null;

        lock (resultLock)
        {
            if (!resultReady) return false;

            // Only consume the result once we are actually going to act on it.
            if (Time.time < earliestMoveTime) return true;

            move = searchResult;
            searchResult = null;
            resultReady = false;
        }

        return true;
    }

    private void ApplyMove(Movement move)
    {
        if (move == null)
        {
            // No legal move: the game is over. Nothing to do until it restarts.
            return;
        }

        Square from = move.Start;
        Square to = move.End;

        if (!gameManager.TryGetPiece(from, out ChessPiece piece))
        {
            Debug.LogError($"[ChessAI] No piece object on {from}, engine move dropped.");
            return;
        }

        // false: the engine must not emit a network move, it is not a remote player.
        if (!piece.SetSquare(to, false))
        {
            Debug.LogError($"[ChessAI] Engine produced an illegal move {from}->{to}.");
            return;
        }

        SnapToBoardOnRelease snap = piece.GetComponent<SnapToBoardOnRelease>();
        if (snap != null) snap.MoveToSquareInstant(to);

        if (gameManager.audio_manager != null) gameManager.audio_manager.play_slide();

        gameManager.SwitchSide();
        gameManager.ShowGameState();
    }

    private void OnDestroy()
    {
        if (searchThread != null && searchThread.IsAlive) searchThread.Join(2000);
    }
}
