using System.Collections;
using System.Reflection;
using UnityEngine;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using UnityChess;
using System.Collections.Generic;

[RequireComponent(typeof(Rigidbody))]
public class MoveBroom : MonoBehaviour
{
    [Header("Board Setup")]
    public Transform board;
    
    public int rows = 8;
    public int cols = 8;

    [Header("Snap Options")]
    public float heightOffset = 0;
    public bool smoothSnap = true;
    public float snapSpeed = 20f;
    private float boardWidth;
    private float boardHeight;
    private float cellSize;
    private Rigidbody rb;

    private Animator animator;

    // Connecting to Backend:
    private ChessPiece chessPiece;

    private Square currSquare;
    private bool isMoving = false;

    void Awake()
    {
        animator = GetComponent<Animator>();
        rb = GetComponent<Rigidbody>();
        if (board == null)
        {
            Debug.LogError("set board in Inspector");
        }
        else
        {
            ComputeBoardSize();
        }
        heightOffset = 3 * cellSize; // set height offset to be two cell heights 
    }

    void ComputeBoardSize()
    {
        MeshRenderer mr = board.GetComponent<MeshRenderer>();
        Collider col = board.GetComponent<Collider>();
        Bounds bounds;

        if (mr != null)
            bounds = mr.bounds;
        else if (col != null)
            bounds = col.bounds;
        else
        {
            bounds = new Bounds(Vector3.zero, new Vector3(1, 0, 1));
        }

        Vector3 localSize = board.InverseTransformVector(bounds.size);
        boardWidth = Mathf.Abs(localSize.x);
        boardHeight = Mathf.Abs(localSize.z);

        cellSize = boardWidth / cols;
    }

    void Update()
    {
        if (!isMoving)
        {
            //move broom up and down slightly for effect
            float yOffset = Mathf.Sin(Time.time * 3) * 0.0002f;
            Vector3 pos = transform.position;
            pos.y += yOffset;
            transform.position = pos;
        }
    }

     public void MoveBroomPosition(Side side)
    {
        isMoving = true;
        if (board == null)
        {
            Debug.LogError("Board reference missing on SnapToBoardOnRelease.");
            return;
        }

        float sideoffset = (side == Side.White) ? -1 : 1f;

        Square targetSquare;
        if (side == Side.White)
            targetSquare = new Square(5, 1); // E1
        else
            targetSquare = new Square(5, 8); // E8
        Vector3 up = board.up;

        float originX = -boardWidth * 0.5f;
        float originZ = -boardHeight * 0.5f;

        int c = Mathf.Clamp(targetSquare.File - 1, 0, cols - 1);
        int r = Mathf.Clamp(targetSquare.Rank - 1, 0, rows - 1);

        float cx = originX + c * cellSize;
        float cz = originZ + (r + 0.5f) * cellSize + sideoffset * 1 * cellSize;

        Vector3 worldTarget = board.TransformPoint(new Vector3(cx, 0f, cz)) + up * heightOffset;

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        if (!smoothSnap)
        {
            transform.position = worldTarget;
            transform.rotation = Quaternion.LookRotation(board.forward, board.up);
        }
        else
        {
            StopAllCoroutines();
            StartCoroutine(SmoothMove(worldTarget, side));
        }

        currSquare = targetSquare;
    }


    IEnumerator SmoothMove(Vector3 target, Side side)
    {
        Quaternion turnRotation;
        if (side == Side.White) 
        {
            turnRotation = Quaternion.Euler(0, -90, 0) * transform.rotation;
        }
        else 
        {
            turnRotation = Quaternion.Euler(0, 90, 0) * transform.rotation;
        }
        
        // rotate by 90 degrees before moving:
        while (Quaternion.Angle(transform.rotation, turnRotation) > 0.1f)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, turnRotation, Time.deltaTime * 2 * snapSpeed);
            yield return null;
        }
        transform.rotation = turnRotation;

        while ((transform.position - target).sqrMagnitude > 0.0001f)
        {
            transform.position = Vector3.Lerp(transform.position, target, Time.deltaTime * snapSpeed);
            // transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(board.forward, board.up), Time.deltaTime * snapSpeed);
            yield return null;
        }
        
        transform.position = target;
        
        //rotate back to original rotation:
        Quaternion originalRotation = Quaternion.Euler(0, -90 * (side == Side.White ? -1 : 1), 0) * turnRotation;
        while (Quaternion.Angle(transform.rotation, originalRotation) > 0.1f)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, originalRotation, Time.deltaTime * 2 * snapSpeed);
            yield return null;
        }
        transform.rotation = originalRotation;
        isMoving = false;
    }
}
