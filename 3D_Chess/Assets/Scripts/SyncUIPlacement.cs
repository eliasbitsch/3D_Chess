using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SyncUIPlacement : MonoBehaviour
{
    public Transform t1;
    public GameObject o1;

    public Transform t2;
    public GameObject o2;

    public Transform t3;
    public GameObject o3;


    // Update is called once per frame
    void Update()
    {
        if (o1.activeSelf) { 
            t2.position = t1.position;
            t2.rotation = t1.rotation;
        }

        if (o2.activeSelf) { 
            t3.position = t2.position;
            t3.rotation = t2.rotation;
        }
    }
}
