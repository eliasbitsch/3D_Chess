using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class NetworkDebugger : MonoBehaviour
{
    public TextMeshPro text;
    public void set_text(string new_text)
    {
        text.text = new_text;
    }

    // Start is called before the first frame update
    void Start()
    {
        set_text("Start");
    }
}
