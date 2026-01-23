using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class GUI_Interactions : MonoBehaviour
{
    public void do_disable()
    {
        gameObject.SetActive(false);
    }

    public void do_enable()
    {
        gameObject.SetActive(true);
    }
}
