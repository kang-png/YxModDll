// Billboard rendering adapted with permission from Haoren-x/testdify fd14ae9.
// HumanMod P2P state/emote protocol; rendering ownership is the player skinUserId.
using System;
using System.Collections.Generic;
using System.IO;
using Multiplayer;
using UnityEngine;

namespace YxModDll.Mod.Pets
{
    internal static class RemotePetManager
    {
        private class RemotePet
        {
            public ulong owner;
            public string petId, action, name, spriteKey;
            public int frame;
            public float blinkAt, blinkUntil, emoteUntil;
            public int emoteFrame;
            public string nameCalcFor;
            public int nameCalcFs;
            public Vector2 nameSize;
        }
        private class PetSprite { public Texture2D tex; public int frames; }
        private static readonly Dictionary<ulong, RemotePet> pets = new Dictionary<ulong, RemotePet>();
        private static readonly Dictionary<string, PetSprite> sprites = new Dictionary<string, PetSprite>();
        private static RemotePetRenderer renderer;
        internal static int Count => pets.Count;
        internal static void Apply(ulong owner, string petId, string action, string name)
        {
            if (action == "off") { pets.Remove(owner); return; }
            var def = Array.Find(PetCatalog.All, item => item.PetId == petId);
            if (owner == 0 || def == null || !Array.Exists(def.Skins, skin => skin.action == action)) return;
            string clean = (name ?? "").Replace("<", "").Replace(">", "");
            var chars = clean.ToCharArray();
            for (int i = 0; i < chars.Length; i++) if (char.IsControl(chars[i])) chars[i] = ' ';
            clean = new string(chars, 0, Math.Min(12, chars.Length));
            if (clean.Length == 0) clean = def.DisplayName;
            RemotePet pet;
            if (!pets.TryGetValue(owner, out pet)) pets.Add(owner, pet = new RemotePet { owner = owner });
            if (pet.petId != petId || pet.action != action) { pet.frame = 0; pet.emoteUntil = 0; }
            pet.petId = petId; pet.action = action; pet.name = clean;
            pet.spriteKey = petId + "\u0001" + action;
            EnsureRenderer();
        }
        internal static void Emote(ulong owner, string name, float duration)
        {
            RemotePet pet; if (!pets.TryGetValue(owner, out pet)) return;
            string[] common = { "呆住", "哭泣", "喜欢", "生气", "疑惑", "睡觉" };
            int index = Array.IndexOf(common, name);
            if (index >= 0) pet.emoteFrame = 2 + index;
            else
            {
                var def = Array.Find(PetCatalog.All, item => item.PetId == pet.petId);
                if (def == null) return;
                var skin = Array.Find(def.Skins, item => item.action == pet.action);
                index = Array.IndexOf(def.Expression.EmotesFor(skin.emoteStage), name);
                if (index < 0) return;
                pet.emoteFrame = 8 + index;
            }
            pet.emoteUntil = Time.realtimeSinceStartup + duration;
        }
        internal static void Remove(ulong owner) { pets.Remove(owner); }
        internal static bool HitLocal(Vector2 point) => renderer != null && renderer.HitLocal(point);
        internal static void ResetState() { pets.Clear(); }
        internal static void OnAssetsChanged()
        {
            foreach (PetSprite sprite in sprites.Values) if (sprite != null && sprite.tex != null) UnityEngine.Object.Destroy(sprite.tex);
            sprites.Clear();
            if (renderer != null) renderer.InvalidateSprites();
        }
        private static PetSprite LoadSprite(string petId, string action)
        {
            try
            {
                var definition = PetCatalog.Find(petId);
                if (definition == null) return null;
                string dir = Path.Combine(PetPaths.BepInExRoot, definition.SpriteDir);
                if (!Directory.Exists(dir)) return null;
                string[] files = Directory.GetFiles(dir, "*.png");
                string prefix = action + "_";
                for (int i = 0; i < files.Length; i++)
                {
                    string stem = Path.GetFileNameWithoutExtension(files[i]);
                    if (!stem.StartsWith(prefix)) continue;
                    int n;
                    if (!int.TryParse(stem.Substring(prefix.Length), out n) || n <= 0) continue;
                    Texture2D tex = new Texture2D(2, 2, TextureFormat.ARGB32, false);
                    if (tex.LoadImage(File.ReadAllBytes(files[i])))
                    {
                        Color32[] px = tex.GetPixels32();
                        for (int k = 0; k < px.Length; k++)
                        {
                            Color32 c = px[k];
                            if (c.a != 255)
                            {
                                c.r = (byte)(c.r * c.a / 255);
                                c.g = (byte)(c.g * c.a / 255);
                                c.b = (byte)(c.b * c.a / 255);
                                px[k] = c;
                            }
                        }
                        tex.SetPixels32(px);
                        tex.Apply(false, false);
                        return new PetSprite { tex = tex, frames = n };
                    }
                    UnityEngine.Object.Destroy(tex);
                    break;
                }
            }
            catch { }
            return null;
        }

