using HarmonyLib;
using HarmonyLib.Tools;
using HumanAPI;
using Microsoft.Win32;
using Multiplayer;
using Steamworks;
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using static FileTools;
using YxModDll.Patches;

namespace YxModDll.Mod.Features
{
    public class FeatureManager : MonoBehaviour
    {
        public static bool flyCheat;

        public static bool kickCheat;

        public static bool pointCheat;

        public static bool debugCheat;

        public static bool enableHotkeys;

        public static bool xrayPlayers;

        public static bool objectsCheat;

        public static bool controlCheat;

        public static bool unconsciousCheat;

        public static bool achievementCheat;

        public static bool playersCheat;

        public static bool extraCheat;

        public static bool hotkeysCheat;

        public static bool guiOpened;

        public static bool objectsExtra;

        public static float scroll;

        public static float scrollPlayers;

        public static float scrollComponents;

        public static GameObject parent;

        public static GameObject selected;

        public static Human selectedPlayer;

        public static Human following;

        public static CSteamID previousLobbyID;

        public static float superJump;

        public static bool debugInfect;

        public static bool autoReach;

        public static bool liuhai;

        public static bool ignoreCollision;

        public static bool previewOnly;

        public static bool modifyHand;

        public static bool modifySpeed;

        public static bool minimap;

        public static bool modifyScale;

        public static bool noWorkshopReload;

        public static bool noDelay;

        public static bool loadingPreview;

        public static bool fixSkin;

        public static bool deleteFakeObjects;

        public static bool autoBhop;

        public static bool removeBugHuman;
        public static bool safeForceGuardEnabled;
        public static bool safeForceHeadRescueEnabled;

        private const float SafeForceJointBreakThreshold = 20000f;
        private const float SafeForceIncidentWindowSeconds = 2f;
        private const float SafeForceNormalizeCooldownSeconds = 2f;
        private const float SafeForceStretchCheckIntervalSeconds = 0.25f;
        private const int SafeForceIncidentLimit = 3;
        private const float SafeForceBaseStretchDistance = 12f;
        private const float SafeForceSolverLogCooldownSeconds = 5f;
        private const int SafeForceHeadRescueHoldFrames = 4;
        private const float SafeForceHeadRescueLift = 2f;
        private const float SafeForceHeadRescueDropSide = 1.2f;
        private const float SafeForceHeadRescueDropUp = 0.6f;
        private static readonly Dictionary<Human, SafeForceHumanState> safeForceHumanStates = new Dictionary<Human, SafeForceHumanState>();
        private static readonly HashSet<Human> safeForceHeadRescueHumans = new HashSet<Human>();
        private static readonly FieldInfo NetSceneManagerIdentityField = typeof(NetSceneManager).GetField("identity", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo NetIdentityScopeField = typeof(NetIdentity).GetField("scope", BindingFlags.NonPublic | BindingFlags.Instance);
        private static float lastSafeForceStateCleanupTime;
        private static float lastSafeForceSolverGuardLogTime;
        private static float lastCheckpointNetGuardLogTime;

        private sealed class SafeForceHumanState
        {
            public float incidentWindowStart;
            public int incidentCount;
            public float nextStretchCheckTime;
            public float lastNormalizeTime;
        }

        private static bool IsSafeForceIncidentDetectionEnabled()
        {
            return safeForceGuardEnabled || (safeForceHeadRescueEnabled && (NetGame.isServer || NetGame.isLocal));
        }


        public static bool hookMode;

        public static bool followServer;

        public static bool newbieMode;

        public static bool strongConnect;

        public static bool quickPoint;

        public static bool advNewbieMode;

        public static bool advAirWall;

        public static int page;

        public static bool reach;

        public static Vector3 speed;

        public static float vspeed;

        public static Vector3 lastSpeed;

        public static int gameLevel;

        public static int lastCp;

        public static int lastHumanCount;

        public static string personaName;

        public static GameObject controlObject;

        public static float controlDistance;

        public static Vector3 controlStart;

        public static int netBodyCount;

        public static float initialTravel;

        public static float initialCarry;

        public static float initialClimb;

        public static float initialShip;

        public static float initialDrive;

        public static float initialDumpster;

        public static bool skinFixed;

        public static AudioSource bgm;

        public static SignalSoundPlayRandom randomBgm1;

        public static SignalScriptPlayaRandomSound1 randomBgm2;

        public static float bhopDir;

        public static int loadCheckpointState;

        public static bool autoClimb;

        public static int climbState;

        public static float? yawOverride;

        public static int jumpDir;

        public static bool aiMode;

        public static int pointState;

        public static string curSizeX;

        public static string curSizeY;

        public static string curSizeZ;

        public static string curLobbyMax;

        public static string curPersonaName;

        public static string curMass;

        public static string curInfectTime;

        public static string curSuperJump;

        public static string curSearch;

        public static string tasFile;

        public static string curHand;

        public static string curExtendedHand;

        public static string curSpeed;

        public static string curScale;

        public static string curGravity;

        public static bool bypassRichPresence;

        public static string levelName;

        public static NodeGraphViewer nodeGraphViewer;

        public static FreeRoamCam freeRoamCam;

        public static StackTrace stackTrace;

        public static Material glMaterial;

        public static Dictionary<Human, HumanAttribute> humans = new Dictionary<Human, HumanAttribute>();

        public static PerformanceCounter pc;

        public static Rect guiRect;

        public static Rect debugRect;

        public static Rect playersRect;

        public static Rect extraRect;

        public static Vector3 oldPos;

        public static GameObject cubePrimitive;

        public static GameObject cylinderPrimitive;

        public static GameObject spherePrimitive;

        public static GameObject markPrefab;

        public static List<GameObject> checkpointVisuals;

        public static List<GameObject> loadingZoneVisuals;

        public static List<GameObject> deathZoneVisuals;

        public static bool showCheckpoint;

        public static bool showLoadingZone;

        public static bool showDeathZone;

        public static bool showAirWall;

        public static bool showZoneVisuals;

        public static GameObject prefab;

        public static List<GameObject> instances = new List<GameObject>();

        public static List<GameObject> marks = new List<GameObject>();

        public static List<GameObject> airWallVisuals;

        private const float AirWallRefreshInterval = 3f;

        private static readonly Type[] AirWallExcludedComponents = new Type[8]
        {
            typeof(Checkpoint),
            typeof(LevelPassTrigger),
            typeof(FallTrigger),
            typeof(ReverbZone),
            typeof(AmbienceZone),
            typeof(Sound2),
            typeof(MusicPlayer),
            typeof(OptimisationVolume)
        };

        private static readonly Type[] AirWallWindComponents = new Type[3]
        {
            typeof(WindEffector),
            typeof(Wind2),
            typeof(ForceArea)
        };

        private static readonly string[] InvisibleShaderNames = new string[4]
        {
            "Hidden/ProBuilder/HideVertices",
            "GUI/Text Shader",
            "Legacy Shaders/Transparent/Diffuse",
            "Sprites/Mask"
        };

        private static readonly string[] InvisibleMeshNames = new string[3]
        {
            "Plane",
            "Quad",
            "LargeStoneFloorLargeTiled2"
        };

        private WaitForSeconds airWallRefreshWait;

        public static Material fakeMaterial;

        public static GameObject mapObject;

        public static Camera mapCamera;

        public static RenderTexture mapTexture;

        public static float mapHeight;

        public static List<GameObject> objectsList = new List<GameObject>();

        public static string curText;

        public static Dictionary<Renderer, Material[]> fakeObjects = new Dictionary<Renderer, Material[]>();

        public static TriggerVolume[] triggerVolumes;

        public static GameObject[] triggerObjects;

        public static ColliderLabelTriggerVolume[] labelVolumes;

        public static ColliderLabel[] labelObjects;

        public static GameObject[] grabSensors;

        public static OtherCollisionSensor[] otherSensors;

        public static Material translucentMaterial;

        public static Coroutine loadCheckpointCoroutine;

        private Coroutine bhopCoroutine = null;

        public static readonly string[] exceptScenes = new string[2] { "DontDestroyOnLoad", "HideAndDontSave" };

        public static readonly Dictionary<Type, string> typeColors = new Dictionary<Type, string>
        {
            {
                typeof(short),
                "00FFFF"
            },
            {
                typeof(int),
                "00FFFF"
            },
            {
                typeof(long),
                "00FFFF"
            },
            {
                typeof(ushort),
                "00FFFF"
            },
            {
                typeof(uint),
                "00FFFF"
            },
            {
                typeof(ulong),
                "00FFFF"
            },
            {
                typeof(bool),
                "FFFF00"
            },
            {
                typeof(float),
                "FF00FF"
            },
            {
                typeof(double),
                "FF00FF"
            },
            {
                typeof(string),
                "00FF00"
            },
            {
                typeof(Vector3),
                "FF80FF"
            },
            {
                typeof(Vector2),
                "FF80FF"
            },
            {
                typeof(Quaternion),
                "FF80FF"
            },
            {
                typeof(Color),
                "008000"
            }
        };

        public const string version = "1.5.20.3";

        public const string guid = "com.plcc.hff.humanmod";

        public const int windowIdBase = 536705900;

        public static FeatureManager instance;

        private const float HumanCleanupInterval = 10f;
        private static float lastHumanCleanupTime;
        private static readonly List<Human> staleHumans = new List<Human>();
        private static readonly HashSet<Human> activeHumans = new HashSet<Human>();
        private static GUIStyle cachedXrayLabelStyle;
        private const float XrayPlayerMaxDistance = 200f;
        private static readonly int[] XraySkeletonPairs =
        {
            7, 8,
            8, 9,
            9, 10,
            7, 11,
            11, 12,
            12, 13,
            7, 6,
            6, 5,
            5, 2,
            2, 3,
            3, 4,
            5, 14,
            14, 15,
            15, 16
        };
        private static Material xraySkeletonMaterial;
        private static Camera xraySkeletonCamera;
        private static XraySkeletonRenderer xraySkeletonRenderer;
        public static Harmony harmony;

        public static int receiveCount;

        private bool cameraAdjusted;

        public static Camera MainCamera
        {
            get
            {
                if (FreeRoamCam.allowFreeRoam)
                {
                    if (freeRoamCam == null)
                    {
                        freeRoamCam = UnityEngine.Object.FindObjectOfType<FreeRoamCam>();
                    }
                    return Utils.cam.Invoke(freeRoamCam);
                }
                return Human.Localplayer.player.cameraController.gameCam;
            }
        }

        public void Start()
        {
            instance = this;
            xrayPlayers = false;
            removeBugHuman = PlayerPrefs.GetInt("removeBugHuman", 0) > 0;
            safeForceGuardEnabled = PlayerPrefs.GetInt("safeForceGuardEnabled", 0) > 0;
            safeForceHeadRescueEnabled = PlayerPrefs.GetInt("safeForceHeadRescueEnabled", 0) > 0;
            previewOnly = true;
            noWorkshopReload = false;
            noDelay = true;
            fixSkin = false;
            kickCheat = true;
            pointCheat = true;
            enableHotkeys = true;
            loadingPreview = true;
            pointState = 2;
            curHand = "0";
            curExtendedHand = "0.25";
            parent = (selected = null);
            previousLobbyID = new CSteamID((ulong)PlayerPrefs.GetInt("previousLobbyID"));
            superJump = 1f;
            guiRect = new Rect(10f, Screen.height - 330, 300f, 320f);
            int num = Screen.width * 85 / 128;
            int num2 = 285;
            debugRect = new Rect(num - num2, 90f, num2 * 2, 470f);
            playersRect = new Rect(Screen.width - 300, 200f, 300f, 290f);
            extraRect = new Rect(Screen.width - 300, 500f, 300f, 310f);
            checkpointVisuals = new List<GameObject>();
            loadingZoneVisuals = new List<GameObject>();
            deathZoneVisuals = new List<GameObject>();
            airWallVisuals = new List<GameObject>();
            EnsureVisualResources();
            //stackTrace = new StackTrace();
            //pc = new PerformanceCounter("Process", "Working Set - Private", Process.GetCurrentProcess().ProcessName);
            HarmonyFileLog.Enabled = false;
            harmony = Harmony.CreateAndPatchAll(typeof(FeatureManager), "com.plcc.hff.humanmod");
            // 确保外部补丁类也被注册（如黑名单入房拦截）
            Harmony.CreateAndPatchAll(typeof(YxModDll.Mod.BlacklistJoinPatch), "com.plcc.hff.humanmod");
            Harmony.CreateAndPatchAll(typeof(YxModDll.Mod.KeJiQuanXianJoinPatch), "com.plcc.hff.humanmod");
            //存档点开关注册
            Harmony.CreateAndPatchAll(typeof(YxModDll.Patches.Patcher_Checkpoint), "com.plcc.hff.humanmod");
            //物体列表补丁注册
            Harmony.CreateAndPatchAll(typeof(YxModDll.Patches.Patcher_Level), "com.plcc.hff.humanmod");
            //躲猫猫补丁
            Harmony.CreateAndPatchAll(typeof(YxModDll.Patches.Patcher_FreeRoamCam), "com.plcc.hff.humanmod");
            //碰撞补丁
            Harmony.CreateAndPatchAll(typeof(YxModDll.Patches.Patcher_CollisionSensor), "com.plcc.hff.humanmod");
            //聊天等级补丁
            Harmony.CreateAndPatchAll(typeof(YxModDll.Patches.Patcher_NetGameOnHelo), "com.plcc.hff.humanmod");
            Harmony.CreateAndPatchAll(typeof(YxModDll.Patches.Patcher_NetGameSendChatMessage), "com.plcc.hff.humanmod");
        }

        private static void CleanupHumanCache()
        {
            if (Time.unscaledTime - lastHumanCleanupTime < HumanCleanupInterval)
            {
                return;
            }

            lastHumanCleanupTime = Time.unscaledTime;
            activeHumans.Clear();
            if (Human.all != null)
            {
                for (int i = 0; i < Human.all.Count; i++)
                {
                    Human human = Human.all[i];
                    if (human != null)
                    {
                        activeHumans.Add(human);
                    }
                }
            }

            staleHumans.Clear();

            foreach (KeyValuePair<Human, HumanAttribute> pair in humans)
            {
                if (pair.Key == null || !activeHumans.Contains(pair.Key))
                {
                    staleHumans.Add(pair.Key);
                }
            }

            for (int i = 0; i < staleHumans.Count; i++)
            {
                humans.Remove(staleHumans[i]);
            }

            staleHumans.Clear();
            activeHumans.Clear();
        }

        private static GUIStyle GetXrayLabelStyle()
        {
            if (cachedXrayLabelStyle == null)
            {
                cachedXrayLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.UpperLeft,
                    richText = true
                };
            }

            return cachedXrayLabelStyle;
        }

        private static bool IsTheFieldOfView(Camera camera, Transform cameraTransform, Vector3 pos, out Vector3 screenPos)
        {
            screenPos = camera.WorldToScreenPoint(pos);
            if (screenPos.z <= 0f)
            {
                return false;
            }

            Vector3 normalized = (pos - cameraTransform.position).normalized;
            Vector3 viewport = camera.WorldToViewportPoint(pos);
            return Vector3.Dot(cameraTransform.forward, normalized) > 0f && viewport.x > 0f && viewport.x < 1f && viewport.y > 0f && viewport.y < 1f;
        }

        private static void EnsureXraySkeletonRenderer(Camera camera)
        {
            if (camera == null)
            {
                return;
            }

            if (xraySkeletonCamera == camera && xraySkeletonRenderer != null)
            {
                return;
            }

            xraySkeletonCamera = camera;
            xraySkeletonRenderer = camera.gameObject.GetComponent<XraySkeletonRenderer>();
            if (xraySkeletonRenderer == null)
            {
                xraySkeletonRenderer = camera.gameObject.AddComponent<XraySkeletonRenderer>();
            }
        }

        private static void EnsureXraySkeletonMaterial()
        {
            if (xraySkeletonMaterial != null)
            {
                return;
            }

            xraySkeletonMaterial = new Material(Shader.Find("Hidden/Internal-Colored"))
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            xraySkeletonMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            xraySkeletonMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            xraySkeletonMaterial.SetInt("_Cull", (int)CullMode.Off);
            xraySkeletonMaterial.SetInt("_ZWrite", 0);
            xraySkeletonMaterial.color = Color.green;
        }

        private static void DrawXraySkeletons(Camera camera)
        {
            if (!xrayPlayers || camera == null || Human.Localplayer == null || Human.all == null)
            {
                return;
            }

            Human localHuman = Human.Localplayer;
            Transform cameraTransform = camera.transform;
            Transform localTransform = localHuman.transform;

            EnsureXraySkeletonMaterial();
            xraySkeletonMaterial.SetPass(0);

            GL.PushMatrix();
            GL.LoadPixelMatrix();
            GL.Begin(GL.LINES);
            for (int i = 0; i < Human.all.Count; i++)
            {
                Human targetHuman = Human.all[i];
                if (targetHuman == null || targetHuman.IsLocalPlayer || targetHuman.rigidbodies == null || targetHuman.rigidbodies.Length <= 16)
                {
                    continue;
                }

                Vector3 targetPosition = targetHuman.transform.position;
                float distance = Vector3.Distance(localTransform.position, targetPosition);
                if (distance > XrayPlayerMaxDistance || !IsTheFieldOfView(camera, cameraTransform, targetPosition, out _))
                {
                    continue;
                }

                DrawXraySkeleton(camera, targetHuman);
            }
            GL.End();
            GL.PopMatrix();
        }

        private static void DrawXraySkeleton(Camera camera, Human human)
        {
            Vector3 head = camera.WorldToScreenPoint(human.rigidbodies[7].transform.position);
            Vector3 headTop = camera.WorldToScreenPoint(human.rigidbodies[7].transform.position + human.rigidbodies[7].transform.up / 4f);
            DrawScreenLine(headTop, head);

            for (int i = 0; i < XraySkeletonPairs.Length; i += 2)
            {
                Rigidbody from = human.rigidbodies[XraySkeletonPairs[i]];
                Rigidbody to = human.rigidbodies[XraySkeletonPairs[i + 1]];
                if (from == null || to == null)
                {
                    continue;
                }

                DrawScreenLine(camera.WorldToScreenPoint(from.transform.position), camera.WorldToScreenPoint(to.transform.position));
            }
        }

        private static void DrawScreenLine(Vector3 from, Vector3 to)
        {
            if (from.z <= 0f || to.z <= 0f)
            {
                return;
            }

            GL.Vertex3(from.x, from.y, 0f);
            GL.Vertex3(to.x, to.y, 0f);
        }

        private sealed class XraySkeletonRenderer : MonoBehaviour
        {
            private void OnPostRender()
            {
                DrawXraySkeletons(GetComponent<Camera>());
            }
        }

        private static void DisableVisualColliders(GameObject visual)
        {
            if (visual == null)
            {
                return;
            }

            Collider collider = visual.GetComponent<Collider>();
            if (collider != null)
            {
                // Destroy 在当前帧结束时才真正移除组件，先禁用才能保证房主物理不会碰到显示物体。
                collider.enabled = false;
                UnityEngine.Object.Destroy(collider);
            }

            Transform transform = visual.transform;
            for (int i = 0; i < transform.childCount; i++)
            {
                DisableVisualColliders(transform.GetChild(i).gameObject);
            }
        }

        private static void EnsureVisualResources()
        {
            if (cubePrimitive != null && cylinderPrimitive != null && spherePrimitive != null && markPrefab != null && fakeMaterial != null && translucentMaterial != null && glMaterial != null)
            {
                return;
            }
            cubePrimitive = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cylinderPrimitive = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            spherePrimitive = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            markPrefab = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            markPrefab.transform.localScale = 0.5f * Vector3.one;
            markPrefab.GetComponent<Renderer>().material.SetColor("_Color", new Color(1f, 0f, 1f, 1f));
            DisableVisualColliders(markPrefab);
            markPrefab.name = "Mark";
            UnityEngine.Object.DontDestroyOnLoad(markPrefab);
            markPrefab.SetActive(value: false);
            GameObject[] array = new GameObject[3] { cubePrimitive, cylinderPrimitive, spherePrimitive };
            foreach (GameObject gameObject in array)
            {
                gameObject.layer = LayerMask.NameToLayer("DefaultNoCam");
                gameObject.transform.localScale = Vector3.one;
                DisableVisualColliders(gameObject);
                UnityEngine.Object.DontDestroyOnLoad(gameObject);
                gameObject.SetActive(value: false);
                Renderer component = gameObject.GetComponent<Renderer>();
                SetRenderMode(component);
            }
            fakeMaterial = new Material(cubePrimitive.GetComponent<Renderer>().material);
            fakeMaterial.SetColor("_Color", new Color(1f, 1f, 0f, 0.33f));
            translucentMaterial = new Material(cubePrimitive.GetComponent<Renderer>().material);
            translucentMaterial.SetColor("_Color", new Color(0f, 0f, 1f, 0.33f));
            glMaterial = new Material(Shader.Find("Particles/Alpha Blended"));
        }

