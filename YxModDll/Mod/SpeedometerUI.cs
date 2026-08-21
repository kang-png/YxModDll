using System.Collections.Generic;
using UnityEngine;
using YxModDll.Mod.Features;

namespace YxModDll.Mod
{
    public class SpeedometerUI : MonoBehaviour
    {
        public static bool showSpeedometer;
        public static SpeedometerUI instance;

        private const string WindowXKey = "yxmod_speedometer_x";
        private const string WindowYKey = "yxmod_speedometer_y";
        private const float WindowWidth = 300f;
        private const float WindowHeight = 210f;
        private const int WindowId = 0x594D01;

        private readonly Queue<float> speedSamples = new Queue<float>();
        private Rect windowRect;
        private GUIStyle titleStyle;
        private GUIStyle valueStyle;
        private GUIStyle extraStyle;
        private GUIStyle buttonStyle;
        private float speedSum;
        private float sampleTimer;
        private float displayedSpeed;
        private float displayedAcceleration;
        private float displayedHorizontalSpeed;
        //private float displayedVerticalSpeed;
        private float peakSpeed;
        private bool hasLastSpeed;
        private float lastDisplayedSpeed;
        private Vector2 lastWindowPos;
        private Human lastHuman;

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(this);
                return;
            }

            instance = this;
            enabled = showSpeedometer;
            float defaultX = 12f;
            float defaultY = Mathf.Max(12f, UI.GuiScreenHeight - WindowHeight - 60f);
            float savedX = PlayerPrefs.GetFloat(WindowXKey, defaultX);
            float savedY = PlayerPrefs.GetFloat(WindowYKey, defaultY);
            windowRect = new Rect(savedX, savedY, WindowWidth, WindowHeight);
            ClampWindowToScreen();
            lastWindowPos = windowRect.position;
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }

        public static SpeedometerUI EnsureInstance()
        {
            if (instance != null)
            {
                instance.enabled = true;
                return instance;
            }

            GameObject hostObject = YxMod.GetHostObject();
            if (hostObject == null)
            {
                return null;
            }

            return hostObject.AddComponent<SpeedometerUI>();
        }

        public static void ApplyEnabledState(bool value)
        {
            showSpeedometer = value;
            if (value)
            {
                EnsureInstance();
                return;
            }

            if (instance != null)
            {
                instance.enabled = false;
            }
        }

        private void Update()
        {
            if (!showSpeedometer)
            {
                return;
            }

            Human human = Human.Localplayer;
            if (human == null)
            {
                ResetDisplay();
                lastHuman = null;
                return;
            }

            if (human != lastHuman)
            {
                ResetDisplay();
                lastHuman = human;
            }

            float horizontalSpeed = FeatureManager.speed.magnitude;
            float verticalSpeed = FeatureManager.vspeed;
            float currentSpeed = Mathf.Sqrt(horizontalSpeed * horizontalSpeed + verticalSpeed * verticalSpeed);

            if (float.IsNaN(currentSpeed) || float.IsInfinity(currentSpeed))
            {
                return;
            }

            displayedHorizontalSpeed = horizontalSpeed;
            //displayedVerticalSpeed = verticalSpeed;

            speedSamples.Enqueue(currentSpeed);
            speedSum += currentSpeed;

            const int maxSamples = 20;
            while (speedSamples.Count > maxSamples)
            {
                speedSum -= speedSamples.Dequeue();
            }

            sampleTimer += Time.unscaledDeltaTime;
            if (sampleTimer < 0.1f)
            {
                return;
            }

            float delta = Mathf.Max(sampleTimer, 0.0001f);
            sampleTimer = 0f;

            displayedSpeed = speedSamples.Count > 0 ? speedSum / speedSamples.Count : currentSpeed;
            if (hasLastSpeed)
            {
                displayedAcceleration = (displayedSpeed - lastDisplayedSpeed) / delta;
            }
            else
            {
                displayedAcceleration = 0f;
                hasLastSpeed = true;
            }

            if (displayedSpeed > peakSpeed)
            {
                peakSpeed = displayedSpeed;
            }

            lastDisplayedSpeed = displayedSpeed;
        }

        private void OnGUI()
        {
            using (UI.BeginGuiScale())
            {
                if (!showSpeedometer || FreeRoamCam.allowFreeRoam)
                {
                    return;
                }

                if (Human.Localplayer == null)
                {
                    return;
                }

                EnsureStyles();
                ClampWindowToScreen();
                windowRect = GUI.Window(WindowId, windowRect, DrawWindow, "速度计");

                if ((windowRect.position - lastWindowPos).sqrMagnitude > 0.01f)
                {
                    lastWindowPos = windowRect.position;
                    PlayerPrefs.SetFloat(WindowXKey, windowRect.x);
                    PlayerPrefs.SetFloat(WindowYKey, windowRect.y);
                }
            }
        }

        private void DrawWindow(int id)
        {
            if (Human.Localplayer == null)
            {
                GUI.DragWindow(new Rect(0f, 0f, WindowWidth, 26f));
                return;
            }

            GUILayout.BeginVertical();
            GUILayout.Space(4f);
            GUILayout.Label(BuildRichLine("速度", displayedSpeed, "m/s", GetSpeedColor(displayedSpeed)), valueStyle);
            GUILayout.Label(BuildRichLine("峰值", peakSpeed, "m/s", GetSpeedColor(peakSpeed)), valueStyle);
            GUILayout.Label(BuildRichLine("加速度", displayedAcceleration, "m/s²", GetAccelerationColor(displayedAcceleration), true), valueStyle);
            GUILayout.Space(2f);
            GUILayout.Label($"水平: {displayedHorizontalSpeed:F2} m/s", extraStyle);
            //GUILayout.Label($"垂直: {displayedVerticalSpeed:F2} m/s", extraStyle);
            GUILayout.Space(2f);

            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("重置峰值", buttonStyle, GUILayout.Width(88f), GUILayout.Height(22f)))
            {
                peakSpeed = 0f;
            }
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();

            GUI.DragWindow(new Rect(0f, 0f, WindowWidth, 24f));
        }

        private static string BuildRichLine(string label, float value, string unit, string colorHex, bool signed = false)
        {
            string format = signed ? "+0.00;-0.00;0.00" : "0.00";
            return $"<size=20><color=#FFFFFF>{label}:</color></size> <size=28><color=#{colorHex}>{value.ToString(format)}</color></size> <size=16><color=#DDDDDD>{unit}</color></size>";
        }

        private static string GetSpeedColor(float speed)
        {
            if (speed < 9f)
            {
                return "7CFF7C";
            }

            if (speed < 12f)
            {
                return "F6F658";
            }

            return "FF6A6A";
        }

        private static string GetAccelerationColor(float acceleration)
        {
            float abs = Mathf.Abs(acceleration);
            if (abs < 4f)
            {
                return "7CD6FF";
            }

            if (abs < 8f)
            {
                return "FFD36A";
            }

            return "FF8A8A";
        }

        private void EnsureStyles()
        {
            if (titleStyle == null)
            {
                titleStyle = new GUIStyle(GUI.skin.window)
                {
                    alignment = TextAnchor.UpperCenter,
                    fontSize = 16
                };
            }

            if (valueStyle == null)
            {
                valueStyle = new GUIStyle(GUI.skin.label)
                {
                    richText = true,
                    alignment = TextAnchor.MiddleLeft,
                    fontSize = 20,
                    wordWrap = false
                };
            }

            if (extraStyle == null)
            {
                extraStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    fontSize = 16,
                    normal = { textColor = Color.white }
                };
            }

            if (buttonStyle == null)
            {
                buttonStyle = new GUIStyle(GUI.skin.button)
                {
                    fontSize = 13,
                    alignment = TextAnchor.MiddleCenter
                };
            }
        }

        private void ClampWindowToScreen()
        {
            float maxX = Mathf.Max(0f, UI.GuiScreenWidth - WindowWidth);
            float maxY = Mathf.Max(0f, UI.GuiScreenHeight - WindowHeight);
            windowRect.x = Mathf.Clamp(windowRect.x, 0f, maxX);
            windowRect.y = Mathf.Clamp(windowRect.y, 0f, maxY);
        }

        private void ResetDisplay()
        {
            speedSamples.Clear();
            speedSum = 0f;
            displayedSpeed = 0f;
            displayedAcceleration = 0f;
            displayedHorizontalSpeed = 0f;
            //displayedVerticalSpeed = 0f;
            peakSpeed = 0f;
            lastDisplayedSpeed = 0f;
            hasLastSpeed = false;
            sampleTimer = 0f;
        }
    }
}
