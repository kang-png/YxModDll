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
        private const float ObjectListRange = 300f;
        private const float RefreshInterval = 1f;
        private const int ObjectsPerPage = 20;
        private static float nextRefreshTime;
        private static bool wasOpen;
        private static int objectPage;
        private static float listViewportHeight = 400f;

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
            public bool thumbnailAttempted;
            public float distanceToPlayer; 
            public int chainIndex = -1; 
            public bool isCopy; 
            public GameObject originalSource; 
            public NetBody netBody; 
            public NetIdentity netIdentity; 
        }

        private static List<MovableObjectInfo> movableObjects = new List<MovableObjectInfo>();
        private static readonly List<MovableObjectInfo> staleObjects = new List<MovableObjectInfo>();
        private static readonly Dictionary<Rigidbody, MovableObjectInfo> objectsByBody = new Dictionary<Rigidbody, MovableObjectInfo>();
        private static readonly HashSet<Rigidbody> nearbyBodies = new HashSet<Rigidbody>();
        private static readonly List<MovableObjectInfo> visibleThumbnails = new List<MovableObjectInfo>();

        private static Level currentLevel;

        private static Camera thumbnailCamera;
        private const int THUMBNAIL_SIZE = 128;

        private static Level GetCurrentLevel()
        {
            if (Game.currentLevel != null)
            {
                currentLevel = Game.currentLevel;
            }
            else if (currentLevel == null)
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

            if (UI.Button("刷新物体列表", GUILayout.Height(30)))
            {
                RefreshMovableObjects();
            }

            if (UI.Button("更新位置和排序", GUILayout.Height(30)))
            {
                RefreshMovableObjects();
            }
            GUILayout.EndHorizontal();

            UI_CaiDan.DrawItemControlToggle();
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (ObjectCameraFollow.IsActive)
                {
                    UI.Label("镜头控制中：" + ObjectCameraFollow.TargetName);
                    if (UI.Button("退出镜头控制")) ObjectCameraFollow.StopFollow();
                }
                UI.Label("点击物体下方“镜头控制”即可接管。" + ObjectCameraFollow.Usage);
            }
            if (UI_CaiDan.WuPinKongZhi)
            {
                UI.Label("关闭菜单后，右键瞄准并按住右键＋J；滚轮向下拉近、向上拉远，松开右键释放。");
            }

            if (needsManualRefresh || !isInitialized)
            {
                UI.Label("等待关卡物体加载，可点击“刷新物体列表”重新扫描。");
            }

            DisplayObjectsList();
        }

        public static void Update()
        {
            if (!UI_Main.ShowWuTiUI)
            {
                wasOpen = false;
                visibleThumbnails.Clear();
                return;
            }

            if (Game.currentLevel == null || Game.currentLevel.chains == null) return;

            if (!wasOpen || needsManualRefresh || Time.unscaledTime >= nextRefreshTime)
            {
                RefreshMovableObjects();
            }
            wasOpen = true;

            // 只为滚动区域内的条目生成预览，每帧最多渲染一张。
            for (int i = 0; i < visibleThumbnails.Count; i++)
            {
                var obj = visibleThumbnails[i];
                if (obj.thumbnailAttempted || obj.rb == null) continue;
                obj.thumbnailAttempted = true;
                InitializeThumbnailCamera();
                obj.thumbnail = GenerateThumbnail(obj.rb.gameObject);
                break;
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
                foreach (var obj in objectsByBody.Values)
                {
                    DestroyThumbnail(obj.thumbnail);
                    obj.thumbnail = null;
                }
            }

            movableObjects.Clear();
            objectsByBody.Clear();
            nearbyBodies.Clear();
            visibleThumbnails.Clear();
        }

        public static void OnLevelChanged()
        {
            ObjectCameraFollow.StopFollow();
            UI_CaiDan.ReleaseControlledItem();
            currentLevel = null;
            isInitialized = false;
            needsManualRefresh = true;
            ClearMovableObjects(true);
            objectPage = 0;
            wuti_scrollPosition = Vector2.zero;
            wasOpen = false;
            if (thumbnailCamera != null)
            {
                UnityEngine.Object.Destroy(thumbnailCamera.gameObject);
                thumbnailCamera = null;
            }
        }

        public static void RefreshMovableObjects()
        {
            Level level = GetCurrentLevel();
            if (level == null || level.chains == null)
            {
                Debug.LogError("无法获取Level实例或chains列表");
                return;
            }

            Human player = Human.Localplayer;
            if (player == null)
            {
                movableObjects.Clear();
                visibleThumbnails.Clear();
                isInitialized = false;
                needsManualRefresh = true;
                return;
            }

            Vector3 playerPos = player.transform.position;
            movableObjects.Clear();
            nearbyBodies.Clear();
            visibleThumbnails.Clear();
            needsManualRefresh = false;

            for (int i = 0; i < level.chains.Count; i++)
            {
                var chain = level.chains[i];
                if (chain == null || chain.Length == 0) continue;

                Rigidbody rb = chain[0]; 
                if (rb == null || rb.gameObject == null) continue;

                if (rb.isKinematic || rb.gameObject.isStatic) continue;

                Vector3 position = rb.transform.position;
                float sqrDistance = (playerPos - position).sqrMagnitude;
                if (sqrDistance > ObjectListRange * ObjectListRange) continue;
                if (ShouldExcludeObject(rb.gameObject) || !nearbyBodies.Add(rb)) continue;

                if (!objectsByBody.TryGetValue(rb, out var objInfo))
                {
                    objInfo = new MovableObjectInfo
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
                        chainIndex = i,
                        isCopy = rb.gameObject.name.StartsWith(COPY_PREFIX),
                        originalSource = null,
                        netBody = rb.gameObject.GetComponent<NetBody>(),
                        netIdentity = rb.gameObject.GetComponent<NetIdentity>()
                    };

                    objectsByBody.Add(rb, objInfo);
                }
                objInfo.position = position;
                objInfo.distanceToPlayer = Mathf.Sqrt(sqrDistance);
                objInfo.chainIndex = i;
                movableObjects.Add(objInfo);
            }

            staleObjects.Clear();
            foreach (var obj in objectsByBody.Values)
            {
                if (!nearbyBodies.Contains(obj.rb))
                {
                    DestroyThumbnail(obj.thumbnail);
                    obj.thumbnail = null;
                    obj.thumbnailAttempted = false;
                    // 保留离开范围物体的初始位置，重新靠近后“复原”仍可用。
                    if (obj.rb == null) staleObjects.Add(obj);
                }
            }
            for (int i = 0; i < staleObjects.Count; i++)
            {
                objectsByBody.Remove(staleObjects[i].rb);
            }
            staleObjects.Clear();

            SortObjectsByDistance();

            isInitialized = true;
            nextRefreshTime = Time.unscaledTime + RefreshInterval;
            objectPage = Math.Min(objectPage, Math.Max(0, (movableObjects.Count - 1) / ObjectsPerPage));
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

                rt = RenderTexture.GetTemporary(THUMBNAIL_SIZE, THUMBNAIL_SIZE, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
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
            objectsByBody.Remove(obj.rb);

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
            if (Event.current.type == EventType.Repaint) visibleThumbnails.Clear();
            if (movableObjects.Count == 0)
            {
                UI.Label($"附近 {ObjectListRange:F0} 米内暂无可移动物体");
                return;
            }

            UI.Label($"附近 {ObjectListRange:F0} 米内: {movableObjects.Count} 个物体（每秒更新）");
            int pageCount = (movableObjects.Count + ObjectsPerPage - 1) / ObjectsPerPage;
            objectPage = Math.Min(objectPage, pageCount - 1);
            int displayedPage = objectPage;
            GUILayout.BeginHorizontal();
            if (UI.Button("上一页") && objectPage > 0)
            {
                objectPage--;
                wuti_scrollPosition = Vector2.zero;
                visibleThumbnails.Clear();
            }
            UI.Label($"{displayedPage + 1} / {pageCount}");
            if (UI.Button("下一页") && objectPage + 1 < pageCount)
            {
                objectPage++;
                wuti_scrollPosition = Vector2.zero;
                visibleThumbnails.Clear();
            }
            GUILayout.EndHorizontal();
            wuti_scrollPosition = GUILayout.BeginScrollView(wuti_scrollPosition, GUILayout.ExpandHeight(true));

            int pageEnd = Math.Min(movableObjects.Count, (displayedPage + 1) * ObjectsPerPage);
            for (int i = displayedPage * ObjectsPerPage; i < pageEnd && i < movableObjects.Count; i++)
            {
                var obj = movableObjects[i];
                if (obj.rb == null || obj.rb.gameObject == null) continue;

                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.BeginHorizontal();
                Rect imageRect = GUILayoutUtility.GetRect(64f, 64f, GUILayout.Width(64f), GUILayout.Height(64f));
                if (Event.current.type == EventType.Repaint && imageRect.yMax >= wuti_scrollPosition.y
                    && imageRect.yMin <= wuti_scrollPosition.y + listViewportHeight)
                {
                    visibleThumbnails.Add(obj);
                }
                if (obj.thumbnail != null)
                {
                    UI.DrawImage(ref imageRect, obj.thumbnail, ScaleMode.ScaleToFit);
                }
                else
                {
                    GUI.Box(imageRect, GUIContent.none);
                }

                GUILayout.Space(6f);
                GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                UI.Label($"【{obj.name}】");
                UI.Label($"距离: {obj.distanceToPlayer:F2}米  质量: {obj.mass:F2}");
                if (obj.netBody != null && obj.netIdentity != null)
                    UI.Label($"网络 ID: {obj.netIdentity.sceneId}");
                else if (obj.netBody != null)
                    UI.Label("缺少网络标识");
                else
                    UI.Label("无网络组件");
                GUILayout.EndVertical();

                if (UI.Button(obj.showDetails ? "▼" : "▶", GUILayout.Width(28), GUILayout.Height(32)))
                {
                    obj.showDetails = !obj.showDetails;
                }
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                if (UI.Button("起飞", GUILayout.Width(60), GUILayout.Height(30))) MakeObjectFly(obj.rb);
                if (UI.Button("拉近", GUILayout.Width(60), GUILayout.Height(30))) PullObjectToPlayer(obj.rb);
                if (UI.Button("停止", GUILayout.Width(60), GUILayout.Height(30))) StopObject(obj.rb);
                if (UI.Button("复制", GUILayout.Width(60), GUILayout.Height(30))) CopyObject(obj);
                if (obj.isCopy)
                {
                    if (UI.Button("删除", GUILayout.Width(60), GUILayout.Height(30))) DeleteObject(obj);
                }
                else
                {
                    if (UI.Button("复原", GUILayout.Width(60), GUILayout.Height(30))) RestoreObjectToOriginal(obj);
                }
                GUILayout.EndHorizontal();

                if ((NetGame.isServer || NetGame.isLocal)
                    && UI.Button(ObjectCameraFollow.IsControlling(obj.rb) ? "退出镜头控制" : "镜头控制", GUILayout.Height(30)))
                {
                    ObjectCameraFollow.ToggleFromUI(obj.rb);
                }

                if (obj.showDetails)
                {
                    GUILayout.Space(5);
                    GUILayout.BeginVertical(GUI.skin.box);
                    UI.Label($"当前位置: X={obj.position.x:F2}, Y={obj.position.y:F2}, Z={obj.position.z:F2}");
                    if (!obj.isCopy)
                        UI.Label($"初始位置: X={obj.initialPosition.x:F2}, Y={obj.initialPosition.y:F2}, Z={obj.initialPosition.z:F2}");
                    UI.Label($"速度: {obj.rb.velocity.magnitude:F2} m/s");
                    UI.Label($"角速度: {obj.rb.angularVelocity.magnitude:F2}");
                    UI.Label($"是否睡眠: {obj.rb.IsSleeping()}");
                    UI.Label($"阻力: {obj.rb.drag:F2}  角阻力: {obj.rb.angularDrag:F2}");
                    UI.Label($"标签: {obj.rb.gameObject.tag}");
                    UI.Label($"层级: {LayerMask.LayerToName(obj.rb.gameObject.layer)}");
                    if (obj.netIdentity != null)
                        UI.Label($"网络 ID: {obj.netIdentity.sceneId}");
                    if (obj.netBody != null)
                    {
                        UI.Label($"同步位置: {obj.netBody.syncPosition}, 同步旋转: {obj.netBody.syncRotation}");
                        UI.Label($"重生: {obj.netBody.respawn}, 重生高度: {obj.netBody.respawnHeight}");
                        UI.Label($"位置范围: {obj.netBody.posRangeOverride}, 精度: {obj.netBody.posPrecision}");
                    }
                    Renderer[] renderers = obj.rb.gameObject.GetComponentsInChildren<Renderer>();
                    if (renderers.Length > 0)
                    {
                        Bounds bounds = renderers[0].bounds;
                        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                        UI.Label($"尺寸: {bounds.size.x:F2} x {bounds.size.y:F2} x {bounds.size.z:F2}");
                    }
                    GUILayout.BeginHorizontal();
                    if (UI.Button("重置速度"))
                    {
                        obj.rb.velocity = Vector3.zero;
                        obj.rb.angularVelocity = Vector3.zero;
                    }
                    if (UI.Button("冻结")) obj.rb.constraints = RigidbodyConstraints.FreezeAll;
                    if (UI.Button("解冻")) obj.rb.constraints = RigidbodyConstraints.None;
                    GUILayout.EndHorizontal();
                    GUILayout.EndVertical();
                }
                GUILayout.EndVertical();
                GUILayout.Space(5);
            }
            GUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint)
                listViewportHeight = GUILayoutUtility.GetLastRect().height;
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
