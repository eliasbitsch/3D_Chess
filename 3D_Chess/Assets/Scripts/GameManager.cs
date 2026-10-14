using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityChess;
using System;
using UnityEngine.XR.ARFoundation.VisualScripting;
using UnityEngine.Tilemaps;
using TMPro;

public class GameManager : MonoBehaviour
{
    public Transform boardParent;

    public GameObject BlackTurn;
    public GameObject WhiteTurn;

    public TextMeshPro WhiteCheck;
    public TextMeshPro BlackCheck;
    public TextMeshPro WhiteCheckmate;
    public TextMeshPro BlackCheckmate;
    public TextMeshPro WhiteStalemate;
    public TextMeshPro BlackStalemate;

    public GameObject broom;
    public AudioManager audio_manager;

    public List<GameObject> squareHighlights;
    public Game chessGame;
    private Dictionary<Square, ChessPiece> squareToPiece = new Dictionary<Square, ChessPiece>();
    private Dictionary<ChessPiece, Square> pieceToSquare = new Dictionary<ChessPiece, Square>();
    private Dictionary<Square, String> squareToPieceName = new Dictionary<Square, String>();

    public string BlackName;
    public string WhiteName;

    private GameStatus _lastStatus = GameStatus.Unknown;
    private Side _lastSideToMove = (Side)(-1);

    public ParticleSystem particle_system;
    public ParticleSystemRenderer particle_renderer;
    public Material white_material;
    public Material black_material;

    void Start()
    {   
        chessGame = new Game();
        InitSquareToPieceName();
        Setup();

        if (audio_manager == null)
            audio_manager = FindObjectOfType<AudioManager>();
    }

    private void Setup() 
    {
        if (!chessGame.BoardTimeline.TryGetCurrent(out Board board))
        {
            Debug.Log("Could not get current board state");
            return;
        }

        for (int rank = 1; rank <= 8; rank++) 
        {
            if (rank > 2 && rank < 7) continue; 
            for (int file = 1; file <= 8; file++) 
            {
                Square square = new Square(file, rank);
                Piece piece = board[square];
                if (piece != null) 
                {
                    GameObject pieceObject = GameObject.Find(squareToPieceName[square]);
                    if (pieceObject == null) 
                    {
                        Debug.LogError("Could not find piece object: " + squareToPieceName[square]);
                        continue;
                    }
                    ChessPiece chessPiece = pieceObject.GetComponent<ChessPiece>();
                    if (chessPiece != null)
                    {
                        squareToPiece[square] = chessPiece;
                        pieceToSquare[chessPiece] = square;
                    }
                    else 
                    {
                        Debug.LogError("Prefab missing ChessPiece component");
                    }
                }
            }
        }
    }

    /// <summary>
    /// Puts the logical game back to the opening position and re-syncs the board maps.
    /// Purely logical - it moves nothing in the scene, so a caller can play whatever
    /// animation it likes and call this when the pieces have arrived.
    /// </summary>
    public void ResetToStartPosition()
    {
        // Captured pieces are only deactivated, never destroyed, so they can come back.
        // They have to be active again BEFORE Setup() runs: Setup() locates pieces with
        // GameObject.Find, which skips inactive objects and would leave every captured
        // piece out of the board map - present in the scene but unknown to the game.
        foreach (ChessPiece piece in FindObjectsOfType<ChessPiece>(true))
        {
            piece.gameObject.SetActive(true);
            piece.logicalSquare = new Square(piece.startFile, piece.startRank);
        }

        chessGame = new Game();
        squareToPiece.Clear();
        pieceToSquare.Clear();
        squareToPieceName.Clear();
        InitSquareToPieceName();
        Setup();

        HideLegalMoves();
        ShowGameState();
        SwitchSide();
    }

    public void OnPieceMoved(ChessPiece piece, Square from, Square to)
    {
        squareToPiece.Remove(from);
        squareToPiece[to] = piece;
    }

    public bool TryGetPiece(Square square, out ChessPiece piece)
        => squareToPiece.TryGetValue(square, out piece);

