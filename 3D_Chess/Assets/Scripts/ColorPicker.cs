using UnityEngine;
using System.Collections.Generic;
using Meta.XR.ImmersiveDebugger.UserInterface.Generic;
using UnityChess;

public class ColorPicker : GUI_Interactions
{
    public ChessBoard chessboard;
    public Multiplayer multiplayer;
    public GameManager manager;

    public Material white_piece_material;
    public Material black_piece_material;
    public Material gryff_scarf;
    public Material slyth_scarf;
    public Material raven_scarf;
    public Material huff_scarf;

    // Those should all be toggles or smt else but not buttons
    public UnityEngine.UI.Button gryff_button_1;
    public UnityEngine.UI.Button slyth_button_1;
    public UnityEngine.UI.Button raven_button_1;
    public UnityEngine.UI.Button huff_button_1;
            
    public UnityEngine.UI.Button gryff_button_2;
    public UnityEngine.UI.Button slyth_button_2;
    public UnityEngine.UI.Button raven_button_2;
    public UnityEngine.UI.Button huff_button_2;

    public UnityEngine.UI.Button confirm_button;

    public Color gryff_primary = new Color(1.0f, 0.55f, 0.6f);
    //public Color gryff_secondary = new Color(0.90f, 0.70f, 0.20f);

    public Color slyth_primary = new Color(0.7f, 1.0f, 0.85f);
    //public Color slyth_secondary = new Color(0.75f, 0.75f, 0.75f);

    public Color raven_primary = new Color(0.55f, 0.65f, 1.0f);
    //public Color raven_secondary = new Color(0.70f, 0.45f, 0.20f);

    public Color huff_primary = new Color(1.0f, 0.9f, 0.4f);
    //public Color huff_secondary = new Color(0.0f, 0.0f, 0.0f);

    [Header("Single player")]
    [Tooltip("No human opponent: you pick your own house, the engine always plays the same one.")]
    public bool singlePlayer = true;
    [Tooltip("House of the computer opponent. 0 Gryffindor, 1 Slytherin, 2 Ravenclaw, 3 Hufflepuff.")]
    public int opponentHouse = 1;      // Slytherin
    [Tooltip("Where the opponent moves if YOU take its house, so both sides never share a colour.")]
    public int opponentFallbackHouse = 0;   // Gryffindor

    public int selectedIndex = -1;
    public bool selectedSide = false;

    public int otherIndex = -1;
    public bool otherSide = false;

    private List<ChessPiece> white_chess_pieces;
    private List<ChessPiece> black_chess_pieces;

    /// <summary>A house picked on this headset: index (0 Gryffindor, 1 Slytherin, 2 Ravenclaw,
    /// 3 Hufflepuff) and side (true = the side that moves first).</summary>
    public static event System.Action<int, bool> HouseChosen;

    public void SelectHouseFirst(int index)
    {
        multiplayer.send_house_update(index, true);
        SelectHouse(index, true, true);
    }

    public void SelectHouseSecond(int index)
    {
        multiplayer.send_house_update(index, false);
        SelectHouse(index, false, true);
    }

    void toggle_interactive_button(int index, bool side, bool toggle)
    {
        switch (index)
        {
            case 0:
                if (side)
                    gryff_button_1.interactable = toggle;
                else
                    gryff_button_2.interactable = toggle;
                break;
            case 1:
                if (side)
                    slyth_button_1.interactable = toggle;
                else
                    slyth_button_2.interactable = toggle;
                break;
            case 2:
                if (side)
                    raven_button_1.interactable = toggle;
                else
                    raven_button_2.interactable = toggle;
                break;
            case 3:
                if (side)
                    huff_button_1.interactable = toggle;
                else
                    huff_button_2.interactable = toggle;
                break;
            default:
                Debug.LogError("Unexpected house selected " + index);
                break;
        }
    }

    void toggle_interactive_side(bool side, bool value)
    {
        for (int i = 0; i < 4; i++)
        {
            toggle_interactive_button(i, side, value);
        }
    }

    public void SelectHouse(int index, bool side, bool local)
    {
        Debug.LogError("Select house " + index + " " + side);

        // TODO: Should have a visual difference for what is remote and what is local
        if (local) { 
            HouseChosen?.Invoke(index, side);
            if (selectedIndex != -1)
                toggle_interactive_button(selectedIndex, selectedSide, true);

            selectedSide = side;
            selectedIndex = index;

            toggle_interactive_button(selectedIndex, selectedSide, false);
        } else
        {
            if (otherIndex != -1)
                toggle_interactive_button(otherIndex, otherSide, true);

            otherSide = side;
            otherIndex = index;

            toggle_interactive_button(otherIndex, otherSide, false);
        }

        if (side)
        {
            manager.WhiteName = index_to_name(index);
        }
        else
        {
            manager.BlackName = index_to_name(index);
        }

        if (singlePlayer && local && side) SyncOpponentHouse(index);

        switch (index)
        {
            case 0:
                ApplyTheme(gryff_primary, gryff_scarf, side);
                break;
            case 1:
                ApplyTheme(slyth_primary, slyth_scarf, side);
                break;
            case 2:
                ApplyTheme(raven_primary, raven_scarf, side);
                break;
            case 3:
                ApplyTheme(huff_primary, huff_scarf, side);
                break;
            default:
                Debug.LogError("Unexpected house selected " + index);
                break;
        }
    }
    /// <summary>
    /// Keeps the two sides on different colours. Pick Slytherin for yourself and the engine
    /// moves to Gryffindor - otherwise both armies would be green and unreadable.
    /// Guarded by `local` at the call site, so this never recurses.
    /// </summary>
    private void SyncOpponentHouse(int playerHouse)
    {
        int house = playerHouse == opponentHouse ? opponentFallbackHouse : opponentHouse;
        if (house == playerHouse) return;          // paranoia: never match the player
        if (house == otherIndex) return;           // already right, nothing to redraw

        SelectHouse(house, false, false);
    }

