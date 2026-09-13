using UnityEngine;
using UnityEngine.InputSystem;

public class ManualCameraLook : MonoBehaviour
{
    public Transform playerTarget;
    public float mouseSensitivity = 20f;
    public float verticalLimit = 40f;

    private float xRotation = 0f;
    private float yRotation = 0f;

    void Start()
    {
        
    }

    void LateUpdate()
    {
        // NEW: If the target is missing, find the player YOU own
        if (playerTarget == null)
        {
            FindLocalPlayer();
            return; 
        }

        // 1. Follow the player's position
        transform.position = playerTarget.position;

        // 2. Get Mouse input from the New Input System
        Vector2 mouseDelta = Mouse.current.delta.ReadValue();

        float mouseX = mouseDelta.x * mouseSensitivity * Time.deltaTime;
        float mouseY = mouseDelta.y * mouseSensitivity * Time.deltaTime;

        // 3. Calculate Rotations
        yRotation += mouseX;
        xRotation -= mouseY;
        xRotation = Mathf.Clamp(xRotation, -verticalLimit, verticalLimit); // Stops flipping

        // 4. Apply Rotation
        transform.rotation = Quaternion.Euler(xRotation, yRotation, 0);
    }
    void FindLocalPlayer()
    {
        // Look for all players in the scene
        PlayerController[] players = GameObject.FindObjectsByType<PlayerController>(FindObjectsSortMode.None);
        foreach (var p in players)
        {
            if (p.IsOwner) // Only follow the one this computer controls
            {
                playerTarget = p.transform;
                break;
            }
        }
    }
}