using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public sealed class UIButtonClickSound : MonoBehaviour, IPointerDownHandler, ISubmitHandler
{
    private Button button;
    private UIAudioManager audioManager;

    public void Initialize(UIAudioManager manager)
    {
        audioManager = manager;
        if (button == null)
            button = GetComponent<Button>();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && CanPlay())
            audioManager.PlayClick();
    }

    public void OnSubmit(BaseEventData eventData)
    {
        if (CanPlay())
            audioManager.PlayClick();
    }

    private bool CanPlay()
    {
        if (button == null)
            button = GetComponent<Button>();
        return audioManager != null && button != null && button.IsInteractable();
    }
}