        // ==== 渲染宿主（世界空间公告板，2026-10-30 定稿：宠物进地图 2D 显示脚边） ====

        /// <summary>宠物世界高度（米）——原 0.45（小腿高），2026-10-30 用户要求 ×1.5 = 0.675；
        /// 宽度按条图帧格比例推导（wWorld=PetWorldH×帧格宽高比），右偏移=宽×RightOffsetMul，
        /// 名字标签高度=PetWorldH×0.5+0.08——整链从 PetWorldH 派生，改一处全缩放</summary>
        private const float PetWorldH = 0.675f;
        /// <summary>锚点相对 hips 下移量（米）——用户手调参数（2026-10-30 定稿 0.4）</summary>
        private const float AnchorDrop = 0.4f;
        /// <summary>右侧偏移系数（×宠物宽）——用户手调参数（2026-10-30 定稿 2.0）</summary>
        private const float RightOffsetMul = 2f;

        private static void EnsureRenderer()
        {
            if (renderer != null) return;
            GameObject go = new GameObject("RemotePetRenderer");
            renderer = go.AddComponent<RemotePetRenderer>();
            UnityEngine.Object.DontDestroyOnLoad(go);
        }

        /// <summary>渲染宿主：Update 推眨眼计时+摆位公告板（一帧一次）；
        /// OnGUI 只画名字标签（世界坐标投影屏幕）。懒创建（首次广播/收包时），常驻无宠物零开销</summary>
        private class RemotePetRenderer : MonoBehaviour
        {
            internal bool HitLocal(Vector2 point)
            {
                Billboard bb; Camera cam=ViewCamera;
                if (cam == null || !billboards.TryGetValue(PetChannel.LocalOwner,out bb) || bb.go == null || !bb.rdr.enabled || cam.WorldToScreenPoint(bb.go.transform.position).z <= 0) return false;
                Bounds bounds=bb.rdr.bounds;
                Vector2 min=new Vector2(float.PositiveInfinity,float.PositiveInfinity), max=new Vector2(float.NegativeInfinity,float.NegativeInfinity);
                for (int i=0;i<8;i++)
                {
                    Vector3 p=bounds.center + Vector3.Scale(bounds.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                    Vector2 q=UI.ScreenToGuiPoint(cam.WorldToScreenPoint(p)); min=Vector2.Min(min,q); max=Vector2.Max(max,q);
                }
                Vector2 center=(min+max)*0.5f, radius=(max-min)*0.5f;
                return radius.x>0 && radius.y>0 && Mathf.Pow((point.x-center.x)/radius.x,2)+Mathf.Pow((point.y-center.y)/radius.y,2)<=1;
            }
            internal void InvalidateSprites()
            {
                foreach (var board in billboards.Values) { board.spriteKey = null; board.frame = -1; }
            }
            private Camera camCache;
            private Camera ViewCamera
            {
                get
                {
                    // F8 disables the old camera without destroying it.
                    if (camCache == null || !camCache.isActiveAndEnabled || !camCache.CompareTag("MainCamera")) camCache = Camera.main;
                    return camCache;
                }
            }
            private const float NameDistance = 60f, NameFadeStart = 45f;
            private readonly RaycastHit[] nameHits = new RaycastHit[32];
            private readonly Dictionary<ulong, Human> humanCache = new Dictionary<ulong, Human>();
            private GUIStyle nameStyle, nameShadowStyle;   // 懒建（白字昵称同款：白字+黑色阴影）
            // 活动公告板（owner→网格宿主）；pets 字典移除时销毁对应项
            private readonly Dictionary<ulong, Billboard> billboards = new Dictionary<ulong, Billboard>();

            /// <summary>世界空间公告板条目：自建四顶点网格+材质。
            /// Sprites/Default 不吃材质 tiling/offset（顶点着色器直接透传 UV——首版踩坑：
            /// 用 mainTextureScale 切帧无效，整条条图糊上面板上），所以**帧选择走网格 UV 子矩形**
            /// （PetAnim.TexCoords 同约定：u 从 帧/帧数 到 (帧+1)/帧数，v 全高）</summary>
            private class Billboard
            {
                public GameObject go;
                public Renderer rdr;        // MeshRenderer（可见性开关用）
                public Material mat;        // Sprites/Default（内置无光照+alpha；PlayerVisibilityManager 同款）
                public Mesh mesh;           // 自建网格（每宠物独立实例，UV 可安全改）
                public string spriteKey;    // 当前贴的条图键（切换皮肤时重贴+UV 重建）
                public int frame = -1;      // 当前 UV 帧号（眨眼切换才重建 UV，平时零分配）
                public Vector3 anchorPos;   // 本帧锚点（onPreCull 渲染前重摆位置用）
                public float wWorld;        // 本帧宠物宽（onPreCull 同上）
                public Camera nameCamera;
                public Vector3 namePoint;
                public float nameDistance, nameAlpha;
                public bool nameVisible;
            }

            private void OnEnable()
            {
                Camera.onPreCull += OnCameraPreCull;   // 渲染前公告板最终对准（见处理器注释）
            }

            private void OnDisable()
            {
                Camera.onPreCull -= OnCameraPreCull;   // 宿主销毁/禁用时必须摘除（静态委托残留=野回调）
            }

            /// <summary>渲染前重摆全部活动公告板。为什么 Update 里已摆过还要来一次：
            /// 相机控制器多在 LateUpdate/更晚的 Update 转动，Update 阶段对准的朝向到渲染时已落后——
            /// 转视角瞬间纸片以侧面斜对相机，露出"薄片"（2026-10-30 用户实测反馈）。
            /// onPreCull 在剔除/渲染前回调，此处按最终相机姿态重摆=渲染时严格正对。
            /// 位置也重摆：右侧偏移随 cam.transform.right，同样落后一帧。
            /// **只认主相机**（2026-10-30 修复名字错位）：onPreCull 对场景里每台相机都触发
            /// （UI/小地图相机等），不筛的话公告板被最后一台相机按它的朝向重摆——
            /// 宠物图像位置对上了那台相机，而 OnGUI 名字用 Camera.main 投影，两者错位、名字飘离头顶</summary>
            private void OnCameraPreCull(Camera cam)
            {
                if (billboards.Count == 0) return;
                if (cam == null || cam != Camera.main) return;   // 只跟主相机（公告板与名字投影同源，不错位）
                camCache = cam;
                foreach (KeyValuePair<ulong, Billboard> kv in billboards)
                {
                    Billboard bb = kv.Value;
                    if (bb.go == null || !bb.rdr.enabled) continue;
                    bb.go.transform.position = bb.anchorPos + cam.transform.right * (bb.wWorld * RightOffsetMul)
                        + Vector3.up * (PetWorldH * 0.5f);
                    bb.go.transform.rotation = cam.transform.rotation;
                    UpdateNameVisibility(bb, cam);
                }
            }

            private void UpdateNameVisibility(Billboard bb, Camera cam)
            {
                bb.nameVisible = false;
                bb.nameCamera = cam;
                Vector3 center = bb.go.transform.position;
                Vector3 sight = center - cam.transform.position;
                bb.nameDistance = sight.magnitude;
                if (bb.nameDistance > NameDistance || bb.nameDistance <= cam.nearClipPlane) return;
                Vector3 top = center + bb.go.transform.up * (PetWorldH * 0.5f + 0.08f);
                Vector3 point = cam.WorldToScreenPoint(top);
                if (point.z <= cam.nearClipPlane || !cam.pixelRect.Contains(new Vector2(point.x, point.y))) return;

                // Ignore player bodies and trigger volumes, but retain scenery and moving objects.
                int count = Physics.RaycastNonAlloc(cam.transform.position, sight / bb.nameDistance, nameHits,
                    Mathf.Max(0f, bb.nameDistance - 0.05f), cam.cullingMask & Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (count == nameHits.Length) return;
                for (int i = 0; i < count; i++)
                {
                    Collider obstacle = nameHits[i].collider;
                    if (obstacle != null && obstacle.GetComponentInParent<Human>() == null) return;
                }
                bb.namePoint = point;
                bb.nameAlpha = 1f - Mathf.InverseLerp(NameFadeStart, NameDistance, bb.nameDistance);
                bb.nameVisible = true;
            }

            private void Update()
            {
                // The pet toggle hides all pets; keep received state for re-enabling.
                if (!PetHostUI.Enabled || pets.Count == 0) { DespawnAll(); return; }
                if ((!NetGame.isNetStarted && !NetGame.isLocal)) { DespawnAll(); return; }
                Camera cam = ViewCamera;
                if (cam == null) { DespawnAll(); return; }

                // owner→Human 每帧重建一次（Human.all 个位数扫描）
                humanCache.Clear();
                if (Human.all != null)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human h = Human.all[i];
                        if (h == null || h.player == null || h.player.host == null) continue;
                        ulong key = PetChannel.Owner(h.player);
                        if (key != 0 && !humanCache.ContainsKey(key)) humanCache[key] = h;
                    }
                }

                ulong myId = PetChannel.LocalOwner;
                float dt = Time.unscaledDeltaTime;
                List<ulong> dead = null;   // 惰性分配：本帧需销毁的公告板（Human 消失/面板模式切换）
                foreach (KeyValuePair<ulong, RemotePet> kv in pets)
                {
                    // The management home owns the local pet while its stage is visible.
                    bool hidden = kv.Key.Equals(myId) && (PetHostUI.petDisplayMode != 2
                        || (PetSystem.instance != null && PetSystem.instance.ShowsPetInPanel));

                    RemotePet rp = kv.Value;
                    float now = Time.realtimeSinceStartup;
                    if (now >= rp.blinkAt) { rp.blinkUntil = now + 0.12f; rp.blinkAt = now + 2.5f; }
                    rp.frame = now < rp.emoteUntil ? rp.emoteFrame : now < rp.blinkUntil ? 1 : 0;

                    Human h;
                    if (!humanCache.TryGetValue(rp.owner, out h) || h == null)
                    {
                        if (dead == null) dead = new List<ulong>();
                        dead.Add(kv.Key);
                        continue;
                    }
                    if (hidden)
                    {
                        Billboard bb;
                        if (billboards.TryGetValue(kv.Key, out bb)) { bb.rdr.enabled = false; }
                        continue;
                    }

                    // 锚点（2026-10-30 用户改定）：绑 hips（身体），不用脚——脚乱动宠物跟着晃；
                    // hips 是 ragdoll 重心稳定得多。位置=hips 下方 AnchorDrop（腿侧），
                    // hips 关节缺失回退 waist 再回退整体跳过
                    Vector3 anchor;
                    Ragdoll rag = h.ragdoll;
                    if (rag != null && rag.partHips != null)
                    {
                        anchor = rag.partHips.transform.position - Vector3.up * AnchorDrop;
                    }
                    else if (rag != null && rag.partWaist != null)
                    {
                        anchor = rag.partWaist.transform.position - Vector3.up * AnchorDrop;
                    }
                    else
                    {
                        if (dead == null) dead = new List<ulong>();
                        dead.Add(kv.Key);
                        continue;
                    }

                    Billboard board = EnsureBillboard(kv.Key);
                    if (board == null) continue;

                    // 宽度=高度×帧格宽高比（条图竖向满格）
                    PetSprite spr;
                    if (!sprites.TryGetValue(rp.spriteKey, out spr)) { spr = LoadSprite(rp.petId, rp.action); sprites[rp.spriteKey] = spr; }
                    if (spr == null || spr.tex == null)
                    {
                        board.rdr.enabled = false;   // 缺图哨兵（素材补齐后 OnAssetsChanged 清缓存本局补上）
                        continue;
                    }
                    if (board.spriteKey != rp.spriteKey)
                    {
                        board.spriteKey = rp.spriteKey;
                        board.mat.mainTexture = spr.tex;
                        board.frame = -1;   // 换条图（帧数可能不同）：强制下句重建 UV
                    }

                    float wWorld = PetWorldH * ((float)spr.tex.width / spr.frames) / spr.tex.height;
                    // 锚点跟随定稿=硬跟随直通 hips（2026-10-31 用户 A/B 实测拍板）：曾因"跳跃抖动"试过
                    // 0.1s/0.22s 两档指数平滑，实测反而出现"一帧一帧"的不均匀追赶（平滑遇上帧率波动，
                    // 追赶速度忽快忽慢）；硬跟随无累积状态每帧直接锁位，50Hz 物理阶梯人眼不可辨，观感最稳
                    board.anchorPos = anchor;   // 存锚点/宽：onPreCull 渲染前按最终相机姿态重摆（防转视角露纸片）
                    board.wWorld = wWorld;
                    board.go.transform.position = board.anchorPos + cam.transform.right * (wWorld * RightOffsetMul) + Vector3.up * (PetWorldH * 0.5f);
                    // +Z 背向相机=相机看到 -Z 正面（图像正向不镜像——首版 LookRotation(-forward) 看到背面左右镜像）
                    board.go.transform.rotation = cam.transform.rotation;
                    board.go.transform.localScale = new Vector3(wWorld, PetWorldH, 1f);

                    // 眨眼帧：帧 1=闭眼（条图 >=2 帧才有睁闭对——PetAnim.HasBlinkPair 同约定）；
                    // 帧选择=网格 UV 子矩形（PetAnim.TexCoords 同款），眨眼切换才重建（平时零分配）
                    int f = Mathf.Clamp(rp.frame, 0, spr.frames - 1);
                    if (board.frame != f)
                    {
                        board.frame = f;
                        float u0 = (float)f / spr.frames;
                        float u1 = (float)(f + 1) / spr.frames;
                        board.mesh.uv = new Vector2[]
                        {
                            new Vector2(u0, 0f), new Vector2(u1, 0f),
                            new Vector2(u0, 1f), new Vector2(u1, 1f)
                        };
                    }
                    board.rdr.enabled = true;
                }
                // 字典里没了的（off/断线）销毁公告板
                List<ulong> stale = null;
                foreach (ulong id in billboards.Keys)
                {
                    if (!pets.ContainsKey(id)) { if (stale == null) stale = new List<ulong>(); stale.Add(id); }
                }
                if (stale != null) for (int i = 0; i < stale.Count; i++) Despawn(stale[i]);
                if (dead != null) for (int i = 0; i < dead.Count; i++) Despawn(dead[i]);
            }