        public void Update()
        {
            if (Game.instance == null)
            {
                return;
            }

            CleanupHumanCache();
            YxModDll.Mod.MapLoadJoinGuard.Update();
            if (MenuSystem.keyboardState == KeyboardState.None && enableHotkeys)
            {
                FolderReplay.TryHandleHotkeys();

                if (Input.GetKeyDown(KeyCode.H) && Human.Localplayer.hasGrabbed)
                {
                    foreach (GameObject grabbedObject in Utils.grabManager.Invoke(Human.Localplayer).grabbedObjects)
                    {
                        grabbedObject.SetActive(value: false);
                    }
                    Chat.TiShi(NetGame.instance.local, "已隐藏抓取物体");
                }
                if (Input.GetKeyDown(KeyCode.N) && Input.GetKey(KeyCode.LeftControl))
                {
                    autoClimb = !autoClimb;
                    if (autoClimb)
                    {
                        climbState = 0;
                        Vector3 vector = (Human.Localplayer.ragdoll.partLeftHand.transform.position - Human.Localplayer.ragdoll.partRightHand.transform.position).ZeroY();
                        float num = Mathf.Atan2(vector.x, vector.z) * 57.29578f;
                        Human.Localplayer.controls.cameraYawAngle = (((Human.Localplayer.controls.cameraYawAngle - num) % 360f < 180f) ? (num + 90f) : (num - 90f));
                    }
                }
                //if (Input.GetKeyDown(KeyCode.R) && !Input.GetKey(KeyCode.LeftControl))
                if (HotKey.Is(HotKey.QuanJiZiShi) && !Input.GetKey(KeyCode.LeftControl))
                {
                    modifyHand = !modifyHand;
                    if (modifyHand)
                    {
                        Chat.TiShi(NetGame.instance.local, "已开启手部修改,按R键关闭");
                        curHand = "0.4";
                        curExtendedHand = "1.0";
                    }
                    else
                    {
                        //Chat.TiShi(NetGame.instance.local, "已关闭手部修改,按R键开启");
                        curHand = "0";
                        curExtendedHand = "1.0";
                    }
                }

                if (HotKey.Is(HotKey.AutoReach))
                {
                    autoReach = !autoReach; 
                    Chat.TiShi(NetGame.instance.local, $"按{HotKey.GetKeyName(HotKey.AutoReach)}键{(autoReach ? "开启" : "关闭")}自动伸手");
                }
                if (FreeRoamCam.allowFreeRoam && !cameraAdjusted)
                {
                    MainCamera.farClipPlane = UI_SheZhi.freeRoamCamDistance;
                    //UI_Main.ShowUI = false;
                    cameraAdjusted = true;
                    //UnityEngine.Debug.Log("[YxMod] FreeRoamCam 视距调整为 " + MainCamera.farClipPlane);
                }
                if (!FreeRoamCam.allowFreeRoam)
                {
                    cameraAdjusted = false;
                }
            }
            //if (gameLevel != Game.instance.currentLevelNumber)
            //{
            //    //RenderCheckpoints();
            //    //RenderLoadingZones();
            //    //RenderDeathZones();
            //    RenderZoneVisuals();
            //    RenderAirWalls();
            //    RenderFakeObjects();
            //    foreach (GameObject instance in instances)
            //    {
            //        UnityEngine.Object.Destroy(instance);
            //    }
            //    instances.Clear();
            //    lastCp = (from checkpoint in FindObjects<Checkpoint>()
            //              select checkpoint.number).MaxOr(0);
            //    netBodyCount = FindObjects<NetBody>().Count((NetBody netBody) => !exceptScenes.Contains(netBody.gameObject.scene.name));
            //    triggerVolumes = FindObjects<TriggerVolume>().ToArray();
            //    triggerObjects = triggerVolumes.SelectMany(GetTriggerObjects).Distinct().ToArray();
            //    labelVolumes = FindObjects<ColliderLabelTriggerVolume>().ToArray();
            //    labelObjects = FindObjects<ColliderLabel>().ToArray();
            //    grabSensors = (from c in ((IEnumerable<Component>)FindObjects<GrabSensor>()).Concat((IEnumerable<Component>)FindObjects<HumanAPI.Button>()).Concat(FindObjects<Lever>())
            //                   select c.gameObject).ToArray();
            //    otherSensors = FindObjects<OtherCollisionSensor>().ToArray();
            //    if (newbieMode)
            //    {
            //        CollectionExtensions.Do<LODGroup>(FindObjects<LODGroup>(), (Action<LODGroup>)UnityEngine.Object.Destroy);
            //    }
            //    gameLevel = Game.instance.currentLevelNumber;
            //}
            if (lastHumanCount != Human.all.Count)
            {
                IgnoreCollisionUpdate();
                lastHumanCount = Human.all.Count;
            }
            //if (NetGame.isServer || NetGame.isClient)
            //{
            //    previousLobbyID = ((NetTransportSteam)NetGame.instance.transport).lobbyID;
            //    PlayerPrefs.SetInt("previousLobbyID", (int)(ulong)previousLobbyID);
            //}
            //if (FreeRoamCam.allowFreeRoam && controlCheat)
            //{
            //    ControlObject();
            //}
            //if ((object)freeRoamCam == null)
            //{
            //    freeRoamCam = UnityEngine.Object.FindObjectOfType<FreeRoamCam>();
            //}
            //if ((object)nodeGraphViewer == null)
            //{
            //    nodeGraphViewer = ((Component)this).gameObject.AddComponent<NodeGraphViewer>();
            //}
            //foreach (Human item3 in Human.all)
            //{
            //    if (!item3.player.host.players.Contains(item3.player) && !item3.IsLocalPlayer && removeBugHuman)
            //    {
            //        Shell.Print("Removed Bug Human " + item3.player?.host.name);
            //        Human.all.Remove(item3);
            //        UnityEngine.Object.Destroy(item3.player);
            //    }
            //}
        }

        public void FixedUpdate()
        {
            if (Game.instance == null || Human.Localplayer == null)
            {
                return;
            }

            ShadowFollowManager.UpdateAll();

            Vector3 position = Human.Localplayer.transform.position;
            reach = (position - oldPos).y < 0f;
            if (autoReach && reach)
            {
                Human.Localplayer.controls.leftExtend = 1f;
                Human.Localplayer.controls.rightExtend = 1f;
            }
            lastSpeed = speed;
            if (NetGame.isClient)
            {
                if (position != oldPos)
                {
                    speed = (position - oldPos).ZeroY() / Time.fixedDeltaTime;
                    vspeed = (position - oldPos).y / Time.fixedDeltaTime;
                }
            }
            else
            {
                speed = Human.Localplayer.velocity.ZeroY();
                vspeed = Human.Localplayer.velocity.y;
            }
            oldPos = position;
        }

        public void OnGUI()
        {
            if (YxMod.IsHideAndSeek)
            {
                return;
            }
            if (xrayPlayers)
            {
                XrayPlayers();
            }
        }

        private int CalcSize(float distance)
        {
            return (int)Mathf.Clamp(20f - (distance - 5f) / 5f, 14f, 20f);
        }

        public void XrayPlayers()
        {
            Human localHuman = Human.Localplayer;
            if (localHuman == null)
            {
                return;
            }

            Camera camera = MainCamera;
            if (camera == null)
            {
                return;
            }

            EnsureXraySkeletonRenderer(camera);

            Transform cameraTransform = camera.transform;
            Transform localTransform = localHuman.transform;
            float screenHeight = Screen.height;
            GUIStyle style = GetXrayLabelStyle();

            for (int i = 0; i < Human.all.Count; i++)
            {
                Human targetHuman = Human.all[i];
                if (targetHuman == null || targetHuman.player == null)
                {
                    continue;
                }

                if (!targetHuman.IsLocalPlayer || FreeRoamCam.allowFreeRoam)
                {
                    Vector3 targetPosition = targetHuman.transform.position;
                    if (IsTheFieldOfView(camera, cameraTransform, targetPosition, out Vector3 screenPos))
                    {
                        float distance = Vector3.Distance(localTransform.position, targetPosition);
                        if (distance > XrayPlayerMaxDistance)
                        {
                            continue;
                        }
                        GUI.Label(new Rect(screenPos.x - 50f, screenHeight - screenPos.y, 200f, 35f), $"<color=#{(targetHuman.IsLocalPlayer ? "00FF00" : "FF0000")}>{targetHuman.player.host.name} {distance:0.0}m</color>", style);
                    }
                }
            }
            if (showLoadingZone && loadingZoneVisuals != null)
            {
                foreach (GameObject loadingZoneVisual in loadingZoneVisuals)
                {
                    if (loadingZoneVisual == null)
                    {
                        continue;
                    }

                    Vector3 position = loadingZoneVisual.transform.position;
                    if (IsTheFieldOfView(camera, cameraTransform, position, out Vector3 screenPos))
                    {
                        float distance = Vector3.Distance(localTransform.position, position);
                        GUI.Label(new Rect(screenPos.x - 50f, screenHeight - screenPos.y, 200f, 35f), $"<color=#00FF00>Pass {distance:0.0}m</color>", style);
                    }
                }
            }
            if (showCheckpoint && checkpointVisuals != null)
            {
                foreach (GameObject checkpointVisual in checkpointVisuals)
                {
                    if (checkpointVisual == null)
                    {
                        continue;
                    }

                    Vector3 position = checkpointVisual.transform.position;
                    Checkpoint component = checkpointVisual.transform.parent.GetComponent<Checkpoint>();
                    int checkpointNumber = component?.number ?? checkpointVisual.transform.parent.GetComponent<SignalTriggerCheckpoint>().checkpointNum;
                    int subObjective = component?.subObjective ?? 0;
                    if (IsTheFieldOfView(camera, cameraTransform, position, out Vector3 screenPos))
                    {
                        float distance = Vector3.Distance(localTransform.position, position);
                        GUI.Label(new Rect(screenPos.x - 50f, screenHeight - screenPos.y, 200f, 35f), $"<color=#FF8000>CP{checkpointNumber}{(subObjective > 0 ? subObjective.ToString() : string.Empty)} {distance:0.0}m</color>", style);
                    }
                }
            }
            for (int i = 0; i < marks.Count; i++)
            {
                GameObject mark = marks[i];
                if (mark == null)
                {
                    continue;
                }

                Vector3 position = mark.transform.position;
                if (IsTheFieldOfView(camera, cameraTransform, position, out Vector3 screenPos))
                {
                    float distance = Vector3.Distance(localTransform.position, position);
                    GUI.Label(new Rect(screenPos.x - 50f, screenHeight - screenPos.y, 200f, 35f), $"<color=#FF00FF>#{i + 1} {distance:0.0}m</color>", style);
                }
            }
        }


        public static bool IsTheFieldOfView(Vector3 pos)
        {
            Transform transform = MainCamera.transform;
            Vector2 vector = MainCamera.WorldToViewportPoint(pos);
            Vector3 normalized = (pos - transform.position).normalized;
            return Vector3.Dot(transform.forward, normalized) > 0f && vector.x > 0f && vector.x < 1f && vector.y > 0f && vector.y < 1f;
        }

        public static Vector3 GetBoundsCenter(Collider collider)
        {
            if (1 == 0)
            {
            }
            Vector3 result = ((collider is BoxCollider boxCollider) ? boxCollider.center : ((collider is SphereCollider sphereCollider) ? sphereCollider.center : ((!(collider is CapsuleCollider capsuleCollider)) ? collider.bounds.center : capsuleCollider.center)));
            if (1 == 0)
            {
            }
            return result;
        }

        public static bool IsInvisible(Collider collider, bool advanced)
        {
            if (collider.gameObject.layer == 31)
            {
                return true;
            }
            MeshRenderer component = collider.GetComponent<MeshRenderer>();
            string value = component?.material?.shader?.name;
            if (component == null || !component.enabled || InvisibleShaderNames.Contains(value))
            {
                return true;
            }
            MeshFilter component2 = collider.GetComponent<MeshFilter>();
            if (component2?.mesh == null)
            {
                return true;
            }
            string text = (advanced ? component2.mesh.name.TrimInstance() : null);
            if ((collider is BoxCollider boxCollider && ((advanced && text != "Cube") || boxCollider.size != Vector3.one || boxCollider.center != Vector3.zero)) || (collider is SphereCollider sphereCollider && ((advanced && text != "Sphere") || sphereCollider.radius != 0.5f || sphereCollider.center != Vector3.zero)))
            {
                return true;
            }
            if (collider is MeshCollider { sharedMesh: var sharedMesh } && sharedMesh != null)
            {
                if (advanced)
                {
                    string text2 = sharedMesh.name.TrimInstance();
                    if ((!text.Contains("Combined Mesh (root: scene)") && text2 != text) || InvisibleMeshNames.Contains(text2))
                    {
                        return true;
                    }
                }
                else if (InvisibleMeshNames.Any(sharedMesh.name.Contains))
                {
                    return true;
                }
            }
            return false;
        }

        public static bool IsOpenMesh(Mesh mesh)
        {
            Dictionary<Side, int> dictionary = new Dictionary<Side, int>();
            int[] triangles = mesh.triangles;
            Vector3[] vertices = mesh.vertices;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                dictionary.AddOrCreate(new Side(vertices[triangles[i]], vertices[triangles[i + 1]]));
                dictionary.AddOrCreate(new Side(vertices[triangles[i]], vertices[triangles[i + 2]]));
                dictionary.AddOrCreate(new Side(vertices[triangles[i + 1]], vertices[triangles[i + 2]]));
            }
            return dictionary.Values.Any((int x) => x % 2 != 0);
        }

        public static IEnumerable<T> FindObjects<T>() where T : Component
        {
            return from x in Resources.FindObjectsOfTypeAll<T>()
                   where x.gameObject.scene.name != null
                   select x;
        }

        public static GameObject[] GetTriggerObjects(TriggerVolume volume)
        {
            GameObject[] array = volume.additionalColliders ?? Array.Empty<GameObject>();
            IEnumerable<GameObject> source;
            if (!(volume.colliderToCheckFor != null))
            {
                IEnumerable<GameObject> enumerable = array;
                source = enumerable;
            }
            else
            {
                source = CollectionExtensions.AddItem<GameObject>((IEnumerable<GameObject>)array, volume.colliderToCheckFor.gameObject);
            }
            return source.ToArray();
        }

        public void DebugMesh(MeshFilter filter)
        {
            Mesh mesh = filter.mesh;
            mesh.MarkDynamic();
            Color[] array = new Color[mesh.vertexCount];
            Type nestedType = typeof(Mesh).GetNestedType("InternalShaderChannel");
            Vector3[] array2 = (Vector3[])Utils.GetAllocArrayFromChannelImpl.Invoke(mesh, new object[3] { 1, 0, 3 });
            for (int i = 0; i < array2.Length; i++)
            {
                Color[] array3 = array;
                int num = i;
                float num2 = Vector3.Angle(array2[i], Vector3.up);
                if (1 == 0)
                {
                }
                Color color = ((num2 < 45f) ? Color.blue : ((!(num2 < 60f)) ? Color.green : Color.red));
                if (1 == 0)
                {
                }
                array3[num] = color;
            }
            mesh.colors = array;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(markNoLogerReadable: false);
        }

        public static void ComponentInfo(Component component)
        {
            HashSet<string> hashSet = new HashSet<string> { "transform", "gameObject", "tag", "name", "hideFlags", "useGUILayout", "enabled", "isActiveAndEnabled" };
            FieldInfo[] fields = component.GetType().GetFields();
            PropertyInfo[] properties = component.GetType().GetProperties();
            curText = $"--- {fields.Length + properties.Length - 5} ---\n";
            for (int i = 0; i < fields.Length + properties.Length - 5; i++)
            {
                if (i >= fields.Length && properties[i - fields.Length].GetIndexParameters().Length != 0)
                {
                    continue;
                }
                string text = ((i < fields.Length) ? fields[i].Name : properties[i - fields.Length].Name);
                Type type = ((i < fields.Length) ? fields[i].FieldType : properties[i - fields.Length].PropertyType);
                object obj = ((i < fields.Length) ? fields[i].GetValue(component) : properties[i - fields.Length].GetValue(component, null));
                if (hashSet.Contains(text))
                {
                    continue;
                }
                if (typeColors.TryGetValue(type, out var value))
                {
                    curText += $"<color=#{value}>{type.Name} {text}: {obj}</color>\n";
                }
                else if (obj is NodeInput nodeInput)
                {
                    curText = curText + "<color=#FF0000>NodeInput " + nodeInput.name + ": " + GetNodeInputName(nodeInput) + "</color>\n";
                }
                else if (obj is NodeOutput nodeOutput)
                {
                    NodeGraph componentInParent = nodeOutput.node.GetComponentInParent<NodeGraph>();
                    if ((object)componentInParent != null)
                    {
                        curText = curText + "<color=#00FF00>NodeOutput " + nodeOutput.name + ": " + GetNodeOutputs(componentInParent, nodeOutput) + "</color>\n";
                    }
                }
                else if (obj is IEnumerable<NodeInput> source)
                {
                    curText = curText + "<color=#FF8000>NodeInput[] " + text + ": {" + string.Join(", ", source.Select(GetNodeInputName)) + "}</color>\n";
                }
                else if (obj is IEnumerable<NodeOutput> source2)
                {
                    NodeGraph nodeGraph = selected.GetComponentInParent<NodeGraph>();
                    if ((object)nodeGraph != null)
                    {
                        curText = curText + "<color=#FF8000>NodeOutput[] " + text + ": {" + string.Join(", ", source2.Select((NodeOutput x) => "(" + GetNodeOutputs(nodeGraph, x) + ")")) + "}</color>\n";
                    }
                }
                else if (obj is IEnumerable<object> values)
                {
                    Type[] genericArguments = type.GetGenericArguments();
                    curText = curText + "<color=#FF8000>" + (type.IsArray ? type.GetElementType().Name : genericArguments[0]?.Name) + "[] " + text + ": {" + string.Join(", ", values) + "}</color>\n";
                }
                else
                {
                    curText += string.Format("{0} {1}: {2}\n", type.Name, text, obj ?? "null");
                }
            }
            if (component is Human human)
            {
                curText = curText + Array.IndexOf(human.rigidbodies, human.GetComponent<Rigidbody>()) + "\n";
            }
            else if (component is NodeGraph nodeGraph2)
            {
                NodeGraph nodeGraph3 = nodeGraph2.transform.parent?.GetComponentInParent<NodeGraph>();
                if ((object)nodeGraph3 != null)
                {
                    curText += "<color=#00C0FF>Inputs:\n";
                    foreach (NodeGraphInput input in nodeGraph2.inputs)
                    {
                        curText = curText + input.name + ": " + GetNodeInputName(input.input) + " -> " + GetNodeOutputs(nodeGraph2, input.inputSocket) + "\n";
                    }
                    curText += "Outputs:\n";
                    foreach (NodeGraphOutput output in nodeGraph2.outputs)
                    {
                        curText = curText + output.name + ": " + GetNodeInputName(output.outputSocket) + " -> " + GetNodeOutputs(nodeGraph3, output.output) + "\n";
                    }
                    curText += "</color>";
                }
            }
            else if (component is SignalUnityEvent { triggerEvent: not null } signalUnityEvent)
            {
                curText = curText + "<color=#00C0FF>" + ShowUnityEvent(signalUnityEvent.triggerEvent) + "</color>";
            }
            else if (component is UnityEngine.UI.Button { onClick: not null } button)
            {
                curText = curText + "<color=#00C0FF>" + ShowUnityEvent(button.onClick) + "</color>";
            }
            Shell.Print(curText);
        }

        public static void SetFreeRoamCam()
        {
            if (!FreeRoamCam.allowFreeRoam)
            {
                Camera gameCam = NetGame.instance.local.players[0].cameraController.gameCam;
                freeRoamCam.transform.rotation = gameCam.transform.rotation;
                FreeRoamCam.allowFreeRoam = true;
                Utils.cam.Invoke(freeRoamCam) = MenuCameraEffects.instance.OverrideCamera(freeRoamCam.transform, applyEffects: true);
            }
        }


        public void IgnoreCollisionUpdate()
        {
            for (int i = 0; i < Human.all.Count; i++)
            {
                for (int j = i + 1; j < Human.all.Count; j++)
                {
                    if (ignoreCollision)
                    {
                        IgnoreCollision.Ignore(Human.all[i].transform, Human.all[j].transform);
                    }
                    else
                    {
                        IgnoreCollision.Unignore(Human.all[i].transform, Human.all[j].transform);
                    }
                }
            }
        }

        public void RefreshObjects()
        {
            if (string.IsNullOrEmpty(curSearch))
            {
                objectsList.Clear();
                objectsList.AddRange(from x in parent.transform.Children()
                                     select x.gameObject);
            }
            else
            {
                objectsList = GetAllChildren(Game.currentLevel.gameObject, search: true);
            }
        }

