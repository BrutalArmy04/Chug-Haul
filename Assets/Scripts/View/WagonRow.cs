using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ChugHaul.View
{
    // One cargo line in the station panel: its icon and name, how many are chosen out of the stock,
    // -/+ buttons, and what those wagons would earn. Shows what StationPanel tells it, nothing more.
    public class WagonRow : MonoBehaviour
    {
        [SerializeField] Image icon;          // optional; hidden for a cargo without an icon
        [SerializeField] TMP_Text nameText;
        [SerializeField] TMP_Text countText;
        [SerializeField] TMP_Text earningsText;
        [SerializeField] Button minusButton;
        [SerializeField] Button plusButton;

        public void Bind(string cargoName, Sprite cargoIcon, UnityAction onMinus, UnityAction onPlus)
        {
            if (icon != null)
            {
                icon.sprite = cargoIcon;
                icon.preserveAspect = true; // never stretched, whatever size the row gives it
                icon.enabled = cargoIcon != null;
            }

            nameText.text = cargoName;
            minusButton.onClick.RemoveAllListeners();
            plusButton.onClick.RemoveAllListeners();
            minusButton.onClick.AddListener(onMinus);
            plusButton.onClick.AddListener(onPlus);
        }

        public void Show(string count, string earnings, bool canRemove, bool canAdd)
        {
            countText.text = count;
            earningsText.text = earnings;
            minusButton.interactable = canRemove;
            plusButton.interactable = canAdd;
        }
    }
}
