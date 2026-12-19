using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Component gắn lên UI prefab để hiển thị một vật phẩm trong inventory.</summary>
public class Item : MonoBehaviour
{
    [SerializeField] private ShopItem itemData;
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text itemNameText;
    [SerializeField] private TMP_Text quantityText;

    public ShopItem Data => itemData;
    public string ItemId => itemData != null ? itemData.itemId : string.Empty;

    private void Awake()
    {
        FindUIReferences();
        if (itemData != null) SetItem(itemData, 1);
    }

    private void OnValidate()
    {
        FindUIReferences();
    }

    /// <summary>Gán dữ liệu vật phẩm và số lượng hiển thị cho UI này.</summary>
    public void SetItem(ShopItem data, int quantity)
    {
        itemData = data;
        FindUIReferences();

        bool hasItem = itemData != null && quantity > 0;
        bool showIcon = hasItem && itemData.icon != null;
        if (iconImage != null)
        {
            iconImage.sprite = showIcon ? itemData.icon : null;
            iconImage.enabled = showIcon;
        }

        if (itemNameText != null)
        {
            itemNameText.text = hasItem ? itemData.itemName : string.Empty;
            itemNameText.gameObject.SetActive(hasItem);
        }

        if (quantityText != null)
        {
            quantityText.text = hasItem ? quantity.ToString() : string.Empty;
            quantityText.gameObject.SetActive(hasItem);
        }

        // Hide the entire icon object for empty slots so any fallback background
        // graphic on the same object cannot appear as a black square.
        gameObject.SetActive(showIcon);
    }

    private void FindUIReferences()
    {
        if (iconImage == null) iconImage = GetComponent<Image>();

        if (itemNameText == null)
        {
            TMP_Text[] texts = GetComponentsInChildren<TMP_Text>(true);
            foreach (TMP_Text text in texts)
                if (!text.gameObject.name.ToLowerInvariant().Contains("quantity"))
                {
                    itemNameText = text;
                    break;
                }
        }

        if (quantityText == null)
        {
            Transform quantityTransform = transform.Find("quantity");
            if (quantityTransform == null && transform.parent != null)
                quantityTransform = transform.parent.Find("quantity");
            if (quantityTransform != null)
                quantityText = quantityTransform.GetComponent<TMP_Text>();
        }
    }
}