        public void RenderCheckpoints()
        {
            CollectionExtensions.Do<GameObject>((IEnumerable<GameObject>)checkpointVisuals, (Action<GameObject>)UnityEngine.Object.Destroy);
            checkpointVisuals.Clear();
            if (!showCheckpoint)
            {
                return;
            }
            foreach (Component item in ((IEnumerable<Component>)FindObjects<Checkpoint>()).Concat((IEnumerable<Component>)FindObjects<SignalTriggerCheckpoint>()))
            {
                if (!(item is Checkpoint { number: 0 }))
                {
                    checkpointVisuals.AddRange(from collider in item.GetComponents<Collider>()
                                               select GenerateHitboxVisual(collider, new Color(1f, 0.66f, 0f, 0.33f)));
                }
            }
        }

        public void RenderLoadingZones()
        {
            CollectionExtensions.Do<GameObject>((IEnumerable<GameObject>)loadingZoneVisuals, (Action<GameObject>)UnityEngine.Object.Destroy);
            loadingZoneVisuals.Clear();
            if (!showLoadingZone)
            {
                return;
            }
            foreach (LevelPassTrigger item in FindObjects<LevelPassTrigger>())
            {
                loadingZoneVisuals.AddRange(from collider in item.GetComponents<Collider>()
                                            select GenerateHitboxVisual(collider, new Color(0f, 1f, 0f, 0.33f)));
            }
        }

        public void RenderDeathZones()
        {
            CollectionExtensions.Do<GameObject>((IEnumerable<GameObject>)deathZoneVisuals, (Action<GameObject>)UnityEngine.Object.Destroy);
            deathZoneVisuals.Clear();
            if (!showDeathZone)
            {
                return;
            }
            foreach (FallTrigger item in FindObjects<FallTrigger>())
            {
                deathZoneVisuals.AddRange(from collider in item.GetComponents<Collider>()
                                          select GenerateHitboxVisual(collider, new Color(1f, 0f, 0f, 0.33f)));
            }
        }

        //public void RenderAirWalls()
        //{
        //	CollectionExtensions.Do<GameObject>((IEnumerable<GameObject>)airWallVisuals, (Action<GameObject>)UnityEngine.Object.Destroy);
        //	airWallVisuals.Clear();
        //	if (showAirWall)
        //	{
        //		((MonoBehaviour)this).StartCoroutine(RenderAirWallsCoroutine());
        //	}
        //}
        private Coroutine autoRefreshCoroutine;

        public void RenderAirWalls()
        {
            // 清除旧的可视化物体
            CollectionExtensions.Do<GameObject>((IEnumerable<GameObject>)airWallVisuals, (Action<GameObject>)UnityEngine.Object.Destroy);
            airWallVisuals.Clear();

            // 如果开启了空气墙显示
            if (showAirWall)
            {
                // 防止重复开启协程
                if (autoRefreshCoroutine != null)
                {
                    ((MonoBehaviour)this).StopCoroutine(autoRefreshCoroutine);
                }

                // 启动自动刷新
                autoRefreshCoroutine = ((MonoBehaviour)this).StartCoroutine(AutoRefreshAirWalls());
            }
            else
            {
                // 如果关闭了空气墙显示，也关闭刷新协程
                if (autoRefreshCoroutine != null)
                {
                    ((MonoBehaviour)this).StopCoroutine(autoRefreshCoroutine);
                    autoRefreshCoroutine = null;
                }
            }
        }
        private IEnumerator AutoRefreshAirWalls()
        {
            while (true)
            {
                // 清除旧的可视化物体
                CollectionExtensions.Do<GameObject>((IEnumerable<GameObject>)airWallVisuals, (Action<GameObject>)UnityEngine.Object.Destroy);
                airWallVisuals.Clear();
                yield return RenderAirWallsCoroutine();
                if (airWallRefreshWait == null)
                {
                    airWallRefreshWait = new WaitForSeconds(AirWallRefreshInterval);
                }
                yield return airWallRefreshWait;
            }
        }


        public void RenderZoneVisuals()
        {
            // Checkpoints
            CollectionExtensions.Do<GameObject>(checkpointVisuals, UnityEngine.Object.Destroy);
            checkpointVisuals.Clear();
            if (showZoneVisuals)
            {
                foreach (Component item in ((IEnumerable<Component>)FindObjects<Checkpoint>()).Concat((IEnumerable<Component>)FindObjects<SignalTriggerCheckpoint>()))
                {
                    if (!(item is Checkpoint { number: 0 }))
                    {
                        checkpointVisuals.AddRange(from collider in item.GetComponents<Collider>()
                                                   select GenerateHitboxVisual(collider, new Color(1f, 0.66f, 0f, 0.33f)));
                    }
                }
            }

            // LoadingZones
            CollectionExtensions.Do<GameObject>(loadingZoneVisuals, UnityEngine.Object.Destroy);
            loadingZoneVisuals.Clear();
            if (showZoneVisuals)
            {
                foreach (LevelPassTrigger item in FindObjects<LevelPassTrigger>())
                {
                    loadingZoneVisuals.AddRange(from collider in item.GetComponents<Collider>()
                                                select GenerateHitboxVisual(collider, new Color(0f, 1f, 0f, 0.33f)));
                }
            }

            // DeathZones
            CollectionExtensions.Do<GameObject>(deathZoneVisuals, UnityEngine.Object.Destroy);
            deathZoneVisuals.Clear();
            if (showZoneVisuals)
            {
                foreach (FallTrigger item in FindObjects<FallTrigger>())
                {
                    deathZoneVisuals.AddRange(from collider in item.GetComponents<Collider>()
                                              select GenerateHitboxVisual(collider, new Color(1f, 0f, 0f, 0.33f)));
                }
            }
        }

        public IEnumerator RenderAirWallsCoroutine()
        {
            EnsureVisualResources();
            int counter = 0;
            Vector3 center = Human.all.Count > 0 ? Human.all[0].transform.position : Vector3.zero;
            foreach (Collider collider in FindObjects<Collider>())
            {
                if ((collider.transform.position - center).sqrMagnitude > 100f * 100f)
                    continue;
                //MonoBehaviour.print(collider.name);
                collider.GetComponent<Renderer>();
                _ = collider.GetComponent<MeshCollider>()?.sharedMesh;
                _ = collider.GetComponents<Collider>().Length;
                if (IsInvisible(collider, advanced: false) && !exceptScenes.Contains(collider.gameObject.scene.name) && AirWallExcludedComponents.All((Type c) => collider.GetComponent(c) == null))
                {
                    GameObject obj = GenerateHitboxVisual(color: AirWallWindComponents.Any((Type x) => collider.GetComponent(x) != null) ? new Color(0f, 1f, 1f, 0.33f) : (collider.isTrigger ? new Color(1f, 0f, 1f, 0.33f) : ((collider.gameObject.activeInHierarchy && collider.enabled) ? new Color(0f, 0f, 1f, 0.33f) : new Color(1f, 1f, 1f, 0.33f))), collider: collider);
                    if (obj != null)
                    {
                        airWallVisuals.Add(obj);
                    }
                }
                counter++;
                if (counter % 1000 == 0)
                {
                    yield return null;
                }
            }
            foreach (EasterGrab easterGrab in FindObjects<EasterGrab>())
            {
                GameObject obj2 = UnityEngine.Object.Instantiate(spherePrimitive, easterGrab.transform);
                obj2.transform.localScale = Vector3.one * easterGrab.dist * 2f;
                DisableVisualColliders(obj2);
                Material[] materials = obj2.GetComponent<Renderer>().materials;
                foreach (Material material in materials)
                {
                    material.SetColor("_Color", new Color(0.5f, 0f, 1f, 0.33f));
                }
                obj2.name = "Visual";
                obj2.SetActive(value: true);
                airWallVisuals.Add(obj2);
                counter++;
                if (counter % 1000 == 0)
                {
                    yield return null;
                }
            }
            List<Transform> waypoints = new List<Transform>();
            foreach (FollowWaypoints followWaypoints in FindObjects<FollowWaypoints>())
            {
                Transform[] waypoints2 = followWaypoints.waypoints;
                foreach (Transform waypoint in waypoints2)
                {
                    if (!waypoints.Contains(waypoint))
                    {
                        waypoints.Add(waypoint);
                    }
                }
            }
            using List<Transform>.Enumerator enumerator4 = waypoints.GetEnumerator();
            while (enumerator4.MoveNext())
            {
                GameObject obj3 = UnityEngine.Object.Instantiate(parent: enumerator4.Current.transform, original: spherePrimitive);
                obj3.transform.localScale = Vector3.one * 0.5f;
                DisableVisualColliders(obj3);
                Material[] materials2 = obj3.GetComponent<Renderer>().materials;
                foreach (Material material2 in materials2)
                {
                    material2.SetColor("_Color", new Color(0.5f, 0f, 1f, 0.33f));
                }
                obj3.name = "Visual";
                obj3.SetActive(value: true);
                airWallVisuals.Add(obj3);
                counter++;
                if (counter % 1000 == 0)
                {
                    yield return null;
                }
            }
        }

        public void RenderFakeObjects()
        {
            EnsureVisualResources();
            foreach (Renderer item in fakeObjects.Keys.ToList())
            {
                if (!item)
                {
                    fakeObjects.Remove(item);
                }
            }
            if (fakeObjects.Count == 0)
            {
                foreach (Renderer item2 in FindObjects<Renderer>())
                {
                    Collider[] components = item2.GetComponents<Collider>();
                    if (components.Length > 1)
                    {
                        continue;
                    }
                    Collider collider = components.ElementAtOrDefault(0);
                    if ((collider == null || !collider.enabled || collider.isTrigger || (0xE7F1FE65u & (1 << collider.gameObject.layer)) == 0L || (collider is MeshCollider meshCollider && meshCollider.sharedMesh == null)) && !exceptScenes.Contains(item2.gameObject.scene.name) && item2.gameObject.name != "Visual")
                    {
                        fakeObjects[item2] = new Material[item2.materials.Length];
                        for (int i = 0; i < item2.materials.Length; i++)
                        {
                            fakeObjects[item2][i] = UnityEngine.Object.Instantiate(item2.materials[i]);
                        }
                    }
                }
            }
            foreach (KeyValuePair<Renderer, Material[]> fakeObject in fakeObjects)
            {
                for (int j = 0; j < fakeObject.Key.materials.Length; j++)
                {
                    Material material = fakeObject.Key.materials[j];
                    if (deleteFakeObjects)
                    {
                        material.CopyPropertiesFromMaterial(fakeMaterial);
                    }
                    else
                    {
                        material.CopyPropertiesFromMaterial(fakeObject.Value[j]);
                    }
                }
            }
        }

        public GameObject GenerateHitboxVisual(Collider collider, Color color)
        {
            EnsureVisualResources();
            GameObject gameObject = null;
            if ((bool)collider)
            {
                if (collider is BoxCollider boxCollider)
                {
                    gameObject = UnityEngine.Object.Instantiate(cubePrimitive, collider.transform);
                    gameObject.transform.localScale = boxCollider.size;
                    gameObject.transform.position = boxCollider.bounds.center;
                }
                else if (collider is CapsuleCollider capsuleCollider)
                {
                    float num = capsuleCollider.height / 2f - capsuleCollider.radius;
                    gameObject = UnityEngine.Object.Instantiate(cylinderPrimitive, collider.transform);
                    gameObject.transform.localScale = new Vector3(capsuleCollider.radius * 2f, num, capsuleCollider.radius * 2f);
                    gameObject.transform.position = capsuleCollider.bounds.center;
                    GameObject gameObject2 = UnityEngine.Object.Instantiate(spherePrimitive, gameObject.transform);
                    gameObject2.transform.localPosition = Vector3.up;
                    gameObject2.transform.localScale = new Vector3(1f, capsuleCollider.radius * 2f / num, 1f);
                    Material[] materials = gameObject2.GetComponent<Renderer>().materials;
                    foreach (Material material in materials)
                    {
                        material.SetColor("_Color", color);
                    }
                    gameObject2.name = "Visual";
                    gameObject2.SetActive(value: true);
                    GameObject gameObject3 = UnityEngine.Object.Instantiate(spherePrimitive, gameObject.transform);
                    gameObject3.transform.localPosition = Vector3.down;
                    gameObject3.transform.localScale = new Vector3(1f, capsuleCollider.radius * 2f / num, 1f);
                    Material[] materials2 = gameObject3.GetComponent<Renderer>().materials;
                    foreach (Material material2 in materials2)
                    {
                        material2.SetColor("_Color", color);
                    }
                    gameObject3.name = "Visual";
                    gameObject3.SetActive(value: true);
                    Transform transform = gameObject.transform;
                    int direction = capsuleCollider.direction;
                    if (1 == 0)
                    {
                    }
                    Vector3 localEulerAngles = direction switch
                    {
                        0 => new Vector3(0f, 0f, 90f),
                        2 => new Vector3(90f, 0f, 0f),
                        _ => Vector3.zero,
                    };
                    if (1 == 0)
                    {
                    }
                    transform.localEulerAngles = localEulerAngles;
                }
                else if (collider is SphereCollider sphereCollider)
                {
                    gameObject = UnityEngine.Object.Instantiate(spherePrimitive, collider.transform);
                    gameObject.transform.localScale = Vector3.one * sphereCollider.radius * 2f;
                    gameObject.transform.position = sphereCollider.bounds.center;
                }
                else if (collider is MeshCollider meshCollider)
                {
                    gameObject = UnityEngine.Object.Instantiate(cubePrimitive, collider.transform);
                    Mesh sharedMesh = meshCollider.sharedMesh;
                    if (sharedMesh == null)
                    {
                        return null;
                    }
                    gameObject.GetComponent<MeshFilter>().mesh = sharedMesh;
                    if (sharedMesh.name.Contains("Plane") || sharedMesh.name.Contains("Quad") || sharedMesh.name.Contains("LargeStoneFloorLargeTiled2"))
                    {
                        GameObject gameObject4 = UnityEngine.Object.Instantiate(gameObject, gameObject.transform);
                        gameObject4.transform.localScale = -gameObject4.transform.localScale;
                        Material[] materials3 = gameObject4.GetComponent<Renderer>().materials;
                        foreach (Material material3 in materials3)
                        {
                            material3.SetColor("_Color", color);
                        }
                        gameObject4.name = "Visual";
                        gameObject4.SetActive(value: true);
                    }
                }
            }
            if (gameObject == null)
            {
                gameObject = UnityEngine.Object.Instantiate(cubePrimitive, collider.transform);
            }
            DisableVisualColliders(gameObject);
            Material[] materials4 = gameObject.GetComponent<Renderer>().materials;
            foreach (Material material4 in materials4)
            {
                material4.SetColor("_Color", color);
            }
            gameObject.name = "Visual";
            gameObject.SetActive(value: true);
            return gameObject;
        }

        public GameObject GenerateHitboxVisual(GameObject gameObject, Color color)
        {
            return GenerateHitboxVisual(gameObject.GetComponent<Collider>(), color);
        }

        public static List<GameObject> GetAllChildren(GameObject gameObject, bool search)
        {
            List<GameObject> list = new List<GameObject>();
            if (search)
            {
                string[] array = curSearch.Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                bool flag = true;
                for (int i = 0; i < array.Length; i++)
                {
                    if (gameObject == Game.currentLevel.gameObject)
                    {
                        flag = false;
                        break;
                    }
                    if (array[i][0] == '@')
                    {
                        bool flag2 = false;
                        Component[] components = gameObject.GetComponents<Component>();
                        for (int j = 0; j < components.Length; j++)
                        {
                            if (components[j] != null && components[j].GetType().ToString().ToLower()
                                .Contains(array[i].Substring(1).ToLower()))
                            {
                                flag2 = true;
                                break;
                            }
                        }
                        if (!flag2)
                        {
                            flag = false;
                            break;
                        }
                    }
                    else if (array[i][0] == '#')
                    {
                        bool flag3 = false;
                        if (uint.TryParse(array[i].Substring(1), out var result) && gameObject.TryGetComponent<NetIdentity>(out var component) && component.sceneId == result)
                        {
                            flag3 = true;
                        }
                        if (!flag3)
                        {
                            flag = false;
                            break;
                        }
                    }
                    else if (!gameObject.name.ToLower().Contains(array[i].ToLower()))
                    {
                        flag = false;
                        break;
                    }
                }
                if (flag)
                {
                    list.Add(gameObject);
                }
            }
            else
            {
                list.Add(gameObject);
            }
            if (gameObject.transform.childCount > 0)
            {
                list.AddRange(gameObject.transform.Children().SelectMany((Transform x) => GetAllChildren(x.gameObject, search)));
            }
            return list;
        }

        public static string GetNodeInputName(NodeInput nodeInput)
        {
            return (nodeInput.connectedNode != null) ? (nodeInput.connectedNode.name + "." + nodeInput.connectedNode.GetType().Name + "." + nodeInput.connectedSocket) : $"{nodeInput.value}";
        }

        public static List<string> GetNodeOutputs(Node node, NodeOutput nodeOutput)
        {
            IEnumerable<NodeInput> source;
            if (node is NodeGraph nodeGraph)
            {
                List<NodeInput> list = new List<NodeInput>();
                foreach (NodeInput item in nodeGraph.inputs.Select((NodeGraphInput input) => input.input))
                {
                    list.Add(item);
                }
                foreach (NodeInput item2 in nodeGraph.outputs.Select((NodeGraphOutput output) => output.outputSocket))
                {
                    list.Add(item2);
                }
                source = new _003C_003Ez__ReadOnlyList<NodeInput>(list);
            }
            else
            {
                source = node.ListNodeSockets().OfType<NodeInput>();
            }
            return (from input in source
                    where input.GetConnectedOutput() == nodeOutput
                    select node.name + "." + node.GetType().Name + "." + input.name).ToList();
        }

        public static string GetNodeOutputs(NodeGraph nodeGraph, NodeOutput nodeOutput)
        {
            return string.Join(", ", nodeGraph.GetComponentsInChildren<Node>().SelectMany((Node x) => GetNodeOutputs(x, nodeOutput)));
        }

        public static string ShowUnityEvent(UnityEventBase unityEventBase)
        {
            string text = "";
            foreach (object item in Traverse.Create((object)unityEventBase).Field("m_PersistentCalls").Field("m_Calls")
                .GetValue() as IList)
            {
                Traverse val = Traverse.Create(item);
                UnityEngine.Object value = val.Property<UnityEngine.Object>("target", (object[])null).Value;
                string value2 = val.Property<string>("methodName", (object[])null).Value;
                text = ((!(value is GameObject gameObject)) ? ((!(value is Component component)) ? (text + "null") : (text + component.name + "." + component.GetType().Name)) : (text + gameObject.name));
                if (string.IsNullOrEmpty(value2))
                {
                    text += ".No Function\n";
                    continue;
                }
                Traverse val2 = val.Property("arguments", (object[])null);
                PersistentListenerMode value3 = val.Property<PersistentListenerMode>("mode", (object[])null).Value;
                if (1 == 0)
                {
                }
                string text2 = value3 switch
                {
                    PersistentListenerMode.Void => "",
                    PersistentListenerMode.Object => val2.Property<UnityEngine.Object>("unityObjectArgument", (object[])null).Value?.name ?? "null",
                    PersistentListenerMode.Int => val2.Property<int>("intArgument", (object[])null).Value.ToString(),
                    PersistentListenerMode.Float => val2.Property<float>("floatArgument", (object[])null).Value.ToString(),
                    PersistentListenerMode.String => val2.Property<string>("stringArgument", (object[])null).Value.ToString(),
                    PersistentListenerMode.Bool => val2.Property<bool>("boolArgument", (object[])null).Value.ToString(),
                    _ => "???",
                };
                if (1 == 0)
                {
                }
                string text3 = text2;
                text = text + "." + value2 + "(" + text3 + ")\n";
            }
            return text;
        }

