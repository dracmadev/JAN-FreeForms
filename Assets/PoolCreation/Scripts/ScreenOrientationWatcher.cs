using UnityEngine;
using UnityEngine.Events;

namespace PoolCreator
{

    public class ScreenOrientationWatcher : MonoBehaviour
    {
        public enum Layout { Portrait, Landscape }

        [Header("Layouts alternativos (opcional)")]
        public GameObject portraitLayout;
        public GameObject landscapeLayout;

        [Header("Evento al cambiar (opcional)")]
        public UnityEvent<Layout> onLayoutChanged;

        public Layout Current { get; private set; }

        int _lastWidth, _lastHeight;

        void Start() => Refresh(true);

        void Update()
        {
            
            if (Screen.width != _lastWidth || Screen.height != _lastHeight)
                Refresh(false);
        }

        void Refresh(bool force)
        {
            _lastWidth = Screen.width;
            _lastHeight = Screen.height;

            Layout newLayout = Screen.width >= Screen.height ? Layout.Landscape : Layout.Portrait;
            if (!force && newLayout == Current) return;

            Current = newLayout;
            if (portraitLayout != null) portraitLayout.SetActive(Current == Layout.Portrait);
            if (landscapeLayout != null) landscapeLayout.SetActive(Current == Layout.Landscape);
            onLayoutChanged?.Invoke(Current);
        }
    }
}
