using HumanAPI;
using Multiplayer;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using YxModDll.Mod.Features;



namespace YxModDll.Mod
{
    internal class UI_WuTi
    {
        private static Vector2 wuti_scrollPosition;
        private static Vector2 thing_scrollPosition;

        private static int wutilist_kuan = 200;
        public static int wutiID = 0;
        public static bool rigidbodyShow;

        private static readonly HashSet<string> ExcludedBodyParts = new HashSet<string>
        {
            "Hips", "Waist", "Chest", "Head",
            "LeftArm", "LeftForearm", "LeftHand",
            "RightArm", "RightForearm", "RightHand",
            "LeftThigh", "LeftLeg", "LeftFoot",
            "RightThigh", "RightLeg", "RightFoot",
            "Balls", "Ball"
        };

        private const string COPY_PREFIX = "[复制]";
        private static int copyCounter = 0;
        private static uint nextIdentityId = 10000;

        public static bool isInitialized = false;
        public static bool needsManualRefresh = true;

        private class MovableObjectInfo
        {
            public Rigidbody rb;
            public string name;
            public Vector3 position;
            public Vector3 initialPosition; 
            public Quaternion initialRotation;
            public float mass;
            public bool isKinematic;
            public bool isStatic;
            public bool showDetails; 
            public Texture2D thumbnail; 
            public float distanceToPlayer; 
            public int chainIndex = -1; 
            public bool isCopy; 
            public GameObject originalSource; 
            public NetBody netBody; 
            public NetIdentity netIdentity; 
        }

        private static List<MovableObjectInfo> movableObjects = new List<MovableObjectInfo>();
        private static readonly List<MovableObjectInfo> staleObjects = new List<MovableObjectInfo>();

        private static Level currentLevel;

        private static Camera thumbnailCamera;
        private const int THUMBNAIL_SIZE = 64;

        private static Level GetCurrentLevel()
        {
            if (currentLevel == null)
            {
                currentLevel = UnityEngine.Object.FindObjectOfType<Level>();
            }
            return currentLevel;
        }

        private static Vector3 GetPlayerPosition()
        {
            try
            {
                if (NetGame.instance != null &&
                    NetGame.instance.local != null &&
                    NetGame.instance.local.players != null &&
                    NetGame.instance.local.players.Count > 0 &&
                    NetGame.instance.local.players[0] != null &&
                    NetGame.instance.local.players[0].human != null)
                {
                    return NetGame.instance.local.players[0].human.transform.position;
                }
            }
            catch (Exception e)
            {
                Debug.LogError($"获取玩家位置失败: {e.Message}");
            }

            return Vector3.zero;
        }

        public static void CreatUI()
        {
            GUILayout.Space(5);
            UI.CreatFenGeXian();
            GUILayout.Space(5);

            GUILayout.BeginHorizontal();

            if (GUILayout.Button(ColorfulSpeek.colorshows(UI.TranslateButtonText("刷新物体列表")), UI.styleButton(), GUILayout.Height(30)))
            {
                RefreshMovableObjects();
            }

            GUI.color = Color.cyan;
            if (GUILayout.Button(ColorfulSpeek.colorshows(UI.TranslateButtonText("生成缩略图")), UI.styleButton(), GUILayout.Height(30)))
            {
                GenerateAllThumbnails();
            }
            GUI.color = Color.white;

            GUI.color = Color.yellow;
            if (GUILayout.Button(ColorfulSpeek.colorshows(UI.TranslateButtonText("更新位置和排序")), UI.styleButton(), GUILayout.Height(30)))
            {
                UpdateObjectsPositionAndDistance();
                SortObjectsByDistance();
                //Debug.Log("已更新物体位置和排序");
            }
            GUI.color = Color.white;

            rigidbodyShow = GUILayout.Toggle(rigidbodyShow, "显示物体列表", GUILayout.Height(30));
            GUILayout.EndHorizontal();

            if (needsManualRefresh || !isInitialized)
            {
                GUILayout.Label("当前关卡物体列表未加载，点击上方“刷新物体列表”后才会扫描全部物体。", UI.SetLabelStyle_JuZhong());
            }

            if (rigidbodyShow)
            {
                DisplayObjectsList();
            }
        }

        private static bool ShouldExcludeObject(GameObject obj)
        {
            if (ExcludedBodyParts.Contains(obj.name))
                return true;

            if (obj.transform.parent != null && ExcludedBodyParts.Contains(obj.transform.parent.name))
                return true;

            if (obj.GetComponent<SkinnedMeshRenderer>() != null)
            {
                return true;
            }

            return false;
        }