    public bool TryMoveByVoice(Square from, Square to, out string error)
    {
        error = null;

        if (!TryGetPiece(from, out ChessPiece piece))
        {
            error = $"No piece on {from}.";
            return false;
        }

        bool success = piece.SetSquare(to, true);  

        if (!success)
        {
            error = $"Illegal move from {from} to {to}.";
            if (audio_manager != null) audio_manager.play_illegal_move();
            return false;
        }

        var snap = piece.GetComponent<SnapToBoardOnRelease>();
        if (snap != null)
        {
            snap.MoveToSquareInstant(to);
            MoveBroom();
        }

        return true;
    }

    /// <summary>
    /// A move made by carrying the piece (the wand). Same engine path as the voice move,
    /// plus the turn and game-state updates the hand drop does - the voice path skips those.
    /// On an illegal move the piece glides back to where it came from.
    /// </summary>
    public bool TryMoveCarried(ChessPiece piece, Square from, Square to)
    {
        var snap = piece.GetComponent<SnapToBoardOnRelease>();
        bool success = from != to && piece.SetSquare(to, true);

        if (snap != null)
        {
            if (success) snap.MoveToSquareInstant(to);
            else snap.SlideToSquare(from);
        }

        if (!success && from != to && audio_manager != null) audio_manager.play_illegal_move();
        else if (audio_manager != null) audio_manager.play_piece_drop();

        HideLegalMoves();
        if (success)
        {
            SwitchSide();
            ShowGameState();
        }
        return success;
    }

    public void ShowLegalMoves(List<Square> legalMoves) {
        if (audio_manager != null && legalMoves != null && legalMoves.Count > 0)
            audio_manager.play_highlight_show();

        foreach (Square square in legalMoves)
        {
            int index = (square.Rank - 1) * 8 + (square.File - 1);
            if (index >= 0 && index < squareHighlights.Count)
            {
                squareHighlights[index].SetActive(true);
            }
            else
            {
                Debug.LogWarning($"No highlight tile found for square {square}");
            }
        }
    }

    public void HideLegalMoves() {
        foreach (GameObject square in squareHighlights)
        {
            square.SetActive(false);
        }
    }

    public void SetSquareAndPiece(ChessPiece chessPiece, Square newSquare)
    {
        Square oldSquare = pieceToSquare[chessPiece];
        pieceToSquare[chessPiece] = newSquare;
        squareToPiece.Remove(oldSquare);
        squareToPiece[newSquare] = chessPiece;
        squareToPieceName.Remove(oldSquare);
        squareToPieceName[newSquare] = chessPiece.gameObject.name;
    }

    public Piece getPiecefromSquare(Square square)
    {
        if(!chessGame.BoardTimeline.TryGetCurrent(out Board board))
        {
            Debug.Log("Could not get current board state");
            return null;
        }

        return board[square];
    }

    public bool CastlingMove(Movement move, Board oldBoard)
    {
        Piece piece = oldBoard[move.Start];
        if (piece is King)
        {
            if (Math.Abs(move.End.File - move.Start.File) == 2 && move.End.Rank == move.Start.Rank)
            {
                if (audio_manager != null) audio_manager.play_castling();

                Square rook = move.End.File == 3 ? new Square(1, move.Start.Rank) : new Square(8, move.Start.Rank);
                if (squareToPiece.TryGetValue(rook, out ChessPiece rookPiece))
                {
                    var snap = rookPiece.GetComponent<SnapToBoardOnRelease>();
                    if (snap != null)
                    {
                        Square to = move.End.File == 3 ? new Square(4, move.Start.Rank) : new Square(6, move.Start.Rank);
                        snap.MoveToSquareInstant(to);
                    }
                }

                _toggleTurnSfxAndUi();
                return true;
            }
        }
        return false;
    }

    public bool isEnpassant(Movement move, Board oldBoard)
    {
        Piece piece = oldBoard[move.Start];
        if (piece is Pawn)
        {
            if (Math.Abs(move.End.File - move.Start.File) == 1 && Math.Abs(move.End.Rank - move.Start.Rank) == 1)
            {
                if (oldBoard[move.End] == null)
                    return true;
            }
        }
        return false;
    }

