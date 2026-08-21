using Multiplayer;
using UnityEngine;

using YxModDll.Patches;

namespace YxModDll.Mod
{
    public class MiniMap : MonoBehaviour
    {
        private static Camera camera_0;

        private static GameObject gameObject_0;

        private static RenderTexture renderTexture_0;

        private float float_0;

        public static bool SetMiniMap;

        public static MiniMap instance;

        private Color color_0;

        private RaycastHit raycastHit_0;

        private GameObject gameObject_1;

        private int int_0;

        private int int_1;

        private int int_2;

        private int int_3;

        private GameObject levelObject;
        private float nextLevelCheckTime;

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(this);
                return;
            }

            instance = this;
            enabled = SetMiniMap;
            if (float_0 <= 0f)
            {
                float_0 = 10f;
            }
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }

            RestoreHiddenObject();

            if (camera_0 != null)
            {
                Destroy(camera_0.gameObject);
                camera_0 = null;
                gameObject_0 = null;
            }

            if (renderTexture_0 != null)
            {
                renderTexture_0.Release();
                Destroy(renderTexture_0);
                renderTexture_0 = null;
            }
        }

        public static void ApplyEnabledState(bool value)
        {
            SetMiniMap = value;
            if (value)
            {
                EnsureInstance();
                if (instance != null)
                {
                    instance.enabled = true;
                }
                return;
            }

            if (instance != null)
            {
                instance.RestoreHiddenObject();
                instance.enabled = false;
            }
        }

        public static MiniMap EnsureInstance()
        {
            if (instance != null)
            {
                return instance;
            }

            GameObject hostObject = YxMod.GetHostObject();
            if (hostObject == null)
            {
                return null;
            }

            return hostObject.AddComponent<MiniMap>();
        }

        private void OnGUI()
        {
            using (UI.BeginGuiScale())
            {
                if (!SetMiniMap || !HasLevel())//UI.Home ||
                {
                    return;
                }
                try
                {
                    if (camera_0 != null && renderTexture_0 != null)
                    {
                        camera_0.targetTexture = renderTexture_0;
                        GUILayout.Box(renderTexture_0);
                    }
                }
                catch
                {
                }
            }
        }

        private void Update()
        {
            if (!SetMiniMap || !HasLevel())
            {
                return;
            }

            float scrollWheel = Input.GetAxis("Mouse ScrollWheel");
            if (scrollWheel != 0f && float_0 > 6f)
            {
                float_0 += scrollWheel * 3f;
                if (float_0 < 6f)
                {
                    float_0 = 6.1f;
                }
            }
        }

        private void LateUpdate()
        {
            if (!SetMiniMap || !HasLevel())
            {
                return;
            }

            try
            {
                EnsureCameraResources();
                UpdateCameraTransform();
            }
            catch
            {
            }
        }

        private void FixedUpdate()
        {
            if (!SetMiniMap || !HasLevel())
            {
                RestoreHiddenObject();
                return;
            }

            try
            {
                if (gameObject_0 == null)
                {
                    return;
                }

                Vector3 vector = Vector3.down;
                if (Physics.Raycast(gameObject_0.transform.position - Vector3.down, vector, out raycastHit_0) && raycastHit_0.collider.gameObject.GetComponent<MeshRenderer>() != null)
                {
                    Material material = raycastHit_0.collider.gameObject.GetComponent<MeshRenderer>().material;
                    if (gameObject_1 == null || gameObject_1 != raycastHit_0.collider.gameObject)
                    {
                        if (gameObject_1 != null && gameObject_1 != raycastHit_0.collider.gameObject)
                        {
                            RestoreHiddenObject();
                        }
                        gameObject_1 = raycastHit_0.collider.gameObject;
                        color_0 = new Color(material.color.r, material.color.g, material.color.b, material.color.a);
                        material.color = new Color(material.color.r, material.color.g, material.color.b, 0f);
                        int_0 = material.GetInt("_SrcBlend");
                        material.SetInt("_SrcBlend", 1);
                        int_1 = material.GetInt("_DstBlend");
                        material.SetInt("_DstBlend", 2);
                        int_2 = material.GetInt("_ZWrite");
                        material.SetInt("_ZWrite", 0);
                        material.DisableKeyword("_ALPHATEST_ON");
                        material.DisableKeyword("_ALPHABLEND_ON");
                        material.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                        int_3 = material.renderQueue;
                        material.renderQueue = 3000;
                    }
                }
                else
                {
                    RestoreHiddenObject();
                }
            }
            catch
            {
            }
        }

        private bool HasLevel()
        {
            if (levelObject != null)
            {
                return true;
            }

            if (Time.unscaledTime < nextLevelCheckTime)
            {
                return false;
            }

            nextLevelCheckTime = Time.unscaledTime + 1f;
            levelObject = GameObject.Find("Level");
            return levelObject != null;
        }

        private static void EnsureCameraResources()
        {
            if (camera_0 == null)
            {
                gameObject_0 = new GameObject("YxModMiniMapCamera");
                gameObject_0.hideFlags = HideFlags.HideAndDontSave;
                camera_0 = gameObject_0.AddComponent<Camera>();
                camera_0.tag = "Untagged";
            }
            if (renderTexture_0 == null)
            {
                renderTexture_0 = new RenderTexture(256, 256, 16, RenderTextureFormat.ARGB32);
            }
            if (!renderTexture_0.IsCreated())
            {
                renderTexture_0.Create();
            }
        }

        private void UpdateCameraTransform()
        {
            if (camera_0 == null || gameObject_0 == null || NetGame.instance == null || NetGame.instance.local == null || NetGame.instance.local.players.Count == 0)
            {
                return;
            }

            Human human = NetGame.instance.local.players[0].human;
            if (human == null)
            {
                return;
            }

            gameObject_0.transform.position = human.transform.position + new Vector3(0f, float_0, 0f);
            Vector3 vector = human.transform.rotation * Vector3.one;
            camera_0.transform.rotation = Quaternion.Euler(90f, human.controls.cameraYawAngle, vector.z);
        }

        private void RestoreHiddenObject()
        {
            if (gameObject_1 == null)
            {
                return;
            }

            MeshRenderer renderer = gameObject_1.GetComponent<MeshRenderer>();
            if (renderer != null)
            {
                Material material = renderer.material;
                material.color = color_0;
                material.SetInt("_SrcBlend", int_0);
                material.SetInt("_DstBlend", int_1);
                material.SetInt("_ZWrite", int_2);
                material.renderQueue = int_3;
            }

            gameObject_1 = null;
        }
    }
}
