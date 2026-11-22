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

    public void Show(string number, Sprite art, bool unlocked, bool selected, bool canChoose)
    {
        label.text = number;
        thumbnail.sprite = art;
        thumbnail.enabled = art;
        thumbnail.color = unlocked ? Color.white : new Color(0.58f, 0.58f, 0.64f);
        lockIcon.SetActive(!unlocked);
        selectionRing.SetActive(selected);
        button.interactable = unlocked && canChoose;
    }
}
