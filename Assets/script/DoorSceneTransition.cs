using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

/// <summary>Nhìn vào cửa và click chuột trái để chuyển sang scene được chọn.</summary>
[RequireComponent(typeof(Collider))]
public class DoorSceneTransition : MonoBehaviour
{
    [SerializeField] private string destinationSceneName = "Kitchen";
    [SerializeField] private Camera playerCamera;
    [SerializeField, Min(0.5f)] private float clickDistance = 5f;
    [SerializeField] private LayerMask raycastLayers = Physics.DefaultRaycastLayers;

    private void Awake()
    {
        if (playerCamera == null) playerCamera = Camera.main;
    }

    private static void PlacePlayerInsideKitchen(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != "Kitchen") return;
        SceneManager.sceneLoaded -= PlacePlayerInsideKitchen;

        foreach (var door in FindObjectsByType<DoorSceneTransition>(FindObjectsSortMode.None))
        {
            if (door.gameObject.scene != scene || door.destinationSceneName != "Town")
                continue;

            var player = door.playerCamera != null
                ? door.playerCamera.GetComponentInParent<PlayerMovement>() : null;
            if (player == null || player.controller == null) continue;

            // Both the door and the player's capsule have off-centre pivots.
            var controller = player.controller;
            Vector3 inside = -door.transform.forward;
            Vector3 target = door.GetComponent<Collider>().bounds.center + inside * 1.5f;
            Vector3 offset = target - controller.transform.TransformPoint(controller.center);
            offset.y = 0f;
            bool wasEnabled = controller.enabled;
            controller.enabled = false;
            player.transform.position += offset;
            controller.enabled = wasEnabled;

            door.playerCamera.transform.rotation = Quaternion.LookRotation(inside, Vector3.up);
            door.playerCamera.GetComponent<MouseMovement>()?.SyncLookAnglesToCamera();
            return;
        }
    }

    private void Update()
    {
        // cutScreen is a story-only scene. A world-space door click there
        // could unload the scene while a PlayableDirector was still running,
        // preventing the Timeline from reaching its choice buttons.
        if (SceneManager.GetActiveScene().name == "cutScreen") return;

        if (!Input.GetMouseButtonDown(0) || string.IsNullOrWhiteSpace(destinationSceneName)) return;
        if (CursorUIState.IsUIOpen) return;
        if (Cursor.lockState != CursorLockMode.Locked && EventSystem.current != null &&
            EventSystem.current.IsPointerOverGameObject()) return;

        if (playerCamera == null) playerCamera = Camera.main;
        if (playerCamera == null) return;

        Vector3 screenPoint = Cursor.lockState == CursorLockMode.Locked
            ? new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f)
            : Input.mousePosition;
        Ray ray = playerCamera.ScreenPointToRay(screenPoint);

        if (!Physics.Raycast(ray, out RaycastHit hit, clickDistance, raycastLayers,
                QueryTriggerInteraction.Ignore)) return;

        // Cho phép script ở object gốc bắt va chạm từ collider của object con.
        if (hit.transform != transform && !hit.transform.IsChildOf(transform)) return;

        if (!Application.CanStreamedLevelBeLoaded(destinationSceneName))
        {
            Debug.LogError($"Scene '{destinationSceneName}' không có trong Build Settings hoặc tên scene sai.", this);
            return;
        }

        CursorUIState.ForceLockCursor();
        if (gameObject.scene.name == "Town" && destinationSceneName == "Kitchen")
            SceneManager.sceneLoaded += PlacePlayerInsideKitchen;
        SceneManager.LoadScene(destinationSceneName);
    }
}