    public bool Captured(Movement move, Board oldBoard)
    {
        bool pieceCaptured = oldBoard[move.End] != null || isEnpassant(move, oldBoard);
        if (!pieceCaptured) return false;

        Square capturedSquare;

        if (oldBoard[move.End] != null)
        {
            Piece attacker = oldBoard[move.Start];
            if (audio_manager != null) audio_manager.play_capture_by_attacker(attacker);

            capturedSquare = move.End;
            if (squareToPiece.TryGetValue(capturedSquare, out ChessPiece capturedPiece)) {

                Side sideToMove = SideToMove();
                if (sideToMove == Side.Black)
                    particle_renderer.material = black_material;
                else
                    particle_renderer.material = white_material;
                var shape = particle_system.shape;
                shape.meshRenderer = capturedPiece.GetComponentInChildren<MeshRenderer>();
                particle_system.Play();

                capturedPiece.gameObject.SetActive(false);
            }
        }
        else
        {
            if (audio_manager != null) audio_manager.play_enpassant();

            Side sideToMove = SideToMove();
            if (sideToMove == Side.White)
                capturedSquare = new Square(move.End.File, move.End.Rank + 1);
            else
                capturedSquare = new Square(move.End.File, move.End.Rank - 1);

            if (squareToPiece.TryGetValue(capturedSquare, out ChessPiece capturedPiece1)) {

                if (sideToMove == Side.Black)
                    particle_renderer.material = black_material;
                else
                    particle_renderer.material = white_material;
                var shape = particle_system.shape;
                shape.meshRenderer = capturedPiece1.GetComponentInChildren<MeshRenderer>();
                particle_system.Play();

                capturedPiece1.gameObject.SetActive(false);
            }
        }

        return true;
    }

    public Side SideToMove() 
    {
        chessGame.ConditionsTimeline.TryGetCurrent(out GameConditions currentConditions);
        return currentConditions.SideToMove;
    }

    public void SwitchSide()
    {
        chessGame.ConditionsTimeline.TryGetCurrent(out GameConditions currentConditions);
        Side nextSide = currentConditions.SideToMove;

        if (audio_manager != null && nextSide != _lastSideToMove)
        {
            audio_manager.play_turn_switch();
            _lastSideToMove = nextSide;
        }

        if (nextSide == Side.White)
        {
            BlackTurn.SetActive(false);
            WhiteTurn.SetActive(true);
        }
        else
        {
            BlackTurn.SetActive(true);
            WhiteTurn.SetActive(false);
        }
    }

    private void _toggleTurnSfxAndUi()
    {
        SwitchSide();
    }

    public void MoveBroom()
    {
        chessGame.ConditionsTimeline.TryGetCurrent(out GameConditions currentConditions);
        Side nextSide = currentConditions.SideToMove;
        broom.GetComponent<MoveBroom>().MoveBroomPosition(nextSide);
    }

    public void ShowGameState()
    {
        GameStatus status = GetGameStatus();
        Side currentSide = SideToMove();

        WhiteCheck.gameObject.SetActive(false);
        BlackCheck.gameObject.SetActive(false);
        WhiteCheckmate.gameObject.SetActive(false);
        BlackCheckmate.gameObject.SetActive(false);
        WhiteStalemate.gameObject.SetActive(false);
        BlackStalemate.gameObject.SetActive(false);

        if (status != _lastStatus && audio_manager != null)
        {
            if (status == GameStatus.Check) audio_manager.play_check();
            else if (status == GameStatus.Checkmate) audio_manager.play_checkmate();
            else if (status == GameStatus.Stalemate) audio_manager.play_stalemate();

            _lastStatus = status;
        }

        switch (status)
        {
            case GameStatus.Check:
                if (currentSide != Side.White)
                {
                    BlackCheck.text = BlackName + " In Check";
                    BlackCheck.gameObject.SetActive(true);
                }
                else
                {
                    WhiteCheck.text = WhiteName + " In Check";
                    WhiteCheck.gameObject.SetActive(true);
                }
                break;

            case GameStatus.Checkmate:
                if (currentSide != Side.White)
                {
                    BlackCheckmate.text = BlackName + " is Checkmated";
                    BlackCheckmate.gameObject.SetActive(true);
                }
                else
                {
                    WhiteCheckmate.text = WhiteName + " is Checkmated";
                    WhiteCheckmate.gameObject.SetActive(true);
                }
                if (audio_manager != null) audio_manager.play_loss();
                break;

            case GameStatus.Stalemate:
                if (currentSide != Side.White)
                {
                    BlackStalemate.text = BlackName + " stalemates";
                    BlackStalemate.gameObject.SetActive(true);
                }
                else
                {
                    WhiteStalemate.text = WhiteName + " stalemates";
                    WhiteStalemate.gameObject.SetActive(true);
                }
                break;

            default:
                break;
        }
    }

