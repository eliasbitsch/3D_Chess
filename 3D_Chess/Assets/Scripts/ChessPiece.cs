using System.Collections;
using UnityEngine;
using UnityChess;
using System.Collections.Generic;
using Oculus.Interaction;

public class ChessPiece : MonoBehaviour
{
    public Square logicalSquare { get; set; }

    public Piece logicalPiece { get; private set; }

    public int startFile;
    public int startRank;

    Multiplayer multiplayer;
    private AudioManager audioManager;
    private IInteractableView interactableView;

    public void Start()
    {
        multiplayer = GetComponentInParent<Multiplayer>();
        audioManager = FindObjectOfType<AudioManager>();
        
        interactableView = GetComponent<IInteractableView>();
        if (interactableView != null)
        {
            interactableView.WhenStateChanged += OnInteractionStateChanged;
        }
    }

    public void Awake()
    {
        logicalSquare = new Square(startFile, startRank);
    }

    private void OnDestroy()
    {
        if (interactableView != null)
        {
            interactableView.WhenStateChanged -= OnInteractionStateChanged;
        }
    }

    private void OnInteractionStateChanged(InteractableStateChangeArgs args)
    {
        if (args.NewState == InteractableState.Select)
        {
            if (audioManager != null)
                audioManager.play_piece_pickup();
        }
        else if (args.PreviousState == InteractableState.Select && args.NewState == InteractableState.Normal)
        {
            if (audioManager != null)
                audioManager.play_piece_drop();
        }
    }

    public bool SetSquare(Square square, bool send_multiplayer=false)
    {
        Square old = logicalSquare;
        
        Game game = this.GetComponentInParent<GameManager>().chessGame;
        game.BoardTimeline.TryGetCurrent(out Board board);
        if (game != null)
        {
            Movement moveAttempt = new Movement(old, square);

            // A PromotionMove throws when executed without a promotion piece, which would
            // abort any pawn reaching the last rank. Auto-queen for now.
            if (game.TryGetLegalMove(old, square, out Movement legalMove)
                && legalMove is PromotionMove promotion
                && promotion.PromotionPiece == null)
            {
                game.ConditionsTimeline.TryGetCurrent(out GameConditions conditions);
                promotion.SetPromotionPiece(new Queen(conditions.SideToMove));
            }

            bool move = game.TryExecuteMove(moveAttempt);
            if (!move)
            {
                return false;
            }
            else
            {   
                if (send_multiplayer) { 
                    multiplayer.send_move(old, square);
                }
                bool castling = this.GetComponentInParent<GameManager>().CastlingMove(moveAttempt, board);

                bool captured = this.GetComponentInParent<GameManager>().Captured(moveAttempt, board);
                this.GetComponentInParent<GameManager>().SetSquareAndPiece(this, square);
                logicalSquare = square;
                return true;
            }
        }
        return false;      
    }

    public List<Square> getLegalMoves(Square square)
    {
        List<Square> legalMoves = new List<Square>();
        Game game = this.GetComponentInParent<GameManager>().chessGame;
        if (game.LegalMovesTimeline.TryGetCurrent(out Dictionary<Piece, Dictionary<(Square, Square), Movement>> legalMovesByPiece))
        {
            Piece currPiece = this.GetComponentInParent<GameManager>().getPiecefromSquare(square);
            if (legalMovesByPiece.TryGetValue(currPiece, out Dictionary<(Square, Square), Movement> movesForThisPiece))
            {
                foreach ((Square start, Square end) in movesForThisPiece.Keys)
                {
                    legalMoves.Add(end);
                }
            }
        }
        return legalMoves;
    }
}