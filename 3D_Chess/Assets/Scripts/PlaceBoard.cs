using UnityEngine;

public class PlaceBoard : GUI_Interactions
{
    public ChessBoard chessboard;
    public ColorPicker themeManager;

    public void onClicked()
    {
        Debug.Log("[PlaceBoard] onClicked");
        do_disable();

        if (chessboard != null)
            chessboard.finish_placement();

        if (themeManager != null)
            themeManager.OpenThemePopup();
        else
            Debug.LogError("[PlaceBoard] themeManager is NULL");
    }

    public void onClickeded()
    {
        onClicked();
    }
}