    private GameStatus GetGameStatus()
    {
        if (!chessGame.BoardTimeline.TryGetCurrent(out Board board))
        {
            Debug.Log("Could not get current board state");
            return GameStatus.Unknown;
        }
        
        Side currentSide = SideToMove();
        bool isInCheck = Rules.IsPlayerInCheck(board, currentSide);

        chessGame.ConditionsTimeline.TryGetCurrent(out GameConditions currentConditions);
        Dictionary<Piece, Dictionary<(Square, Square), Movement>> legalMovesByPiece
            = CalculateLegalMovesForPosition(board, currentConditions);

        int numLegalMoves = GetNumLegalMoves(legalMovesByPiece);
        
        if (numLegalMoves == 0)
            return isInCheck ? GameStatus.Checkmate : GameStatus.Stalemate;
        
        return isInCheck ? GameStatus.Check : GameStatus.Normal;
    }

    internal static int GetNumLegalMoves(Dictionary<Piece, Dictionary<(Square, Square), Movement>> legalMovesByPiece) {
        int result = 0;
        
        if (legalMovesByPiece != null) {
            foreach (Dictionary<(Square, Square), Movement> movesByStartEndSquares in legalMovesByPiece.Values) {
                result += movesByStartEndSquares.Count;
            }
        }

        return result;
    }
    
    internal static Dictionary<Piece, Dictionary<(Square, Square), Movement>> CalculateLegalMovesForPosition(
        Board board,
        GameConditions gameConditions
    ) {
        Dictionary<Piece, Dictionary<(Square, Square), Movement>> result = null;
        
        for (int file = 1; file <= 8; file++) {
            for (int rank = 1; rank <= 8; rank++) {
                if (board[file, rank] is Piece piece
                    && piece.Owner == gameConditions.SideToMove
                    && piece.CalculateLegalMoves(board, gameConditions, new Square(file, rank)) is
                        { } movesByStartEndSquares
                ) {
                    if (result == null) {
                        result = new Dictionary<Piece, Dictionary<(Square, Square), Movement>>();
                    }

                    result[piece] = movesByStartEndSquares;
                }
            }
        }

        return result;
    }

    private void InitSquareToPieceName()
    {
        for (int file = 1; file <= 8; file++)
        {
            if (file == 1)
            {
                squareToPieceName[new Square(file, 2)] = "White Pawn";
                squareToPieceName[new Square(file, 7)] = "Black Pawn";
            }
            else {
                squareToPieceName[new Square(file, 2)] = "White Pawn (" + (file-1) + ")";
                squareToPieceName[new Square(file, 7)] = "Black Pawn (" + (file-1) + ")";
            }
        }

        squareToPieceName[new Square(1,1)] = "White Rook";
        squareToPieceName[new Square(2,1)] = "White Knight";
        squareToPieceName[new Square(3,1)] = "White Bishop";
        squareToPieceName[new Square(4,1)] = "White Queen";
        squareToPieceName[new Square(5,1)] = "White King";
        squareToPieceName[new Square(6,1)] = "White Bishop (1)";
        squareToPieceName[new Square(7,1)] = "White Knight (1)";
        squareToPieceName[new Square(8,1)] = "White Rook (1)";
        squareToPieceName[new Square(1,8)] = "Black Rook";
        squareToPieceName[new Square(2,8)] = "Black Knight";
        squareToPieceName[new Square(3,8)] = "Black Bishop";
        squareToPieceName[new Square(4,8)] = "Black Queen";
        squareToPieceName[new Square(5,8)] = "Black King";
        squareToPieceName[new Square(6,8)] = "Black Bishop (1)";
        squareToPieceName[new Square(7,8)] = "Black Knight (1)";
        squareToPieceName[new Square(8,8)] = "Black Rook (1)";
    }

    public enum GameStatus
    {
        Normal,
        Check,
        Checkmate,
        Stalemate,
        Unknown
    }

    void Update()
    {
    }
}