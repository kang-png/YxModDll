using HumanAPI;
using Multiplayer;
using System;
using UnityEngine;

namespace YxModDll.Mod
{
    internal partial class UI_CaiDan
    {
        public static bool WuPinKongZhi;
        public static GameObject selectedObject;
        public static Human selectedHuman; // 存储选中的玩家人物
        public static GameObject controlLineObject;
        public static float controlDistance = 15f;
        public static bool hasSelectedObject = false; // 标记是否已经选中过物体
        private static Rigidbody selectedBody;
        private static Vector3 controlGrabOffset;
        private static Material controlLineMaterial;

        public static void DrawItemControlToggle()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                UI.CreatAnNiu_AnXia("物品控制", ref WuPinKongZhi, false, OnWuPinKongZhi_CaiDan, UI.Tip.ItemControl);
            }
        }

        private static void OnWuPinKongZhi_CaiDan()
        {
            ReleaseControlledItem();
            if (NetGame.instance != null && NetGame.instance.local != null)
            {
                Chat.TiShi(NetGame.instance.local, WuPinKongZhi
                    ? "物品控制已打开：关闭菜单后，右键瞄准，按住右键+J控制；滚轮向下拉近、向上拉远，松开右键释放。"
                    : "物品控制已关闭");
            }
        }

        internal static float AdjustItemControlDistance(float distance, float scroll)
        {
            return Math.Max(1f, Math.Min(200f, distance + scroll * 5f));
        }

        public static void ReleaseControlledItem()
        {
            selectedObject = null;
            selectedHuman = null;
            selectedBody = null;
            hasSelectedObject = false;
            controlGrabOffset = Vector3.zero;
            if (controlLineObject != null)
            {
                UnityEngine.Object.Destroy(controlLineObject);
                controlLineObject = null;
            }
            if (controlLineMaterial != null)
            {
                UnityEngine.Object.Destroy(controlLineMaterial);
                controlLineMaterial = null;
            }
        }

        private static void UpdateWuPinKongZhi()
        {
            if (!WuPinKongZhi || !(NetGame.isServer || NetGame.isLocal) || Game.currentLevel == null
                || NetChat.typing || UI_Main.ShowShuBiao || Cursor.visible
                || MiniMap.IsWorldMapOpen || FreeRoamCam.allowFreeRoam || !Input.GetMouseButton(1))
            {
                ReleaseControlledItem();
                return;
            }

            Camera camera = Camera.main;
            Human player = Human.Localplayer;
            if (player == null || camera == null)
            {
                ReleaseControlledItem();
                return;
            }

            // 用画面中心拾取；射线的显示起点仍在右手，避免第三人称视角的瞄准偏差。
            Ray ray = camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            bool isJPressed = Input.GetKey(KeyCode.J);
            Vector3 aimPoint = ray.GetPoint(100f);
            if (selectedObject == null)
            {
                selectedBody = null;
                selectedHuman = null;
                hasSelectedObject = false;
                RaycastHit[] hits = Physics.RaycastAll(ray, 500f, ~0, QueryTriggerInteraction.Ignore);
                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (RaycastHit hit in hits)
                {
                    Human hitHuman = hit.collider.GetComponentInParent<Human>();
                    if (hitHuman == player) continue;

                    aimPoint = hit.point;
                    // attachedRigidbody 支持碰撞器在子节点、刚体在父节点的常见物品。
                    Rigidbody body = hit.rigidbody;
                    if (isJPressed && (hitHuman != null || (body != null && !body.isKinematic)))
                    {
                        selectedHuman = hitHuman;
                        selectedBody = hitHuman == null ? body : null;
                        selectedObject = hitHuman != null ? hitHuman.gameObject : body.gameObject;
                        controlGrabOffset = selectedObject.transform.position - hit.point;
                        controlDistance = AdjustItemControlDistance(hit.distance, 0f);
                        hasSelectedObject = true;
                    }
                    // 第一个非自身碰撞器遮挡后续目标，避免隔墙拾取。
                    break;
                }
            }

            if (selectedObject != null)
            {
                controlDistance = AdjustItemControlDistance(controlDistance, Input.GetAxis("Mouse ScrollWheel"));
                aimPoint = ray.GetPoint(controlDistance);
                if (isJPressed)
                {
                    Vector3 targetPosition = aimPoint + controlGrabOffset;
                    if (selectedHuman != null)
                    {
                        selectedHuman.transform.position = targetPosition;
                        foreach (Rigidbody body in selectedHuman.rigidbodies)
                        {
                            body.velocity = Vector3.zero;
                            body.angularVelocity = Vector3.zero;
                        }
                    }
                    else if (selectedBody != null)
                    {
                        selectedBody.position = targetPosition;
                        selectedBody.velocity = Vector3.zero;
                        selectedBody.angularVelocity = Vector3.zero;
                        selectedBody.WakeUp();
                    }
                }
            }

            if (controlLineObject == null) CreateControlLine();
            Vector3 lineStart = player.ragdoll != null && player.ragdoll.partRightHand != null
                ? player.ragdoll.partRightHand.transform.position
                : camera.transform.position;
            UpdateControlLine(lineStart, aimPoint);
        }

        private static void CreateControlLine()
        {
            if(controlLineObject != null)
            {
                UnityEngine.Object.Destroy(controlLineObject);
            }
            controlLineObject = new GameObject("ControlItemLine");
            LineRenderer lineRenderer = controlLineObject.AddComponent<LineRenderer>();
            Shader shader = Shader.Find("Unlit/Color");
            if(shader != null)
            {
                controlLineMaterial = new Material(shader);
                controlLineMaterial.color = Color.yellow;
                lineRenderer.sharedMaterial = controlLineMaterial;
            }
            else
            {
                // 如果找不到shader，使用默认颜色
                lineRenderer.startColor = UnityEngine.Color.yellow;
                lineRenderer.endColor = UnityEngine.Color.yellow;
            }
            lineRenderer.startWidth = 0.02f;
            lineRenderer.endWidth = 0.02f;
            lineRenderer.positionCount = 2;
            lineRenderer.useWorldSpace = true;
            lineRenderer.loop = false;
        }

        private static void UpdateControlLine(Vector3 startPos, Vector3 endPos)
        {
            if (controlLineObject == null)
            {
                return;
            }

            LineRenderer lineRenderer = controlLineObject.GetComponent<LineRenderer>();
            if (lineRenderer != null)
            {
                lineRenderer.SetPosition(0, startPos);
                lineRenderer.SetPosition(1, endPos);
            }
        }
    }
}
