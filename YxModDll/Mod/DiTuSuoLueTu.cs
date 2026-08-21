
using UnityEngine;


namespace YxModDll.Mod
{
    internal class DiTuSuoLueTu : MonoBehaviour
    {
        public static bool Show;

        public static Rect windowRect = new Rect();
        public static Rect hoveredRect = new Rect();

        private void Awake()
        {
            //windowRect.width = 200;
        }

        private void Update()
        {
            Show = false;
        }

        private void OnGUI()
        {
            using (UI.BeginGuiScale())
            {
                if (!Show)
                {
                    return;
                }
            }
        }
    }
}
