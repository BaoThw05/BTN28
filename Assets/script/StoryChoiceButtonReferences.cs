using UnityEngine;
using UnityEngine.UI;

public sealed class StoryChoiceButtonReferences : MonoBehaviour
{
    private static StoryChoiceButtonReferences activeInstance;

    [Header("Night 1 - after TakePic")]
    [SerializeField] private Button night1NewspaperButton;
    [SerializeField] private Button night1FarmOwnerButton;
    [SerializeField] private Button night1NoActionButton;

    [Header("Night 2 - final choice")]
    [SerializeField] private Button night2NewspaperButton;
    [SerializeField] private Button night2FarmOwnerButton;

    public Button Night1NewspaperButton => ResolveButton(
        "night1", night1NewspaperButton, "Bao");
    public Button Night1FarmOwnerButton => ResolveButton(
        "night1", night1FarmOwnerButton, "NTrai");
    public Button Night1NoActionButton => ResolveButton(
        "night1", night1NoActionButton, "Ko");
    public Button Night2NewspaperButton => ResolveButton(
        "night2", night2NewspaperButton, "Bao2", "Bao");
    public Button Night2FarmOwnerButton => ResolveButton(
        "night2", night2FarmOwnerButton, "NTrai2", "NTrai");

    private Button ResolveButton(string groupName, Button serializedButton, params string[] names)
    {
        Transform group = transform.Find(groupName);
        if (group == null)
            return serializedButton;

        Button[] groupButtons = group.GetComponentsInChildren<Button>(true);
        foreach (string buttonName in names)
        {
            foreach (Button button in groupButtons)
                if (button != null && button.gameObject.name == buttonName)
                    return button;
        }

        if (serializedButton != null && serializedButton.transform.IsChildOf(group))
            return serializedButton;

        return null;
    }

    public static StoryChoiceButtonReferences FindForScene(UnityEngine.SceneManagement.Scene scene)
    {
        if (activeInstance != null && activeInstance.gameObject.scene == scene)
            return activeInstance;

        return null;
    }

    public static StoryChoiceButtonReferences FindActive()
    {
        if (activeInstance != null && activeInstance.gameObject.activeInHierarchy &&
            activeInstance.gameObject.scene.IsValid())
            return activeInstance;

        foreach (StoryChoiceButtonReferences candidate in
                 Resources.FindObjectsOfTypeAll<StoryChoiceButtonReferences>())
        {
            if (candidate != null && candidate.gameObject.activeInHierarchy &&
                candidate.gameObject.scene.IsValid())
            {
                activeInstance = candidate;
                return candidate;
            }
        }

        return null;
    }

    private void OnEnable()
    {
        activeInstance = this;
    }

    private void OnDisable()
    {
        if (activeInstance == this)
            activeInstance = null;
    }
}