        private static void DestroyThumbnail(Texture2D thumbnail)
        {
            if (thumbnail != null)
            {
                UnityEngine.Object.Destroy(thumbnail);
            }
        }

        private static void ClearMovableObjects(bool destroyThumbnails)
        {
            if (destroyThumbnails)
            {
                for (int i = 0; i < movableObjects.Count; i++)
                {
                    DestroyThumbnail(movableObjects[i].thumbnail);
                    movableObjects[i].thumbnail = null;
                }
            }

            movableObjects.Clear();
        }

        public static void OnLevelChanged()
        {
            currentLevel = null;
            isInitialized = false;
            needsManualRefresh = true;
            ClearMovableObjects(true);
        }

        private static MovableObjectInfo FindMovableObject(Rigidbody rb)
        {
            for (int i = 0; i < movableObjects.Count; i++)
            {
                if (movableObjects[i].rb == rb)
                {
                    return movableObjects[i];
                }
            }

            return null;
        }

        public static void RefreshMovableObjects()
        {
            Level level = GetCurrentLevel();
            if (level == null || level.chains == null)
            {
                Debug.LogError("无法获取Level实例或chains列表");
                return;
            }

            if (!isInitialized)
            {
                ClearMovableObjects(true);
            }

            Vector3 playerPos = GetPlayerPosition();
            needsManualRefresh = false;

            for (int i = 0; i < level.chains.Count; i++)
            {
                var chain = level.chains[i];
                if (chain == null || chain.Length == 0) continue;

                Rigidbody rb = chain[0]; 
                if (rb == null || rb.gameObject == null) continue;

                if (ShouldExcludeObject(rb.gameObject)) continue;

                if (rb.isKinematic || rb.gameObject.isStatic) continue;

                float distance = Vector3.Distance(playerPos, rb.transform.position);

                NetBody netBody = rb.gameObject.GetComponent<NetBody>();
                NetIdentity netIdentity = rb.gameObject.GetComponent<NetIdentity>();

                var existingObj = FindMovableObject(rb);

                if (existingObj != null)
                {
                    existingObj.position = rb.transform.position;
                    existingObj.distanceToPlayer = distance;
                }
                else
                {
                    var objInfo = new MovableObjectInfo
                    {
                        rb = rb,
                        name = rb.gameObject.name,
                        position = rb.transform.position,
                        initialPosition = rb.transform.position, 
                        initialRotation = rb.transform.rotation, 
                        mass = rb.mass,
                        isKinematic = rb.isKinematic,
                        isStatic = rb.gameObject.isStatic,
                        showDetails = false,
                        thumbnail = null,
                        distanceToPlayer = distance,
                        chainIndex = i,
                        isCopy = rb.gameObject.name.StartsWith(COPY_PREFIX),
                        originalSource = null,
                        netBody = netBody,
                        netIdentity = netIdentity
                    };

                    movableObjects.Add(objInfo);
                    //Debug.Log($"新物体 {rb.gameObject.name} 已添加到列表，初始位置: {rb.transform.position}");
                }
            }

            staleObjects.Clear();
            for (int i = 0; i < movableObjects.Count; i++)
            {
                var obj = movableObjects[i];
                if (obj.rb == null || obj.rb.gameObject == null)
                {
                    DestroyThumbnail(obj.thumbnail);
                    obj.thumbnail = null;
                    staleObjects.Add(obj);
                }
            }
            for (int i = 0; i < staleObjects.Count; i++)
            {
                movableObjects.Remove(staleObjects[i]);
            }
            staleObjects.Clear();

            SortObjectsByDistance();

            isInitialized = true;

            Debug.Log($"刷新完成，当前共有 {movableObjects.Count} 个可移动物体");

            InitializeThumbnailCamera();
        }

        private static void SortObjectsByDistance()
        {
            movableObjects.Sort((a, b) => a.distanceToPlayer.CompareTo(b.distanceToPlayer));
        }