            /// <summary>取/建公告板（owner 一块）：自建四顶点网格（±0.5 平面，顶点色白——
            /// Sprites/Default 乘顶点色，网格缺 COLOR 通道值未定义必须显式给）+ Sprites/Default 材质；
            /// 不用 CreatePrimitive：Quad 原始网格疑似共享缓存，改 UV 会串到其他实例，自建最稳</summary>
            private Billboard EnsureBillboard(ulong owner)
            {
                Billboard bb;
                if (billboards.TryGetValue(owner, out bb) && bb.go != null) return bb;
                GameObject go = new GameObject("RemotePet_" + owner);
                go.transform.parent = transform;   // 挂宿主下：宿主 DontDestroyOnLoad 时跟随
                Mesh mesh = new Mesh();
                mesh.vertices = new Vector3[]
                {
                    new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                    new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
                };
                Color32 white = new Color32(255, 255, 255, 255);
                mesh.colors32 = new Color32[] { white, white, white, white };
                mesh.uv = new Vector2[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };   // 占位（贴图首帧重建）
                mesh.triangles = new int[] { 0, 2, 1, 2, 3, 1 };   // Cull Off 双面可见，绕序不敏感
                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.mesh = mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                Material mat = new Material(Shader.Find("Sprites/Default"));   // 内置无光照+alpha（PlayerVisibilityManager 同款，可用性已在游戏内验证）
                mr.material = mat;
                bb = new Billboard { go = go, rdr = mr, mat = mat, mesh = mesh, spriteKey = null, frame = -1 };
                billboards[owner] = bb;
                return bb;
            }

