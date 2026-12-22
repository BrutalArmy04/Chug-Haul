using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ChugHaul.View
{
    public class QuitDialog : MonoBehaviour
    {
        [SerializeField] Button quitButton;
        [SerializeField] Button cancelButton;

        public static bool TakesEscape => IsOpen || closedFrame == Time.frameCount;
        public static bool IsOpen { get; private set; }

        static int closedFrame = -1;
        bool opened;
        float savedTimeScale = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            IsOpen = false;
            closedFrame = -1;
        }

        void Awake()
        {
            if (quitButton != null) quitButton.onClick.AddListener(Quit);
            if (cancelButton != null) cancelButton.onClick.AddListener(Close);
        }

        void OnDestroy()
        {
            if (quitButton != null) quitButton.onClick.RemoveListener(Quit);
            if (cancelButton != null) cancelButton.onClick.RemoveListener(Close);
            Release();
            closedFrame = -1;
        }

        public void Open()
        {
            if (opened) return;
            opened = true;
            IsOpen = true;
            savedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            gameObject.SetActive(true);
        }

        public void Close()
        {
            bool shown = opened || gameObject.activeSelf;
            Release();
            gameObject.SetActive(false);
            if (shown) closedFrame = Time.frameCount;
        }

        void OnDisable()
        {
            Release();
            closedFrame = -1;
        }

        void Release()
        {
            if (!opened) return;
            opened = false;
            IsOpen = false;
            Time.timeScale = savedTimeScale;
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                Close();
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
            Application.Quit();
        }
    }
}
