using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class MouseMovement : MonoBehaviour
{

    public float mouseSensitivity = 100f;

    float xRotation = 0f;
    float YRotation = 0f;

    void Start()
    {
        // Tôn trọng trạng thái menu nếu Option/Shop đã mở khi scene khởi động.
        CursorUIState.Apply();

        // The camera is attached to the player model. Hide that model so it does
        // not fill the view or clip into the camera in first-person mode.
        Transform playerVisual = transform.parent;
        if (playerVisual != null)
        {
            Renderer[] playerRenderers = playerVisual.GetComponentsInChildren<Renderer>(true);
            foreach (Renderer playerRenderer in playerRenderers)
            {
                playerRenderer.enabled = false;
            }
        }
    }

    void Update()
    {
        // Không đọc input chuột khi đang dùng con trỏ để thao tác UI.
        if (CursorUIState.IsUIOpen || FridgeUI.IsOpen || Time.timeScale <= 0f)
            return;

        // Unity can release the pointer when the Game view loses focus.
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            if (Application.isFocused && Input.GetMouseButtonDown(0))
            {
                SyncLookAnglesToCamera();
                CursorUIState.Apply();
            }
            return;
        }

        float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity * Time.deltaTime;
        float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity * Time.deltaTime;

        //control rotation around x axis (Look up and down)
        xRotation -= mouseY;

        //we clamp the rotation so we cant Over-rotate (like in real life)
        xRotation = Mathf.Clamp(xRotation, -90f, 90f);

        //control rotation around y axis (Look up and down)
        YRotation += mouseX;

        //applying both rotations
        transform.localRotation = Quaternion.Euler(xRotation, YRotation, 0f);

    }

    public void SyncLookAnglesToCamera()
    {
        Vector3 angles = transform.localEulerAngles;
        xRotation = angles.x > 180f ? angles.x - 360f : angles.x;
        YRotation = angles.y;
    }
}
