using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod
{
    public class SpeedometerUI : MonoBehaviour
    {
        public static bool showSpeedometer;
        public static SpeedometerUI instance;

        private const string WindowXKey = "yxmod_speedometer_x";
        private const string WindowYKey = "yxmod_speedometer_y";
        private const float WindowWidth = 380f;
        private const float WindowHeight = 430f;
        private const int WindowId = 0x594D01;
        private const float SampleInterval = 0.1f;

        private Rect windowRect;
        private GUIStyle titleStyle;
        private GUIStyle valueStyle;
        private GUIStyle extraStyle;
        private GUIStyle buttonStyle;
        private float speedIntegral;
        private float squaredSpeedIntegral;
        private float sampleTimer;
        private float displayedSpeed;
        private float displayedSquaredSpeed;
        private float displayedAcceleration;
        private float displayedHorizontalSpeed;
        private float displayedVerticalSpeed;
        private float peakSpeed;
        private bool hasLastSpeed;
        private float lastDisplayedSpeed;
        private Vector2 lastWindowPos;
        private Human lastHuman;
        private Vector3 lastPosition;
        private bool wasClient;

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
            windowRect = new Rect(
                PlayerPrefs.GetFloat(WindowXKey, defaultX),
                PlayerPrefs.GetFloat(WindowYKey, defaultY),
                WindowWidth, WindowHeight);
            ClampWindowToScreen();
            lastWindowPos = windowRect.position;
        }

        private void OnEnable()
        {
            ResetDisplay();
            lastHuman = null;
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
            return hostObject != null ? hostObject.AddComponent<SpeedometerUI>() : null;
        }

        public static void ApplyEnabledState(bool value)
        {
            showSpeedometer = value;
            if (value)
            {
                EnsureInstance();
            }
            else if (instance != null)
            {
                instance.enabled = false;
            }
        }

        private void FixedUpdate()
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

            Vector3 position = human.transform.position;
            bool isClient = NetGame.isClient;
            if (human != lastHuman || human.spawning || isClient != wasClient)
            {
                ResetDisplay();
                lastHuman = human;
                lastPosition = position;
                wasClient = isClient;
                return;
            }

            float delta = Time.fixedDeltaTime;
            // 客户端按位置差取速度；静止帧也必须采样为零，不能沿用上次速度。
            Vector3 velocity = isClient ? (position - lastPosition) / delta : human.velocity;
            lastPosition = position;
            float currentSpeed = velocity.magnitude;
            // 速度平方使用人物物理速度，单独标注单位以免与速度混淆。
            float squaredSpeed = human.velocity.sqrMagnitude;
            if (float.IsNaN(currentSpeed) || float.IsInfinity(currentSpeed)
                || float.IsNaN(squaredSpeed) || float.IsInfinity(squaredSpeed))
            {
                ResetDisplay();
                return;
            }

            displayedHorizontalSpeed = new Vector2(velocity.x, velocity.z).magnitude;
            displayedVerticalSpeed = velocity.y;
            speedIntegral += currentSpeed * delta;
            squaredSpeedIntegral += squaredSpeed * delta;
            sampleTimer += delta;
            if (sampleTimer + 0.00001f < SampleInterval)
            {
                return;
            }

            displayedSpeed = speedIntegral / sampleTimer;
            displayedSquaredSpeed = squaredSpeedIntegral / sampleTimer;
            displayedAcceleration = hasLastSpeed
                ? (displayedSpeed - lastDisplayedSpeed) / sampleTimer
                : 0f;
            hasLastSpeed = true;
            peakSpeed = Mathf.Max(peakSpeed, displayedSpeed);
            lastDisplayedSpeed = displayedSpeed;
            speedIntegral = 0f;
            squaredSpeedIntegral = 0f;
            sampleTimer = 0f;
        }

        private void OnGUI()
        {
            if (MiniMap.IsWorldMapOpen || !showSpeedometer || FreeRoamCam.allowFreeRoam || Human.Localplayer == null)
            {
                return;
            }

            Color previousColor = GUI.color;
            Color previousBackground = GUI.backgroundColor;
            Color previousContent = GUI.contentColor;
            try
            {
                using (UI.BeginGuiScale())
                {
                    GUI.color = Color.white;
                    GUI.backgroundColor = Color.white;
                    GUI.contentColor = Color.white;
                    EnsureStyles();
                    ClampWindowToScreen();
                    windowRect = GUI.Window(WindowId, windowRect, DrawWindow, "速度计 / 个人数值", titleStyle);
                    ClampWindowToScreen();
                    if ((windowRect.position - lastWindowPos).sqrMagnitude > 0.01f)
                    {
                        lastWindowPos = windowRect.position;
                        PlayerPrefs.SetFloat(WindowXKey, windowRect.x);
                        PlayerPrefs.SetFloat(WindowYKey, windowRect.y);
                    }
                }
            }
            finally
            {
                GUI.color = previousColor;
                GUI.backgroundColor = previousBackground;
                GUI.contentColor = previousContent;
            }
        }

        private void DrawWindow(int id)
        {
            Human human = Human.Localplayer;
            if (human == null)
            {
                return;
            }

            DrawValue(30f, BuildRichLine("合速度", displayedSpeed, "m/s", GetSpeedColor(displayedSpeed)));
            DrawValue(64f, BuildRichLine("峰值", peakSpeed, "m/s", GetSpeedColor(peakSpeed)));
            DrawValue(98f, BuildRichLine("加速度", displayedAcceleration, "m/s²", GetAccelerationColor(displayedAcceleration), true));
            DrawExtra(136f, $"水平速度: {displayedHorizontalSpeed:F2} m/s");
            DrawExtra(158f, $"垂直: {displayedVerticalSpeed:+0.00;-0.00;0.00} m/s");
            DrawExtra(180f, $"速度平方: {displayedSquaredSpeed:F2} m²/s²");
            DrawExtra(210f, $"人物 mass: {human.mass:F2}    weight: {human.weight:F2}");
            DrawBodyValues(human);
            DrawExtra(298f, human.motionControl2?.hands != null
                ? $"手部举力: {human.motionControl2.hands.maxLiftForce:F2}"
                : "手部举力: --");
            DrawExtra(320f, $"世界重力: {Physics.gravity.magnitude:F2} m/s²");
            DrawExtra(348f, "个人参数读取当前值；仅显示，不修改物理。");
            DrawExtra(370f, "速度平方单位为 m²/s²，速度单位为 m/s。");

            if (GUI.Button(new Rect(WindowWidth - 108f, 398f, 96f, 22f), "重置峰值", buttonStyle))
            {
                peakSpeed = 0f;
            }

            GUI.DragWindow(new Rect(0f, 0f, WindowWidth, 26f));
        }

        private void DrawBodyValues(Human human)
        {
            float totalMass = 0f;
            float minDrag = float.PositiveInfinity;
            float maxDrag = float.NegativeInfinity;
            float minAngularDrag = float.PositiveInfinity;
            float maxAngularDrag = float.NegativeInfinity;
            int count = 0;
            if (human.rigidbodies != null)
            {
                foreach (Rigidbody body in human.rigidbodies)
                {
                    if (body == null)
                    {
                        continue;
                    }

                    totalMass += body.mass;
                    minDrag = Mathf.Min(minDrag, body.drag);
                    maxDrag = Mathf.Max(maxDrag, body.drag);
                    minAngularDrag = Mathf.Min(minAngularDrag, body.angularDrag);
                    maxAngularDrag = Mathf.Max(maxAngularDrag, body.angularDrag);
                    count++;
                }
            }

            DrawExtra(232f, count > 0 ? $"刚体总质量 (sumMass): {totalMass:F2}" : "刚体总质量 (sumMass): --");
            DrawExtra(254f, "阻力 (drag): " + FormatRange(count, minDrag, maxDrag));
            DrawExtra(276f, "角阻力: " + FormatRange(count, minAngularDrag, maxAngularDrag));
        }

        private static string FormatRange(int count, float min, float max)
        {
            if (count == 0)
            {
                return "--";
            }

            return Mathf.Approximately(min, max) ? $"{min:0.###}" : $"{min:0.###} ~ {max:0.###} (各部位不同)";
        }

        private void DrawValue(float y, string text)
        {
            GUI.Label(new Rect(12f, y, WindowWidth - 24f, 34f), text, valueStyle);
        }

        private void DrawExtra(float y, string text)
        {
            GUI.Label(new Rect(12f, y, WindowWidth - 24f, 22f), text, extraStyle);
        }

        private static string BuildRichLine(string label, float value, string unit, string colorHex, bool signed = false)
        {
            string format = signed ? "+0.00;-0.00;0.00" : "0.00";
            return $"<size=20><color=#FFFFFF>{label}:</color></size> <size=28><color=#{colorHex}>{value.ToString(format)}</color></size> <size=16><color=#DDDDDD>{unit}</color></size>";
        }

        private static string GetSpeedColor(float speed)
        {
            return speed < 9f ? "7CFF7C" : speed < 12f ? "F6F658" : "FF6A6A";
        }

        private static string GetAccelerationColor(float acceleration)
        {
            float abs = Mathf.Abs(acceleration);
            return abs < 4f ? "7CD6FF" : abs < 8f ? "FFD36A" : "FF8A8A";
        }

        private void EnsureStyles()
        {
            if (titleStyle != null)
            {
                return;
            }

            titleStyle = new GUIStyle(GUI.skin.window)
            {
                alignment = TextAnchor.UpperCenter,
                fontSize = 16,
                normal = { textColor = Color.white }
            };
            valueStyle = new GUIStyle(GUI.skin.label)
            {
                richText = true,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                padding = new RectOffset(0, 0, 0, 0)
            };
            extraStyle = new GUIStyle(valueStyle)
            {
                richText = false,
                fontSize = 16,
                normal = { textColor = Color.white }
            };
            buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleCenter
            };
        }

        private void ClampWindowToScreen()
        {
            windowRect.x = Mathf.Clamp(windowRect.x, 0f, Mathf.Max(0f, UI.GuiScreenWidth - WindowWidth));
            windowRect.y = Mathf.Clamp(windowRect.y, 0f, Mathf.Max(0f, UI.GuiScreenHeight - WindowHeight));
        }

        private void ResetDisplay()
        {
            speedIntegral = 0f;
            squaredSpeedIntegral = 0f;
            displayedSpeed = 0f;
            displayedSquaredSpeed = 0f;
            displayedAcceleration = 0f;
            displayedHorizontalSpeed = 0f;
            displayedVerticalSpeed = 0f;
            peakSpeed = 0f;
            lastDisplayedSpeed = 0f;
            hasLastSpeed = false;
            sampleTimer = 0f;
        }
    }
}