        private static void InitializeThumbnailCamera()
        {
            if (thumbnailCamera == null)
            {
                GameObject cameraObj = new GameObject("ThumbnailCamera");
                cameraObj.hideFlags = HideFlags.HideAndDontSave;
                thumbnailCamera = cameraObj.AddComponent<Camera>();
                thumbnailCamera.enabled = false; 
                thumbnailCamera.clearFlags = CameraClearFlags.SolidColor;
                thumbnailCamera.backgroundColor = new Color(0.2f, 0.2f, 0.2f, 1f);
                thumbnailCamera.orthographic = true;
                thumbnailCamera.orthographicSize = 2f;
                thumbnailCamera.nearClipPlane = 0.1f;
                thumbnailCamera.farClipPlane = 10f;
            }
        }

        private static void GenerateAllThumbnails()
        {
            if (movableObjects.Count == 0)
            {
                //Debug.Log("没有物体可以生成缩略图");
                return;
            }

            Debug.Log($"开始为 {movableObjects.Count} 个物体生成缩略图...");

            foreach (var obj in movableObjects)
            {
                if (obj.rb != null && obj.rb.gameObject != null)
                {
                    DestroyThumbnail(obj.thumbnail);
                    obj.thumbnail = GenerateThumbnail(obj.rb.gameObject);
                }
            }

            Debug.Log("缩略图生成完成");
        }

        private static Texture2D GenerateThumbnail(GameObject obj)
        {
            RenderTexture rt = null;
            RenderTexture previousActive = RenderTexture.active;

            try
            {
                if (obj == null) return null;

                Renderer[] renderers = obj.GetComponentsInChildren<Renderer>();
                if (renderers.Length == 0) return null;

                Bounds bounds = renderers[0].bounds;
                foreach (var renderer in renderers)
                {
                    bounds.Encapsulate(renderer.bounds);
                }

                float size = bounds.size.magnitude;
                thumbnailCamera.orthographicSize = size * 0.6f;

                Vector3 cameraPos = bounds.center + new Vector3(size, size * 0.5f, size) * 1.5f;
                thumbnailCamera.transform.position = cameraPos;
                thumbnailCamera.transform.LookAt(bounds.center);

                rt = RenderTexture.GetTemporary(THUMBNAIL_SIZE, THUMBNAIL_SIZE, 24, RenderTextureFormat.ARGB32);
                thumbnailCamera.targetTexture = rt;

                thumbnailCamera.Render();

                Texture2D thumbnail = new Texture2D(THUMBNAIL_SIZE, THUMBNAIL_SIZE, TextureFormat.RGB24, false);
                RenderTexture.active = rt;
                thumbnail.ReadPixels(new Rect(0, 0, THUMBNAIL_SIZE, THUMBNAIL_SIZE), 0, 0);
                thumbnail.Apply(false, true);

                return thumbnail;
            }
            catch (Exception e)
            {
                Debug.LogError($"生成缩略图失败: {e.Message}");
                return null;
            }
            finally
            {
                thumbnailCamera.targetTexture = null;
                RenderTexture.active = previousActive;
                if (rt != null)
                {
                    RenderTexture.ReleaseTemporary(rt);
                }
            }
        }

        private static void UpdateObjectsPositionAndDistance()
        {
            Vector3 playerPos = GetPlayerPosition();

            for (int i = movableObjects.Count - 1; i >= 0; i--)
            {
                var obj = movableObjects[i];

                if (obj.rb == null || obj.rb.gameObject == null)
                {
                    DestroyThumbnail(obj.thumbnail);
                    obj.thumbnail = null;
                    movableObjects.RemoveAt(i);
                    continue;
                }

                obj.position = obj.rb.transform.position;
                obj.distanceToPlayer = Vector3.Distance(playerPos, obj.position);
            }
        }