        public string ShowNodes(GameObject parent)
        {
            curText = "";
            Dictionary<NodeOutput, int> dictionary = new Dictionary<NodeOutput, int>();
            Node[] componentsInChildren = parent.GetComponentsInChildren<Node>();
            Node[] array = componentsInChildren;
            foreach (Node node in array)
            {
                foreach (NodeSocket item in node.ListNodeSockets())
                {
                    if (item is NodeInput nodeInput)
                    {
                        if (nodeInput.connectedNode != null)
                        {
                            NodeOutput connectedOutput = nodeInput.GetConnectedOutput();
                            if (connectedOutput != null && !dictionary.ContainsKey(connectedOutput))
                            {
                                dictionary[connectedOutput] = dictionary.Count;
                            }
                        }
                    }
                    else if (item is NodeOutput key && !dictionary.ContainsKey(key))
                    {
                        dictionary[key] = dictionary.Count;
                    }
                }
            }
            Node[] array2 = componentsInChildren;
            foreach (Node node2 in array2)
            {
                if (!(node2 is NodeGraph nodeGraph))
                {
                    continue;
                }
                foreach (NodeGraphInput input in nodeGraph.inputs)
                {
                    NodeOutput connectedOutput2 = input.input.GetConnectedOutput();
                    if (connectedOutput2 != null && dictionary.ContainsKey(connectedOutput2))
                    {
                        dictionary[input.inputSocket] = dictionary[connectedOutput2];
                    }
                }
                foreach (NodeGraphOutput output in nodeGraph.outputs)
                {
                    NodeOutput connectedOutput3 = output.outputSocket.GetConnectedOutput();
                    if (connectedOutput3 != null && dictionary.ContainsKey(output.output))
                    {
                        dictionary[connectedOutput3] = dictionary[output.output];
                    }
                }
            }
            Type[] excludes = new Type[3]
            {
                typeof(NodeSocket),
                typeof(List<NodeGraphInput>),
                typeof(List<NodeGraphOutput>)
            };
            Node[] array3 = componentsInChildren;
            foreach (Node node3 in array3)
            {
                List<int> list = new List<int>();
                List<int> list2 = new List<int>();
                foreach (NodeSocket item2 in node3.ListNodeSockets())
                {
                    if (item2 is NodeInput nodeInput2)
                    {
                        NodeOutput connectedOutput4 = nodeInput2.GetConnectedOutput();
                        if (connectedOutput4 != null && dictionary.ContainsKey(connectedOutput4))
                        {
                            list.Add(dictionary[connectedOutput4]);
                        }
                    }
                    else if (item2 is NodeOutput key2)
                    {
                        list2.Add(dictionary[key2]);
                    }
                }
                FieldInfo[] source = (from field in node3.GetType().GetFields(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public)
                                      where excludes.All((Type type) => !type.IsAssignableFrom(field.FieldType))
                                      select field).ToArray();
                curText = curText + ((node3 is NodeGraph) ? "*" : "") + "[" + string.Join("][", list) + "]" + node3.name + "." + node3.GetType().Name + "(" + string.Join(", ", source.Select((FieldInfo field) => field.GetValue(node3))) + ")[" + string.Join("][", list2) + "]\n";
            }
            return curText;
        }

        public void ControlObject()
        {
            Ray ray = Utils.cam.Invoke(freeRoamCam).ScreenPointToRay(Input.mousePosition);
            if (Physics.Raycast(ray, out var hitInfo, 5f) && hitInfo.collider != null && Input.GetMouseButtonDown(0))
            {
                controlObject = hitInfo.collider.gameObject;
                controlDistance = Vector3.Distance(controlObject.transform.position, ray.origin);
                controlStart = controlObject.transform.position;
            }
            if (controlObject != null)
            {
                if (Input.GetMouseButtonDown(1))
                {
                    controlObject.transform.position = controlStart;
                    controlObject = null;
                    controlDistance = 0f;
                    controlStart = Vector3.zero;
                }
                if (Input.GetMouseButton(2))
                {
                    float axisRaw = Input.GetAxisRaw("Mouse Look Vertical");
                    if (axisRaw > 0f)
                    {
                        controlDistance += controlDistance * 2f * Time.deltaTime;
                    }
                    else if (axisRaw < 0f)
                    {
                        controlDistance -= controlDistance * 2f * Time.deltaTime;
                    }
                }
                controlObject.transform.position = ray.origin + ray.direction * controlDistance;
            }
            if (Input.GetMouseButtonUp(0))
            {
                if (controlObject.TryGetComponent<Rigidbody>(out var component))
                {
                    component.velocity = Vector3.zero;
                }
                controlObject = null;
                controlDistance = 0f;
                controlStart = Vector3.zero;
            }
        }

        public void Minimap()
        {
            if (!(Game.currentLevel != null))
            {
                return;
            }
            if (mapCamera == null)
            {
                GameObject gameObject = new GameObject("Minimap");
                gameObject.transform.parent = ((Component)this).transform;
                mapCamera = gameObject.AddComponent<Camera>();
                mapCamera.tag = "Untagged";
            }
            if (mapTexture == null)
            {
                mapTexture = new RenderTexture(256, 256, 16, RenderTextureFormat.ARGB32);
                if (!mapTexture.IsCreated())
                {
                    mapTexture.Create();
                }
            }
            if (mapCamera != null)
            {
                mapCamera.transform.position = Human.Localplayer.transform.position + Vector3.up * mapHeight;
                mapCamera.transform.rotation = Quaternion.Euler(90f, Human.Localplayer.controls.cameraYawAngle, Human.Localplayer.transform.rotation.z);
                if (Input.GetAxis("Mouse ScrollWheel") != 0f)
                {
                    mapHeight += Input.GetAxis("Mouse ScrollWheel") * 3f;
                }
                mapCamera.targetTexture = mapTexture;
                GUI.Box(new Rect(Screen.width - 400, 0f, 200f, 200f), mapTexture);
            }
        }

        public void FollowServer()
        {
            if (!NetGame.isClient)
            {
                return;
            }
            if (mapCamera == null)
            {
                GameObject gameObject = new GameObject("Minimap");
                gameObject.transform.parent = ((Component)this).transform;
                mapCamera = gameObject.AddComponent<Camera>();
                mapCamera.tag = "Untagged";
            }
            if (mapTexture == null)
            {
                mapTexture = new RenderTexture(256, 256, 16, RenderTextureFormat.ARGB32);
                if (!mapTexture.IsCreated())
                {
                    mapTexture.Create();
                }
            }
            if (mapCamera != null)
            {
                Transform transform = NetGame.instance.server.players[0].human.ragdoll.partHead.transform;
                mapCamera.transform.position = transform.position - 4f * transform.forward;
                mapCamera.transform.rotation = transform.rotation;
                mapCamera.targetTexture = mapTexture;
                GUI.Box(new Rect(Screen.width - 400, 0f, 200f, 200f), mapTexture);
            }
        }



        public IEnumerator LoadCheckpointClient()
        {
            for (int i = 0; i < 23; i++)
            {
                NetGame.instance.SendRequestRespawn();
                yield return new WaitForSeconds(1f);
            }
            NetGame.instance.SendRequestRespawn();
            loadCheckpointState = 1;
            yield return null;
            loadCheckpointState = 2;
            yield return null;
            loadCheckpointState = 0;
        }

        public IEnumerator TestBhop()
        {
            jumpDir = 1;
            for (yawOverride = -90f; yawOverride < 0f; yawOverride += 0.5f)
            {
                yield return new WaitForFixedUpdate();
            }
            for (int i = 0; i < 5; i++)
            {
                jumpDir = 1;
                for (yawOverride = 0f; yawOverride < 45f; yawOverride += 0.5f)
                {
                    yield return new WaitForFixedUpdate();
                }
                jumpDir = -1;
                for (yawOverride = 0f; yawOverride > -45f; yawOverride -= 0.5f)
                {
                    yield return new WaitForFixedUpdate();
                }
            }
            yawOverride = null;
            jumpDir = 0;
        }

        public static NetHost GetClientNoNotice(string txt)
        {
            if (string.IsNullOrEmpty(txt))
            {
                return null;
            }
            string[] array = txt.Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (array.Length != 1)
            {
                return null;
            }
            if (int.TryParse(array[0], out var result))
            {
                if (result == 1)
                {
                    return NetGame.instance.server;
                }
                if (result - 2 < NetGame.instance.readyclients.Count && result > 1)
                {
                    return NetGame.instance.readyclients[result - 2];
                }
            }
            return null;
        }


        public static void SetRenderMode(Renderer component)
        {
            Material[] materials = component.materials;
            foreach (Material material in materials)
            {
                material.SetFloat("_Mode", 3f);
                material.SetInt("_SrcBlend", 1);
                material.SetInt("_DstBlend", 10);
                material.SetInt("_ZWrite", 0);
                material.DisableKeyword("_ALPHATEST_ON");
                material.DisableKeyword("_ALPHABLEND_ON");
                material.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                material.renderQueue = 3000;
            }
            component.shadowCastingMode = ShadowCastingMode.Off;
            component.receiveShadows = false;
        }

        public static void SetRenderModeMaterial(Material material)
        {
            material.SetFloat("_Mode", 3f);
            material.SetInt("_SrcBlend", 1);
            material.SetInt("_DstBlend", 10);
            material.SetInt("_ZWrite", 0);
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHABLEND_ON");
            material.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            material.renderQueue = 3000;
        }

        public static void SendChatMessage_(string name, string msg)
        {
            NetChat.OnReceive(NetGame.instance.local.hostId, "<size=20><color=#FF00FF>" + name + "</color></size>", msg);
            NetStream netStream = NetGame.BeginMessage(NetMsgId.Chat);
            try
            {
                netStream.WriteNetId(NetGame.instance.local.hostId);
                netStream.Write("<size=20><color=#FF00FF>" + name + "</color></size>");
                netStream.Write(msg);
                if (!NetGame.isServer)
                {
                    return;
                }
                foreach (NetHost readyclient in NetGame.instance.readyclients)
                {
                    NetGame.instance.SendReliable(readyclient, netStream);
                }
            }
            finally
            {
                if (netStream != null)
                {
                    netStream = netStream.Release();
                }
            }
        }

        public static void SendChatMessage_(NetHost netHost, string name, string msg)
        {
            if (netHost == NetGame.instance.local)
            {
                NetChat.Print("<size=20><color=#FF00FF>" + name + "</color></size>");
                return;
            }
            NetStream netStream = NetGame.BeginMessage(NetMsgId.Chat);
            try
            {
                netStream.WriteNetId(netHost.hostId);
                netStream.Write("<size=20><color=#FF00FF>" + name + "</color></size>");
                netStream.Write(msg);
                if (NetGame.isServer)
                {
                    NetGame.instance.SendReliable(netHost, netStream);
                }
            }
            finally
            {
                if (netStream != null)
                {
                    netStream = netStream.Release();
                }
            }
        }

        public static void SendReliable(NetHost client, byte[] data, int len)
        {
            int num = NetStream.CalculateSizeForTier(0);
            if (len <= num)
            {
                SteamNetworking.SendP2PPacket(new CSteamID(ulong.Parse(client.players[0].skinUserId)), data, (uint)len, EP2PSend.k_EP2PSendReliable);
                return;
            }
            int num2 = 0;
            int num3 = num - 4;
            int num4 = len / num3;
            if (num4 * num3 < len)
            {
                num4++;
            }
            byte[] array = NetStream.AllocateBuffer(0);
            for (int i = 0; i < num4; i++)
            {
                int num5 = num4 - i - 1;
                array[0] = 0;
                array[1] = (byte)(num5 / 256 / 256);
                array[2] = (byte)(num5 / 256 % 256);
                array[3] = (byte)(num5 % 256);
                if (num2 + num3 > len)
                {
                    num3 = len - num2;
                }
                Array.Copy(data, num2, array, 4, num3);
                if (!SteamNetworking.SendP2PPacket(new CSteamID(ulong.Parse(client.players[0].skinUserId)), array, (uint)(num3 + 4), EP2PSend.k_EP2PSendReliable))
                {
                    UnityEngine.Debug.LogErrorFormat("Failed to send packet {0} of {1}", i, num4);
                }
                num2 += num3;
            }
            NetStream.ReleaseBuffer(0, array);
        }


        //public static bool CanFly(Human human)
        //{
        //	return flyCheat || humans[human].fly || InfectMod.UsingSkill(human, SkillType.Fly);
        //}

        public void OnDestroy()
        {
            Harmony.UnpatchID("com.plcc.hff.humanmod");
            ((MonoBehaviour)this).StopAllCoroutines();
            deleteFakeObjects = false;
            RenderFakeObjects();
            ignoreCollision = false;
            IgnoreCollisionUpdate();
            UnityEngine.Object.Destroy(cubePrimitive);
            UnityEngine.Object.Destroy(spherePrimitive);
            UnityEngine.Object.Destroy(cylinderPrimitive);
            UnityEngine.Object.Destroy(markPrefab);
            UnityEngine.Object.Destroy(prefab);
            CollectionExtensions.Do<GameObject>(checkpointVisuals.Concat(loadingZoneVisuals).Concat(deathZoneVisuals).Concat(airWallVisuals)
                .Concat(instances)
                .Concat(marks), (Action<GameObject>)UnityEngine.Object.Destroy);
            UnityEngine.Object.Destroy(mapCamera?.gameObject);
        }




        public static bool SteamRichPresenceUpdate(SteamRichPresence __instance)
        {
            if (bypassRichPresence)
            {
                if (Game.instance == null || WorkshopRepository.instance == null)
                {
                    Utils.SetGameMode.Invoke(__instance, new object[1] { "#Local_level" });
                    Utils.SetLevelName.Invoke(__instance, new object[1] { levelName });
                }
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(NetPlayer), "PreFixedUpdate")]
        [HarmonyPrefix]
        public static bool PreFixedUpdateReplace(NetPlayer __instance, ref object ___moveLock, ref float ___walkForward, ref float ___walkRight, ref float ___cameraPitch, ref float ___cameraYaw, ref float ___leftExtend, ref float ___rightExtend, ref bool ___jump, ref bool ___playDead, ref bool ___holding, ref bool ___shooting, ref int ___moveFrames)
        {
            //自由视角 /////修改
            if (__instance.isLocalPlayer && ((UI_Main.ShowShuBiao && UI_SheZhi.noKong_xianshishubiao) || FreeRoamCam.allowFreeRoam))
            {
                return false;
            }
            if (!autoReach && !modifyHand && !modifySpeed && loadCheckpointState == 0 && !autoClimb && !aiMode && !enableHotkeys && !FolderReplay.IsPlaying && !FolderReplay.IsRecording)
            {
                return true;
            }
            object obj = ___moveLock;
            lock (obj)
            {
                if (__instance.isLocalPlayer && !__instance.human.disableInput)
                {
                    bool flag = true;
                    if (MenuSystem.instance.state == MenuSystemState.PauseMenu)
                    {
                        flag = false;
                    }
                    else
                    {
                        if ((App.state == AppSate.ServerLobby || App.state == AppSate.ClientLobby) && MenuSystem.instance.state != MenuSystemState.Inactive)
                        {
                            flag = false;
                        }
                        if (NetChat.typing && (NetGame.isClient || NetGame.isServer))
                        {
                            flag = false;
                        }
                    }
                    if (flag)
                    {
                        __instance.controls.ReadInput(out var walkForward, out var walkRight, out var cameraPitch, out var cameraYaw, out var leftExtend, out var rightExtend, out var jump, out var playDead, out var shooting);
                        if (modifyHand && float.TryParse(curHand, out var result) && float.TryParse(curExtendedHand, out var result2))
                        {
                            leftExtend = ((leftExtend > 0f) ? result2 : result);
                            rightExtend = ((rightExtend > 0f) ? result2 : result);
                        }
                        if (modifySpeed && float.TryParse(curSpeed, out var result3))
                        {
                            walkForward *= result3;
                            walkRight *= result3;
                        }
                        if (loadCheckpointState > 0)
                        {
                            walkForward = -1f;
                            walkRight = 0f;
                            if (loadCheckpointState == 2)
                            {
                                shooting = true;
                            }
                        }
                        if (autoClimb)
                        {
                            walkForward = 1f;
                            climbState++;
                            if (climbState <= 45)
                            {
                                cameraPitch = 80f;
                                leftExtend = (rightExtend = 1f);
                            }
                            else if (climbState == 46)
                            {
                                cameraPitch = -80f;
                                leftExtend = (rightExtend = 1f);
                            }
                            else if (climbState <= 49)
                            {
                                cameraPitch = -80f;
                                leftExtend = (rightExtend = 0f);
                            }
                            else
                            {
                                leftExtend = (rightExtend = 1f);
                                cameraPitch = ((climbState < 57) ? (-80f) : ((climbState >= 61) ? (-70f + 3.5f * (float)(climbState - 45 - 16)) : (-80f + 2.5f * (float)(climbState - 45 - 12))));
                                if (climbState == 80)
                                {
                                    climbState = 0;
                                }
                            }
                        }
                        else if (aiMode)
                        {
                            AI component = __instance.human.GetComponent<AI>();
                            if (component != null)
                            {
                                walkForward = component.walkForward;
                                walkRight = component.walkRight;
                                cameraPitch = component.cameraPitch;
                                jump = component.jump;
                                leftExtend = (component.reach ? 1 : 0);
                                rightExtend = (component.reach ? 1 : 0);
                            }
                        }
                        if (pointState < 2)
                        {
                            walkForward = -1f;
                            shooting = pointState == 1;
                            pointState++;
                        }
                        if (FolderReplay.IsPlaying)
                        {
                            FolderReplay.ApplyCurrentFrame(ref walkForward, ref walkRight, ref cameraPitch, ref cameraYaw, ref leftExtend, ref rightExtend, ref jump);
                        }
                        ___walkForward = walkForward;
                        ___walkRight = walkRight;
                        ___cameraPitch = cameraPitch;
                        ___cameraYaw = cameraYaw;
                        ___leftExtend = leftExtend;
                        ___rightExtend = rightExtend;
                        ___jump = jump;
                        ___playDead = playDead;
                        ___shooting = shooting;
                        if (FolderReplay.IsRecording)
                        {
                            FolderReplay.RecordFrame(
                                walkForward,
                                walkRight,
                                jump,
                                leftExtend,
                                rightExtend,
                                cameraPitch,
                                cameraYaw
                            );
                        }
                    }
                    else
                    {
                        ___walkForward = 0f;
                        ___walkRight = 0f;
                        ___jump = false;
                        ___shooting = false;
                    }
                    if (autoReach && reach && !FolderReplay.IsPlaying)
                    {
                        ___leftExtend = 1f;
                        ___rightExtend = 1f;
                    }
                }
                if (NetGame.isClient)
                {
                    __instance.SendMove(___walkForward, ___walkRight, ___cameraPitch, ___cameraYaw, ___leftExtend, ___rightExtend, ___jump, ___playDead, ___shooting);
                }
                else
                {
                    ___holding = __instance.human.hasGrabbed;
                }
                __instance.controls.HandleInput(___walkForward, ___walkRight, ___cameraPitch, ___cameraYaw, ___leftExtend, ___rightExtend, ___jump, ___playDead, ___holding, ___shooting);
                ___moveFrames = 0;
            }
            return false;
        }




        public static string GetFriendPersonaName(string __result, CSteamID steamIDFriend)
        {
            if (steamIDFriend == SteamUser.GetSteamID() && !string.IsNullOrEmpty(personaName))
            {
                return personaName;
            }
            return __result;
        }

        [HarmonyPatch(typeof(LegMuscles), "JumpAnimation")]
        [HarmonyPrefix]
        public static bool JumpAnimation(LegMuscles __instance, Vector3 torsoFeedback, ref Human ___human, ref float ___upImpulse, ref float ___forwardImpulse, ref int ___framesToApplyJumpImpulse)
        {
            HumanAttribute value;
            bool flag = humans.TryGetValue(___human, out value);
            if (superJump == 1f && (!flag || value.scale == 1f))
            {
                return true;
            }
            ___human.ragdoll.partHips.rigidbody.SafeAddForce(torsoFeedback);
            if (___human.jump)
            {
                float num = 0.75f;
                int num2 = 2;
                float num3 = Mathf.Sqrt(2f * num / Physics.gravity.magnitude);
                float f = Mathf.Clamp(Utils.groundManager.Invoke(___human).groudSpeed.y, 0f, 100f);
                f = Mathf.Pow(f, 1.2f);
                float num4 = (num3 + f / Physics.gravity.magnitude) * ___human.weight;
                float num5 = ___human.controls.unsmoothedWalkSpeed * ((float)num2 + f / 2f) * ___human.mass;
                Vector3 momentum = ___human.momentum;
                float num6 = Vector3.Dot(___human.controls.walkDirection.normalized, momentum);
                if (num6 < 0f)
                {
                    num6 = 0f;
                }
                float num7 = (num4 - momentum.y) * superJump;
                if (num7 < 0f)
                {
                    num7 = 0f;
                }
                float num8 = (num5 - num6) * superJump;
                if (num8 < 0f)
                {
                    num8 = 0f;
                }
                ___framesToApplyJumpImpulse = 1;
                if (___human.onGround || Time.time - ___human.GetComponent<Ball>().timeSinceLastNonzeroImpulse < 0.2f)
                {
                    num7 /= (float)___framesToApplyJumpImpulse;
                    num8 /= (float)___framesToApplyJumpImpulse;
                    ___upImpulse = num7;
                    ___forwardImpulse = num8;
                    Utils.ApplyJumpImpulses.Invoke(__instance, null);
                    ___framesToApplyJumpImpulse--;
                }
                ___human.skipLimiting = true;
                ___human.jump = false;
            }
            else
            {
                if (___framesToApplyJumpImpulse-- > 0)
                {
                    Utils.ApplyJumpImpulses.Invoke(__instance, null);
                }
                int num9 = 3;
                int num10 = 500;
                float num11 = ___human.controls.unsmoothedWalkSpeed * (float)num9 * ___human.mass;
                float num12 = Vector3.Dot(___human.controls.walkDirection.normalized, ___human.momentum);
                float num13 = Mathf.Clamp((num11 - num12) / Time.fixedDeltaTime, 0f, num10);
                if (flag)
                {
                    num13 *= Mathf.Pow(value.scale, 3f);
                }
                ___human.ragdoll.partChest.rigidbody.SafeAddForce(num13 * ___human.controls.walkDirection.normalized);
            }
            return false;
        }

