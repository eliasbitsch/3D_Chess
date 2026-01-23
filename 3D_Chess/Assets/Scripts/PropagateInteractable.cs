using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PropagateInteractable : MonoBehaviour
{
    public Button button;
    public TextMeshProUGUI text;
    public Color active_color;
    public Color inactive_color;

    private void Update()
    {
        if (button.interactable)
        {
            text.color = active_color;
        }
        else
        {
            text.color = inactive_color;
        }
    }
}