        private static void CopyObject(MovableObjectInfo obj)
        {
            if (obj == null || obj.rb == null || obj.rb.gameObject == null) return;

            GameObject sourceObj = obj.rb.gameObject;

            GameObject newObj = UnityEngine.Object.Instantiate(sourceObj);

            copyCounter++;
            newObj.name = $"{COPY_PREFIX}{copyCounter}_{sourceObj.name}";

            Vector3 newPos = sourceObj.transform.position + Vector3.up * 2f;
            newObj.transform.position = newPos;

            newObj.transform.rotation = sourceObj.transform.rotation;

            Rigidbody newRb = newObj.GetComponent<Rigidbody>();
            if (newRb == null)
            {
                newRb = newObj.AddComponent<Rigidbody>();
            }

            newRb.mass = obj.rb.mass;
            newRb.drag = obj.rb.drag;
            newRb.angularDrag = obj.rb.angularDrag;
            newRb.useGravity = obj.rb.useGravity;
            newRb.isKinematic = obj.rb.isKinematic;
            newRb.interpolation = obj.rb.interpolation;
            newRb.collisionDetectionMode = obj.rb.collisionDetectionMode;
            newRb.constraints = obj.rb.constraints;

            NetIdentity netIdentity = newObj.GetComponent<NetIdentity>();
            if (netIdentity == null)
            {
                netIdentity = newObj.AddComponent<NetIdentity>();
            }
            netIdentity.sceneId = nextIdentityId++;

            NetBody netBody = newObj.GetComponent<NetBody>();
            if (netBody == null)
            {
                netBody = newObj.AddComponent<NetBody>();
            }

            netBody.despawnHeight = float.NegativeInfinity;
            netBody.disableSleep = true;

            netBody.syncPosition = NetBodySyncPosition.Absolute;
            netBody.syncRotation = NetBodySyncRotation.Absolute;
            netBody.relativeTo = null;

            netBody.rotPrecision = 0;
            netBody.posPrecision = 2; 

            netBody.posRangeOverride = 4000f;

            netBody.Start();

            if (NetGame.isClient)
            {
                
            }

            Debug.Log($"已复制物体 {sourceObj.name} 到位置 {newPos}，新名称: {newObj.name}，NetIdentity ID: {netIdentity.sceneId}");

            Level level = GetCurrentLevel();
            if (level != null)
            {
                Rigidbody[] newChain = new Rigidbody[] { newRb };
                level.chains.Add(newChain);

                Array.Resize(ref level.cachedPos, level.chains.Count);
                Array.Resize(ref level.cachedRot, level.chains.Count);

                level.cachedPos[level.chains.Count - 1] = newPos;
                level.cachedRot[level.chains.Count - 1] = newObj.transform.rotation;

                Debug.Log($"已将复制物体添加到Level.chains，索引: {level.chains.Count - 1}");
            }

            RefreshMovableObjects();
        }

        private static void DeleteObject(MovableObjectInfo obj)
        {
            if (obj == null || obj.rb == null || obj.rb.gameObject == null) return;

            if (!obj.isCopy)
            {
                Debug.LogWarning("只能删除复制出来的物体！");
                return;
            }

            string objName = obj.rb.gameObject.name;

            Level level = GetCurrentLevel();
            if (level != null && obj.chainIndex >= 0 && obj.chainIndex < level.chains.Count)
            {
                level.chains.RemoveAt(obj.chainIndex);

                List<Vector3> newCachedPos = new List<Vector3>();
                List<Quaternion> newCachedRot = new List<Quaternion>();

                for (int i = 0; i < level.chains.Count; i++)
                {
                    var chain = level.chains[i];
                    if (chain != null && chain.Length > 0 && chain[0] != null)
                    {
                        Rigidbody rb = chain[0];
                        newCachedPos.Add(rb.transform.position);
                        newCachedRot.Add(rb.transform.rotation);
                    }
                }

                level.cachedPos = newCachedPos.ToArray();
                level.cachedRot = newCachedRot.ToArray();

                Debug.Log($"已从Level.chains中移除物体，当前chains数量: {level.chains.Count}");
            }

            DestroyThumbnail(obj.thumbnail);
            obj.thumbnail = null;
            movableObjects.Remove(obj);

            UnityEngine.Object.Destroy(obj.rb.gameObject);

            Debug.Log($"已删除复制物体: {objName}");
        }

        private static void RestoreObjectToOriginal(MovableObjectInfo obj)
        {
            if (obj == null || obj.rb == null || obj.rb.gameObject == null) return;

            if (obj.isCopy)
            {
                Debug.LogWarning("复制物体没有记录的初始位置，无法复原");
                return;
            }

            obj.rb.transform.position = obj.initialPosition;
            obj.rb.transform.rotation = obj.initialRotation;

            obj.rb.velocity = Vector3.zero;
            obj.rb.angularVelocity = Vector3.zero;

            obj.rb.constraints = RigidbodyConstraints.None;

            obj.position = obj.initialPosition;

            //Debug.Log($"物体 {obj.name} 已恢复到初始位置: {obj.initialPosition}");
        }