        [HarmonyPatch(typeof(LegMuscles), "AddWalkForce")]
        [HarmonyPrefix]
        public static bool AddWalkForce(LegMuscles __instance, ref Human ___human, ref Ragdoll ___ragdoll)
        {
            if (!humans.TryGetValue(___human, out var value) || value.scale == 1f)
            {
                return true;
            }
            Vector3 vector = ___human.controls.walkDirection * 300f * Mathf.Pow(value.scale, 3f);
            ___ragdoll.partBall.rigidbody.SafeAddForce(vector);
            if (___human.onGround)
            {
                Utils.groundManager.Invoke(___human).DistributeForce(-vector, ___ragdoll.partBall.rigidbody.position);
            }
            else if (___human.hasGrabbed)
            {
                Utils.grabManager.Invoke(___human).DistributeForce(-vector * 0.5f);
            }
            return false;
        }

        [HarmonyPatch(typeof(FreeRoamCam), "Update")]
        [HarmonyPostfix]
        public static void FreeRoamCamUpdate(FreeRoamCam __instance)
        {
            if (FreeRoamCam.allowFreeRoam && enableHotkeys && !SpectatorMode.IsActive)
            {
                Utils.keyframes.Invoke(__instance)[0].pos = Vector3.zero;
                int num = ((Game.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) ? 1 : 10);
                int num2 = ((Game.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) ? 100 : num);
                int num3 = num2 - num;
                if (Game.GetKey(KeyCode.W))
                {
                    __instance.transform.position += __instance.transform.forward * Time.unscaledDeltaTime * num3;
                }
                if (Game.GetKey(KeyCode.S))
                {
                    __instance.transform.position -= __instance.transform.forward * Time.unscaledDeltaTime * num3;
                }
                if (Game.GetKey(KeyCode.A))
                {
                    __instance.transform.position -= __instance.transform.right * Time.unscaledDeltaTime * num3;
                }
                if (Game.GetKey(KeyCode.D))
                {
                    __instance.transform.position += __instance.transform.right * Time.unscaledDeltaTime * num3;
                }
                if (Game.GetKey(KeyCode.Q))
                {
                    __instance.transform.position += __instance.transform.up * Time.unscaledDeltaTime * num3;
                }
                if (Game.GetKey(KeyCode.Z))
                {
                    __instance.transform.position -= __instance.transform.up * Time.unscaledDeltaTime * num3;
                }
            }
        }

        [HarmonyPatch(typeof(HumanControls), "HandleInput")]
        [HarmonyPrefix]
        public static void HandleInput(HumanControls __instance, ref float cameraYaw, ref float walkForward, ref float walkRight, ref bool jump, ref Human ___humanScript)
        {
            Human human = ___humanScript;
            if (yawOverride.HasValue)
            {
                cameraYaw = yawOverride.Value;
                walkForward = 1f;
                walkRight = jumpDir;
                jump = true;
            }
            if (autoBhop && __instance.walkLocalDirection.x != 0f && human.velocity.ZeroY().magnitude > 3f)
            {
                float num = __instance.unsmoothedWalkSpeed * 3f * human.mass - 500f * Time.fixedDeltaTime;
                float num2 = num / human.momentum.magnitude;
                if (0f < num2 && num2 < Mathf.Sqrt(0.75f))
                {
                    cameraYaw = Quaternion.LookRotation(human.momentum.normalized).y + Mathf.Acos(num2) * 57.29578f * Mathf.Sign(__instance.walkLocalDirection.x);
                }
            }
        }

        [HarmonyPatch(typeof(HumanControls), "HandleInput")]
        [HarmonyPostfix]
        public static void HandleInput(HumanControls __instance, ref Human ___humanScript)
        {
            Human human = ___humanScript;
            if (human.IsLocalPlayer && liuhai)
            {
                Quaternion quaternion = Quaternion.Euler(0f, __instance.cameraYawAngle, 0f);
                Vector3 walkDirection = quaternion * __instance.walkLocalDirection;
                __instance.walkDirection = walkDirection;
            }
        }

    	[HarmonyPatch(typeof(LevelInformationBox), "UpdateDisplay", new Type[] { typeof(NetTransport.LobbyDisplayInfo) })]
    	[HarmonyTranspiler]
    	public static IEnumerable<CodeInstruction> UpdateDisplay(IEnumerable<CodeInstruction> instructions)
    	{
    		//IL_0002: Unknown result type (might be due to invalid IL or missing references)
    		//IL_0038: Unknown result type (might be due to invalid IL or missing references)
    		//IL_003e: Expected O, but got Unknown
    		return new CodeMatcher(instructions, (ILGenerator)null).MatchForward(false, (CodeMatch[])(object)new CodeMatch[1]
    		{
    			new CodeMatch((OpCode?)OpCodes.Call, (object)Utils.Method<LevelInformationBox>("GetNewLevel", new Type[1] { typeof(ulong) }), (string)null)
    		}).Advance(-2).SetAndAdvance(OpCodes.Ldarg_1, (object)null)
    			.RemoveInstruction()
    			.Set(OpCodes.Call, (object)Utils.Method<FeatureManager>("GetNewLevel"))
    			.InstructionEnumeration();
    	}
        public static IEnumerator GetNewLevel(LevelInformationBox instance, NetTransport.LobbyDisplayInfo dispInfo)
        {
            bool loaded = false;
            WorkshopLevelMetadata levelData;
            Action<WorkshopLevelMetadata> onRead = delegate (WorkshopLevelMetadata l)
            {
                levelData = l;
                loaded = true;
                NetTransport.LobbyDisplayInfo lobbyDisplayInfo = Utils.prevDispInfo.Invoke(instance);
                if (levelData != null && (lobbyDisplayInfo.FeaturesMask & 0x20000000) != 0 && lobbyDisplayInfo.LevelID == dispInfo.LevelID)
                {
                    instance.LevelText.text = levelData.title;
                    instance.LevelImage.texture = levelData.thumbnailTexture;
                    instance.LevelImage.enabled = instance.LevelImage.texture != null;
                }
            };
            //if (previewOnly && App.state == AppSate.Menu)
            if (UI_SheZhi.guanbidatingxiazai && App.state == AppSate.Menu)
            {
                //只获取图名和图片
                LevelRepository2.instance.GetLevelNameAndThumbnail(dispInfo.LevelID, dispInfo.LevelType, onRead);
                //WorkshopRepository.instance.levelRepo.GetLevel(dispInfo.LevelID, dispInfo.LevelType, onRead);
            }
            else
            {
                WorkshopRepository.instance.levelRepo.LoadLevel(dispInfo.LevelID, onRead);
            }
            while (!loaded)
            {
                yield return null;
            }
        }

        [HarmonyPatch(typeof(NetPlayer), "SpawnPlayer")]
        [HarmonyPrefix]
        public static bool SpawnPlayer(uint id, NetHost host, bool isLocal, string skinUserId, uint localCoopIndex, byte[] skinCRC, ref NetPlayer __result)
        {
            // 黑名单拦截（主机侧、非本地玩家）
            try
            {
                if (NetGame.isServer && !isLocal && HeiMingDan.Enabled)
                {
                    string playerName = host != null ? host.name : "玩家";
                    if (HeiMingDan.ShouldBlockPlayerJoin(skinUserId, playerName))
                    {
                        if (host != null) NetGame.instance.Kick(host);
                        __result = null;
                        return false;
                    }
                }
            }
            catch { }
            if (!isLocal)
            {
                TryRestoreNetSkinMultiCacheForSpawn(localCoopIndex, skinUserId, skinCRC);
            }
            return true;
        }
        //static HashSet<NetPlayer> delayedPlayers = new HashSet<NetPlayer>();
        //static HashSet<NetPlayer> bypassPlayers = new HashSet<NetPlayer>();

        //[HarmonyPatch(typeof(NetPlayer), "ApplyPreset")]
        //[HarmonyPrefix]
        //public static bool ApplyPresetPrefix(NetPlayer __instance, RagdollPresetMetadata preset, bool bake, bool useBaseTexture)
        //{
        //    if (__instance == null) return true;
        //    if (bypassPlayers.Contains(__instance)) return true;
        //    if (!UI_SheZhi.DelaySkinApply) return true;
        //    if (__instance.isLocalPlayer) return true;
        //    if (preset == null) return true;
        //    if (delayedPlayers.Contains(__instance)) return true;

        //    delayedPlayers.Add(__instance);
        //    __instance.StartCoroutine(DelayApply(__instance, preset, bake, useBaseTexture));
        //    return false;
        //}

        //private static IEnumerator DelayApply(NetPlayer player, RagdollPresetMetadata preset, bool bake, bool useBaseTexture)
        //{
        //    yield return new WaitForSeconds(1f);

        //    if (player == null)
        //    {
        //        delayedPlayers.Remove(player);
        //        yield break;
        //    }

        //    bypassPlayers.Add(player);
        //    try
        //    {
        //        player.ApplyPreset(preset, bake, useBaseTexture);
        //    }
        //    finally
        //    {
        //        bypassPlayers.Remove(player);
        //        delayedPlayers.Remove(player);
        //    }
        //}
        private static readonly HashSet<int> temporaryBakeTextureIds = new HashSet<int>();
        private static readonly object temporaryBakeTextureLock = new object();
        private static readonly HashSet<int> skinTexturesPendingCpuRelease = new HashSet<int>();
        private static readonly object skinTexturesPendingCpuReleaseLock = new object();
        private static readonly FieldInfo ragdollPresetSerializedField =
            typeof(RagdollPresetMetadata).GetField("serialized", BindingFlags.Instance | BindingFlags.NonPublic);
        private static bool ragdollPresetSerializedFieldWarningLogged;
        private const int LargeRoomSkinCacheOnlyThreshold = 10;
        private const int LargeRoomSkinCacheOnlySize = 512;
        private static readonly Dictionary<string, DateTime> skippedSkinTextureLogTimes =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private static readonly string workshopThumbnailCacheDirectory =
            Path.Combine(Application.persistentDataPath, "YxModCache", "WorkshopThumbnailCache");

        private static readonly string skinTextureCacheDirectory =
            Path.Combine(Application.persistentDataPath, "YxModCache", "SkinTextureCache");
        private static readonly int[] skinTextureCacheTargetSizes = { 512, 1024 };
        private static readonly string netSkinMultiCacheDirectory =
            Path.Combine(Application.persistentDataPath, "YxModCache", "NetSkinCache");
        private const int NetSkinMultiCachePerPlayerLimit = 8;
        private const string NetSkinMultiCacheExtension = ".yxnetskin";

        private enum TextureDiskCacheKind
        {
            None,
            WorkshopThumbnail,
            SkinTexture
        }

        private static int GetConfiguredTextureMaxSize()
        {
            if (IsLargeRoomSkinCacheOnlyMode())
            {
                return LargeRoomSkinCacheOnlySize;
            }

            return UI_SheZhi.GetSkinMaxTextureSize();
        }

        private static bool ShouldGuardTextures()
        {
            return UI_SheZhi.skinCheckEnabled || IsLargeRoomSkinCacheOnlyMode();
        }

        private static bool IsLargeRoomSkinCacheOnlyMode()
        {
            try
            {
                if (!UI_SheZhi.largeRoomSkinCacheOnlyEnabled)
                    return false;

                if (!NetGame.isServer || NetGame.isLocal || NetGame.instance == null)
                    return false;

                int playerCount = NetGame.instance.players != null ? NetGame.instance.players.Count : 0;
                int readyClientCount = NetGame.instance.readyclients != null ? NetGame.instance.readyclients.Count : 0;
                int allClientCount = NetGame.instance.allclients != null ? NetGame.instance.allclients.Count : 0;
                int roomCount = Math.Max(playerCount, Math.Max(readyClientCount, allClientCount));
                return roomCount > LargeRoomSkinCacheOnlyThreshold;
            }
            catch
            {
                return false;
            }
        }

        private static void LogSkippedSkinTexture(string name, string cachePath)
        {
            string key = string.IsNullOrEmpty(cachePath) ? NormalizeTextureName(name) : cachePath;
            DateTime now = DateTime.UtcNow;

            lock (skippedSkinTextureLogTimes)
            {
                DateTime last;
                if (skippedSkinTextureLogTimes.TryGetValue(key, out last) && (now - last).TotalSeconds < 30)
                    return;

                skippedSkinTextureLogTimes[key] = now;
            }

            UnityEngine.Debug.LogWarning("[YxMod] 大房间跳过未缓存皮肤贴图: " + name);
        }

        private static void LogUsingPreviousNetSkin(string skinUserId, uint localCoopIndex)
        {
            string key = "net:" + skinUserId + ":" + localCoopIndex;
            DateTime now = DateTime.UtcNow;

            lock (skippedSkinTextureLogTimes)
            {
                DateTime last;
                if (skippedSkinTextureLogTimes.TryGetValue(key, out last) && (now - last).TotalSeconds < 30)
                    return;

                skippedSkinTextureLogTimes[key] = now;
            }

            UnityEngine.Debug.LogWarning("[YxMod] 大房间使用旧皮肤缓存: " + skinUserId + "/" + localCoopIndex);
        }

        private static string NormalizeTextureName(string name)
        {
            return string.IsNullOrEmpty(name) ? string.Empty : name.Replace('\\', '/');
        }

