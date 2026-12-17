#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class TutorialFocusPointBuilder
{
    [MenuItem("Tools/Tutorial/Create Focus Points")]
    private static void CreateFocusPoints()
    {
        GameObject root = GameObject.Find("TutorialFocusPoints");
        if (root == null)
        {
            root = new GameObject("TutorialFocusPoints");
            Undo.RegisterCreatedObjectUndo(root, "Create tutorial focus points");
        }

        CreatePoint(root.transform, "Focus_Intro",
            FindFirst("Focus_Counter", "counter", "Counter", "cashier", "Cashier", "OrderPoint", "kitchentable_A_large"), 1.15f);
        CreatePoint(root.transform, "Focus_Pan", FindFirst("pan_B"), 0.2f);
        CreatePoint(root.transform, "Focus_CuttingBoard", FindFirst("cuttingboard"), 0.25f);
        CreatePoint(root.transform, "Focus_Assembly", FindFirst("crate_lid (1)", "crate_lid", "kitchentable_A_large", "kitchentable_A_large (1)"), 0.35f);

        CustomerAI customer = Object.FindObjectOfType<CustomerAI>();
        Transform customerTarget = customer != null
            ? customer.transform
            : FindFirst("OrderPoint", "counter", "Counter");
        CreatePoint(root.transform, "Focus_Customer", customerTarget, 1f);

        Undo.RegisterFullObjectHierarchyUndo(root, "Update tutorial focus points");
        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        Debug.Log("Created tutorial focus points under TutorialFocusPoints. Adjust their positions in the Hierarchy as needed.");
    }

    private static Transform FindFirst(params string[] names)
    {
        foreach (string name in names)
        {
            GameObject found = GameObject.Find(name);
            if (found != null)
                return found.transform;
        }
        return null;
    }

    private static void CreatePoint(Transform root, string pointName, Transform target, float heightOffset)
    {
        Transform point = root.Find(pointName);
        if (point == null)
        {
            GameObject pointObject = new GameObject(pointName);
            Undo.RegisterCreatedObjectUndo(pointObject, "Create " + pointName);
            point = pointObject.transform;
            point.SetParent(root, true);
        }

        if (target == null)
        {
            Debug.LogWarning("Could not find a scene target for " + pointName + "; move this focus point by hand.");
            return;
        }

        point.position = GetTargetCenter(target) + Vector3.up * heightOffset;
        Vector3 towardTarget = GetTargetCenter(target) - point.position;
        if (towardTarget.sqrMagnitude > 0.001f)
            point.rotation = Quaternion.LookRotation(towardTarget, Vector3.up);
    }

    private static Vector3 GetTargetCenter(Transform target)
    {
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return target.position;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            if (renderers[i] != null)
                bounds.Encapsulate(renderers[i].bounds);
        return bounds.center;
    }
}
#endif
