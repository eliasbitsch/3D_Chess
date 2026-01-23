using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class PlayerJoined : MonoBehaviour
{
    public TextMeshPro text;
    
    public void show_text()
    {
        text.color = new Color(1, 1, 1, 1);
    }

    // Update is called once per frame
    void FixedUpdate()
    {
        Color current = text.color;
        if (current.a > 0) { 
            current.a -= 0.005f;
            text.color = current;
        }
    }
}