        private static string ComputeMd5Hex(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
                return "empty";

            using (MD5 md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(bytes);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2"));
                }
                return sb.ToString();
            }
        }

        private static string ComputeMd5Hex(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "empty";

            return ComputeMd5Hex(Encoding.UTF8.GetBytes(text));
        }

        private static string BytesToHex(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
                return string.Empty;

            StringBuilder builder = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++)
            {
                builder.Append(bytes[i].ToString("x2"));
            }
            return builder.ToString();
        }

        private static string GetNetSkinSingleCachePath(uint localCoopIndex, string skinUserId)
        {
            if (string.IsNullOrEmpty(skinUserId))
                return null;

            return Path.Combine(
                Application.persistentDataPath,
                "net/" + skinUserId.ToLowerInvariant() + localCoopIndex.ToString()
            );
        }

        private static bool TryGetNetSkinMultiCacheDirectory(uint localCoopIndex, string skinUserId, out string cacheDirectory)
        {
            cacheDirectory = null;
            if (string.IsNullOrEmpty(skinUserId))
                return false;

            string userHash = ComputeMd5Hex(skinUserId.ToLowerInvariant());
            cacheDirectory = Path.Combine(netSkinMultiCacheDirectory, userHash, localCoopIndex.ToString());
            return true;
        }

        private static bool TryGetNetSkinMultiCachePath(uint localCoopIndex, string skinUserId, byte[] skinCRC, out string cachePath)
        {
            cachePath = null;
            if (skinCRC == null || skinCRC.Length == 0)
                return false;

            string cacheDirectory;
            if (!TryGetNetSkinMultiCacheDirectory(localCoopIndex, skinUserId, out cacheDirectory))
                return false;

            string crcHex = BytesToHex(skinCRC);
            if (string.IsNullOrEmpty(crcHex))
                return false;

            cachePath = Path.Combine(cacheDirectory, crcHex + NetSkinMultiCacheExtension);
            return true;
        }

        private static bool HasValidNetSkinSingleCache(uint localCoopIndex, string skinUserId, byte[] skinCRC)
        {
            if (string.IsNullOrEmpty(skinUserId) || skinCRC == null || skinCRC.Length == 0)
                return false;

            try
            {
                RagdollPresetMetadata skin = RagdollPresetMetadata.LoadNetSkin(localCoopIndex, skinUserId);
                return skin != null && skin.CheckCRC(skinCRC);
            }
            catch
            {
                return false;
            }
        }

        private static bool TryReadValidNetSkinMultiCache(
            uint localCoopIndex,
            string skinUserId,
            byte[] skinCRC,
            out byte[] skinBytes)
        {
            skinBytes = null;

            string cachePath;
            if (!TryGetNetSkinMultiCachePath(localCoopIndex, skinUserId, skinCRC, out cachePath) ||
                string.IsNullOrEmpty(cachePath) ||
                !File.Exists(cachePath))
            {
                return false;
            }

            try
            {
                byte[] cachedBytes = File.ReadAllBytes(cachePath);
                RagdollPresetMetadata cachedSkin = RagdollPresetMetadata.Deserialize(cachedBytes);
                if (cachedSkin == null || !cachedSkin.CheckCRC(skinCRC))
                    return false;

                File.SetLastWriteTimeUtc(cachePath, DateTime.UtcNow);
                skinBytes = cachedBytes;
                return true;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[YxMod] 多皮肤缓存读取失败: " + cachePath + " => " + ex.Message);
                return false;
            }
        }

        private static void TryRestoreNetSkinMultiCacheForSpawn(uint localCoopIndex, string skinUserId, byte[] skinCRC)
        {
            if (HasValidNetSkinSingleCache(localCoopIndex, skinUserId, skinCRC))
                return;

            byte[] skinBytes;
            if (!TryReadValidNetSkinMultiCache(localCoopIndex, skinUserId, skinCRC, out skinBytes))
                return;

            string singleCachePath = GetNetSkinSingleCachePath(localCoopIndex, skinUserId);
            if (string.IsNullOrEmpty(singleCachePath))
                return;

            try
            {
                string dir = Path.GetDirectoryName(singleCachePath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                FileTools.WriteAllBytes(singleCachePath, skinBytes, true);
                UnityEngine.Debug.Log("[YxMod] 已从多皮肤缓存恢复玩家皮肤: " + skinUserId + "/" + localCoopIndex + "/" + BytesToHex(skinCRC));
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[YxMod] 多皮肤缓存恢复失败: " + ex.Message);
            }
        }

        public static void SaveNetSkinMultiCache(NetPlayer player, byte[] skinBytes)
        {
            if (player == null || string.IsNullOrEmpty(player.skinUserId))
                return;

            RagdollPresetMetadata skin = null;
            try
            {
                skin = player.skin;
                if (skin == null && skinBytes != null && skinBytes.Length > 0)
                {
                    skin = RagdollPresetMetadata.Deserialize(skinBytes);
                }
                if (skin == null)
                    return;

                byte[] skinCRC = skin.GetCRC();
                if (skinCRC == null || skinCRC.Length == 0)
                    return;

                if (skinBytes == null || skinBytes.Length == 0)
                {
                    skinBytes = skin.GetSerialized();
                }
                if (skinBytes == null || skinBytes.Length == 0)
                    return;

                string cachePath;
                if (!TryGetNetSkinMultiCachePath(player.localCoopIndex, player.skinUserId, skinCRC, out cachePath))
                    return;

                string dir = Path.GetDirectoryName(cachePath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                File.WriteAllBytes(cachePath, skinBytes);
                File.SetLastWriteTimeUtc(cachePath, DateTime.UtcNow);
                TrimNetSkinMultiCache(player.skinUserId, player.localCoopIndex);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[YxMod] 多皮肤缓存写入失败: " + ex.Message);
            }
            finally
            {
                // GetCRC/Serialize 可能按需重新生成 serialized；写盘完成后不要让活动皮肤长期保留这份副本。
                if (ShouldGuardTextures())
                {
                    ReleaseSerializedSkinCopy(skin);
                }
            }
        }

        private static void TrimNetSkinMultiCache(string skinUserId, uint localCoopIndex)
        {
            string cacheDirectory;
            if (!TryGetNetSkinMultiCacheDirectory(localCoopIndex, skinUserId, out cacheDirectory) ||
                string.IsNullOrEmpty(cacheDirectory) ||
                !Directory.Exists(cacheDirectory))
            {
                return;
            }

            try
            {
                FileInfo[] files = new DirectoryInfo(cacheDirectory)
                    .GetFiles("*" + NetSkinMultiCacheExtension, SearchOption.TopDirectoryOnly)
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .ToArray();

                for (int i = NetSkinMultiCachePerPlayerLimit; i < files.Length; i++)
                {
                    files[i].Delete();
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[YxMod] 多皮肤缓存裁剪失败: " + ex.Message);
            }
        }

        private static int ClearNetSkinMultiCache(string skinUserId, uint localCoopIndex)
        {
            string cacheDirectory;
            if (!TryGetNetSkinMultiCacheDirectory(localCoopIndex, skinUserId, out cacheDirectory) ||
                string.IsNullOrEmpty(cacheDirectory) ||
                !Directory.Exists(cacheDirectory))
            {
                return 0;
            }

            int deletedCount = 0;
            try
            {
                string[] files = Directory.GetFiles(cacheDirectory, "*" + NetSkinMultiCacheExtension, SearchOption.TopDirectoryOnly);
                for (int i = 0; i < files.Length; i++)
                {
                    File.Delete(files[i]);
                    deletedCount++;
                }

                if (Directory.GetFileSystemEntries(cacheDirectory).Length == 0)
                {
                    Directory.Delete(cacheDirectory);
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[YxMod] 多皮肤缓存清理失败: " + ex.Message);
            }

            return deletedCount;
        }

        private static byte[] EncryptCacheBytes(byte[] plainBytes)
        {
            if (plainBytes == null || plainBytes.Length == 0)
                return plainBytes;

            return ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser);
        }

        private static byte[] DecryptCacheBytes(byte[] encryptedBytes)
        {
            if (encryptedBytes == null || encryptedBytes.Length == 0)
                return encryptedBytes;

            return ProtectedData.Unprotect(encryptedBytes, null, DataProtectionScope.CurrentUser);
        }

        private static bool TryGetWorkshopThumbnailCachePath(string name, out string cachePath)
        {
            cachePath = null;
            if (string.IsNullOrEmpty(name))
                return false;

            string normalized = NormalizeTextureName(name);
            if (!normalized.StartsWith("ws:", StringComparison.OrdinalIgnoreCase) ||
                !normalized.EndsWith("/thumbnail.png", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string relativeName = normalized.Substring(3);
            string safeName = relativeName.Replace('/', '_').Replace(':', '_');
            int targetSize = GetConfiguredTextureMaxSize();
            cachePath = Path.Combine(workshopThumbnailCacheDirectory, safeName + "_" + targetSize + ".png");
            return true;
        }

        private static bool LooksLikeSkinTexture(string name)
        {
            if (string.IsNullOrEmpty(name))
                return false;

            string normalized = NormalizeTextureName(name);

            if (normalized.StartsWith("pr:", StringComparison.OrdinalIgnoreCase))
                return true;

            if (normalized.IndexOf("SkinTextures/", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            if (normalized.IndexOf("ModelFull", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            if (normalized.IndexOf("ModelHead", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            if (normalized.IndexOf("ModelUpper", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            if (normalized.IndexOf("ModelLower", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;

            return false;
        }

        private static bool TryGetSkinTextureCachePath(string name, byte[] bytes, int targetSize, out string cachePath)
        {
            cachePath = null;

            if (!LooksLikeSkinTexture(name))
                return false;

            if (bytes == null || bytes.Length == 0)
                return false;

            targetSize = UI_SheZhi.NormalizeSkinMaxTextureSize(targetSize);

            // 用 name + bytes 双 hash，避免同名不同内容复用错缓存
            string normalized = NormalizeTextureName(name);
            string nameHash = ComputeMd5Hex(normalized);
            string bytesHash = ComputeMd5Hex(bytes);

            cachePath = Path.Combine(
                skinTextureCacheDirectory,
                nameHash + "_" + bytesHash + "_" + targetSize + ".yxskin"
            );
            return true;
        }

        private static bool TryGetSkinTextureCachePath(string name, byte[] bytes, out string cachePath)
        {
            return TryGetSkinTextureCachePath(name, bytes, GetConfiguredTextureMaxSize(), out cachePath);
        }

        private static bool TryGetTextureDiskCacheInfo(
            string name,
            byte[] bytes,
            out TextureDiskCacheKind kind,
            out string cachePath)
        {
            kind = TextureDiskCacheKind.None;
            cachePath = null;

            if (TryGetWorkshopThumbnailCachePath(name, out cachePath))
            {
                kind = TextureDiskCacheKind.WorkshopThumbnail;
                return true;
            }

            if (TryGetSkinTextureCachePath(name, bytes, out cachePath))
            {
                kind = TextureDiskCacheKind.SkinTexture;
                return true;
            }

            return false;
        }

        private static bool TryLoadWorkshopThumbnailFromDiskCache(string cachePath, string name, out Texture2D texture)
        {
            texture = null;

            if (string.IsNullOrEmpty(cachePath) || !File.Exists(cachePath))
                return false;

            try
            {
                byte[] cachedBytes = File.ReadAllBytes(cachePath);
                Texture2D cachedTexture = new Texture2D(2, 2, TextureFormat.RGB24, false);
                bool loaded = cachedTexture.LoadImage(cachedBytes);
                cachedBytes = null;
                if (!loaded)
                {
                    UnityEngine.Object.Destroy(cachedTexture);
                    return false;
                }

                cachedTexture.name = name;
                cachedTexture.Apply(false, true); // 地图缩略图可以转不可读
                texture = cachedTexture;
                return true;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[地图缩略图缓存读取失败] " + name + " => " + ex.Message);
                return false;
            }
        }

        private static bool TryLoadSkinTextureFromDiskCache(string cachePath, string name, out Texture2D texture)
        {
            texture = null;

            if (string.IsNullOrEmpty(cachePath) || !File.Exists(cachePath))
                return false;

            try
            {
                // 让加密文件的 byte[] 只存活到 DPAPI 解密结束，避免它和纹理解码数据一起长期存活。
                byte[] pngBytes = DecryptCacheBytes(File.ReadAllBytes(cachePath));

                Texture2D cachedTexture = new Texture2D(2, 2, TextureFormat.RGB24, false);
                bool loaded = cachedTexture.LoadImage(pngBytes);
                pngBytes = null;
                if (!loaded)
                {
                    UnityEngine.Object.Destroy(cachedTexture);
                    return false;
                }

                cachedTexture.name = name;
                // 先保持可读，等 RagdollTexture.LoadFromPreset 完成内部处理后再释放 CPU 副本。
                texture = cachedTexture;
                return true;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[皮肤缓存读取失败] " + name + " => " + ex.Message);
                return false;
            }
        }

        private static bool TryLoadTextureFromDiskCache(
            string name,
            byte[] bytes,
            out Texture2D texture,
            out TextureDiskCacheKind kind)
        {
            texture = null;
            kind = TextureDiskCacheKind.None;

            string cachePath;
            if (!TryGetTextureDiskCacheInfo(name, bytes, out kind, out cachePath))
                return false;

            switch (kind)
            {
                case TextureDiskCacheKind.WorkshopThumbnail:
                    return TryLoadWorkshopThumbnailFromDiskCache(cachePath, name, out texture);

                case TextureDiskCacheKind.SkinTexture:
                    return TryLoadSkinTextureFromDiskCache(cachePath, name, out texture);

                default:
                    return false;
            }
        }

        private static void TrackSkinTextureForCpuRelease(Texture2D texture)
        {
            if (texture == null)
                return;

            lock (skinTexturesPendingCpuReleaseLock)
            {
                skinTexturesPendingCpuRelease.Add(texture.GetInstanceID());
            }
        }

        private static bool ConsumeSkinTextureCpuRelease(Texture2D texture)
        {
            if (texture == null)
                return false;

            lock (skinTexturesPendingCpuReleaseLock)
            {
                return skinTexturesPendingCpuRelease.Remove(texture.GetInstanceID());
            }
        }

        private static void ReleaseSerializedSkinCopy(RagdollPresetMetadata preset)
        {
            if (preset == null || ragdollPresetSerializedField == null)
                return;

            try
            {
                // Deserialize 会同时把输入保存到 serialized，并拆成各部位 bytes。
                // 应用完成后释放 serialized，只保留各部位 bytes；GetSerialized 需要时会按原版逻辑重新 Serialize。
                if (ragdollPresetSerializedField.GetValue(preset) is byte[] serialized && serialized.Length > 0)
                {
                    ragdollPresetSerializedField.SetValue(preset, null);
                }
            }
            catch (Exception ex)
            {
                if (!ragdollPresetSerializedFieldWarningLogged)
                {
                    ragdollPresetSerializedFieldWarningLogged = true;
                    UnityEngine.Debug.LogWarning("[YxMod] 释放皮肤 serialized 缓存失败: " + ex.Message);
                }
            }
        }

        private static void TrySaveWorkshopThumbnailToDiskCache(string cachePath, Texture2D texture)
        {
            if (texture == null || string.IsNullOrEmpty(cachePath))
                return;

            try
            {
                string dir = Path.GetDirectoryName(cachePath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                File.WriteAllBytes(cachePath, texture.EncodeToPNG());
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[地图缩略图缓存写入失败] " + cachePath + " => " + ex.Message);
            }
        }

        private static void TrySaveSkinTextureToDiskCache(string cachePath, Texture2D texture)
        {
            if (texture == null || string.IsNullOrEmpty(cachePath))
                return;

            try
            {
                string dir = Path.GetDirectoryName(cachePath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                byte[] pngBytes = texture.EncodeToPNG();
                byte[] encryptedBytes = EncryptCacheBytes(pngBytes);
                File.WriteAllBytes(cachePath, encryptedBytes);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[皮肤缓存写入失败] " + cachePath + " => " + ex.Message);
            }
        }

        private static void TrySaveTextureToDiskCache(TextureDiskCacheKind kind, string cachePath, Texture2D texture)
        {
            switch (kind)
            {
                case TextureDiskCacheKind.WorkshopThumbnail:
                    TrySaveWorkshopThumbnailToDiskCache(cachePath, texture);
                    break;

                case TextureDiskCacheKind.SkinTexture:
                    TrySaveSkinTextureToDiskCache(cachePath, texture);
                    break;
            }
        }

        public static void ClearWorkshopThumbnailDiskCache()
        {
            try
            {
                if (Directory.Exists(workshopThumbnailCacheDirectory))
                {
                    Directory.Delete(workshopThumbnailCacheDirectory, true);
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[缩略图缓存清理失败] " + ex.Message);
            }
        }

        public static void ClearSkinTextureDiskCache()
        {
            try
            {
                if (Directory.Exists(skinTextureCacheDirectory))
                {
                    Directory.Delete(skinTextureCacheDirectory, true);
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[皮肤缓存清理失败] " + ex.Message);
            }
        }

        public static int ClearPlayerSkinTextureDiskCache(NetPlayer player)
        {
            if (player == null)
                return 0;

            int deletedCount = ClearNetSkinMultiCache(player.skinUserId, player.localCoopIndex);
            RagdollPresetMetadata preset = player.skin;
            if (preset == null && !string.IsNullOrEmpty(player.skinUserId))
            {
                try
                {
                    preset = RagdollPresetMetadata.LoadNetSkin(player.localCoopIndex, player.skinUserId);
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogWarning("[个人皮肤缓存清理] 读取玩家皮肤失败: " + ex.Message);
                }
            }

            return deletedCount + ClearSkinTextureDiskCache(preset);
        }

        private static int ClearSkinTextureDiskCache(RagdollPresetMetadata preset)
        {
            if (preset == null)
                return 0;

            HashSet<string> cachePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddSkinPartTextureCachePaths(cachePaths, "ModelFull", preset.main);
            AddSkinPartTextureCachePaths(cachePaths, "ModelHead", preset.head);
            AddSkinPartTextureCachePaths(cachePaths, "ModelUpperBody", preset.upperBody);
            AddSkinPartTextureCachePaths(cachePaths, "ModelLowerBody", preset.lowerBody);

            int deletedCount = 0;
            foreach (string cachePath in cachePaths)
            {
                if (string.IsNullOrEmpty(cachePath) || !File.Exists(cachePath))
                    continue;

                try
                {
                    File.Delete(cachePath);
                    deletedCount++;
                    lock (skippedSkinTextureLogTimes)
                    {
                        skippedSkinTextureLogTimes.Remove(cachePath);
                    }
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogWarning("[个人皮肤缓存清理失败] " + cachePath + " => " + ex.Message);
                }
            }

            return deletedCount;
        }

        private static void AddSkinPartTextureCachePaths(HashSet<string> cachePaths, string name, RagdollPresetPartMetadata part)
        {
            if (cachePaths == null || part == null || part.suppressCustomTexture || part.bytes == null || part.bytes.Length == 0)
                return;

            for (int i = 0; i < skinTextureCacheTargetSizes.Length; i++)
            {
                string cachePath;
                if (TryGetSkinTextureCachePath(name, part.bytes, skinTextureCacheTargetSizes[i], out cachePath))
                {
                    cachePaths.Add(cachePath);
                }
            }
        }

        public static void ClearAllTextureDiskCache()
        {
            ClearWorkshopThumbnailDiskCache();
            ClearSkinTextureDiskCache();
        }

        [HarmonyPatch(typeof(RagdollTexture), "LoadFromPreset")]
        [HarmonyPostfix]
        public static void Postfix_LoadFromPresetForSkinMemory(ref Texture2D ___baseTexture)
        {
            if (!ShouldGuardTextures() || ___baseTexture == null)
                return;

            if (!ConsumeSkinTextureCpuRelease(___baseTexture))
                return;

            try
            {
                // LoadFromPreset 已经完成 Compress/Apply；此时只需要 GPU 采样，
                // 释放 Texture2D 的 CPU 像素副本，避免和 baked/render texture 同时占用内存。
                ___baseTexture.Apply(false, true);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[YxMod] 释放皮肤 CPU 纹理副本失败: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(NetPlayer), "ApplyPreset", new Type[] { typeof(RagdollPresetMetadata), typeof(bool), typeof(bool) })]
        [HarmonyPostfix]
        public static void Postfix_ApplyPresetForSkinMemory(NetPlayer __instance, RagdollPresetMetadata preset)
        {
            if (!ShouldGuardTextures())
                return;

            ReleaseSerializedSkinCopy(preset);

            // 某些调用只传 preset，不一定先更新 NetPlayer.skin；两者都处理，避免留下重复副本。
            if (__instance != null && __instance.skin != null && !ReferenceEquals(__instance.skin, preset))
            {
                ReleaseSerializedSkinCopy(__instance.skin);
            }
        }

        [HarmonyPatch(typeof(RagdollTexture), "BakeTexture")]
        [HarmonyPrefix]
        public static bool Prefix_BakeTexture(RagdollTexture __instance, ref RenderTexture rt, bool compress)
        {
            DownscaleBakeRenderTexture(__instance, ref rt);
            return true;
        }

        [HarmonyPatch(typeof(RagdollTexture), "BakeTexture")]
        [HarmonyPostfix]
        public static void Postfix_BakeTexture(RenderTexture rt)
        {
            ReleaseTemporaryBakeRenderTexture(rt);
        }

        [HarmonyPatch(typeof(RagdollTexture), "BakeTextureNoMip")]
        [HarmonyPrefix]
        public static bool Prefix_BakeTextureNoMip(RagdollTexture __instance, ref RenderTexture rt)
        {
            DownscaleBakeRenderTexture(__instance, ref rt);
            return true;
        }

        [HarmonyPatch(typeof(RagdollTexture), "BakeTextureNoMip")]
        [HarmonyPostfix]
        public static void Postfix_BakeTextureNoMip(RenderTexture rt)
        {
            ReleaseTemporaryBakeRenderTexture(rt);
        }

        private static void DownscaleBakeRenderTexture(RagdollTexture texture, ref RenderTexture rt)
        {
            if (!ShouldGuardTextures() || rt == null)
                return;

            int targetSize = GetConfiguredTextureMaxSize();
            if (targetSize <= 0)
                return;

            int max = Mathf.Max(rt.width, rt.height);
            if (max <= targetSize)
                return;

            float scale = (float)targetSize / max;
            int newW = Mathf.Max(1, Mathf.RoundToInt(rt.width * scale));
            int newH = Mathf.Max(1, Mathf.RoundToInt(rt.height * scale));

            RenderTexture downscaled = RenderTexture.GetTemporary(newW, newH, 0, rt.format);
            Graphics.Blit(rt, downscaled);

            lock (temporaryBakeTextureLock)
            {
                temporaryBakeTextureIds.Add(downscaled.GetInstanceID());
            }

            rt = downscaled;
            if (texture != null)
            {
                texture.width = newW;
                texture.height = newH;
            }
        }

        private static bool HasSkinTextureDiskCache(string name, byte[] bytes)
        {
            TextureDiskCacheKind kind;
            string cachePath;
            return TryGetTextureDiskCacheInfo(name, bytes, out kind, out cachePath) &&
                   kind == TextureDiskCacheKind.SkinTexture &&
                   !string.IsNullOrEmpty(cachePath) &&
                   File.Exists(cachePath);
        }

        private static bool HasSkinPartTextureCache(string name, RagdollPresetPartMetadata part)
        {
            if (part == null || part.suppressCustomTexture || part.bytes == null || part.bytes.Length == 0)
                return true;

            return HasSkinTextureDiskCache(name, part.bytes);
        }

        private static bool HasAllSkinTextureCaches(RagdollPresetMetadata preset)
        {
            if (preset == null)
                return false;

            return HasSkinPartTextureCache("ModelFull", preset.main) &&
                   HasSkinPartTextureCache("ModelHead", preset.head) &&
                   HasSkinPartTextureCache("ModelUpperBody", preset.upperBody) &&
                   HasSkinPartTextureCache("ModelLowerBody", preset.lowerBody);
        }

        private static bool TryFindLargeRoomCachedNetSkin(
            uint localCoopIndex,
            string skinUserId,
            out RagdollPresetMetadata cachedSkin)
        {
            cachedSkin = null;
            if (string.IsNullOrEmpty(skinUserId))
                return false;

            try
            {
                RagdollPresetMetadata singleCachedSkin = RagdollPresetMetadata.LoadNetSkin(localCoopIndex, skinUserId);
                if (HasAllSkinTextureCaches(singleCachedSkin))
                {
                    cachedSkin = singleCachedSkin;
                    return true;
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[YxMod] 大房间单皮肤缓存读取失败: " + skinUserId + "/" + localCoopIndex + " => " + ex.Message);
            }

            string cacheDirectory;
            if (!TryGetNetSkinMultiCacheDirectory(localCoopIndex, skinUserId, out cacheDirectory) ||
                string.IsNullOrEmpty(cacheDirectory) ||
                !Directory.Exists(cacheDirectory))
            {
                return false;
            }

            FileInfo[] cacheFiles;
            try
            {
                cacheFiles = new DirectoryInfo(cacheDirectory)
                    .GetFiles("*" + NetSkinMultiCacheExtension, SearchOption.TopDirectoryOnly)
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .ToArray();
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[YxMod] 大房间多皮肤缓存枚举失败: " + skinUserId + "/" + localCoopIndex + " => " + ex.Message);
                return false;
            }

            for (int i = 0; i < cacheFiles.Length; i++)
            {
                try
                {
                    byte[] cachedBytes = File.ReadAllBytes(cacheFiles[i].FullName);
                    RagdollPresetMetadata candidate = RagdollPresetMetadata.Deserialize(cachedBytes);
                    if (!HasAllSkinTextureCaches(candidate))
                        continue;

                    File.SetLastWriteTimeUtc(cacheFiles[i].FullName, DateTime.UtcNow);
                    cachedSkin = candidate;
                    return true;
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogWarning("[YxMod] 大房间旧皮肤缓存读取失败: " + cacheFiles[i].FullName + " => " + ex.Message);
                }
            }

            return false;
        }

        private static bool TryGetReceiveSkinInfo(NetStream stream, out uint localCoopIndex, out string skinUserId, out byte[] skinBytes)
        {
            localCoopIndex = 0;
            skinUserId = null;
            skinBytes = null;

            if (stream == null)
                return false;

            NetStream clone = null;
            try
            {
                clone = NetStream.AllocStream(stream);
                localCoopIndex = clone.ReadNetId();
                skinUserId = clone.ReadString();
                skinBytes = clone.ReadArray(32);
                return !string.IsNullOrEmpty(skinUserId) && skinBytes != null && skinBytes.Length > 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (clone != null)
                {
                    clone.Release();
                }
            }
        }

        private static NetPlayer FindSkinPlayer(string skinUserId, uint localCoopIndex)
        {
            if (NetGame.instance == null || NetGame.instance.players == null || string.IsNullOrEmpty(skinUserId))
                return null;

            for (int i = 0; i < NetGame.instance.players.Count; i++)
            {
                NetPlayer player = NetGame.instance.players[i];
                if (player != null &&
                    player.localCoopIndex == localCoopIndex &&
                    string.Equals(player.skinUserId, skinUserId, StringComparison.Ordinal))
                {
                    return player;
                }
            }

            return null;
        }

        private static void ForwardSkinToQueuedClients(NetPlayer player, uint localCoopIndex, string skinUserId, byte[] skinBytes)
        {
            if (player == null || player.skinQueue == null || skinBytes == null || NetGame.instance == null)
                return;

            while (player.skinQueue.Count > 0)
            {
                NetHost queuedHost = player.skinQueue.Dequeue();
                if (queuedHost == null)
                    continue;

                NetStream netStream = NetGame.BeginMessage(NetMsgId.SendSkin);
                try
                {
                    netStream.WriteNetId(localCoopIndex);
                    netStream.Write(skinUserId);
                    netStream.WriteArray(skinBytes, 32);
                    NetGame.instance.SendReliable(queuedHost, netStream);
                }
                finally
                {
                    if (netStream != null)
                    {
                        netStream = netStream.Release();
                    }
                }
            }
        }

        private static void ReleaseTemporaryBakeRenderTexture(RenderTexture rt)
        {
            if (rt == null)
                return;

            bool shouldRelease;
            lock (temporaryBakeTextureLock)
            {
                shouldRelease = temporaryBakeTextureIds.Remove(rt.GetInstanceID());
            }

            if (shouldRelease)
            {
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        [HarmonyPatch(typeof(Texture2D), nameof(Texture2D.Compress))]
        [HarmonyPrefix]
        static bool Prefix_Compress(Texture2D __instance, bool highQuality)
        {
            if (!UI_SheZhi.SkipTextureCompression)
                return true;

            return false;
        }

        [HarmonyPatch(typeof(Texture2D), MethodType.Constructor, new Type[] { typeof(int), typeof(int) })]
        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> Texture2D_ctor_Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            if (PlayerPrefs.GetInt("skinUseRGB24Format", 1) <= 0)
                return instructions;

            var codes = new List<CodeInstruction>(instructions);

            for (int i = 0; i < codes.Count; i++)
            {
                var code = codes[i];

                // RGBA32 = 4 -> RGB24 = 3
                if (
                    (code.opcode == OpCodes.Ldc_I4 && (int)code.operand == 4) ||
                    code.opcode == OpCodes.Ldc_I4_4 ||
                    (code.opcode == OpCodes.Ldc_I4_S && (sbyte)code.operand == 4)
                )
                {
                    codes[i] = new CodeInstruction(OpCodes.Ldc_I4_3);
                }

                // mipmap true -> false
                if (code.opcode == OpCodes.Ldc_I4_1)
                {
                    codes[i] = new CodeInstruction(OpCodes.Ldc_I4_0);
                }
            }

            return codes;
        }

        [HarmonyPatch(typeof(FileTools), nameof(FileTools.NativeTextureDecodeHeader))]
        [HarmonyPostfix]
        public static void Postfix_NativeTextureDecodeHeader(ref NativeTextureHeader header)
        {
            if (!UI_SheZhi.skinUseRGB24Format)
                return;

            if (header.format == TextureFormat.RGBA32)
            {
                header.format = TextureFormat.RGB24;
            }
        }

        [HarmonyPatch(typeof(FileTools), "TextureFromBytes")]
        [HarmonyPrefix]
        public static bool Prefix_TextureFromBytes(ref Texture2D __result, string name, byte[] bytes)
        {
            if (!ShouldGuardTextures())
                return true;

            TextureDiskCacheKind cacheKind;
            Texture2D cachedTexture;
            if (TryLoadTextureFromDiskCache(name, bytes, out cachedTexture, out cacheKind))
            {
                if (cacheKind == TextureDiskCacheKind.SkinTexture)
                {
                    TrackSkinTextureForCpuRelease(cachedTexture);
                }

                __result = cachedTexture;
                return false;
            }

            string cachePath;
            if (IsLargeRoomSkinCacheOnlyMode() &&
                TryGetTextureDiskCacheInfo(name, bytes, out cacheKind, out cachePath) &&
                cacheKind == TextureDiskCacheKind.SkinTexture)
            {
                LogSkippedSkinTexture(name, cachePath);
                __result = null;
                return false;
            }

            return true;
        }

        [HarmonyPatch(typeof(NetGame), "OnReceiveSkin")]
        [HarmonyPrefix]
        public static bool Prefix_OnReceiveSkin(NetStream stream)
        {
            if (!IsLargeRoomSkinCacheOnlyMode())
                return true;

            uint localCoopIndex;
            string skinUserId;
            byte[] skinBytes;
            if (!TryGetReceiveSkinInfo(stream, out localCoopIndex, out skinUserId, out skinBytes))
                return true;

            RagdollPresetMetadata incomingSkin = RagdollPresetMetadata.Deserialize(skinBytes);
            if (HasAllSkinTextureCaches(incomingSkin))
                return true;

            RagdollPresetMetadata previousSkin;
            if (!TryFindLargeRoomCachedNetSkin(localCoopIndex, skinUserId, out previousSkin))
                return true;

            NetPlayer player = FindSkinPlayer(skinUserId, localCoopIndex);
            if (player == null)
                return true;

            try
            {
                player.skin = previousSkin;
                if (Options.parental == 1)
                {
                    player.skin.ClearCustomisation();
                }

                player.ApplyPreset(player.skin, bake: true, useBaseTexture: false);
                byte[] previousSkinBytes = previousSkin.GetSerialized();
                try
                {
                    ForwardSkinToQueuedClients(player, localCoopIndex, skinUserId, previousSkinBytes);
                }
                finally
                {
                    // Forward 可能触发了 GetSerialized 的按需重建，发送完立即释放活动副本。
                    ReleaseSerializedSkinCopy(previousSkin);
                }
                LogUsingPreviousNetSkin(skinUserId, localCoopIndex);
                return false;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[YxMod] 大房间旧皮肤缓存应用失败: " + ex.Message);
                return true;
            }
        }

        [HarmonyPatch(typeof(NetPlayer), "ApplySkin")]
        [HarmonyPostfix]
        public static void Postfix_ApplySkin(NetPlayer __instance, byte[] bytes)
        {
            SaveNetSkinMultiCache(__instance, bytes);
        }

        [HarmonyPatch(typeof(FileTools), "TextureFromBytes")]
        [HarmonyPostfix]
        public static void Patch_TextureFromBytes(ref Texture2D __result, string name, byte[] bytes)
        {
            if (!ShouldGuardTextures() || __result == null)
                return;

            int targetSize = GetConfiguredTextureMaxSize();
            if (targetSize <= 0)
                return;

            TextureDiskCacheKind cacheKind;
            string cachePath;
            bool canUseDiskCache = TryGetTextureDiskCacheInfo(name, bytes, out cacheKind, out cachePath);

            int max = Mathf.Max(__result.width, __result.height);

            // 不需要缩放的情况
            if (max <= targetSize)
            {
                if (canUseDiskCache && !File.Exists(cachePath))
                {
                    TrySaveTextureToDiskCache(cacheKind, cachePath, __result);

                    // 只有地图缩略图可以设为不可读
                    if (cacheKind == TextureDiskCacheKind.WorkshopThumbnail)
                    {
                        __result.Apply(false, true);
                    }
                }

                if (canUseDiskCache && cacheKind == TextureDiskCacheKind.SkinTexture)
                {
                    TrackSkinTextureForCpuRelease(__result);
                }

                return;
            }

            float scale = (float)targetSize / max;
            int newW = Mathf.Max(1, Mathf.RoundToInt(__result.width * scale));
            int newH = Mathf.Max(1, Mathf.RoundToInt(__result.height * scale));

            RenderTexture rt = RenderTexture.GetTemporary(newW, newH, 0);
            RenderTexture previousActive = RenderTexture.active;
            Texture2D resized = null;

            try
            {
                Graphics.Blit(__result, rt);
                RenderTexture.active = rt;

                resized = new Texture2D(newW, newH);
                resized.ReadPixels(new Rect(0, 0, newW, newH), 0, 0);
                resized.Apply(false);

                if (canUseDiskCache)
                {
                    TrySaveTextureToDiskCache(cacheKind, cachePath, resized);
                }

                // 只有地图缩略图才转不可读
                if (cacheKind == TextureDiskCacheKind.WorkshopThumbnail)
                {
                    resized.Apply(false, true);
                }
            }
            finally
            {
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(rt);
            }

            UnityEngine.Object.Destroy(__result);

            resized.name = name;
            __result = resized;

            if (canUseDiskCache && cacheKind == TextureDiskCacheKind.SkinTexture)
            {
                TrackSkinTextureForCpuRelease(resized);
            }

            // 平时建议关掉，调试时再开
            // UnityEngine.Debug.Log("[TextureFromBytes缩放] " + name + " => " + newW + "x" + newH);
        }


        private static readonly ConcurrentDictionary<string, DateTime> lastSkinReceiveTime = new();

        [HarmonyPatch(typeof(NetGame), "OnClientReceive")]
        [HarmonyPrefix]
        public static bool Prefix_OnClientReceive(object connection, NetStream stream)
        {
            //UnityEngine.Debug.Log("OnClientReceive 补丁触发");
            // 克隆 NetStream
            NetStream clone = NetStream.AllocStream(stream);
            NetMsgId netMsgId = clone.ReadMsgId();
            if (netMsgId == NetMsgId.RemoveHost)
            {
                uint hostId = clone.ReadNetId();
                NetHost netHost = NetGame.instance.FindAnyHost(hostId);

                if (netHost != null)
                {
                    string playerId = connection.ToString();
                    ulong ulSteamID = ulong.Parse(playerId);
                    CSteamID steamIDFriend = new CSteamID(ulSteamID);
                    string playername = SteamFriends.GetFriendPersonaName(steamIDFriend);
                    UnityEngine.Debug.Log($"[YxMod] connection:{playername} - 房主：{Human.all[0].player.host.name} - 被移除的是：{netHost.name}");

                    if (playerId != NetGame.instance.server.players[NetGame.instance.server.players.Count-1].skinUserId)
                    {
                        Chat.TiShi(NetGame.instance.local, $"玩家 {playername} 在强踢你！");
                        UnityEngine.Debug.Log($"玩家 {playername} 在强踢你！");
                        return false;
                    }

                }
            }
            clone.Release();
            return true;
        }
        [HarmonyPatch(typeof(NetGame), "OnServerReceive")]
        [HarmonyPrefix]
        public static bool Prefix_OnServerReceive(NetHost client, NetStream stream)
        {
            try
            {
                if (!NetGame.isServer || client == null || stream == null)
                {
                    return true;
                }

                // 只读取消息ID用于判定，不破坏原始流
                NetStream clone = NetStream.AllocStream(stream);
                NetMsgId netMsgId = clone.ReadMsgId();
                clone.Release();

                if (HeiMingDan.Enabled && netMsgId == NetMsgId.AddPlayer)
                {
                    string steamID = client.connection != null ? client.connection.ToString() : null;
                    string playerName = client.name ?? "玩家";
                    if (!string.IsNullOrEmpty(steamID) && HeiMingDan.ShouldBlockPlayerJoin(steamID, playerName))
                    {
                        NetGame.instance.Kick(client);
                        return false;
                    }
                }
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning($"[YxMod] Prefix_OnServerReceive failed: {ex}");
            }
            return true;
        }

        [HarmonyPatch(typeof(NetSceneManager), "EnterCheckpoint")]
        [HarmonyPrefix]
        public static bool Prefix_NetSceneManagerEnterCheckpoint()
        {
            NetSceneManager manager = NetSceneManager.instance;
            if (manager == null)
            {
                return false;
            }

            NetIdentity identity = NetSceneManagerIdentityField?.GetValue(manager) as NetIdentity;
            if (identity == null)
            {
                LogCheckpointNetGuard("NetSceneManager identity is null");
                return false;
            }

            NetScope scope = NetIdentityScopeField?.GetValue(identity) as NetScope;
            if (scope == null)
            {
                scope = identity.GetComponentInParent<NetScope>();
                if (scope != null && NetIdentityScopeField != null)
                {
                    NetIdentityScopeField.SetValue(identity, scope);
                }
            }

            if (scope == null)
            {
                LogCheckpointNetGuard("NetSceneManager identity has no NetScope");
                return false;
            }

            return true;
        }

        private static void LogCheckpointNetGuard(string message)
        {
            float now = Time.unscaledTime;
            if (now - lastCheckpointNetGuardLogTime < 5f)
            {
                return;
            }

            lastCheckpointNetGuardLogTime = now;
            UnityEngine.Debug.LogWarning("[YxMod] 跳过异常检查点网络同步: " + message);
        }

        [HarmonyPatch(typeof(CollisionSensor), "OnJointBreak")]
        [HarmonyPrefix]
        public static bool Prefix_CollisionSensor_OnJointBreak(CollisionSensor __instance, float breakForce)
        {
            if (!IsSafeForceIncidentDetectionEnabled())
            {
                return true;
            }

            if (__instance == null)
            {
                return true;
            }

            if (breakForce < SafeForceJointBreakThreshold)
            {
                return true;
            }

            try
            {
                __instance.ReleaseGrab(0f);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[YxMod] SafeForce ReleaseGrab failed: " + ex.Message);
            }

            RegisterSafeForceIncident(__instance.human, "joint break " + breakForce.ToString("0"));
            return false;
        }

        [HarmonyPatch(typeof(SafeForces), "SafeAddForce")]
        [HarmonyPrefix]
        public static bool SafeAddForce(Rigidbody body, ref Vector3 force)
        {
            if (body == null)
            {
                return !IsSafeForceIncidentDetectionEnabled();
            }

            Human componentInParent = body.GetComponentInParent<Human>();
            if ((object)componentInParent != null && humans.TryGetValue(componentInParent, out var value) && value.scale != 1f)
            {
                force *= Mathf.Pow(value.scale, 1f);
            }

            if (!IsSafeForceIncidentDetectionEnabled())
            {
                return true;
            }

            if (IsBadForce(force, 2.5E+11f))
            {
                StabilizeInvalidBody(body);
                RegisterSafeForceIncident(componentInParent, "bad force");
                return false;
            }

            return true;
        }

        [HarmonyPatch(typeof(SafeForces), "SafeAddForceAtPosition")]
        [HarmonyPrefix]
        public static bool SafeAddForceAtPosition(Rigidbody body, ref Vector3 force, ref Vector3 position)
        {
            if (!IsSafeForceIncidentDetectionEnabled())
            {
                return true;
            }

            if (body == null)
            {
                return false;
            }

            Human componentInParent = body.GetComponentInParent<Human>();
            if (IsBadForce(force, 2.5E+11f) || IsBadForce(position, 2.5E+11f))
            {
                StabilizeInvalidBody(body);
                RegisterSafeForceIncident(componentInParent, "bad force at position");
                return false;
            }

            return true;
        }

        [HarmonyPatch(typeof(SafeForces), "SafeAddTorque")]
        [HarmonyPrefix]
        public static bool SafeAddTorque(Rigidbody body, ref Vector3 torque)
        {
            if (!IsSafeForceIncidentDetectionEnabled())
            {
                return true;
            }

            if (body == null)
            {
                return false;
            }

            Human componentInParent = body.GetComponentInParent<Human>();
            if (IsBadForce(torque, 1E+10f))
            {
                StabilizeInvalidBody(body);
                RegisterSafeForceIncident(componentInParent, "bad torque");
                return false;
            }

            return true;
        }

        [HarmonyPatch(typeof(ConstantAccelerationControl), "Solve")]
        [HarmonyPrefix]
        public static bool Prefix_ConstantAccelerationControl_Solve(ref Vector3 offset, ref Vector3 velocity, ref float maxAcceleration, ref float deadZone, ref Vector3 __result)
        {
            if (!safeForceGuardEnabled)
            {
                return true;
            }

            if (IsBadForce(offset, 1E+10f) ||
                IsBadForce(velocity, 2.5E+11f) ||
                IsBadScalar(maxAcceleration, 1E+8f) ||
                IsBadScalar(deadZone, 1E+8f) ||
                maxAcceleration <= 1E-05f ||
                deadZone <= 1E-05f)
            {
                __result = Vector3.zero;
                LogSafeForceSolverGuard("Solve bad input");
                return false;
            }

            return true;
        }

        [HarmonyPatch(typeof(ConstantAccelerationControl), "Solve")]
        [HarmonyPostfix]
        public static void Postfix_ConstantAccelerationControl_Solve(ref Vector3 __result)
        {
            if (!safeForceGuardEnabled)
            {
                return;
            }

            if (IsBadForce(__result, 2.5E+11f))
            {
                __result = Vector3.zero;
                LogSafeForceSolverGuard("Solve bad result");
            }
        }

        [HarmonyPatch(typeof(ConstantAccelerationControl), "AccelerationFromTime")]
        [HarmonyPrefix]
        public static bool Prefix_ConstantAccelerationControl_AccelerationFromTime(float v, float x, float t, ref float __result)
        {
            if (!safeForceGuardEnabled)
            {
                return true;
            }

            if (IsBadScalar(v, 1E+8f) || IsBadScalar(x, 1E+8f) || IsBadScalar(t, 1E+8f) || Mathf.Abs(t) <= 1E-08f)
            {
                LogSafeForceSolverGuard("AccelerationFromTime bad input");
                __result = 0f;
                return false;
            }

            return true;
        }

        [HarmonyPatch(typeof(ConstantAccelerationControl), "AccelerationFromTime")]
        [HarmonyPostfix]
        public static void Postfix_ConstantAccelerationControl_AccelerationFromTime(ref float __result)
        {
            if (!safeForceGuardEnabled)
            {
                return;
            }

            if (IsBadScalar(__result, 1E+8f))
            {
                LogSafeForceSolverGuard("AccelerationFromTime bad result");
                __result = 0f;
            }
        }

        private static bool IsBadScalar(float value, float maxAbs)
        {
            return float.IsNaN(value) || float.IsInfinity(value) || Mathf.Abs(value) > maxAbs;
        }

        private static bool IsBadForce(Vector3 value, float maxSqrMagnitude)
        {
            return float.IsNaN(value.x) ||
                   float.IsNaN(value.y) ||
                   float.IsNaN(value.z) ||
                   float.IsInfinity(value.x) ||
                   float.IsInfinity(value.y) ||
                   float.IsInfinity(value.z) ||
                   value.sqrMagnitude > maxSqrMagnitude;
        }

        private static void LogSafeForceSolverGuard(string message)
        {
            float now = Time.unscaledTime;
            if (now - lastSafeForceSolverGuardLogTime < SafeForceSolverLogCooldownSeconds)
            {
                return;
            }

            lastSafeForceSolverGuardLogTime = now;
            UnityEngine.Debug.LogWarning("[YxMod] 安全Force已拦截异常加速度求解: " + message);
        }

        private static void StabilizeInvalidBody(Rigidbody body)
        {
            if (body == null)
            {
                return;
            }

            if (!body.isKinematic && IsBadForce(body.velocity, 2.5E+11f))
            {
                body.velocity = Vector3.zero;
            }

            if (!body.isKinematic && IsBadForce(body.angularVelocity, 1E+10f))
            {
                body.angularVelocity = Vector3.zero;
            }
        }

        public static void CheckHumanRagdollGuard(Human human)
        {
            if (!IsSafeForceIncidentDetectionEnabled() || human == null || human.rigidbodies == null || human.ragdoll == null)
            {
                return;
            }

            if (human.state == HumanState.Dead || human.state == HumanState.Spawning)
            {
                return;
            }

            SafeForceHumanState state = GetSafeForceHumanState(human);
            float now = Time.unscaledTime;
            if (now < state.nextStretchCheckTime)
            {
                return;
            }

            state.nextStretchCheckTime = now + SafeForceStretchCheckIntervalSeconds;
            float maxDistanceSqr;
            if (IsHumanRagdollStretched(human, out maxDistanceSqr))
            {
                RegisterSafeForceIncident(human, "ragdoll stretch " + Mathf.Sqrt(maxDistanceSqr).ToString("0.0"));
            }
        }

        private static void RegisterSafeForceIncident(Human human, string reason)
        {
            if (!IsSafeForceIncidentDetectionEnabled() || human == null)
            {
                return;
            }

            SafeForceHumanState state = GetSafeForceHumanState(human);
            float now = Time.unscaledTime;
            if (now - state.incidentWindowStart > SafeForceIncidentWindowSeconds)
            {
                state.incidentWindowStart = now;
                state.incidentCount = 0;
            }

            state.incidentCount++;
            if (state.incidentCount < SafeForceIncidentLimit || now - state.lastNormalizeTime < SafeForceNormalizeCooldownSeconds)
            {
                return;
            }

            state.incidentCount = 0;
            state.incidentWindowStart = now;
            state.lastNormalizeTime = now;
            if (safeForceHeadRescueEnabled && (NetGame.isServer || NetGame.isLocal))
            {
                RescueStretchedHumanOnHostHead(human, reason);
            }
            else
            {
                NormalizeHumanRagdoll(human, reason);
            }
        }

        private static SafeForceHumanState GetSafeForceHumanState(Human human)
        {
            CleanupSafeForceHumanStates();

            SafeForceHumanState state;
            if (!safeForceHumanStates.TryGetValue(human, out state))
            {
                state = new SafeForceHumanState
                {
                    incidentWindowStart = Time.unscaledTime
                };
                safeForceHumanStates[human] = state;
            }

            return state;
        }

        private static void CleanupSafeForceHumanStates()
        {
            float now = Time.unscaledTime;
            if (now - lastSafeForceStateCleanupTime < 10f)
            {
                return;
            }

            lastSafeForceStateCleanupTime = now;
            List<Human> deadKeys = null;
            foreach (KeyValuePair<Human, SafeForceHumanState> entry in safeForceHumanStates)
            {
                if (entry.Key == null)
                {
                    if (deadKeys == null)
                    {
                        deadKeys = new List<Human>();
                    }
                    deadKeys.Add(entry.Key);
                }
            }

            if (deadKeys == null)
            {
                return;
            }

            for (int i = 0; i < deadKeys.Count; i++)
            {
                safeForceHumanStates.Remove(deadKeys[i]);
            }
        }

        private static bool IsHumanRagdollStretched(Human human, out float maxDistanceSqr)
        {
            maxDistanceSqr = 0f;
            Vector3 center;
            if (!TryGetHumanCenter(human, out center))
            {
                return false;
            }

            float limit = GetSafeForceStretchDistance(human);
            float limitSqr = limit * limit;
            Rigidbody[] rigidbodies = human.rigidbodies;
            for (int i = 0; i < rigidbodies.Length; i++)
            {
                Rigidbody rb = rigidbodies[i];
                if (rb == null)
                {
                    continue;
                }

                if (IsBadForce(rb.position, 1E+10f) || IsBadForce(rb.velocity, 2.5E+11f) || IsBadForce(rb.angularVelocity, 1E+10f))
                {
                    maxDistanceSqr = limitSqr;
                    return true;
                }

                float distanceSqr = (rb.position - center).sqrMagnitude;
                if (distanceSqr > maxDistanceSqr)
                {
                    maxDistanceSqr = distanceSqr;
                }

                if (distanceSqr > limitSqr)
                {
                    return true;
                }
            }

            return false;
        }

        private static void NormalizeHumanRagdoll(Human human, string reason)
        {
            try
            {
                if (human == null || human.rigidbodies == null || human.rigidbodies.Length == 0)
                {
                    return;
                }

                Vector3 center;
                if (!TryGetHumanCenter(human, out center))
                {
                    center = human.transform.position;
                }

                float limit = GetSafeForceStretchDistance(human);
                float limitSqr = limit * limit;
                float clampDistance = Mathf.Max(3f, limit * 0.35f);

                human.ReleaseGrab(0.25f);
                Rigidbody[] rigidbodies = human.rigidbodies;
                for (int i = 0; i < rigidbodies.Length; i++)
                {
                    Rigidbody rb = rigidbodies[i];
                    if (rb == null)
                    {
                        continue;
                    }

                    rb.isKinematic = false;
                    rb.useGravity = true;
                    rb.detectCollisions = true;

                    Vector3 offset = rb.position - center;
                    if (IsBadForce(rb.position, 1E+10f) || IsBadForce(offset, 1E+10f))
                    {
                        rb.position = center + Vector3.up * 0.1f;
                    }
                    else if (offset.sqrMagnitude > limitSqr)
                    {
                        rb.position = center + Vector3.ClampMagnitude(offset, clampDistance);
                    }

                    rb.velocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                    rb.WakeUp();
                }

                human.controls.leftGrab = false;
                human.controls.rightGrab = false;
                human.hasGrabbed = false;
                human.isClimbing = false;
                human.jump = false;
                human.unconsciousTime = 0f;
                human.wakeUpTime = 0f;
                if (human.state != HumanState.Dead && human.state != HumanState.Spawning)
                {
                    human.state = HumanState.Fall;
                }

                HumanStateExt.RestoreGameplayDrag(human);
                human.ragdoll?.ReleaseHeavyArms();
                human.Reset();
                UnityEngine.Debug.LogWarning("[YxMod] 安全Force保护已恢复拉丝玩家: " + GetSafeForceHumanName(human) + " (" + reason + ")");
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("[YxMod] 安全Force恢复玩家失败: " + ex.Message);
            }
        }

        private static void RescueStretchedHumanOnHostHead(Human human, string reason)
        {
            if (!(NetGame.isServer || NetGame.isLocal))
            {
                return;
            }

            if (human == null || human.rigidbodies == null || human.rigidbodies.Length == 0)
            {
                return;
            }

            Human hostHuman = ResolveSafeForceHostHuman();
            if (hostHuman == null || hostHuman.rigidbodies == null || hostHuman.rigidbodies.Length == 0)
            {
                return;
            }

            if (human == hostHuman)
            {
                NormalizeHumanRagdoll(human, reason);
                return;
            }

            if (safeForceHeadRescueHumans.Contains(human))
            {
                return;
            }

            if (instance != null)
            {
                instance.StartCoroutine(SafeForceHeadRescueCoroutine(human, hostHuman, reason));
                return;
            }

            PrepareHumanForSafeForceHeadRescue(human);
            SnapHumanToHostHuman(human, hostHuman, GetSafeForceDropOffset(hostHuman), false);
            RestoreHumanAfterSafeForceHeadRescue(human);
            UnityEngine.Debug.LogWarning("[YxMod] 安全Force自动拉丝救援完成: " + GetSafeForceHumanName(human) + " (" + reason + ")");
        }

        private static IEnumerator SafeForceHeadRescueCoroutine(Human human, Human hostHuman, string reason)
        {
            safeForceHeadRescueHumans.Add(human);

            try
            {
                PrepareHumanForSafeForceHeadRescue(human);
                NormalizeHumanRagdoll(human, reason);

                for (int frame = 0; frame < SafeForceHeadRescueHoldFrames; frame++)
                {
                    if (human == null || hostHuman == null)
                    {
                        yield break;
                    }

                    SnapHumanToHostHuman(human, hostHuman, Vector3.up * SafeForceHeadRescueLift, true);
                    yield return new WaitForFixedUpdate();
                }

                Vector3 dropOffset = GetSafeForceDropOffset(hostHuman);
                SnapHumanToHostHuman(human, hostHuman, dropOffset, false);
                RestoreHumanAfterSafeForceHeadRescue(human);

                yield return new WaitForFixedUpdate();

                if (human != null && hostHuman != null)
                {
                    SnapHumanToHostHuman(human, hostHuman, dropOffset, false);
                    RestoreHumanAfterSafeForceHeadRescue(human);
                    UnityEngine.Debug.LogWarning("[YxMod] 安全Force自动拉丝救援完成: " + GetSafeForceHumanName(human) + " (" + reason + ")");
                }
            }
            finally
            {
                safeForceHeadRescueHumans.Remove(human);
            }
        }

        private static void PrepareHumanForSafeForceHeadRescue(Human human)
        {
            if (human == null)
            {
                return;
            }

            try
            {
                human.ReleaseGrab(0f);
            }
            catch { }

            try
            {
                YxMod.QuXiaoGuaJian(human);
                YxMod.QuXiaoQianShou(human);
                YxMod.QuXiaoQinQin(human);
            }
            catch { }

            try
            {
                YxMod.ReleaseLeftWebs(human);
                YxMod.ReleaseRightWebs(human);
            }
            catch { }

            try
            {
                if (human.ragdoll != null)
                {
                    SpringJoint[] joints = human.ragdoll.GetComponentsInChildren<SpringJoint>();
                    for (int i = 0; i < joints.Length; i++)
                    {
                        if (joints[i] != null)
                        {
                            UnityEngine.Object.Destroy(joints[i]);
                        }
                    }
                }
            }
            catch { }

            try
            {
                HumanStateExt ext = human.GetExt();
                ext.Webs.Clear();
                ext.ntp = false;
                ext.ntp_human = null;
                ext.ntp_Offset = Vector3.zero;
                ext.ntp_FormationOffset = Vector3.zero;
                ext.ntp_UseFormationOffset = false;
                ext.bei_human = null;
            }
            catch { }
        }

        private static void SnapHumanToHostHuman(Human human, Human hostHuman, Vector3 offset, bool keepKinematic)
        {
            if (human == null || hostHuman == null || human.rigidbodies == null || hostHuman.rigidbodies == null)
            {
                return;
            }

            Vector3 fallback = GetSafeForceHumanAnchor(hostHuman);
            Rigidbody[] targetBodies = human.rigidbodies;
            Rigidbody[] hostBodies = hostHuman.rigidbodies;

            for (int i = 0; i < targetBodies.Length; i++)
            {
                Rigidbody rb = targetBodies[i];
                if (rb == null)
                {
                    continue;
                }

                Rigidbody anchor = i < hostBodies.Length ? hostBodies[i] : null;
                Vector3 anchorPosition = fallback;
                Quaternion anchorRotation = Quaternion.identity;
                Vector3 anchorVelocity = Vector3.zero;

                if (anchor != null && !IsBadForce(anchor.position, 1E+10f))
                {
                    anchorPosition = anchor.position;
                    anchorVelocity = IsBadForce(anchor.velocity, 2.5E+11f) ? Vector3.zero : anchor.velocity;
                    if (!IsBadQuaternion(anchor.rotation))
                    {
                        anchorRotation = anchor.rotation;
                    }
                }

                rb.isKinematic = keepKinematic;
                rb.useGravity = !keepKinematic;
                rb.detectCollisions = !keepKinematic;
                rb.position = anchorPosition + offset;
                rb.rotation = anchorRotation;
                rb.velocity = keepKinematic ? anchorVelocity : Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.WakeUp();
            }

            human.transform.position = fallback + offset;
        }

        private static void RestoreHumanAfterSafeForceHeadRescue(Human human)
        {
            if (human == null || human.rigidbodies == null)
            {
                return;
            }

            for (int i = 0; i < human.rigidbodies.Length; i++)
            {
                Rigidbody rb = human.rigidbodies[i];
                if (rb == null)
                {
                    continue;
                }

                rb.isKinematic = false;
                rb.useGravity = true;
                rb.detectCollisions = true;
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.WakeUp();
            }

            if (human.controls != null)
            {
                human.controls.leftGrab = false;
                human.controls.rightGrab = false;
                human.controls.shootingFirework = false;
            }

            human.hasGrabbed = false;
            human.isClimbing = false;
            human.jump = false;
            human.unconsciousTime = 0f;
            human.wakeUpTime = 0f;
            if (human.state != HumanState.Dead && human.state != HumanState.Spawning)
            {
                human.state = HumanState.Fall;
            }

            HumanStateExt.RestoreGameplayDrag(human);
            human.ragdoll?.ReleaseHeavyArms();
            human.Reset();
        }

        private static Vector3 GetSafeForceDropOffset(Human hostHuman)
        {
            Vector3 side = Vector3.right;
            if (hostHuman != null && hostHuman.transform != null && !IsBadForce(hostHuman.transform.right, 1E+6f) && hostHuman.transform.right.sqrMagnitude > 0.1f)
            {
                side = hostHuman.transform.right.normalized;
            }

            return side * SafeForceHeadRescueDropSide + Vector3.up * SafeForceHeadRescueDropUp;
        }

        private static Vector3 GetSafeForceHumanAnchor(Human human)
        {
            if (human != null && human.ragdoll != null && human.ragdoll.partBall != null && human.ragdoll.partBall.rigidbody != null && !IsBadForce(human.ragdoll.partBall.rigidbody.position, 1E+10f))
            {
                return human.ragdoll.partBall.rigidbody.position;
            }

            if (human != null && !IsBadForce(human.transform.position, 1E+10f))
            {
                return human.transform.position;
            }

            return Vector3.zero;
        }

        private static Human ResolveSafeForceHostHuman()
        {
            try
            {
                if (NetGame.instance != null && NetGame.instance.server != null && NetGame.instance.server.players != null && NetGame.instance.server.players.Count > 0)
                {
                    Human human = NetGame.instance.server.players[0].human;
                    if (human != null)
                    {
                        return human;
                    }
                }

                if (NetGame.instance != null && NetGame.instance.local != null && NetGame.instance.local.players != null && NetGame.instance.local.players.Count > 0)
                {
                    Human human = NetGame.instance.local.players[0].human;
                    if (human != null)
                    {
                        return human;
                    }
                }
            }
            catch { }

            return Human.Localplayer;
        }

        private static bool IsBadQuaternion(Quaternion value)
        {
            if (float.IsNaN(value.x) || float.IsInfinity(value.x) ||
                float.IsNaN(value.y) || float.IsInfinity(value.y) ||
                float.IsNaN(value.z) || float.IsInfinity(value.z) ||
                float.IsNaN(value.w) || float.IsInfinity(value.w))
            {
                return true;
            }

            float sqrMagnitude = value.x * value.x + value.y * value.y + value.z * value.z + value.w * value.w;
            return sqrMagnitude < 0.5f || sqrMagnitude > 1.5f;
        }

        private static bool TryGetHumanCenter(Human human, out Vector3 center)
        {
            center = Vector3.zero;
            if (human == null)
            {
                return false;
            }

            if (human.ragdoll != null && human.ragdoll.partBall != null && human.ragdoll.partBall.rigidbody != null)
            {
                center = human.ragdoll.partBall.rigidbody.position;
                return !IsBadForce(center, 1E+10f);
            }

            center = human.transform.position;
            return !IsBadForce(center, 1E+10f);
        }

        private static float GetSafeForceStretchDistance(Human human)
        {
            float scale = 1f;
            HumanAttribute attribute;
            if (human != null && humans.TryGetValue(human, out attribute) && attribute != null)
            {
                scale = Mathf.Max(1f, attribute.scale);
            }

            return SafeForceBaseStretchDistance * scale;
        }

        private static string GetSafeForceHumanName(Human human)
        {
            try
            {
                return human?.player?.host?.name ?? human?.name ?? "玩家";
            }
            catch
            {
                return human != null ? human.name : "玩家";
            }
        }

        [HarmonyPatch(typeof(MultiplayerSelectLobbyMenu), "RebindList")]
        [HarmonyPrefix]
        public static bool RebindList(MultiplayerSelectLobbyMenu __instance)
        {
            if (!noDelay)
            {
                return true;
            }
            Dialogs.ShowListGamesProgress();
            __instance.StartCoroutine(DelayedOnlineScreen(__instance));
            return false;
        }

        public static IEnumerator DelayedOnlineScreen(MultiplayerSelectLobbyMenu __instance)
        {
            NetGame.instance.transport.ListLobbies(delegate (List<NetTransport.ILobbyEntry> i)
            {
                Utils.OnLobbiesListed.Invoke(__instance, new object[1] { i });
            });
            yield break;
        }

        [HarmonyPatch(typeof(App), "CancelConnect")]
        [HarmonyPrefix]
        public static bool CancelConnect()
        {
            if (!noDelay)
            {
                return true;
            }
            lock (App.stateLock)
            {
                if (App.state == AppSate.ClientJoin)
                {
                    NetGame.instance.LeaveGame();
                    Utils.EnterMenu.Invoke(App.instance, Array.Empty<object>());
                    MenuSystem.instance.HideMenus();
                    App.instance.StartCoroutine(DelayedCancelConnect());
                }
            }
            return false;
        }

        public static IEnumerator DelayedCancelConnect()
        {
            Utils.FinishCancelConnect.Invoke(App.instance, Array.Empty<object>());
            NetTransportSteam.RemoveOldPackets();
            yield break;
        }

        [HarmonyPatch(typeof(NetGame), "OnHelo")]
        [HarmonyPostfix]
        public static void OnHelo()
        {
            skinFixed = false;
        }

        [HarmonyPatch(typeof(App), "OnHostGameSuccess")]
        [HarmonyPostfix]
        public static void OnHostGameSuccess()
        {
            skinFixed = false;
        }

        [HarmonyPatch(typeof(Game), nameof(Game.BeforeLoad))]
        [HarmonyPrefix]
        public static void BeforeLoad_Prefix()
        {
            YxModDll.Mod.WorkshopMediaCuller.PrepareBeforeLevelLoad();
            YxModDll.Mod.MapLoadJoinGuard.StartBlockBeforeLevelLoad();
        }

        public IEnumerator OnReceiveSkinCoroutine(NetPlayer player)
        {
            yield return new WaitForSeconds(2f);
            if (player.skin == null)
            {
                player.skin = RagdollPresetMetadata.LoadNetSkin(player.localCoopIndex, player.skinUserId);
            }
            if (player.skin != null)
            {
                player.ApplyPreset(player.skin);
            }
            Shell.Print($"Applying {player.host.name} ({player.skin != null})");
        }

        [HarmonyPatch(typeof(Dialogs), "ShowLoadLevelProgress")]
        [HarmonyPrefix]
        public static bool ShowLoadLevelProgress()
        {
            if (!loadingPreview)
            {
                return true;
            }
            MenuCameraEffects.FadeFromBlack(0.02f);
            DialogOverlay.Show(0f, showProgress: true, Dialogs.T("TUTORIAL/LOADING"), null, null, null);
            return false;
        }


        //[HarmonyPatch(typeof(NetSignal), "Process")]
        //[HarmonyTranspiler]
        //public static IEnumerable<CodeInstruction> ProcessPatch(IEnumerable<CodeInstruction> instructions)
        //{
        //    return Transpilers.MethodReplacer(instructions, (MethodBase)Utils.Method<UnityEngine.Debug>("LogError", new Type[1] { typeof(object) }), (MethodBase)Utils.Method<FeatureManager>("LogErrorReplace"));
        //}
        [HarmonyPatch(typeof(NetPlayer), "ReceiveMove")]
        [HarmonyTranspiler]
        public static IEnumerable<CodeInstruction> ReceiveMovePatch(IEnumerable<CodeInstruction> instructions)
        {
            return Transpilers.MethodReplacer(
                instructions,
                AccessTools.Method(typeof(UnityEngine.Debug), "LogError", new[] { typeof(object) }),
                AccessTools.Method(typeof(FeatureManager), nameof(LogErrorReplace))
            );
        }
        static readonly FieldInfo inputDeviceChangeField = AccessTools.Field(typeof(MenuSystem), "InputDeviceChange");
        [HarmonyPatch(typeof(MenuSystem), "SetInputDevice")]
        [HarmonyPrefix]
        static bool Prefix_SetInputDevice(MenuSystem __instance, MenuSystem.eInputDeviceType device)
        {
            // 跳过空事件调用
            var callback = inputDeviceChangeField?.GetValue(__instance) as Action<MenuSystem.eInputDeviceType>;

            if (callback == null)
            {
                //UnityEngine.Debug.Log("[YxMod]Patch: InputDeviceChange is null, skipping SetInputDevice.");
                return false; // 跳过原方法，避免空指针
            }
            return true; 
        }

        public static void LogErrorReplace(string s)
        {
        }
        internal static void TryInitAutoClimb()
        {
            if (autoClimb)
            {
                climbState = 0;
                Vector3 vector = (Human.Localplayer.ragdoll.partLeftHand.transform.position - Human.Localplayer.ragdoll.partRightHand.transform.position).ZeroY();
                float num = Mathf.Atan2(vector.x, vector.z) * 57.29578f;
                Human.Localplayer.controls.cameraYawAngle =
                    ((Human.Localplayer.controls.cameraYawAngle - num) % 360f < 180f)
                        ? (num + 90f)
                        : (num - 90f);
            }
        }
        [HarmonyPatch(typeof(MenuCameraEffects), nameof(MenuCameraEffects.SetupViewports))]
        [HarmonyPrefix]
        static bool Prefix_SetupViewports(MenuCameraEffects __instance)
        {
            if (!UI_SheZhi.splitScreenEnabled)
            {
                return false; 
            }
            // 分屏开时走原方法
            return true;
        }
        [HarmonyPatch(typeof(RagdollCustomization), "AllowPaint", MethodType.Getter)]
        [HarmonyPostfix]
        public static void AllowPaint(ref bool __result)
        {
            __result = true;
        }

        [HarmonyPatch(typeof(SignalDistance), "Update")]
        [HarmonyPrefix]
        static bool Prefix_Update(HumanAPI.SignalDistance __instance)
        {
            // 检查 transform1, transform2 和 distance 是否为空
            if (__instance.transform1 == null || __instance.transform2 == null || __instance.distance == null)
            {
                //UnityEngine.Debug.LogWarning("One or more required references are null in SignalDistance.");
                return false; // 返回 false 表示跳过原本的 Update 方法
            }

            // 如果没有空引用，继续执行原 Update 方法
            return true;
        }
        //[HarmonyPatch(typeof(Multiplayer.NetTransportSteam), "ReadPackets")]
        //[HarmonyFinalizer]
        //static Exception ReadPackets_Finalizer(Exception __exception)
        //{
        //    if (__exception is ArgumentException)
        //    {
        //        UnityEngine.Debug.Log("ReadPackets_Finalizer 补丁触发");
        //        UnityEngine.Debug.LogError("[HarmonyFix] ReadPackets Array.Copy overflow prevented: " + __exception);
        //        return null;
        //    }

        //    return __exception;
        //}
    }
}

