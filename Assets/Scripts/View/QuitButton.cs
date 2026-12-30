using UnityEngine;
using UnityEngine.UI;

namespace ChugHaul.View
{
    public class QuitButton : MonoBehaviour
    {
        [SerializeField] Button button;
        [SerializeField] QuitDialog dialog;

        void OnEnable()
        {
            if (button != null) button.onClick.AddListener(OpenDialog);
        }

        void OnDisable()
        {
            if (button != null) button.onClick.RemoveListener(OpenDialog);
        }

        void OpenDialog()
        {
            if (dialog != null) dialog.Open();
        }
    }
}
