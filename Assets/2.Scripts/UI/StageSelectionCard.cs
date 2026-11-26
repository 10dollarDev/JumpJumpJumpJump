using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class StageSelectionCard : MonoBehaviour
{
    [SerializeField] private Button button;
    [SerializeField] private Image thumbnail;
    [SerializeField] private GameObject lockIcon;
    [SerializeField] private GameObject selectionRing;
    [SerializeField] private TMP_Text label;

    public Button Button => button;
    private TMP_FontAsset defaultLabelFont;

    private void Awake() => defaultLabelFont = label.font;

    public void Show(string title, Sprite art, bool unlocked, bool selected, bool canChoose, TMP_FontAsset titleFont)
    {
        label.font = titleFont ? titleFont : defaultLabelFont;
        label.text = title;
        thumbnail.sprite = art;
        thumbnail.enabled = art;
        thumbnail.color = unlocked ? Color.white : new Color(0.58f, 0.58f, 0.64f);
        lockIcon.SetActive(!unlocked);
        selectionRing.SetActive(selected);
        button.interactable = unlocked && canChoose;
    }
}
