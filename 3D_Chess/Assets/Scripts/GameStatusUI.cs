using UnityEngine;
using TMPro;
using System.Collections;

public class GameStatusUI : MonoBehaviour
{
    public TextMeshProUGUI statusText;
    public static GameStatusUI Instance;

    void Awake()
    {
        Instance = this;
        statusText.gameObject.SetActive(false);
    }

    public void ShowListening()
    {
        statusText.gameObject.SetActive(true);
        statusText.color = Color.yellow;
        statusText.text = "Listening...";
    }

    public void UpdateLiveText(string partialText)
    {
        statusText.gameObject.SetActive(true);
        statusText.color = Color.white;
        statusText.text = partialText + "...";
    }

    public void ShowMessage(string msg)
    {
        UpdateText(msg, Color.cyan, 3f);
    }

    public void ShowSuccess(string msg)
    {
        UpdateText(msg, Color.green, 3f);
    }

    public void ShowError(string msg)
    {
        UpdateText(msg, Color.red, 3f);
    }

    void UpdateText(string text, Color color, float duration)
    {
        statusText.text = text;
        statusText.color = color;
        statusText.gameObject.SetActive(true);
        StopAllCoroutines();
        StartCoroutine(FadeOut(duration));
    }

    IEnumerator FadeOut(float delay)
    {
        yield return new WaitForSeconds(delay);
        statusText.gameObject.SetActive(false);
    }
}