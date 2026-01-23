using UnityEngine;

public class FaceCamera : MonoBehaviour
{
    [Header("Settings")]
    public Transform cameraTransform;
    public float distanceFromFace = 0.8f;
    public float heightOffset = -0.2f;
    
    // --- THIS WAS THE MISSING LINE CAUSING THE ERROR ---
    public float smoothSpeed = 5f; 
    // ---------------------------------------------------

    void Update()
    {
        // Safety check to prevent crashes if camera isn't assigned
        if (cameraTransform == null) return;

        // 1. Calculate where the UI should be (in front of your face)
        Vector3 targetPosition = cameraTransform.position + (cameraTransform.forward * distanceFromFace);
        targetPosition.y += heightOffset;

        // 2. Smoothly move the popup to that position
        // The error happened here because 'smoothSpeed' wasn't found
        transform.position = Vector3.Lerp(transform.position, targetPosition, Time.deltaTime * smoothSpeed);

     
        transform.LookAt(transform.position + cameraTransform.forward);
    }
}