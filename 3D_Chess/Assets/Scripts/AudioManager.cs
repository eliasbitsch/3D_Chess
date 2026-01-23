using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityChess;

public class AudioManager : MonoBehaviour
{
    [Header("Audio Source")]
    public AudioSource source;

    [Header("Existing Sounds")]
    public AudioClip move;
    public AudioClip capture1;
    public AudioClip capture2;
    public AudioClip slide;
    public AudioClip lose;

    [Header("Movement Sounds")]
    public AudioClip piecePickup;
    public AudioClip pieceDrop;
    public AudioClip illegalMove;

    [Header("Special Move Sounds")]
    public AudioClip castling;
    public AudioClip enpassant;

    [Header("Game State Sounds")]
    public AudioClip check;
    public AudioClip checkmate;
    public AudioClip stalemate;
    public AudioClip turnSwitch;
    public AudioClip highlightShow;

    [Header("Capture by Attacker")]
    public AudioClip capturePawn;
    public AudioClip captureKnight;
    public AudioClip captureBishop;
    public AudioClip captureRook;
    public AudioClip captureQueen;
    public AudioClip captureKing;

    [Header("Board Collision (optional)")]
    public Collider chess_board_collider;

    private bool wasIntersecting = true;
    private bool take_side = false;

    void Start()
    {
        if (source == null)
            source = GetComponent<AudioSource>();
    }

    private void Update()
    {
        if (chess_board_collider != null && CheckNewIntersection())
            play_move();
    }

    public void play_move()
    {
        if (move != null && source != null)
            source.PlayOneShot(move);
    }

    public void play_slide()
    {
        if (slide != null && source != null)
            source.PlayOneShot(slide);
    }

    public void play_loss()
    {
        if (lose != null && source != null)
            source.PlayOneShot(lose);
    }

    public void play_take()
    {
        if (source == null) return;

        if (take_side)
        {
            if (capture1 != null) source.PlayOneShot(capture1);
        }
        else
        {
            if (capture2 != null) source.PlayOneShot(capture2);
        }

        take_side = !take_side;
    }

    public void play_piece_pickup(float volume = 0.6f)
    {
        if (piecePickup != null && source != null)
            source.PlayOneShot(piecePickup, volume);
    }

    public void play_piece_drop(float volume = 0.7f)
    {
        if (pieceDrop != null && source != null)
            source.PlayOneShot(pieceDrop, volume);
    }

    public void play_illegal_move(float volume = 0.8f)
    {
        if (illegalMove != null && source != null)
            source.PlayOneShot(illegalMove, volume);
    }

    public void play_castling(float volume = 1.0f)
    {
        if (castling != null && source != null)
            source.PlayOneShot(castling, volume);
    }

    public void play_enpassant(float volume = 1.0f)
    {
        if (enpassant != null && source != null)
            source.PlayOneShot(enpassant, volume);
    }

    public void play_check(float volume = 1.0f)
    {
        if (check != null && source != null)
            source.PlayOneShot(check, volume);
    }

    public void play_checkmate(float volume = 1.0f)
    {
        if (checkmate != null && source != null)
            source.PlayOneShot(checkmate, volume);
    }

    public void play_stalemate(float volume = 1.0f)
    {
        if (stalemate != null && source != null)
            source.PlayOneShot(stalemate, volume);
    }

    public void play_turn_switch(float volume = 0.4f)
    {
        if (turnSwitch != null && source != null)
            source.PlayOneShot(turnSwitch, volume);
    }

    public void play_highlight_show(float volume = 0.3f)
    {
        if (highlightShow != null && source != null)
            source.PlayOneShot(highlightShow, volume);
    }

    public void play_capture_by_attacker(Piece attacker, float volume = 1.0f)
    {
        if (source == null || attacker == null)
        {
            play_take();
            return;
        }

        AudioClip clip = null;

        if (attacker is Pawn) clip = capturePawn;
        else if (attacker is Knight) clip = captureKnight;
        else if (attacker is Bishop) clip = captureBishop;
        else if (attacker is Rook) clip = captureRook;
        else if (attacker is Queen) clip = captureQueen;
        else if (attacker is King) clip = captureKing;

        if (clip != null)
        {
            float oldPitch = source.pitch;
            source.pitch = Random.Range(0.97f, 1.03f);
            source.PlayOneShot(clip, volume);
            source.pitch = oldPitch;
        }
        else
        {
            play_take();
        }
    }

    public bool CheckNewIntersection()
    {
        if (chess_board_collider == null) return false;

        bool isIntersecting = IsIntersectingAny(chess_board_collider);
        bool newIntersection = isIntersecting && !wasIntersecting;
        wasIntersecting = isIntersecting;
        return newIntersection;
    }

    private bool IsIntersectingAny(Collider target)
    {
        Collider[] all = Physics.OverlapSphere(
            target.bounds.center,
            target.bounds.extents.magnitude
        );

        foreach (Collider c in all)
        {
            if (!c.TryGetComponent<ChessPiece>(out _)) continue;

            Vector3 direction;
            float distance;

            if (!Physics.ComputePenetration(
                target, target.transform.position, target.transform.rotation,
                c, c.transform.position, c.transform.rotation,
                out direction, out distance))
            {
                return false;
            }
        }

        return true;
    }
}