    private void ApplyTheme(Color primary, Material scarf_mat, bool side)
    {
        if (side) { 
            white_piece_material.SetColor("_BaseColor", primary);
            foreach (ChessPiece piece in white_chess_pieces)
            {
                ScarfMarker marker = piece.GetComponentInChildren<ScarfMarker>();
                MeshRenderer renderer = marker.gameObject.GetComponent<MeshRenderer>();
                renderer.material = scarf_mat;
            }
        }
        else { 
            black_piece_material.SetColor("_BaseColor", primary);
            foreach (ChessPiece piece in black_chess_pieces)
            {
                ScarfMarker marker = piece.GetComponentInChildren<ScarfMarker>();
                MeshRenderer renderer = marker.gameObject.GetComponent<MeshRenderer>();
                renderer.material = scarf_mat;
            }
        }

    }

    public void OpenThemePopup()
    {
        do_enable();

        white_chess_pieces = new List<ChessPiece>();
        black_chess_pieces = new List<ChessPiece>();

        if (chessboard == null)
        {
            Debug.LogError("WTF WHERE CHESSBOARD GONE");
        }

        foreach (ChessPiece piece in chessboard.GetComponentsInChildren<ChessPiece>())
        {
            if (piece.name.StartsWith("White"))
            {
                white_chess_pieces.Add(piece);
            } else if (piece.name.StartsWith("Black"))
            {
                black_chess_pieces.Add(piece);
            } else
            {
                Debug.LogError("Unexpected chesspiece with name" + piece.name);
            }
        }

        if (singlePlayer) SetUpSinglePlayer();
    }

    /// <summary>
    /// One human, one engine: the opponent's house is fixed, so its row of buttons is
    /// pointless. Hiding it leaves exactly one decision to make - your own colour.
    /// </summary>
    private void SetUpSinglePlayer()
    {
        // The engine plays black; give it its fixed house straight away.
        SelectHouse(opponentHouse, false, false);

        // Hide the opponent's row and slide ours into the middle. The centre is derived
        // from where the two rows sat, not hard-coded: they were laid out symmetrically,
        // so their midpoint IS the centre - and it still is if the panel gets moved later.
        RectTransform mine = gryff_button_1 != null ? gryff_button_1.transform.parent as RectTransform : null;
        RectTransform theirs = gryff_button_2 != null ? gryff_button_2.transform.parent as RectTransform : null;

        if (mine != null && theirs != null)
        {
            float centreX = (mine.anchoredPosition.x + theirs.anchoredPosition.x) * 0.5f;
            theirs.gameObject.SetActive(false);
            mine.anchoredPosition = new Vector2(centreX, mine.anchoredPosition.y);
            Debug.Log($"[ColorPicker] Single player: opponent row hidden, ours centred at x={centreX}.");
        }
        else
        {
            // Fallback if the buttons are not grouped as expected: hide them individually.
            foreach (UnityEngine.UI.Button b in new[]
                     { gryff_button_2, slyth_button_2, raven_button_2, huff_button_2 })
            {
                if (b != null) b.gameObject.SetActive(false);
            }
        }
    }

    private void Update()
    {
        // check if valid
        bool valid = selectedIndex != -1 && (!multiplayer.has_joined || (otherIndex != -1 && selectedIndex != otherIndex && selectedSide != otherSide));
        confirm_button.interactable = valid;

        if (multiplayer.has_confirmed_selection && multiplayer.other_confirmed_selection)
        {
            StartGame();
        }
    }

    void OnDestroy()
    {
        SelectHouse(1, true, true);
        SelectHouse(0, false, true);
    }

    public void confirm()
    {
        confirm_button.gameObject.SetActive(false);
        multiplayer.house_confirm();
    }

    string index_to_name(int index)
    {
        switch (index)
        {
            case 0:
                return "Gryffindor";
            case 1:
                return "Slytherin";
            case 2:
                return "Ravenclaw";
            case 3:
                return "Hufflepuff";
            default:
                Debug.LogError("Unexpected house selected " + index);
                return "Weird house";
        }
    } 
    public void StartGame()
    {
        do_disable();

        if (chessboard != null) chessboard.begin_game();
    }
}