            private void Despawn(ulong owner)
            {
                // 条目随公告板一起清（2026-11-02 修复：原只销毁公告板，pets 幽灵条目永生——
                // Human 消失后槽位被复用/重排，幽灵复活锚到新人=实测"宠物继承"bug 的主漏洞）
                pets.Remove(owner);
                Billboard bb;
                if (!billboards.TryGetValue(owner, out bb)) return;
                if (bb.go != null) UnityEngine.Object.Destroy(bb.go);
                if (bb.mat != null) UnityEngine.Object.Destroy(bb.mat);
                if (bb.mesh != null) UnityEngine.Object.Destroy(bb.mesh);
                billboards.Remove(owner);
            }

            private void DespawnAll()
            {
                foreach (Billboard bb in billboards.Values)
                {
                    if (bb.go != null) UnityEngine.Object.Destroy(bb.go);
                    if (bb.mat != null) UnityEngine.Object.Destroy(bb.mat);
                    if (bb.mesh != null) UnityEngine.Object.Destroy(bb.mesh);
                }
                billboards.Clear();
            }

            private void OnDestroy()
            {
                DespawnAll();
            }

            // ==== 名字标签（屏幕空间，悬在公告板头顶——白字昵称同款） ====

            private void OnGUI()
            {
                if (!PetHostUI.Enabled || Event.current.type != EventType.Repaint || pets.Count == 0 || (!NetGame.isNetStarted && !NetGame.isLocal)) return;
                Camera cam = ViewCamera;
                if (cam == null) return;
                Matrix4x4 previous = GUI.matrix;
                GUI.matrix = Matrix4x4.identity;
                try
                {
                    ulong myId = PetChannel.LocalOwner;
                    foreach (KeyValuePair<ulong, RemotePet> kv in pets)
                    {
                        if (kv.Key.Equals(myId) && PetHostUI.petDisplayMode != 2) continue;
                        Billboard bb;
                        if (!billboards.TryGetValue(kv.Key, out bb) || bb.go == null || !bb.rdr.enabled || bb.nameCamera != cam || !bb.nameVisible) continue;
                        DrawName(kv.Value, bb);
                    }
                }
                finally { GUI.matrix = previous; }
            }