        private static void DisplayObjectsList()
        {
            if (movableObjects.Count == 0)
            {
                GUILayout.Label("暂无可移动物体，请点击刷新按钮");
                return;
            }

            GUILayout.Label($"可移动物体数量: {movableObjects.Count}", GUI.skin.box);
            GUILayout.Label($"当前玩家位置: {GetPlayerPosition()}", GUI.skin.box);

            wuti_scrollPosition = GUILayout.BeginScrollView(wuti_scrollPosition, GUILayout.Height(500));

            for (int i = 0; i < movableObjects.Count; i++)
            {
                var obj = movableObjects[i];

                if (obj.rb == null || obj.rb.gameObject == null)
                    continue;

                GUILayout.BeginVertical(GUI.skin.box);

                GUILayout.BeginHorizontal();

                if (obj.thumbnail != null)
                {
                    GUILayout.Box(obj.thumbnail, GUILayout.Width(50), GUILayout.Height(50));
                }
                else
                {
                    GUI.color = Color.gray;
                    GUILayout.Box("", GUILayout.Width(50), GUILayout.Height(50));
                    GUI.color = Color.white;
                }

                GUILayout.BeginVertical();

                if (obj.isCopy)
                {
                    GUI.color = Color.cyan;
                }
                GUILayout.Label($"【{obj.name}】", GUILayout.Width(150));
                GUI.color = Color.white;

                if (obj.distanceToPlayer < 5f)
                    GUI.color = Color.green;
                else if (obj.distanceToPlayer < 15f)
                    GUI.color = Color.yellow;
                else
                    GUI.color = Color.white;

                GUILayout.Label($"距离: {obj.distanceToPlayer:F2}米", GUILayout.Width(80));
                GUI.color = Color.white;

                GUILayout.Label($"质量: {obj.mass:F2}", GUILayout.Width(60));

                if (obj.netBody != null && obj.netIdentity != null)
                {
                    GUI.color = Color.green;
                    GUILayout.Label($"✓ Net (ID:{obj.netIdentity.sceneId})", GUILayout.Width(100));
                }
                else if (obj.netBody != null)
                {
                    GUI.color = Color.yellow;
                    GUILayout.Label("⚠ 缺NetIdentity", GUILayout.Width(100));
                }
                else
                {
                    GUI.color = Color.red;
                    GUILayout.Label("✗ 无网络组件", GUILayout.Width(100));
                }
                GUI.color = Color.white;

                GUILayout.EndVertical();

                if (GUILayout.Button(ColorfulSpeek.colorshows(obj.showDetails ? "▼" : "▶"), UI.styleButton(), GUILayout.Width(25), GUILayout.Height(50)))
                {
                    obj.showDetails = !obj.showDetails;
                }

                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();

                GUI.color = Color.green;
                if (GUILayout.Button(ColorfulSpeek.colorshows(UI.TranslateButtonText("起飞")), UI.styleButton(), GUILayout.Width(60), GUILayout.Height(25)))
                {
                    MakeObjectFly(obj.rb);
                }

                GUI.color = Color.yellow;
                if (GUILayout.Button(ColorfulSpeek.colorshows(UI.TranslateButtonText("拉近")), UI.styleButton(), GUILayout.Width(60), GUILayout.Height(25)))
                {
                    PullObjectToPlayer(obj.rb);
                }

                GUI.color = Color.red;
                if (GUILayout.Button(ColorfulSpeek.colorshows(UI.TranslateButtonText("停止")), UI.styleButton(), GUILayout.Width(60), GUILayout.Height(25)))
                {
                    StopObject(obj.rb);
                }

                GUI.color = Color.blue;
                if (GUILayout.Button(ColorfulSpeek.colorshows(UI.TranslateButtonText("复制")), UI.styleButton(), GUILayout.Width(60), GUILayout.Height(25)))
                {
                    CopyObject(obj);
                }

                if (obj.isCopy)
                {
                    GUI.color = Color.red;
                    if (GUILayout.Button(ColorfulSpeek.colorshows(UI.TranslateButtonText("删除")), UI.styleButton(), GUILayout.Width(60), GUILayout.Height(25)))
                    {
                        DeleteObject(obj);
                    }
                }

                if (!obj.isCopy)
                {
                    GUI.color = new Color(1f, 0.5f, 0f); // 橙色
                    if (GUILayout.Button(ColorfulSpeek.colorshows(UI.TranslateButtonText("复原")), UI.styleButton(), GUILayout.Width(60), GUILayout.Height(25)))
                    {
                        RestoreObjectToOriginal(obj);
                    }
                }

                GUI.color = Color.white;
                GUILayout.EndHorizontal();

                if (obj.showDetails)
                {
                    GUILayout.Space(5);
                    GUILayout.BeginVertical(GUI.skin.box);

                    GUILayout.Label($"当前位置: X={obj.position.x:F2}, Y={obj.position.y:F2}, Z={obj.position.z:F2}");
                    if (!obj.isCopy)
                    {
                        GUILayout.Label($"初始位置: X={obj.initialPosition.x:F2}, Y={obj.initialPosition.y:F2}, Z={obj.initialPosition.z:F2}");
                    }

                    GUILayout.Label($"速度: {obj.rb.velocity.magnitude:F2} m/s");
                    GUILayout.Label($"角速度: {obj.rb.angularVelocity.magnitude:F2}");
                    GUILayout.Label($"是否睡眠: {obj.rb.IsSleeping()}");
                    GUILayout.Label($"阻力: {obj.rb.drag:F2}");
                    GUILayout.Label($"角阻力: {obj.rb.angularDrag:F2}");

                    GUILayout.Label($"标签: {obj.rb.gameObject.tag}");
                    GUILayout.Label($"层级: {LayerMask.LayerToName(obj.rb.gameObject.layer)}");

                    if (obj.netIdentity != null)
                    {
                        GUILayout.Label($"NetIdentity ID: {obj.netIdentity.sceneId}");
                    }
                    if (obj.netBody != null)
                    {
                        GUILayout.Label($"NetBody: 同步位置={obj.netBody.syncPosition}, 同步旋转={obj.netBody.syncRotation}");
                        GUILayout.Label($"重生={obj.netBody.respawn}, 重生高度={obj.netBody.respawnHeight}");
                        GUILayout.Label($"位置范围: {obj.netBody.posRangeOverride}, 精度: {obj.netBody.posPrecision}");
                    }

                    Renderer[] renderers = obj.rb.gameObject.GetComponentsInChildren<Renderer>();
                    if (renderers.Length > 0)
                    {
                        Bounds bounds = renderers[0].bounds;
                        foreach (var renderer in renderers)
                        {
                            bounds.Encapsulate(renderer.bounds);
                        }
                        GUILayout.Label($"尺寸: {bounds.size.x:F2} x {bounds.size.y:F2} x {bounds.size.z:F2}");
                    }

                    GUILayout.BeginHorizontal();

                    if (GUILayout.Button(ColorfulSpeek.colorshows(UI.TranslateButtonText("重置速度")), UI.styleButton()))
                    {
                        obj.rb.velocity = Vector3.zero;
                        obj.rb.angularVelocity = Vector3.zero;
                    }

                    if (GUILayout.Button(ColorfulSpeek.colorshows(UI.TranslateButtonText("冻结")), UI.styleButton()))
                    {
                        obj.rb.constraints = RigidbodyConstraints.FreezeAll;
                    }

                    if (GUILayout.Button(ColorfulSpeek.colorshows(UI.TranslateButtonText("解冻")), UI.styleButton()))
                    {
                        obj.rb.constraints = RigidbodyConstraints.None;
                    }

                    if (GUILayout.Button(ColorfulSpeek.colorshows(UI.TranslateButtonText("生成缩略图")), UI.styleButton()))
                    {
                        DestroyThumbnail(obj.thumbnail);
                        obj.thumbnail = GenerateThumbnail(obj.rb.gameObject);
                    }

                    GUILayout.EndHorizontal();

                    GUILayout.EndVertical();
                }

                GUILayout.EndVertical();
                GUILayout.Space(5);
            }

            GUILayout.EndScrollView();
        }

        private static void MakeObjectFly(Rigidbody rb)
        {
            if (rb == null) return;

            float force = rb.mass * 20f;
            rb.AddForce(Vector3.up * force, ForceMode.Impulse);

            //Debug.Log($"物体 {rb.gameObject.name} 起飞！施加力: {force}");
        }

        private static void PullObjectToPlayer(Rigidbody rb)
        {
            if (rb == null) return;

            Vector3 playerPos = GetPlayerPosition();

            Vector3 targetPos = playerPos + Vector3.up * 5f;

            rb.transform.position = targetPos;

            rb.velocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;

            //Debug.Log($"物体 {rb.gameObject.name} 已拉近到玩家位置上方5米处");
        }

        private static void StopObject(Rigidbody rb)
        {
            if (rb == null) return;

            rb.velocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.Sleep();

            //Debug.Log($"物体 {rb.gameObject.name} 已停止");
        }
    }
}