            private void DrawName(RemotePet rp, Billboard bb)
            {
                if (string.IsNullOrEmpty(rp.name)) return;
                // Reuse the same final camera pose that rendered the billboard this frame.
                Vector3 sp = bb.namePoint;
                float dist = bb.nameDistance;
                if (nameStyle == null)
                {
                    nameStyle = new GUIStyle(GUI.skin.label);
                    nameStyle.alignment = TextAnchor.LowerCenter;
                    nameStyle.richText = false;
                    nameStyle.font = PetHostUI.TextFont;
                    nameStyle.fontStyle = FontStyle.Bold;
                    nameShadowStyle = new GUIStyle(nameStyle);
                    nameShadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.6f);
                }
                nameStyle.normal.textColor = new Color(1f, 1f, 1f, bb.nameAlpha);
                nameShadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.6f * bb.nameAlpha);
                // 宠物名字=白字昵称字号 ÷1.5（2026-10-30 用户调整：÷2 太小）；
                // 下限 10 防低分辨率屏缩小后小到不可读
                int fs = Mathf.Max(10, Mathf.RoundToInt(Mathf.Clamp(24f / (1f + dist * 0.025f), 12f, 24f) * UI.GuiScale / 1.5f));
                nameStyle.fontSize = fs;
                nameShadowStyle.fontSize = fs;
                // 排版尺寸缓存进条目（名字/字号不变零分配——OnGUI 红线）
                if (rp.nameCalcFor != rp.name || rp.nameCalcFs != fs)
                {
                    rp.nameCalcFor = rp.name;
                    rp.nameCalcFs = fs;
                    rp.nameSize = nameStyle.CalcSize(new GUIContent(rp.name));
                }
                float sh = Mathf.Max(1f, (float)Screen.height / 720f);   // 阴影偏移随分辨率（白字同款）
                Rect nr = new Rect(sp.x - rp.nameSize.x * 0.5f, (Screen.height - sp.y) - rp.nameSize.y,
                    rp.nameSize.x, rp.nameSize.y);
                GUI.Label(new Rect(nr.x + sh, nr.y + sh, nr.width, nr.height), rp.name, nameShadowStyle);
                GUI.Label(nr, rp.name, nameStyle);
            }
        }
    }
}
