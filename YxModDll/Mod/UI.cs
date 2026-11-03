using I2.Loc;
using Multiplayer;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Formatters.Binary;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;




namespace YxModDll.Mod
{
    internal class UI
    {
        // 所有 YxMod IMGUI 坐标都以 2560×1440 为设计基准。
        // 运行时按屏幕宽高比例等比缩放，避免高分辨率下控件过小、低分辨率下控件溢出。
        private const float DesignScreenWidth = 2560f;
        private const float DesignScreenHeight = 1440f;
        private const float MinCustomGuiScale = 0.5f;
        private const float MaxCustomGuiScale = 2.0f;
        private static int _metricsScreenWidth = -1;
        private static int _metricsScreenHeight = -1;
        private static float _guiScale = 1f;
        public static float customGuiScale = 1f;

        public static float GuiScale
        {
            get
            {
                UpdateGuiMetrics();
                return _guiScale * NormalizeCustomGuiScale(customGuiScale);
            }
        }

        public static float NormalizeCustomGuiScale(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                return 1f;
            }

            return Mathf.Clamp(Mathf.Round(value * 10f) / 10f, MinCustomGuiScale, MaxCustomGuiScale);
        }

        public static void ApplyCustomGuiScale(float value)
        {
            customGuiScale = NormalizeCustomGuiScale(value);
        }

        // 这些是缩放后的逻辑坐标尺寸，绘制代码应使用它们进行居中和贴边计算。
        public static float GuiScreenWidth => Mathf.Max(1f, Screen.width) / GuiScale;
        public static float GuiScreenHeight => Mathf.Max(1f, Screen.height) / GuiScale;

        private static void UpdateGuiMetrics()
        {
            int screenWidth = Mathf.Max(1, Screen.width);
            int screenHeight = Mathf.Max(1, Screen.height);
            if (screenWidth == _metricsScreenWidth && screenHeight == _metricsScreenHeight)
            {
                return;
            }

            _metricsScreenWidth = screenWidth;
            _metricsScreenHeight = screenHeight;
            _guiScale = Mathf.Min(
                screenWidth / DesignScreenWidth,
                screenHeight / DesignScreenHeight);

            if (_guiScale <= 0f || float.IsNaN(_guiScale) || float.IsInfinity(_guiScale))
            {
                _guiScale = 1f;
            }
        }

        // 在单个 OnGUI 调用内建立统一的逻辑坐标系，并在结束时恢复游戏原来的矩阵。
        public static IDisposable BeginGuiScale()
        {
            Emoji.EmojiModGui.Enter();
            Matrix4x4 previousMatrix = GUI.matrix;
            GUISkin previousSkin = GUI.skin;
            GUI.skin = RoundedUI.Skin(previousSkin);
            float scale = GuiScale;
            GUI.matrix = Matrix4x4.TRS(
                Vector3.zero,
                Quaternion.identity,
                new Vector3(scale, scale, 1f));
            return new GuiScaleScope(previousMatrix, previousSkin);
        }

        // Camera.WorldToScreenPoint 和 Input.mousePosition 使用左下角原点，
        // IMGUI 使用左上角原点；此方法同时完成坐标系转换和缩放转换。
        public static Vector2 ScreenToGuiPoint(Vector3 screenPoint)
        {
            float scale = GuiScale;
            return new Vector2(
                screenPoint.x / scale,
                (Screen.height - screenPoint.y) / scale);
        }

        private static readonly Vector3[] chatInputWorldCorners = new Vector3[4];

        internal static bool TryGetChatInputRect(out Rect inputRect)
        {
            inputRect = default(Rect);
            if (!NetGame.isNetStarted || !NetChat.visible || !NetChat.typing || NetChat.instance == null || NetChat.instance.input == null)
            {
                return false;
            }

            RectTransform rectTransform = NetChat.instance.input.GetComponent<RectTransform>();
            if (rectTransform == null && NetChat.instance.typeUI != null)
            {
                rectTransform = NetChat.instance.typeUI.GetComponent<RectTransform>();
            }

            if (rectTransform == null)
            {
                return false;
            }

            Canvas canvas = rectTransform.GetComponentInParent<Canvas>();
            if (canvas != null)
            {
                canvas = canvas.rootCanvas;
            }
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera
                : null;

            // 世界坐标只有在 Overlay Canvas 下才等于屏幕像素，其他模式必须经过 Canvas 相机投影。
            rectTransform.GetWorldCorners(chatInputWorldCorners);
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < chatInputWorldCorners.Length; i++)
            {
                Vector2 point = ScreenToGuiPoint(RectTransformUtility.WorldToScreenPoint(camera, chatInputWorldCorners[i]));
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }

            inputRect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return inputRect.width > 0f && inputRect.height > 0f;
        }

        private sealed class GuiScaleScope : IDisposable
        {
            private readonly Matrix4x4 _previousMatrix;
            private readonly GUISkin _previousSkin;
            private bool _disposed;

            public GuiScaleScope(Matrix4x4 previousMatrix, GUISkin previousSkin)
            {
                _previousMatrix = previousMatrix;
                _previousSkin = previousSkin;
            }

            public void Dispose()
            {
                if (_disposed)
                {
                    return;
                }

                GUI.matrix = _previousMatrix;
                GUI.skin = _previousSkin;
                Emoji.EmojiModGui.Exit();
                _disposed = true;
            }
        }

        public static Texture2D anniuTexture = RoundedUI.Texture(130, 130, 130);
        public static Texture2D anniuTexture2 = RoundedUI.Texture(0, 190, 146);//选中按下时
        public static Texture2D anniuTexture3 = RoundedUI.Texture(0, 112, 215);//移动至按钮时

        private static string[] humanNames = new string[0]; // 初始为空的按钮名称数组
        public static int ZiJiId;
        public static float buttonHeight;
        public static string currentTooltip = null;
        public static Vector2 currentTooltipPos;
        private const string NoHotkeyText = "无快捷键";
        private const char TextIdPrefix = '$';
        private const char TextIdArgSeparator = '|';
        private const char TranslationCacheSeparator = '\u001f';
        private static readonly GUIContent _tempContent = new GUIContent();

        public static class Tip
        {
            public const string Toggle = "$tip.toggle";
            public const string AutoReachFall = "$tip.auto_reach.fall";
            public const string AutoClimb = "$tip.auto_climb";
            public const string AutoBhop = "$tip.auto_bhop";
            public const string FakeCullConflict = "$tip.fake_cull.conflict";
            public const string Triggers = "$tip.triggers";
            public const string ZoneVisuals = "$tip.zone_visuals";
            public const string DecryptNearby = "$tip.decrypt.nearby";
            public const string FindDifferentNearby = "$tip.find_different.nearby";
            public const string ItemControl = "$tip.item_control";
            public const string GuestPermission = "$tip.guest_permission";
            public const string ChatPermission = "$tip.chat_permission";
            public const string ChatReceiveTranslate = "$tip.chat.receive_translate";
            public const string ChatSendTranslate = "$tip.chat.send_translate";
            public const string ChatLevelPrefix = "$tip.chat.level_prefix";
            public const string KeepWaypointPose = "$tip.waypoint.keep_pose";
            public const string KeepWaypointVelocity = "$tip.waypoint.keep_velocity";
            public const string KeepLoadVelocity = "$tip.waypoint.keep_load_velocity";
            public const string SendWaypointCommand = "$tip.waypoint.send_command";
            public const string Speedometer = "$tip.speedometer";
            public const string CustomGuiScale = "$tip.custom_gui_scale";
            public const string HostDefaultGuestPermission = "$tip.host.default_guest_permission";
            public const string BlockGuestControl = "$tip.guest.block_control";
            public const string SkinByClone = "$tip.skin.by_clone";
            public const string SkinNoPath = "$tip.skin.no_path";
            public const string HostMapPermission = "$tip.map.host_permission";
            public const string AutoMapAtEnd = "$tip.map.auto_at_end";
            public const string PromptMapChangeAtEnd = "$tip.map.prompt_at_end";
            public const string SequentialMap = "$tip.map.sequential";
            public const string RandomSubscribedMap = "$tip.map.random_subscribed";
            public const string ClearMapList = "$tip.map.clear_list";
            public const string RefreshSubscribedMaps = "$tip.map.refresh_subscribed";
            public const string AutoSubscribe100To300 = "$tip.map.auto_subscribe_100_300";
            public const string AutoSubscribe300To500 = "$tip.map.auto_subscribe_300_500";
            public const string AutoSubscribe100To500 = "$tip.map.auto_subscribe_100_500";
            public const string ClearTemporarySubscriptions = "$tip.map.clear_temp_subscriptions";
            public const string CloneSplitScreen = "$tip.clone.split_screen";
            public const string TargetDistance = "$tip.target_distance";
            public const string HostPhotoLineup = "$tip.photo.lineup";
            public const string PhotoThreeAlt = "$tip.photo.three_alt";
            public const string PhotoThreeLine = "$tip.photo.three_line";
            public const string PhotoFiveWide = "$tip.photo.five_wide";
            public const string PhotoStep = "$tip.photo.step";
            public const string PhotoCircle = "$tip.photo.circle";
            public const string HostAutoReach = "$tip.host.auto_reach";
            public const string ItemPendant = "$tip.item_pendant";
            public const string PanoramaCapture = "$tip.panorama.capture";
            public const string PanoramaRefresh = "$tip.panorama.refresh";
            public const string PanoramaHotkey = "$tip.panorama.hotkey";
            public const string PanoramaQuality = "$tip.panorama.quality";
            public const string PanoramaCopyPath = "$tip.panorama.copy_path";
            public const string PanoramaOpenFolder = "$tip.panorama.open_folder";
        }

        private static GUIStyle _styleSelectionGrid;
        private static GUIStyle _styleButtonTabTrue;
        private static GUIStyle _styleButtonTabFalse;
        private static GUIStyle _styleButton;
        private static GUIStyle _styleButtonLeft;
        private static GUIStyle _styleTxt;
        private static GUIStyle _styleLabelCenter;
        private static GUIStyle _styleNumberInput;
        private static GUIStyle _styleHotKeyLabel;
        private static GUIStyle _styleInputCompact;
        private static GUIStyle _styleButtonCompact;
        private static GUIStyle _styleChatNativeButton;
        private static GUIStyle _styleChatNativeWindow;
        private static GUIStyle _styleChatNativeBox;
        private static GUIStyle _styleChatNativeTextArea;
        private static GUIStyle _styleChatNativeLabel;
        private static bool _stylesInited = false;
        public static void EnsureStyles()
        {
            if (_stylesInited) return;

            _styleSelectionGrid = CreateStyleSelectionGrid();
            _styleButtonTabTrue = CreateStyleButtonTab(true);
            _styleButtonTabFalse = CreateStyleButtonTab(false);
            _styleButton = CreateStyleButton();
            _styleButtonLeft = CreateStyleButtonLeft();
            _styleTxt = CreateTxtStyle();
            _styleLabelCenter = CreateLabelStyleCenter();
            _styleNumberInput = new GUIStyle(_styleLabelCenter)
            {
                fontSize = _styleButton.fontSize,
                wordWrap = false
            };
            RoundedUI.InputStyle(_styleNumberInput);
            SetReadableTextColors(_styleNumberInput);
            _styleHotKeyLabel = new GUIStyle(GUI.skin.label)
            {
                fontSize = _styleButton.fontSize,
                richText = true,
                wordWrap = true,
                fixedHeight = 0f
            };
            _styleInputCompact = CreateInputCompactStyle();
            _styleButtonCompact = CreateButtonCompactStyle();
            CreateChatNativeStyles();

            _stylesInited = true;
        }

        private static void CreateChatNativeStyles()
        {
            _styleChatNativeButton = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 18,
                richText = true
            };
            SetReadableTextColors(_styleChatNativeButton);
            _styleChatNativeWindow = new GUIStyle(GUI.skin.window)
            {
                fontSize = 18,
                richText = true
            };
            SetReadableTextColors(_styleChatNativeWindow);
            _styleChatNativeBox = new GUIStyle(GUI.skin.box)
            {
                fontSize = 18,
                richText = true
            };
            SetReadableTextColors(_styleChatNativeBox);
            _styleChatNativeTextArea = new GUIStyle(GUI.skin.textArea)
            {
                fontSize = 18
            };
            SetReadableTextColors(_styleChatNativeTextArea);
            _styleChatNativeLabel = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 18,
                richText = true,
                wordWrap = true
            };
            SetReadableTextColors(_styleChatNativeLabel);
        }

        private static void SetReadableTextColors(GUIStyle style)
        {
            style.normal.textColor = Color.white;
            style.onNormal.textColor = Color.white;
            style.hover.textColor = Color.white;
            style.onHover.textColor = Color.white;
            style.active.textColor = Color.white;
            style.onActive.textColor = Color.white;
            style.focused.textColor = Color.white;
            style.onFocused.textColor = Color.white;
        }
        public static void UI_ChuShiHua()
        {
            anniuTexture = RoundedUI.Texture(130, 130, 130);
            anniuTexture2 = RoundedUI.Texture(0, 190, 146);
            anniuTexture3 = RoundedUI.Texture(0, 112, 215);

            //LoadCacheFromFile(); // 加载翻译缓存
            //Debug.Log("buttonHeight : " + buttonHeight);
        }
        private static GUIStyle CreateStyleSelectionGrid()
        {
            var styleButton = new GUIStyle(GUI.skin.button)
            {
                normal = { background = anniuTexture, textColor = new Color32(220, 220, 220, 255) },
                onNormal = { background = anniuTexture2 },
                active = { background = anniuTexture2 },
                hover = { background = anniuTexture2, textColor = Color.white },
                onHover = { background = anniuTexture2 },
                alignment = TextAnchor.MiddleLeft,
                fontSize = 20,
                richText = true
            };
            return styleButton;
        }

        private static GUIStyle CreateStyleButtonTab(bool tab)
        {
            var styleButton = new GUIStyle(GUI.skin.button)
            {
                normal = { background = tab ? anniuTexture2 : anniuTexture, textColor = new Color32(220, 220, 220, 255) },
                active = { background = anniuTexture2 },
                hover = { background = tab ? anniuTexture : anniuTexture2, textColor = Color.white },
                alignment = TextAnchor.MiddleCenter,
                fontSize = 20
            };
            return styleButton;
        }

        private static GUIStyle CreateStyleButton()
        {
            var styleButton = new GUIStyle(GUI.skin.button)
            {
                normal = { background = anniuTexture, textColor = Color.white },
                active = { background = anniuTexture2 },
                hover = { background = anniuTexture2, textColor = Color.black },
                alignment = TextAnchor.MiddleCenter,
                fontSize = 20
            };
            return styleButton;
        }
        private static GUIStyle CreateStyleButtonLeft()
        {
            var styleButton = new GUIStyle(GUI.skin.button)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 20
            };
            styleButton.normal.background = anniuTexture;
            styleButton.active.background = anniuTexture2;
            styleButton.hover.background = anniuTexture2;
            styleButton.normal.textColor = Color.white;
            styleButton.hover.textColor = Color.black;
            return styleButton;
        }

        private static GUIStyle CreateTxtStyle()
        {
            var styleTxt = new GUIStyle(GUI.skin.textField)
            {
                alignment = TextAnchor.MiddleLeft,
                fontSize = 20
            };
            styleTxt.normal.textColor = Color.white;
            return styleTxt;
        }

        private static GUIStyle CreateInputCompactStyle()
        {
            var style = new GUIStyle(GUI.skin.textField)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 16,
                fixedHeight = 28f
            };
            style.normal.textColor = Color.white;
            style.padding = new RectOffset(6, 6, 4, 4);
            return style;
        }

        private static GUIStyle CreateButtonCompactStyle()
        {
            var style = new GUIStyle(GUI.skin.button)
            {
                normal = { background = anniuTexture, textColor = Color.white },
                active = { background = anniuTexture2 },
                hover = { background = anniuTexture2, textColor = Color.black },
                alignment = TextAnchor.MiddleCenter,
                fontSize = 16,
                fixedHeight = 28f
            };
            return style;
        }

        private static GUIStyle CreateLabelStyleCenter()
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 16,
                wordWrap = true
            };
            style.normal.textColor = Color.gray;
            return style;
        }

        
        // 缓存上一次生成的玩家名字，用于比较是否变化
        private static List<string> lastHumanNames = new List<string>();

        private static void AppendHostHumans(List<string> tempNames, List<string> tempTokens, NetHost host, ref int displayNo)
        {
            if (host == null || host.players == null)
            {
                return;
            }

            for (int i = 0; i < host.players.Count; i++)
            {
                NetPlayer player = host.players[i];
                if (player == null || player.human == null)
                {
                    continue;
                }

                uint coopIndex = player.localCoopIndex;
                bool hasMultiplePlayers = host.players.Count > 1;
                string suffix = (!hasMultiplePlayers || coopIndex == 0) ? "" : $"分身{coopIndex}";
                string name = $"{displayNo}.{host.name}{suffix}";
                tempNames.Add(ColorfulSpeek.colorshows(name));
                if (tempTokens != null)
                {
                    tempTokens.Add(Chat.GetHumanTargetToken(player.human));
                }
                displayNo++;
            }
        }

        private static void BuildHumanListEntries(List<string> tempNames, List<string> tempTokens, bool quanyuankongzhi)
        {
            if (quanyuankongzhi)
            {
                string quanyuan = UI.TranslateButtonText("全员控制");
                tempNames.Add(ColorfulSpeek.colorshows(quanyuan));
                if (tempTokens != null)
                {
                    tempTokens.Add(Chat.AllTargetsToken);
                }
            }

            if (NetGame.instance == null)
            {
                return;
            }

            int displayNo = 1;
            AppendHostHumans(tempNames, tempTokens, NetGame.instance.server, ref displayNo);

            List<NetHost> hosts = NetGame.instance.readyclients;
            if (hosts == null)
            {
                return;
            }

            for (int j = 0; j < hosts.Count; j++)
            {
                AppendHostHumans(tempNames, tempTokens, hosts[j], ref displayNo);
            }
        }

        private static bool TryResolveHumanFromHost(NetHost host, int targetIndex, ref int currentIndex, out Human human)
        {
            human = null;
            if (host == null || host.players == null)
            {
                return false;
            }

            for (int i = 0; i < host.players.Count; i++)
            {
                NetPlayer player = host.players[i];
                if (player == null || player.human == null)
                {
                    continue;
                }

                if (currentIndex == targetIndex)
                {
                    human = player.human;
                    return true;
                }

                currentIndex++;
            }

            return false;
        }

        private static IEnumerable<Human> EnumerateHumansInListOrder()
        {
            if (NetGame.instance == null)
            {
                yield break;
            }

            NetHost server = NetGame.instance.server;
            if (server != null && server.players != null)
            {
                for (int i = 0; i < server.players.Count; i++)
                {
                    NetPlayer player = server.players[i];
                    if (player != null && player.human != null)
                    {
                        yield return player.human;
                    }
                }
            }

            List<NetHost> hosts = NetGame.instance.readyclients;
            if (hosts == null)
            {
                yield break;
            }

            for (int i = 0; i < hosts.Count; i++)
            {
                NetHost host = hosts[i];
                if (host == null || host.players == null)
                {
                    continue;
                }

                for (int j = 0; j < host.players.Count; j++)
                {
                    NetPlayer player = host.players[j];
                    if (player != null && player.human != null)
                    {
                        yield return player.human;
                    }
                }
            }
        }

        public static Human GetHumanByListIndex(int index, bool quanyuankongzhi = true)
        {
            if (index < 0)
            {
                return null;
            }

            if (quanyuankongzhi && index == 0)
            {
                return null;
            }

            int currentIndex = quanyuankongzhi ? 1 : 0;
            foreach (Human currentHuman in EnumerateHumansInListOrder())
            {
                if (currentIndex == index)
                {
                    return currentHuman;
                }

                currentIndex++;
            }

            return null;
        }

        public static string GetHumanTargetTokenByListIndex(int index, bool quanyuankongzhi = true)
        {
            return Chat.GetHumanTargetToken(GetHumanByListIndex(index, quanyuankongzhi));
        }

        public static Human GetHumanByTargetTokenOrListIndex(string targetToken, int index, bool quanyuankongzhi = true)
        {
            if (targetToken == Chat.AllTargetsToken)
            {
                return null;
            }

            Human target = Chat.ResolveRepresentativeHumanByTargetToken(targetToken);
            if (target != null)
            {
                return target;
            }

            if (!string.IsNullOrEmpty(targetToken))
            {
                return null;
            }

            return GetHumanByListIndex(index, quanyuankongzhi);
        }

        public static int GetHumanListIndex(Human targetHuman, bool quanyuankongzhi = true)
        {
            if (targetHuman == null)
            {
                return -1;
            }

            int currentIndex = quanyuankongzhi ? 1 : 0;
            foreach (Human currentHuman in EnumerateHumansInListOrder())
            {
                if (currentHuman == targetHuman)
                {
                    return currentIndex;
                }

                currentIndex++;
            }

            return -1;
        }

        public static int GetLocalHumanListIndex(bool quanyuankongzhi = true)
        {
            Human localHuman = Human.Localplayer;
            if (localHuman == null && NetGame.instance != null && NetGame.instance.local != null && NetGame.instance.local.players != null && NetGame.instance.local.players.Count > 0)
            {
                NetPlayer localPlayer = NetGame.instance.local.players[0];
                if (localPlayer != null)
                {
                    localHuman = localPlayer.human;
                }
            }

            int resolvedIndex = GetHumanListIndex(localHuman, quanyuankongzhi);
            if (resolvedIndex >= 0)
            {
                return resolvedIndex;
            }

            return quanyuankongzhi ? 1 : 0;
        }

        private static void UpdateHumanListCache(List<string> tempNames)
        {
            bool listChanged = lastHumanNames.Count != tempNames.Count;
            if (!listChanged)
            {
                for (int i = 0; i < tempNames.Count; i++)
                {
                    if (lastHumanNames[i] != tempNames[i])
                    {
                        listChanged = true;
                        break;
                    }
                }
            }

            if (listChanged)
            {
                humanNames = tempNames.ToArray();
                lastHumanNames = new List<string>(tempNames);
                GUI.changed = true;
            }
        }

        public static int CreatHumanList(int index, bool quanyuankongzhi = true)
        {
            try
            {
                List<string> tempNames = new List<string>();
                BuildHumanListEntries(tempNames, null, quanyuankongzhi);
                UpdateHumanListCache(tempNames);

                // 绘制 SelectionGrid
                index = GUILayout.SelectionGrid(index, humanNames, 1, styleSelectionGrid());

                // 防止 index 超出范围
                int totalCount = humanNames.Length;
                index = (index >= totalCount) ? 0 : index;

                return index;
            }
            catch (Exception e)
            {
                Debug.LogError("CreatHumanList 出错: " + e);
                return 0;
            }
        }

        public static bool TryCreatHumanListTargetToken(ref int index, bool quanyuankongzhi, out string targetToken)
        {
            targetToken = string.Empty;
            try
            {
                List<string> tempNames = new List<string>();
                List<string> tempTokens = new List<string>();
                BuildHumanListEntries(tempNames, tempTokens, quanyuankongzhi);
                UpdateHumanListCache(tempNames);

                index = GUILayout.SelectionGrid(index, humanNames, 1, styleSelectionGrid());

                int totalCount = humanNames.Length;
                index = (index >= totalCount) ? 0 : index;
                if (index < 0 || index >= tempTokens.Count)
                {
                    return false;
                }

                targetToken = tempTokens[index];
                return !string.IsNullOrEmpty(targetToken);
            }
            catch (Exception e)
            {
                Debug.LogError("CreatHumanListTargetToken 出错: " + e);
                return false;
            }
        }

        public static GUIStyle styleSelectionGrid() => _styleSelectionGrid;

        public static GUIStyle styleButton_Tab(bool tab) => tab ? _styleButtonTabTrue : _styleButtonTabFalse;
        public static GUIStyle styleButton() => _styleButton;

        public static GUIStyle styleButton_Left() => _styleButtonLeft;
        public static GUIStyle SetTxtStyle() => _styleTxt;
        public static GUIStyle SetLabelStyle_JuZhong() => _styleLabelCenter;
        public static GUIStyle SetInputCompactStyle() => _styleInputCompact;
        public static GUIStyle styleButton_Compact() => _styleButtonCompact;
        public static GUIStyle styleChatNativeButton() => _styleChatNativeButton;
        public static GUIStyle styleChatNativeWindow() => _styleChatNativeWindow;
        public static GUIStyle styleChatNativeBox() => _styleChatNativeBox;
        public static GUIStyle styleChatNativeTextArea() => _styleChatNativeTextArea;
        public static GUIStyle styleChatNativeLabel() => _styleChatNativeLabel;

        // 缓存高度
        internal static readonly Dictionary<string, float> heightCache = new();

        public static float GetButtonHeight(GUIStyle style, string sampleText = "按钮")
        {
            if (heightCache.TryGetValue(sampleText, out float h))
            {
                return h;
            }

            float lineHeight = style.fontSize + style.padding.vertical;

            _tempContent.text = sampleText;
            Vector2 size = style.CalcSize(_tempContent);

            h = Mathf.Max(lineHeight, size.y);
            heightCache[sampleText] = h;

            return h;
        }


        public static LayoutDisposable Horizontal(params GUILayoutOption[] options)
        {
            GUILayout.BeginHorizontal(options);
            return new LayoutDisposable(GUILayout.EndHorizontal);
        }

        public static LayoutDisposable Vertical(params GUILayoutOption[] options)
        {
            GUILayout.BeginVertical(options);
            return new LayoutDisposable(GUILayout.EndVertical);
        }

        public static LayoutDisposable ScrollView(ref Vector2 scrollPos, params GUILayoutOption[] options)
        {
            scrollPos = GUILayout.BeginScrollView(scrollPos, options);
            return new LayoutDisposable(GUILayout.EndScrollView);
        }

        /// <summary>
        /// 布局 disposable 类，利用using语句自动调用End方法
        /// </summary>
        public struct LayoutDisposable : IDisposable
        {
            private Action _onDispose;

            public LayoutDisposable(Action onDispose)
            {
                _onDispose = onDispose;
            }

            // using块结束时自动调用
            public void Dispose()
            {
                _onDispose?.Invoke();
            }
        }
        public static void CreateHotKey(string name, ref List<KuaiJieJian_Type> keycodes, int shuzi = 0, string tishi = "")
        {
            string text = GetHotkeyDisplayText(keycodes, shuzi);
            if (!string.IsNullOrEmpty(name))
            {
                text = TranslateButtonText(name) + "： " + text;
            }
            if (!string.IsNullOrEmpty(tishi))
            {
                text += " " + TranslateButtonText(tishi);
            }

            GUILayout.Label(GetColoredName(text), _styleHotKeyLabel, GUILayout.ExpandWidth(true));
        }

        // 缓存按钮显示文字，避免每帧生成
        internal static Dictionary<string, string> nameCache = new Dictionary<string, string>();

        private static string GetColoredName(string name)
        {
            if (!nameCache.TryGetValue(name, out string colored))
            {
                colored = ColorfulSpeek.colorshows(name);
                nameCache[name] = colored;
            }
            return colored;
        }

        public static string TranslateColoredText(string text)
        {
            return GetColoredName(TranslateButtonText(text));
        }

        internal static readonly Dictionary<string, GUIContent> contentCache = new();
        private static readonly Dictionary<string, string> translationCache = new Dictionary<string, string>();
        private static string cachedLanguageName;
        private static string cachedLanguageCode;

        private static GUIContent GetContent(string text)
        {
            if (!contentCache.TryGetValue(text, out var content))
            {
                content = new GUIContent(text);
                contentCache[text] = content;
            }
            return content;
        }

        private static string GetHotkeyDisplayText(List<KuaiJieJian_Type> keycodes, int shuzi)
        {
            string hotkeyText = HotKey.GetKeyName(keycodes, shuzi);
            return hotkeyText == NoHotkeyText ? TranslateButtonText(NoHotkeyText) : hotkeyText;
        }

        private static string MakeTextId(string id, string arg)
        {
            return $"{id}{TextIdArgSeparator}{arg}";
        }

        // 浮点版
        public static void CreatShuZhi(string name, ref float zhi, float min, float max, float add, Action callback = null, float? yuan = null, string tooltip = null)
        {
            GUILayout.BeginHorizontal();

            name = TranslateButtonText(name);
            GUILayout.Label(GetColoredName(name));
            Rect labelRect = GUILayoutUtility.GetLastRect();
            if (!string.IsNullOrEmpty(tooltip) && labelRect.Contains(Event.current.mousePosition))
            {
                currentTooltip = TranslateButtonText(tooltip);
                currentTooltipPos = Event.current.mousePosition;
            }
            GUILayout.FlexibleSpace();

            if (GUILayout.Button(GetColoredName("-"), UI.styleButton()))
            {
                float oldValue = zhi;
                zhi = Mathf.Max(min, Mathf.Round((zhi - add) * 10f) / 10f);
                if (Math.Abs(zhi - oldValue) > 0.001f) callback?.Invoke();
            }

            // 缓存显示字符串，减少每帧生成
            string displayStr = zhi.ToString("0.0");
            displayStr = GUILayout.TextField(displayStr, _styleNumberInput);
            if (float.TryParse(displayStr, out float inputValue))
            {
                inputValue = Mathf.Clamp(inputValue, min, max);
                float roundedValue = Mathf.Round(inputValue * 10f) / 10f;
                if (Math.Abs(zhi - roundedValue) > 0.001f)
                {
                    zhi = roundedValue;
                    callback?.Invoke();
                }
            }

            if (GUILayout.Button(GetColoredName("+"), UI.styleButton()))
            {
                float oldValue = zhi;
                zhi = Mathf.Min(max, Mathf.Round((zhi + add) * 10f) / 10f);
                if (Math.Abs(zhi - oldValue) > 0.001f) callback?.Invoke();
            }

            GUILayout.FlexibleSpace();
            if (yuan.HasValue && GUILayout.Button(GetColoredName(TranslateButtonText("重置")), UI.styleButton()))
            {
                float oldValue = zhi;
                zhi = Mathf.Round(yuan.Value * 10f) / 10f;
                if (Math.Abs(zhi - oldValue) > 0.001f) callback?.Invoke();
            }

            GUILayout.EndHorizontal();
        }

        // 整数版
        public static void CreatShuZhi(string name, ref int zhi, int min, int max, int add, Action callback = null, int? yuan = null, string tooltip = null)
        {
            GUILayout.BeginHorizontal();

            name = TranslateButtonText(name);
            GUILayout.Label(GetColoredName(name));
            Rect labelRect = GUILayoutUtility.GetLastRect();
            if (!string.IsNullOrEmpty(tooltip) && labelRect.Contains(Event.current.mousePosition))
            {
                currentTooltip = TranslateButtonText(tooltip);
                currentTooltipPos = Event.current.mousePosition;
            }
            GUILayout.FlexibleSpace();

            if (GUILayout.Button(GetColoredName("-"), UI.styleButton()))
            {
                int oldValue = zhi;
                zhi = Mathf.Max(min, zhi - add);
                if (zhi != oldValue) callback?.Invoke();
            }

            string displayStr = zhi.ToString();
            displayStr = GUILayout.TextField(displayStr, _styleNumberInput);
            if (int.TryParse(displayStr, out int inputValue))
            {
                inputValue = Mathf.Clamp(inputValue, min, max);
                if (inputValue != zhi)
                {
                    zhi = inputValue;
                    callback?.Invoke();
                }
            }

            if (GUILayout.Button(GetColoredName("+"), UI.styleButton()))
            {
                int oldValue = zhi;
                zhi = Mathf.Min(max, zhi + add);
                if (zhi != oldValue) callback?.Invoke();
            }

            GUILayout.FlexibleSpace();
            if (yuan.HasValue && GUILayout.Button(GetColoredName("重置"), UI.styleButton()))
            {
                int oldValue = zhi;
                zhi = yuan.Value;
                if (zhi != oldValue) callback?.Invoke();
            }

            GUILayout.EndHorizontal();
        }

        // 文本框
        public static void CreatWenBenKuang(string name, ref string str, int maxChang, int KuanDuan, Action callback = null)
        {
            GUILayout.BeginHorizontal();

            if (!string.IsNullOrEmpty(name))
            {
                name = TranslateButtonText(name);
                GUILayout.Label(GetColoredName(name));
            }

            string newStr = GUILayout.TextField(str, SetTxtStyle(), GUILayout.Width(KuanDuan));
            if (newStr != str)
            {
                if (newStr.Length > maxChang)
                    newStr = newStr.Substring(0, maxChang);

                str = newStr;
                callback?.Invoke();
            }

            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        public static void CreatShuRuShuZhi(string name, ref string str, int maxLength, Action applyCallback, Action resetCallback, string tooltip = null, float labelWidth = 96f, float inputWidth = 92f, float buttonWidth = 58f)
        {
            GUILayout.BeginHorizontal();

            string translatedName = TranslateButtonText(name);
            GUILayout.Label(GetColoredName(translatedName), GUILayout.Width(labelWidth));

            string newStr = GUILayout.TextField(str ?? string.Empty, SetInputCompactStyle(), GUILayout.Width(inputWidth));
            if (newStr.Length > maxLength)
            {
                newStr = newStr.Substring(0, maxLength);
            }
            str = newStr;

            string applyText = TranslateButtonText("更改");
            GUIContent applyContent = GetContent(GetColoredName(applyText));
            Rect applyRect = GUILayoutUtility.GetRect(applyContent, styleButton_Compact(), GUILayout.Width(buttonWidth), GUILayout.Height(28f));
            if (GUI.Button(applyRect, applyContent, styleButton_Compact()))
            {
                applyCallback?.Invoke();
            }

            string resetText = TranslateButtonText("重置");
            GUIContent resetContent = GetContent(GetColoredName(resetText));
            Rect resetRect = GUILayoutUtility.GetRect(resetContent, styleButton_Compact(), GUILayout.Width(buttonWidth), GUILayout.Height(28f));
            if (GUI.Button(resetRect, resetContent, styleButton_Compact()))
            {
                resetCallback?.Invoke();
            }

            if (!string.IsNullOrEmpty(tooltip))
            {
                Vector2 mousePos = Event.current.mousePosition;
                if (applyRect.Contains(mousePos) || resetRect.Contains(mousePos))
                {
                    currentTooltip = TranslateButtonText(tooltip);
                }
            }

            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        // 颜色按钮框
        public static void CreatYanSeKuang(string name, string strYanSe, Action callback)
        {
            GUILayout.BeginHorizontal();

            if (!string.IsNullOrEmpty(name))
            {
                name = TranslateButtonText(name);
                GUILayout.Label(GetColoredName(name));
            }

            // 缓存按钮文本，避免每帧重复生成
            string btnText = $"<color={strYanSe}>{strYanSe}</color>";
            UI.CreatAnNiu(btnText, false, callback);

            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        // 分割线（线条样式可缓存）
        private static GUIStyle lineStyle;
        public static void CreatFenGeXian()
        {
            if (lineStyle == null)
            {
                lineStyle = new GUIStyle(GUI.skin.box);
                lineStyle.border = new RectOffset(0, 0, 0, 0);
            }

            GUILayout.Box("", lineStyle, GUILayout.ExpandWidth(true), GUILayout.Height(2));
        }

        // 左侧按钮
        public static void CreatAnNiu_Left(string name, bool chuizhijuzhong = true, Action callback = null, string tooltip = null)
        {
            if (chuizhijuzhong)
            {
                GUILayout.BeginVertical();
                GUILayout.FlexibleSpace();
            }

            string coloredName = GetColoredName(name);
            GUIContent content = GetContent(coloredName);

            Rect buttonRect = GUILayoutUtility.GetRect(content, styleButton()); // 布局计算用 styleButton()

            if (GUI.Button(buttonRect, content, styleButton_Left()))
            {
                callback?.Invoke();
            }

            if (!string.IsNullOrEmpty(tooltip) && buttonRect.Contains(Event.current.mousePosition))
            {
                currentTooltip = TranslateButtonText(tooltip);
            }

            if (chuizhijuzhong)
            {
                GUILayout.FlexibleSpace();
                GUILayout.EndVertical();
            }

            buttonHeight = GetButtonHeight(styleButton(), coloredName) + 6;
        }

        // 一般按钮
        public static void CreatAnNiu(string name, bool chuizhijuzhong = true, Action callback = null, string tooltip = null)
        {
            if (chuizhijuzhong)
            {
                GUILayout.BeginVertical();
                GUILayout.FlexibleSpace();
            }

            name = TranslateButtonText(name);
            string coloredName = GetColoredName(name); // 缓存彩色字符串
            GUIContent content = GetContent(coloredName);

            Rect buttonRect = GUILayoutUtility.GetRect(content, styleButton());

            if (GUI.Button(buttonRect, content, styleButton()))
            {
                callback?.Invoke();
            }

            if (!string.IsNullOrEmpty(tooltip) && buttonRect.Contains(Event.current.mousePosition))
            {
                currentTooltip = TranslateButtonText(tooltip);
            }

            if (chuizhijuzhong)
            {
                GUILayout.FlexibleSpace();
                GUILayout.EndVertical();
            }

            buttonHeight = GetButtonHeight(styleButton(), coloredName) + 6;
        }

        public static bool Button(string name, params GUILayoutOption[] options)
        {
            return Button(name, styleButton(), options);
        }

        public static void Label(string text, params GUILayoutOption[] options)
        {
            // 动态数值不进入名称缓存；字号、菜单配色和全局 GUI 缩放与其他控件一致。
            GUILayout.Label(ColorfulSpeek.colorshows(text), _styleHotKeyLabel, options);
        }

        // Fixed-position widgets share the same menu colors and styles as GUILayout controls.
        // Keep Rect by reference for the protected x64 build on the game's Mono runtime.
        public static void LabelAt(ref Rect rect, string text, GUIStyle style = null)
        {
            GUIStyle labelStyle = style ?? _styleHotKeyLabel;
            string colored = ColorfulSpeek.colorshows(text);
            if (labelStyle.fontSize > 0 && labelStyle.fontSize != 20)
                colored = colored.Replace("<size=20>", "<size=" + labelStyle.fontSize + ">");
            GUI.Label(rect, colored, labelStyle);
        }

        public static bool ButtonAt(ref Rect rect, string name, bool selected = false)
        {
            return GUI.Button(rect, TranslateColoredText(name), selected ? styleButton_Tab(true) : styleButton());
        }
        public static bool ButtonAt(ref Rect rect, string name, GUIStyle style)
        {
            string colored = TranslateColoredText(name);
            if (style.fontSize > 0 && style.fontSize != 20)
                colored = colored.Replace("<size=20>", "<size=" + style.fontSize + ">");
            return GUI.Button(rect, colored, style);
        }

        public static bool Button(string name, GUIStyle style, params GUILayoutOption[] options)
        {
            string translatedName = TranslateButtonText(name);
            return GUILayout.Button(GetColoredName(translatedName), style ?? styleButton(), options);
        }

        public static bool TabButton(string name, bool tab, params GUILayoutOption[] options)
        {
            return Button(name, styleButton_Tab(tab), options);
        }

        public static string[] TranslateButtonTexts(string[] names, bool colored = false)
        {
            if (names == null)
            {
                return new string[0];
            }

            string[] result = new string[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                string translated = TranslateButtonText(names[i]);
                result[i] = colored ? GetColoredName(translated) : translated;
            }

            return result;
        }

        // Tab按钮
        public static void CreatAnNiu_AnXia(string name, ref bool tab, bool chuizhijuzhong = true, Action callback = null, string tooltip = null)
        {
            if (chuizhijuzhong)
            {
                GUILayout.BeginVertical();
                GUILayout.FlexibleSpace();
            }

            name = TranslateButtonText(name);
            string coloredName = GetColoredName(name); // 缓存彩色字符串
            GUIContent content = GetContent(coloredName);

            Rect buttonRect = GUILayoutUtility.GetRect(content, styleButton_Tab(tab));

            if (GUI.Button(buttonRect, content, styleButton_Tab(tab)))
            {
                tab = !tab;
                callback?.Invoke();
            }

            if (!string.IsNullOrEmpty(tooltip) && buttonRect.Contains(Event.current.mousePosition))
            {
                currentTooltip = TranslateButtonText(tooltip);
            }

            if (chuizhijuzhong)
            {
                GUILayout.FlexibleSpace();
                GUILayout.EndVertical();
            }

            buttonHeight = GetButtonHeight(styleButton(), coloredName) + 6;
        }

        // 缓存样式
        private static GUIStyle tooltipStyle;
        private static readonly Dictionary<Texture2D, GUIStyle> uiBoxStyles = new Dictionary<Texture2D, GUIStyle>();

        // IMGUI 在本游戏的 Linear 项目中绘图时需要显式启用 sRGB 写入。
        // 图片不继承按钮的灰色/禁用态；绘制后恢复调用者的所有状态。
        public static void DrawImage(ref Rect rect, Texture texture, ScaleMode scaleMode, bool alphaBlend = true)
        {
            if (Event.current.type != EventType.Repaint || texture == null) return;
            Color previousColor = GUI.color;
            bool previousEnabled = GUI.enabled;
            bool previousSrgbWrite = GL.sRGBWrite;
            try
            {
                GUI.color = Color.white;
                GUI.enabled = true;
                GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
                GUI.DrawTexture(rect, texture, scaleMode, alphaBlend);
            }
            finally
            {
                GL.sRGBWrite = previousSrgbWrite;
                GUI.enabled = previousEnabled;
                GUI.color = previousColor;
            }
        }

        public static void CreatUiBox(Rect rect, Texture2D texture)
        {
            if (!uiBoxStyles.TryGetValue(texture, out var uiBoxStyle))
            {
                uiBoxStyle = new GUIStyle
                {
                    normal = { background = texture },
                    border = new RectOffset(RoundedUI.Radius, RoundedUI.Radius, RoundedUI.Radius, RoundedUI.Radius)
                };
                uiBoxStyles[texture] = uiBoxStyle;
            }
            GUI.Box(rect, GUIContent.none, uiBoxStyle);
        }

        public static void DrawTooltip()
        {
            if (string.IsNullOrEmpty(currentTooltip)) return;

            if (tooltipStyle == null)
            {
                tooltipStyle = new GUIStyle(GUI.skin.box)
                {
                    wordWrap = true,
                    alignment = TextAnchor.MiddleCenter,
                    padding = new RectOffset(8, 8, 6, 6)
                };
            }

            // 缓存彩色文本
            string coloredText = GetColoredName(currentTooltip);

            // 获取鼠标位置
            Vector2 mousePos = ScreenToGuiPoint(Input.mousePosition);

            float maxWidth = 300;
            Vector2 contentSize = tooltipStyle.CalcSize(new GUIContent(coloredText));
            float width = Mathf.Min(contentSize.x + 16, maxWidth);
            float height = tooltipStyle.CalcHeight(new GUIContent(coloredText), width);

            Rect rect = new Rect(mousePos.x + 15, mousePos.y + 15, width, height + 12);
            GUI.Box(rect, coloredText, tooltipStyle);
        }

        // 正在翻译的记录（防止重复请求）
        private static HashSet<Tuple<string, string>> pendingTranslations = new();

        private static bool TryGetDynamicHotkeyLabelInfo(string originalText, out string baseText, out List<KuaiJieJian_Type> keycodes, out int shuzi)
        {
            baseText = null;
            keycodes = null;
            shuzi = 0;

            switch (originalText)
            {
                case "菜单(Tab)":
                    baseText = "菜单";
                    keycodes = HotKey.CaiDan;
                    return true;
                case "玩家控制(P)":
                    baseText = "玩家控制";
                    keycodes = HotKey.WanJiaKongZhi;
                    return true;
                case "功能开关(K)":
                    baseText = "功能开关";
                    keycodes = HotKey.GongNengKaiGuan;
                    return true;
                case "物体控制(I)":
                    baseText = "物体控制";
                    keycodes = HotKey.WuTiKongZhi;
                    return true;
                case "换图(H)":
                    baseText = "换图";
                    keycodes = HotKey.HuanTu;
                    return true;
                case "设置(O)":
                    baseText = "设置";
                    keycodes = HotKey.SheZhi;
                    return true;
                case "传送至(C)":
                    baseText = "传送至";
                    keycodes = HotKey.ChuanSongChuangKou;
                    return true;
                case "悬浮于(X)":
                    baseText = "悬浮于";
                    keycodes = HotKey.XuanFuChuangKou;
                    return true;
                case "牵手(Z)":
                    baseText = "牵手";
                    keycodes = HotKey.QianShouChuangKou;
                    return true;
                case "亲亲(G)":
                    baseText = "亲亲";
                    keycodes = HotKey.QinQinChuangKou;
                    return true;
                case "载点(Ctrl+F)":
                    baseText = "载点";
                    keycodes = HotKey.ZaiRuZiJi;
                    return true;
                case "上一关(PgUp)":
                    baseText = "上一关";
                    keycodes = HotKey.ShangYiGuan;
                    return true;
                case "下一关(PgDn)":
                    baseText = "下一关";
                    keycodes = HotKey.XiaYiGuan;
                    return true;
                case "重置物品(F3)":
                    baseText = "重置物品";
                    keycodes = HotKey.ChongZhiWuPin;
                    return true;
                case "召集(F2)":
                    baseText = "召集";
                    keycodes = HotKey.JiHe;
                    return true;
                default:
                    return false;
            }
        }

        private static bool TryBuildDynamicHotkeyLabel(string originalText, string targetLang, out string translatedText)
        {
            translatedText = null;

            if (!TryGetDynamicHotkeyLabelInfo(originalText, out string baseText, out List<KuaiJieJian_Type> keycodes, out int shuzi))
            {
                return false;
            }

            string translatedBaseText = TranslateTextInternal(baseText, targetLang);
            string hotkeyText = HotKey.GetKeyName(keycodes, shuzi);

            translatedText = hotkeyText == NoHotkeyText
                ? translatedBaseText
                : $"{translatedBaseText}({hotkeyText})";

            return true;
        }

        private static string TranslateTextInternal(string originalText, string targetLang)
        {
            if (IsTextId(originalText))
            {
                string cacheKey = MakeTranslationCacheKey(originalText, targetLang);
                if (translationCache.TryGetValue(cacheKey, out string cached))
                {
                    return cached;
                }

                if (TryTranslateTextId(originalText, targetLang, out string idResult))
                {
                    translationCache[cacheKey] = idResult;
                    return idResult;
                }
            }

            if (targetLang == "Chinese Simplified")
            {
                return originalText;
            }

            if (buttonTranslations.TryGetValue(originalText, out var langDict) &&
                langDict.TryGetValue(targetLang, out var result))
            {
                return result;
            }

            return originalText;
        }

        private static bool IsTextId(string text)
        {
            return text.Length > 0 && text[0] == TextIdPrefix;
        }

        private static string MakeTranslationCacheKey(string text, string targetLang)
        {
            return $"{targetLang ?? string.Empty}{TranslationCacheSeparator}{text}";
        }

        private static bool TryTranslateTextId(string text, string targetLang, out string translatedText)
        {
            translatedText = null;
            if (!IsTextId(text))
            {
                return false;
            }

            string id = text;
            string arg = null;
            int argStart = text.IndexOf(TextIdArgSeparator);
            if (argStart >= 0)
            {
                id = text.Substring(0, argStart);
                arg = text.Substring(argStart + 1);
            }

            if (!string.IsNullOrEmpty(targetLang) &&
                targetLang != "Chinese Simplified" &&
                idTranslations.TryGetValue(id, out var langDict) &&
                langDict.TryGetValue(targetLang, out var result))
            {
                translatedText = FormatTextIdResult(result, arg);
                return true;
            }

            if (idChineseText.TryGetValue(id, out string fallback))
            {
                translatedText = FormatTextIdResult(fallback, arg);
                return true;
            }

            translatedText = text;
            return true;
        }

        private static string FormatTextIdResult(string text, string arg)
        {
            return arg == null ? text : string.Format(text, arg);
        }

        // 调用方只用这个：返回已知翻译，没翻译就先返回原文，后台自动补全
        public static string TranslateButtonText(string originalText)
        {
            if (string.IsNullOrEmpty(originalText))
            {
                return originalText;
            }

            string targetLang = LocalizationManager.CurrentLanguage;

            if (originalText.IndexOf('(') >= 0 &&
                TryBuildDynamicHotkeyLabel(originalText, targetLang, out string dynamicLabel))
            {
                return dynamicLabel;
            }

            return TranslateTextInternal(originalText, targetLang);
        }

        public static string GetCurrentLanguageCode()
        {
            string targetLang = LocalizationManager.CurrentLanguage;
            if (string.IsNullOrEmpty(targetLang))
            {
                return "en";
            }

            if (targetLang == cachedLanguageName)
            {
                return cachedLanguageCode;
            }

            cachedLanguageName = targetLang;
            cachedLanguageCode = LanguageNameToCode(targetLang);
            return cachedLanguageCode;
        }

        private static string LanguageNameToCode(string name)
        {
            return name switch
            {
                "English" => "en",
                "French" => "fra",
                "Spanish" => "spa",
                "German" => "de",
                "Russian" => "ru",
                "Italian" => "it",
                "Chinese" => "zh",
                "Chinese Simplified" => "zh",
                "ChineseTraditional" => "cht",
                "Japanese" => "jp",
                "Korean" => "kor",
                "Brazilian" => "pt", // 可选写 pt-BR，但通常 pt 足够
                "Portuguese" => "pt",
                "Turkish" => "tr",
                "Thai" => "th",
                "Indonesian" => "id",
                "Polish" => "pl",
                "Ukrainian" => "uk",
                "Arabic" => "ara",
                "Lithuanian" => "lt",
                _ => "en" // fallback
            };
        }

        // 异步翻译，并更新缓存（不重复请求）
        private static DateTime lastTranslateTime = DateTime.MinValue;

        private static async void StartTranslationAsync(string originalText, string targetLang)
        {
            var key = Tuple.Create(originalText, targetLang);
            if (pendingTranslations.Contains(key)) return;

            pendingTranslations.Add(key);

            // ✅ 频率限制：与上次翻译间隔 < 600ms，则等待
            TimeSpan delay = TimeSpan.FromMilliseconds(600);
            var timeSinceLast = DateTime.UtcNow - lastTranslateTime;
            if (timeSinceLast < delay)
                await Task.Delay(delay - timeSinceLast);

            lastTranslateTime = DateTime.UtcNow;

            // ✅ 语言名称 -> 语言代码
            string langCode = LanguageNameToCode(targetLang);

            string translated = await TranslateViaApi(originalText, langCode);
            pendingTranslations.Remove(key);

            if (!string.IsNullOrEmpty(translated))
            {
                if (!buttonTranslations.ContainsKey(originalText))
                    buttonTranslations[originalText] = new Dictionary<string, string>();

                buttonTranslations[originalText][targetLang] = translated;
                translationCache.Remove(MakeTranslationCacheKey(originalText, targetLang));
                SaveCacheToFile(); // ✅ 保存到本地
            }
        }


        private static async Task<string> TranslateViaApi(string text, string toLang)
        {
            try
            {
                WWWForm form = new WWWForm();
                form.AddField("text", text);
                form.AddField("from", "auto");
                form.AddField("to", toLang);

                using (UnityWebRequest www = UnityWebRequest.Post("https://tools.mgtv100.com/external/v1/baidu_translate", form))
                {
                    var request = www.SendWebRequest();
                    while (!request.isDone)
                        await Task.Yield();

                    if (www.isNetworkError || www.isHttpError)
                    {
                        Debug.LogWarning($"翻译失败: {www.error}");
                        return null;
                    }

                    string json = www.downloadHandler.text;
                    Debug.Log($"翻译返回: {json}");

                    // ✅ 手动提取 "trans_result":["xxx"]
                    string key = "\"trans_result\":[\"";
                    int start = json.IndexOf(key);
                    if (start >= 0)
                    {
                        start += key.Length;
                        int end = json.IndexOf("\"", start);
                        if (end > start)
                        {
                            string translated = json.Substring(start, end - start);
                            return translated;
                        }
                    }

                    Debug.LogWarning("翻译失败: 无法从 JSON 中提取结果");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"翻译失败: {e.Message}");
            }

            return null;
        }


        private static readonly Dictionary<string, string> idChineseText = new()
        {
            [Tip.Toggle] = "点按钮切换开关",
            [Tip.AutoReachFall] = "下落状态自动伸手",
            [Tip.AutoClimb] = "举起双手,贴着墙面站好（双手碰到墙），用快捷键 Ctrl+N 触发",
            [Tip.AutoBhop] = "速度大于3时，判断转向，自动转最佳角度",
            [Tip.FakeCullConflict] = "不要和触发器显示一起开",
            [Tip.Triggers] = "会显示检测区域、按钮、拉杆等交互物体。",
            [Tip.ZoneVisuals] = "包括检查点、过关点、死亡点",
            [Tip.DecryptNearby] = "显示30米内的物品机关提示和穿墙描边，以及150米内的对应物品；自动隐藏纯人物触发区域。长按Z两秒可记住视野内机关要求的物品，离开机关30米后仍可追踪；重新标记会替换目标，关闭模式清除标记。绿色表示已触发，红色表示未触发。",
            [Tip.FindDifferentNearby] = "自动显示8米内的不同处",
            [Tip.ItemControl] = "关闭菜单后，右键瞄准物品，按住右键+J控制；滚轮向下拉近、向上拉远，松开右键释放",
            [Tip.GuestPermission] = "建议开启，以便手动赋予个别玩家房主级权限。配合使用时，建议关闭 YxMod 设置中的“房主时默认打开客机权限”选项",
            [Tip.ChatPermission] = "建议开启，开启后玩家只能控制自己，仅可使用传送、挂件等功能",
            [Tip.ChatReceiveTranslate] = "开启后，收到的正常聊天会在聊天框追加一行译文",
            [Tip.ChatSendTranslate] = "发送普通聊天时按发送目标语言自动补发译文",
            [Tip.ChatLevelPrefix] = "关闭后不再给玩家名前面加 [练气] 这类等级前缀",
            [Tip.KeepWaypointPose] = "保留定点时的姿势",
            [Tip.KeepWaypointVelocity] = "保留定点时的速度",
            [Tip.KeepLoadVelocity] = "保留读点时的速度",
            [Tip.SendWaypointCommand] = "网络不佳时若常误触读点，建议开启此功能，通过发送 Q 指令实现定点。",
            [Tip.Speedometer] = "显示合速度、水平/垂直速度、速度平方，以及个人 mass、刚体总质量、weight、阻力、角阻力和举力；只读显示当前数值",
            [Tip.CustomGuiScale] = "在自动按分辨率缩放的基础上调整所有 YxMod 界面大小，1.0 为默认大小。",
            [Tip.HostDefaultGuestPermission] = "开启后，所有人默认拥有房主权限。为避免混乱，建议关闭",
            [Tip.BlockGuestControl] = "开启后，其他客机无法控制你，连自己也不行。如需控制自己，请关闭此选项",
            [Tip.SkinByClone] = "通过分身换肤，并只保留当前这一套皮肤",
            [Tip.SkinNoPath] = "该皮肤没有可用路径，不能换肤",
            [Tip.HostMapPermission] = "房主选项。关闭后，客机无法请求单张 / 顺序 / 随机换图",
            [Tip.AutoMapAtEnd] = "房主选项。到达最后一关时，等待30秒后按右侧换图列表顺序切到下一张地图",
            [Tip.PromptMapChangeAtEnd] = "房主选项。到达最后一关时，提示有权限玩家可发送“顺序请求”或“随机请求”，也可在换图界面请求自己的地图及加入房主列表；主机缺图时会自动订阅下载",
            [Tip.SequentialMap] = "按主机右侧换图列表的顺序切到下一张图，成功后会自动从列表移除",
            [Tip.RandomSubscribedMap] = "从主机已订阅的地图里随机选择一张，排除当前地图",
            [Tip.ClearMapList] = "清空右侧自定义换图列表",
            [Tip.RefreshSubscribedMaps] = "重新读取当前已订阅的 Workshop 地图列表",
            [Tip.AutoSubscribe100To300] = "按需下载轻量地图表，随机临时订阅 10 张 100-300MB 地图并加入换图列表",
            [Tip.AutoSubscribe300To500] = "按需下载地图表，随机临时订阅 10 张 300-500MB 地图并加入换图列表",
            [Tip.AutoSubscribe100To500] = "按需下载轻量地图表，随机临时订阅 10 张 100-500MB 地图并加入换图列表",
            [Tip.ClearTemporarySubscriptions] = "取消本功能临时订阅且不在当前地图/换图列表中的地图，不影响你原本订阅的地图",
            [Tip.CloneSplitScreen] = "控制分身是否分屏显示",
            [Tip.TargetDistance] = "显示玩家骨骼线、玩家距离、存档点距离",
            [Tip.HostPhotoLineup] = "按拍照参数把所有玩家围绕参照人自动站位。",
            [Tip.PhotoThreeAlt] = "适合 3 列交错合影。",
            [Tip.PhotoThreeLine] = "适合 3 列直线排队。",
            [Tip.PhotoFiveWide] = "更宽的交错队形，适合大合照。",
            [Tip.PhotoStep] = "抬高每排高度，做出阶梯感。",
            [Tip.PhotoCircle] = "切换为环形站位。",
            [Tip.HostAutoReach] = "主机版自动伸手，独立于菜单里的简易自动伸手",
            [Tip.ItemPendant] = "左手抓住物体或玩家，按M逐个添加；第一个居中，其余环绕。空手短按M放下最后一个，长按M打开挂件轮盘，指向后松开卸下指定项，滚轮翻页。轮盘或此按钮可全部放下。玩家挂件随承载者传送，自己传送时脱离。",
            [Tip.PanoramaCapture] = "按当前摄像机位置生成一张360度全景图。F8自由视角下会使用自由摄像机。",
            [Tip.PanoramaRefresh] = "重新读取本地全景截图目录。",
            [Tip.PanoramaHotkey] = "开启后可按F9截图。",
            [Tip.PanoramaQuality] = "设置全景图清晰度，数值越高，输出分辨率越高。",
            [Tip.PanoramaCopyPath] = "复制当前选中PNG的本地路径。",
            [Tip.PanoramaOpenFolder] = "打开本地全景截图保存目录。",
        };

        private static readonly Dictionary<string, Dictionary<string, string>> idTranslations = new()
        {
            [Tip.Toggle] = new() { ["English"] = "Click to toggle.", ["Japanese"] = "クリックで切り替えます。", ["Korean"] = "클릭해서 전환합니다.", ["Russian"] = "Нажмите для переключения.", ["Spanish"] = "Haz clic para activar o desactivar." },
            [Tip.AutoReachFall] = new() { ["English"] = "Automatically reaches out while falling.", ["Japanese"] = "落下中に自動で手を伸ばします。", ["Korean"] = "낙하 중 자동으로 손을 뻗습니다.", ["Russian"] = "Автоматически вытягивает руки при падении.", ["Spanish"] = "Extiende las manos automaticamente al caer." },
            [Tip.AutoClimb] = new() { ["English"] = "Raise both hands, stand against the wall, then press Ctrl+N.", ["Japanese"] = "両手を上げて壁に触れた状態で立ち、Ctrl+Nで起動します。", ["Korean"] = "양손을 들고 벽에 붙은 뒤 Ctrl+N으로 실행합니다.", ["Russian"] = "Поднимите обе руки, встаньте у стены и нажмите Ctrl+N.", ["Spanish"] = "Levanta ambas manos, ponte contra la pared y pulsa Ctrl+N." },
            [Tip.AutoBhop] = new() { ["English"] = "Above speed 3, adjusts turning to the best angle.", ["Japanese"] = "速度3以上で向きを判定し、最適な角度へ自動調整します。", ["Korean"] = "속도 3 이상일 때 방향을 판단해 최적 각도로 조정합니다.", ["Russian"] = "При скорости выше 3 подбирает оптимальный угол поворота.", ["Spanish"] = "Con velocidad superior a 3, ajusta el giro al mejor angulo." },
            [Tip.FakeCullConflict] = new() { ["English"] = "Do not use together with Triggers.", ["Japanese"] = "トリガー表示と同時に使わないでください。", ["Korean"] = "트리거 표시와 함께 켜지 마세요.", ["Russian"] = "Не включайте вместе с показом триггеров.", ["Spanish"] = "No lo uses junto con Mostrar disparadores." },
            [Tip.Triggers] = new() { ["English"] = "Shows trigger zones, buttons, levers and other interactive objects.", ["Japanese"] = "判定範囲、ボタン、レバーなどの操作対象を表示します。", ["Korean"] = "감지 구역, 버튼, 레버 등 상호작용 물체를 표시합니다.", ["Russian"] = "Показывает зоны, кнопки, рычаги и другие интерактивные объекты.", ["Spanish"] = "Muestra zonas, botones, palancas y otros objetos interactivos." },
            [Tip.ZoneVisuals] = new() { ["English"] = "Includes checkpoints, finish zones, and death zones.", ["Japanese"] = "チェックポイント、ゴール、死亡エリアを含みます。", ["Korean"] = "체크포인트, 클리어 지점, 사망 구역을 포함합니다.", ["Russian"] = "Включает чекпоинты, финишные зоны и зоны смерти.", ["Spanish"] = "Incluye puntos de control, zonas de final y zonas de muerte." },
            [Tip.DecryptNearby] = new() { ["English"] = "Shows hints and through-wall outlines for triggers within 30m and their required items within 150m. Hold Z for 2 seconds to keep tracking required items after leaving a trigger. Marking again replaces the targets; disabling the mode clears them.", ["Japanese"] = "30m以内の仕掛けのヒントと透視輪郭、150m以内の必要アイテムを表示します。Zを2秒長押しすると、仕掛けから離れても必要アイテムを追跡できます。再登録で対象を置き換え、モードをオフにすると解除します。", ["Korean"] = "30m 이내 장치의 힌트와 투시 윤곽선, 150m 이내의 필요 물품을 표시합니다. Z를 2초간 누르면 장치에서 멀어져도 물품을 추적합니다. 다시 표시하면 대상이 교체되며 모드를 끄면 해제됩니다.", ["Russian"] = "Подсказки и контуры сквозь стены для механизмов в пределах 30 м и нужных предметов в пределах 150 м. Удерживайте Z 2 секунды для отслеживания предметов после ухода от механизма. Повторная отметка заменяет цели, отключение режима очищает их.", ["Spanish"] = "Muestra pistas y contornos a traves de paredes de mecanismos a menos de 30 m y objetos requeridos a menos de 150 m. Manten Z durante 2 segundos para seguir los objetos al alejarte. Otra marca reemplaza los objetivos; desactivar el modo los borra." },
            [Tip.FindDifferentNearby] = new() { ["English"] = "Shows differences within 8 meters.", ["Japanese"] = "8m以内の違いを表示します。", ["Korean"] = "8m 안의 다른 부분을 표시합니다.", ["Russian"] = "Показывает отличия в радиусе 8 м.", ["Spanish"] = "Muestra diferencias a menos de 8 m." },
            [Tip.ItemControl] = new() { ["English"] = "Aim at an item with RMB, hold RMB+J to control it, and use the wheel to adjust distance.", ["Japanese"] = "右クリックで物体を狙い、右クリック+J長押しで操作、ホイールで距離調整します。", ["Korean"] = "우클릭으로 물체를 조준하고 우클릭+J로 제어, 휠로 거리를 조정합니다.", ["Russian"] = "Наведитесь ПКМ, удерживайте ПКМ+J для управления, колесом меняйте дистанцию.", ["Spanish"] = "Apunta al objeto con clic derecho, manten clic derecho+J para controlarlo y usa la rueda para la distancia." },
            [Tip.GuestPermission] = new() { ["English"] = "Recommended when you want to grant host-level permissions to selected players. Turn off the default guest-permission option in YxMod settings.", ["Japanese"] = "個別プレイヤーにホスト級権限を付与する場合に推奨。YxMod設定の既定ゲスト権限はオフ推奨です。", ["Korean"] = "일부 플레이어에게 호스트급 권한을 줄 때 권장합니다. YxMod 설정의 기본 게스트 권한은 끄는 것이 좋습니다.", ["Russian"] = "Рекомендуется для ручной выдачи прав хоста отдельным игрокам. Отключите права гостей по умолчанию в настройках YxMod.", ["Spanish"] = "Recomendado para dar permisos de anfitrion a jugadores concretos. Desactiva los permisos de invitado por defecto en YxMod." },
            [Tip.ChatPermission] = new() { ["English"] = "Recommended. Players can only control themselves and use limited features such as teleport and attachments.", ["Japanese"] = "推奨。プレイヤーは自分だけを操作し、テレポートや飾りなど一部機能のみ使えます。", ["Korean"] = "권장합니다. 플레이어는 자기 자신만 제어하고 순간이동, 장식 같은 일부 기능만 사용할 수 있습니다.", ["Russian"] = "Рекомендуется. Игроки смогут управлять только собой и использовать ограниченные функции.", ["Spanish"] = "Recomendado. Los jugadores solo se controlan a si mismos y usan funciones limitadas." },
            [Tip.ChatReceiveTranslate] = new() { ["English"] = "When enabled, normal received chat adds a translated line.", ["Japanese"] = "有効にすると、受信チャットに翻訳行を追加します。", ["Korean"] = "켜면 받은 일반 채팅에 번역 줄을 추가합니다.", ["Russian"] = "Если включено, к входящему чату добавляется перевод.", ["Spanish"] = "Al activarlo, se añade una linea traducida al chat recibido." },
            [Tip.ChatSendTranslate] = new() { ["English"] = "When sending normal chat, also send a translation in the target language.", ["Japanese"] = "通常チャット送信時、対象言語の翻訳も送信します。", ["Korean"] = "일반 채팅을 보낼 때 대상 언어 번역도 보냅니다.", ["Russian"] = "При отправке обычного чата также отправляется перевод.", ["Spanish"] = "Al enviar chat normal, tambien envia una traduccion." },
            [Tip.ChatLevelPrefix] = new() { ["English"] = "When off, level prefixes such as [Qi Refining] are not added before player names.", ["Korean"] = "끄면 플레이어 이름 앞에 [연기] 같은 등급 접두사를 붙이지 않습니다." },
            [Tip.KeepWaypointPose] = new() { ["English"] = "Keep the pose saved with the waypoint.", ["Japanese"] = "定点保存時のポーズを保持します。", ["Korean"] = "지점 저장 당시의 자세를 유지합니다.", ["Russian"] = "Сохраняет позу из точки.", ["Spanish"] = "Mantiene la postura guardada con el punto." },
            [Tip.KeepWaypointVelocity] = new() { ["English"] = "Keep the velocity saved with the waypoint.", ["Japanese"] = "定点保存時の速度を保持します。", ["Korean"] = "지점 저장 당시의 속도를 유지합니다.", ["Russian"] = "Сохраняет скорость из точки.", ["Spanish"] = "Mantiene la velocidad guardada con el punto." },
            [Tip.KeepLoadVelocity] = new() { ["English"] = "Keep current velocity when loading the waypoint.", ["Japanese"] = "定点読込時の現在速度を保持します。", ["Korean"] = "지점을 불러올 때 현재 속도를 유지합니다.", ["Russian"] = "Сохраняет текущую скорость при загрузке точки.", ["Spanish"] = "Mantiene la velocidad actual al cargar el punto." },
            [Tip.SendWaypointCommand] = new() { ["English"] = "Use this if lag often causes accidental loads. It sets waypoints by sending a Q command.", ["Korean"] = "네트워크가 불안정해 실수로 지점을 불러올 때 사용합니다. Q 명령을 보내 지점을 설정합니다." },
            [Tip.Speedometer] = new() { ["English"] = "Shows total, horizontal and vertical speed, speed squared, and live personal mass, body mass, weight, drag, angular drag and lift force. Read-only.", ["Japanese"] = "ローカルプレイヤーの実速度、最高速度、加速度、水平/垂直速度を表示します。", ["Korean"] = "로컬 플레이어의 실제 속도, 최고 속도, 가속도, 수평/수직 속도를 표시합니다.", ["Russian"] = "Показывает скорость, пик, ускорение, горизонтальную и вертикальную скорость локального игрока.", ["Spanish"] = "Muestra velocidad real, pico, aceleracion, velocidad horizontal y vertical del jugador local." },
            [Tip.CustomGuiScale] = new() { ["English"] = "Adjusts all YxMod UI on top of automatic resolution scaling. 1.0 is the default size.", ["Japanese"] = "解像度に応じた自動拡大縮小に加えて、YxModのUI全体を調整します。1.0が標準です。", ["Korean"] = "자동 해상도 배율에 더해 YxMod UI 전체 크기를 조절합니다. 1.0이 기본 크기입니다.", ["Russian"] = "Дополнительно регулирует размер всего интерфейса YxMod после автоподстройки под разрешение. 1.0 — размер по умолчанию.", ["Spanish"] = "Ajusta toda la interfaz de YxMod además del escalado automatico por resolucion. 1.0 es el tamano predeterminado." },
            [Tip.HostDefaultGuestPermission] = new() { ["English"] = "Gives everyone host-level permission by default. Leave this off unless you really need it.", ["Japanese"] = "全員に既定でホスト級権限を付与します。混乱防止のため通常はオフ推奨です。", ["Korean"] = "모든 사람에게 기본으로 호스트급 권한을 줍니다. 혼란을 피하려면 끄는 것이 좋습니다.", ["Russian"] = "По умолчанию дает всем права хоста. Обычно лучше оставить выключенным.", ["Spanish"] = "Da permisos de anfitrion a todos por defecto. Mejor dejarlo apagado salvo necesidad." },
            [Tip.BlockGuestControl] = new() { ["English"] = "Prevents other guests from controlling you. It also blocks self-control through guest controls.", ["Japanese"] = "他のゲストからの操作を防ぎます。ゲスト操作経由では自分の操作もブロックされます。", ["Korean"] = "다른 게스트가 나를 제어하지 못하게 합니다. 게스트 제어를 통한 자기 제어도 막힙니다.", ["Russian"] = "Запрещает другим гостям управлять вами, а также блокирует самоуправление через гостевые права.", ["Spanish"] = "Impide que otros invitados te controlen; tambien bloquea tu propio control por permisos de invitado." },
            [Tip.SkinByClone] = new() { ["English"] = "Changes skin through a clone and keeps only the current skin set.", ["Japanese"] = "分身経由でスキンを変更し、現在のセットだけを残します。", ["Korean"] = "분신을 통해 스킨을 바꾸고 현재 스킨 세트만 남깁니다.", ["Russian"] = "Меняет скин через клона и оставляет только текущий набор.", ["Spanish"] = "Cambia la skin mediante un clon y conserva solo el conjunto actual." },
            [Tip.SkinNoPath] = new() { ["English"] = "This skin has no usable path and cannot be applied.", ["Japanese"] = "このスキンには有効なパスがないため適用できません。", ["Korean"] = "이 스킨에는 사용할 수 있는 경로가 없어 적용할 수 없습니다.", ["Russian"] = "У этого скина нет доступного пути, применить нельзя.", ["Spanish"] = "Esta skin no tiene una ruta utilizable y no se puede aplicar." },
            [Tip.HostMapPermission] = new() { ["English"] = "Host option. When off, guests cannot request single, sequential, or random map changes.", ["Japanese"] = "ホスト用設定。オフにするとゲストは単体/順番/ランダム換図を要求できません。", ["Korean"] = "호스트 옵션입니다. 끄면 게스트가 단일/순차/랜덤 맵 변경을 요청할 수 없습니다.", ["Russian"] = "Опция хоста. Если выключено, гости не могут запрашивать смену карт.", ["Spanish"] = "Opcion del anfitrion. Desactivada, los invitados no pueden pedir cambios de mapa." },
            [Tip.AutoMapAtEnd] = new() { ["English"] = "Host option. At the final level, waits 30 seconds and switches to the next map in the right-side list.", ["Japanese"] = "ホスト用設定。最終ステージ到達時、30秒後に右側リストの次のマップへ切り替えます。", ["Korean"] = "호스트 옵션입니다. 마지막 스테이지에 도달하면 30초 후 오른쪽 목록의 다음 맵으로 전환합니다.", ["Russian"] = "Опция хоста. На последнем уровне через 30 секунд переключает на следующую карту из правого списка.", ["Spanish"] = "Opcion del anfitrion. Al llegar al ultimo nivel espera 30 segundos y cambia al siguiente mapa de la lista derecha." },
            [Tip.PromptMapChangeAtEnd] = new() { ["English"] = "Host option. At the final level, tells permitted guests to send '顺序请求' or '随机请求', request their own subscribed or Workshop maps in the map window, or add maps to the host list. Missing maps are subscribed and downloaded by the host.", ["Japanese"] = "ホスト用設定。最終ステージで、権限のあるゲストに「顺序请求」または「随机请求」の送信、換図画面で自分の購読/Workshopマップをリクエスト、またはホストリストへ追加できることを案内します。未所持マップはホストが購読してダウンロードします。", ["Korean"] = "호스트 옵션입니다. 마지막 스테이지에서 권한이 있는 게스트에게 '顺序请求' 또는 '随机请求' 전송, 맵 창에서 자신의 구독/Workshop 맵 요청, 호스트 목록 추가를 안내합니다. 없는 맵은 호스트가 구독하고 다운로드합니다.", ["Russian"] = "Опция хоста. На последнем уровне подсказывает гостям с правами отправить '顺序请求' или '随机请求', выбрать свою подписанную карту в окне карт либо добавить ее в список хоста. Отсутствующую карту хост подпишет и загрузит.", ["Spanish"] = "Opcion del anfitrion. Al llegar al ultimo nivel indica a invitados con permiso que envien '顺序请求' o '随机请求', soliciten sus mapas en la ventana de mapas o los añadan a la lista del anfitrion. El anfitrion suscribe y descarga mapas faltantes." },
            [Tip.SequentialMap] = new() { ["English"] = "Switches to the next map in the host's right-side list, then removes it after success.", ["Japanese"] = "ホスト右側リストの順番で次のマップへ切替し、成功後にリストから削除します。", ["Korean"] = "호스트 오른쪽 목록 순서대로 다음 맵으로 바꾸고, 성공하면 목록에서 제거합니다.", ["Russian"] = "Переключает на следующую карту из правого списка хоста и удаляет ее после успеха.", ["Spanish"] = "Cambia al siguiente mapa de la lista derecha del anfitrion y lo quita al completarse." },
            [Tip.RandomSubscribedMap] = new() { ["English"] = "Randomly choose a host-subscribed map other than the current map.", ["Japanese"] = "ホストが購読済みのマップから現在のマップ以外をランダムに選びます。", ["Korean"] = "호스트가 구독한 맵 중 현재 맵을 제외하고 무작위로 선택합니다.", ["Russian"] = "Случайно выбирает подписанную карту хоста, кроме текущей.", ["Spanish"] = "Elige al azar un mapa suscrito por el anfitrion, excepto el actual." },
            [Tip.ClearMapList] = new() { ["English"] = "Clears the custom map list on the right.", ["Japanese"] = "右側のカスタム換図リストを空にします。", ["Korean"] = "오른쪽 사용자 지정 맵 목록을 비웁니다.", ["Russian"] = "Очищает пользовательский список карт справа.", ["Spanish"] = "Vacia la lista personalizada de mapas de la derecha." },
            [Tip.RefreshSubscribedMaps] = new() { ["English"] = "Reloads the currently subscribed Workshop map list.", ["Korean"] = "현재 구독한 Workshop 맵 목록을 다시 읽습니다." },
            [Tip.AutoSubscribe100To300] = new() { ["English"] = "Downloads the light map list on demand, temporarily subscribes 10 random 100-300MB maps, and adds them to the map list.", ["Korean"] = "가벼운 맵 목록을 필요할 때 받아 100-300MB 맵 10개를 임시 구독하고 목록에 추가합니다." },
            [Tip.AutoSubscribe300To500] = new() { ["English"] = "Downloads the map list on demand, temporarily subscribes 10 random 300-500MB maps, and adds them to the map list.", ["Korean"] = "맵 목록을 필요할 때 받아 300-500MB 맵 10개를 임시 구독하고 목록에 추가합니다." },
            [Tip.AutoSubscribe100To500] = new() { ["English"] = "Downloads the light map list on demand, temporarily subscribes 10 random 100-500MB maps, and adds them to the map list.", ["Korean"] = "가벼운 맵 목록을 필요할 때 받아 100-500MB 맵 10개를 임시 구독하고 목록에 추가합니다." },
            [Tip.ClearTemporarySubscriptions] = new() { ["English"] = "Unsubscribes temporary auto-map subscriptions that are not current or queued. Your original subscriptions are kept.", ["Korean"] = "현재/대기 중이 아닌 자동 맵 임시 구독만 해제합니다. 기존 구독은 유지됩니다." },
            [Tip.CloneSplitScreen] = new() { ["English"] = "Controls whether clone view uses split screen.", ["Japanese"] = "分身表示を分割画面にするかを切り替えます。", ["Korean"] = "분신 화면을 분할 표시할지 설정합니다.", ["Russian"] = "Управляет разделением экрана для клонов.", ["Spanish"] = "Controla si los clones usan pantalla dividida." },
            [Tip.TargetDistance] = new() { ["English"] = "Shows player skeleton lines, player distance, and checkpoint distance.", ["Japanese"] = "プレイヤーの骨格線、プレイヤー距離、チェックポイント距離を表示します。", ["Korean"] = "플레이어 골격선, 플레이어 거리, 체크포인트 거리를 표시합니다.", ["Russian"] = "Показывает линии скелета игроков, расстояние до игроков и чекпоинтов.", ["Spanish"] = "Muestra lineas de esqueleto, distancia a jugadores y puntos de control." },
            [Tip.HostPhotoLineup] = new() { ["English"] = "Places all players around the reference player using the photo settings.", ["Japanese"] = "撮影設定に従って、参照プレイヤーの周囲に全員を自動配置します。", ["Korean"] = "사진 설정에 따라 기준 플레이어 주변에 모든 플레이어를 자동 배치합니다.", ["Russian"] = "Расставляет игроков вокруг выбранного игрока по настройкам фото.", ["Spanish"] = "Coloca a todos alrededor del jugador de referencia segun los ajustes de foto." },
            [Tip.PhotoThreeAlt] = new() { ["English"] = "Good for a staggered three-column photo.", ["Japanese"] = "3列の交互配置写真に向いています。", ["Korean"] = "3열 교차 단체 사진에 적합합니다.", ["Russian"] = "Подходит для фото в три смещенные колонки.", ["Spanish"] = "Adecuado para una foto en tres columnas alternas." },
            [Tip.PhotoThreeLine] = new() { ["English"] = "Good for a straight three-column lineup.", ["Japanese"] = "3列の直線整列に向いています。", ["Korean"] = "3열 직선 배치에 적합합니다.", ["Russian"] = "Подходит для прямой расстановки в три колонки.", ["Spanish"] = "Adecuado para una alineacion recta de tres columnas." },
            [Tip.PhotoFiveWide] = new() { ["English"] = "A wider staggered layout for larger group photos.", ["Japanese"] = "大人数の集合写真向けの広めの交互配置です。", ["Korean"] = "큰 단체 사진에 맞는 더 넓은 교차 배치입니다.", ["Russian"] = "Более широкая смещенная схема для больших групп.", ["Spanish"] = "Distribucion alterna mas ancha para fotos de grupo grandes." },
            [Tip.PhotoStep] = new() { ["English"] = "Raises each row to create a stepped layout.", ["Korean"] = "각 줄 높이를 올려 계단식 배치를 만듭니다." },
            [Tip.PhotoCircle] = new() { ["English"] = "Switches to a circular lineup.", ["Japanese"] = "円形配置に切り替えます。", ["Korean"] = "원형 배치로 전환합니다.", ["Russian"] = "Переключает на круговую расстановку.", ["Spanish"] = "Cambia a una formacion circular." },
            [Tip.HostAutoReach] = new() { ["English"] = "Host-side auto reach, separate from the simple menu version.", ["Korean"] = "메뉴의 간단 자동 손뻗기와 별개인 호스트 버전입니다." },
            [Tip.ItemPendant] = new() { ["English"] = "Grab an item or player and press M to add it. Empty-handed: tap M to release the last item; hold M for the attachment wheel, point and release to drop one. Scroll to change pages. Use the wheel or this button to release all. Attached players follow the carrier's teleport and detach when teleporting themselves.", ["Korean"] = "물체나 플레이어를 잡고 M으로 추가합니다. 빈손으로 M을 짧게 누르면 마지막 장식을 해제하고, 길게 누르면 선택 휠이 열립니다. 원하는 항목을 가리키고 M을 놓으면 해제됩니다. 휠로 페이지를 넘기고, 휠의 버튼이나 이 버튼으로 모두 해제할 수 있습니다." },
            [Tip.PanoramaCapture] = new() { ["English"] = "Captures a 360 panorama from the current camera. Uses the F8 free camera when active.", ["Korean"] = "현재 카메라 위치에서 360도 파노라마를 촬영합니다. F8 자유 시점이 켜져 있으면 해당 카메라를 사용합니다." },
            [Tip.PanoramaRefresh] = new() { ["English"] = "Reloads the local panorama screenshot folder.", ["Korean"] = "로컬 파노라마 스크린샷 폴더를 다시 읽습니다." },
            [Tip.PanoramaHotkey] = new() { ["English"] = "When enabled, F9 captures a panorama.", ["Korean"] = "켜면 F9로 파노라마를 촬영합니다." },
            [Tip.PanoramaQuality] = new() { ["English"] = "Sets panorama quality. Higher values produce higher output resolution.", ["Korean"] = "파노라마 품질을 설정합니다. 값이 높을수록 출력 해상도가 높아집니다." },
            [Tip.PanoramaCopyPath] = new() { ["English"] = "Copies the selected PNG path.", ["Korean"] = "선택한 PNG 경로를 복사합니다." },
            [Tip.PanoramaOpenFolder] = new() { ["English"] = "Opens the local panorama screenshot folder.", ["Korean"] = "로컬 파노라마 스크린샷 폴더를 엽니다." },
        };


        static Dictionary<string, Dictionary<string, string>> buttonTranslations = new()
        {
            ["表情"] = new() { ["English"] = "Emoji", ["Japanese"] = "絵文字", ["Korean"] = "이모지", ["Russian"] = "Эмодзи", ["Spanish"] = "Emoji" },
            ["历史记录"] = new() { ["English"] = "History", ["Japanese"] = "履歴", ["Korean"] = "기록", ["Russian"] = "История", ["Spanish"] = "Historial" },
            ["全部表情"] = new() { ["English"] = "All Emojis", ["Japanese"] = "すべての絵文字", ["Korean"] = "모든 이모지", ["Russian"] = "Все эмодзи", ["Spanish"] = "Todos los emojis" },
            ["传图教程"] = new() { ["English"] = "Image Guide", ["Japanese"] = "画像送信ガイド", ["Korean"] = "이미지 전송 안내", ["Russian"] = "Как отправить", ["Spanish"] = "Guía de imágenes" },
            ["清空历史"] = new() { ["English"] = "Clear", ["Japanese"] = "消去", ["Korean"] = "지우기", ["Russian"] = "Очистить", ["Spanish"] = "Borrar" },
            ["还没有历史记录"] = new() { ["English"] = "No history yet", ["Japanese"] = "履歴はまだありません", ["Korean"] = "아직 기록이 없습니다", ["Russian"] = "История пуста", ["Spanish"] = "Aún no hay historial" },
            ["没有可用表情"] = new() { ["English"] = "No emojis available", ["Japanese"] = "利用できる絵文字がありません", ["Korean"] = "사용 가능한 이모지가 없습니다", ["Russian"] = "Нет доступных эмодзи", ["Spanish"] = "No hay emojis disponibles" },
            ["收到的表情"] = new() { ["English"] = "Received emoji", ["Japanese"] = "受信した絵文字", ["Korean"] = "받은 이모지", ["Russian"] = "Полученный эмодзи", ["Spanish"] = "Emoji recibido" },
            ["发送自己的图片"] = new() { ["English"] = "Send Your Own Image", ["Japanese"] = "自分の画像を送信", ["Korean"] = "내 이미지 보내기", ["Russian"] = "Отправка своего изображения", ["Spanish"] = "Envía tu propia imagen" },
            ["点击示例格式复制"] = new() { ["English"] = "Click the example to copy", ["Japanese"] = "例をクリックしてコピー", ["Korean"] = "예시를 클릭해 복사", ["Russian"] = "Нажмите пример, чтобы скопировать", ["Spanish"] = "Haz clic en el ejemplo para copiarlo" },
            ["示例格式已复制"] = new() { ["English"] = "Example copied", ["Japanese"] = "例をコピーしました", ["Korean"] = "예시를 복사했습니다", ["Russian"] = "Пример скопирован", ["Spanish"] = "Ejemplo copiado" },
            ["1. 先把图片上传到你信任的图床。"] = new() { ["English"] = "1. Upload the image to an image host you trust.", ["Japanese"] = "1. 信頼できる画像ホスティングサービスに画像をアップロードします。", ["Korean"] = "1. 신뢰하는 이미지 호스팅 서비스에 이미지를 업로드하세요.", ["Russian"] = "1. Загрузите изображение на доверенный фотохостинг.", ["Spanish"] = "1. Sube la imagen a un alojamiento de confianza." },
            ["2. 上传完成后复制图片直链，链接必须以 http:// 或 https:// 开头。"] = new() { ["English"] = "2. Copy the direct image URL. It must start with http:// or https://.", ["Japanese"] = "2. 画像の直リンクをコピーします。http:// または https:// で始まる必要があります。", ["Korean"] = "2. 이미지 직접 링크를 복사하세요. http:// 또는 https:// 로 시작해야 합니다.", ["Russian"] = "2. Скопируйте прямую ссылку, начинающуюся с http:// или https://.", ["Spanish"] = "2. Copia el enlace directo; debe empezar por http:// o https://." },
            ["3. 在聊天框发送下面的格式，把示例链接替换成你的图片直链。"] = new() { ["English"] = "3. Send the format below in chat, replacing the example with your direct image URL.", ["Japanese"] = "3. 下の形式をチャットで送信し、例のURLを画像の直リンクに置き換えます。", ["Korean"] = "3. 아래 형식을 채팅으로 보내고 예시 주소를 이미지 직접 링크로 바꾸세요.", ["Russian"] = "3. Отправьте формат ниже в чат, заменив пример прямой ссылкой.", ["Spanish"] = "3. Envía el formato siguiente y sustituye el ejemplo por tu enlace directo." },
            ["4. 图片发送成功后会自动进入历史记录，下次可以直接点击发送。"] = new() { ["English"] = "4. After it is sent, the image is saved to History for one-click reuse.", ["Japanese"] = "4. 送信した画像は履歴に保存され、次回からクリックして再送信できます。", ["Korean"] = "4. 전송한 이미지는 기록에 저장되어 다음부터 클릭해 다시 보낼 수 있습니다.", ["Russian"] = "4. После отправки изображение сохранится в истории для повторного использования.", ["Spanish"] = "4. Tras enviarla, la imagen se guardará en el historial para reutilizarla." },
            ["提示：网页地址不等于图片直链。直链通常以 .png、.jpg 或 .jpeg 结尾，也可能带查询参数。"] = new() { ["English"] = "Tip: A web page URL is not a direct image URL. Direct URLs often end in .png, .jpg, or .jpeg and may include query parameters.", ["Japanese"] = "ヒント：WebページのURLは画像の直リンクではありません。直リンクは通常 .png、.jpg、.jpeg で終わり、クエリが付く場合もあります。", ["Korean"] = "팁: 웹페이지 주소는 이미지 직접 링크가 아닙니다. 직접 링크는 보통 .png, .jpg, .jpeg로 끝나며 쿼리가 붙을 수도 있습니다.", ["Russian"] = "Подсказка: адрес страницы не равен прямой ссылке. Прямая ссылка часто оканчивается на .png, .jpg или .jpeg и может содержать параметры.", ["Spanish"] = "Consejo: la URL de una página no es un enlace directo. Suele terminar en .png, .jpg o .jpeg y puede incluir parámetros." },
            ["请勿上传隐私图片，公开图床中的图片链接可能被其他人访问。"] = new() { ["English"] = "Do not upload private images. Links on public image hosts may be accessible to others.", ["Japanese"] = "非公開の画像はアップロードしないでください。公開ホストのリンクは他の人からアクセスされる可能性があります。", ["Korean"] = "개인 이미지는 업로드하지 마세요. 공개 이미지 호스트의 링크는 다른 사람이 볼 수 있습니다.", ["Russian"] = "Не загружайте личные изображения: ссылки на публичном хостинге могут быть доступны другим.", ["Spanish"] = "No subas imágenes privadas; otros pueden acceder a los enlaces de alojamientos públicos." },
            ["记录"] = new() { ["English"] = "Record", ["Japanese"] = "記録", ["Korean"] = "기록", ["Russian"] = "Запись", ["Spanish"] = "Registro" },
            ["翻译"] = new() { ["English"] = "Translate", ["Japanese"] = "翻訳", ["Korean"] = "번역", ["Russian"] = "Перевод", ["Spanish"] = "Traducir" },
            ["当前会话聊天记录"] = new() { ["English"] = "Current Chat Records", ["Japanese"] = "現在のチャット記録", ["Korean"] = "현재 채팅 기록", ["Russian"] = "Текущие записи чата", ["Spanish"] = "Registros del chat actual" },
            ["文件"] = new() { ["English"] = "File", ["Japanese"] = "ファイル", ["Korean"] = "파일", ["Russian"] = "Файл", ["Spanish"] = "Archivo" },
            ["聊天翻译设置"] = new() { ["English"] = "Chat Translation Settings", ["Japanese"] = "チャット翻訳設定", ["Korean"] = "채팅 번역 설정", ["Russian"] = "Настройки перевода чата", ["Spanish"] = "Ajustes de traducción del chat" },
            ["这里分别设置你收到消息时要翻译成什么语言，以及你发出去的消息要翻译成什么语言。"] = new() { ["English"] = "Set the language for received messages and the language for messages you send.", ["Japanese"] = "受信メッセージと送信メッセージの翻訳先言語を設定します。", ["Korean"] = "받은 메시지와 보낼 메시지의 번역 대상 언어를 설정합니다.", ["Russian"] = "Задайте язык перевода входящих и отправляемых сообщений.", ["Spanish"] = "Configura el idioma para mensajes recibidos y enviados." },
            ["接收聊天自动翻译"] = new() { ["English"] = "Auto-translate received chat", ["Japanese"] = "受信チャットを自動翻訳", ["Korean"] = "받은 채팅 자동 번역", ["Russian"] = "Автоперевод входящего чата", ["Spanish"] = "Traducir chat recibido" },
            ["开启后，收到的正常聊天会在聊天框追加一行译文"] = new() { ["English"] = "When enabled, normal received chat adds a translated line.", ["Japanese"] = "有効にすると、受信チャットに翻訳行を追加します。", ["Korean"] = "켜면 받은 일반 채팅에 번역 줄을 추가합니다.", ["Russian"] = "Если включено, к входящему чату добавляется перевод.", ["Spanish"] = "Al activarlo, se añade una línea traducida al chat recibido." },
            ["发送消息自动翻译"] = new() { ["English"] = "Auto-translate sent messages", ["Japanese"] = "送信メッセージを自動翻訳", ["Korean"] = "보낸 메시지 자동 번역", ["Russian"] = "Автоперевод отправки", ["Spanish"] = "Traducir mensajes enviados" },
            ["发送普通聊天时按发送目标语言自动补发译文"] = new() { ["English"] = "When sending normal chat, also send a translation in the target language.", ["Japanese"] = "通常チャット送信時、対象言語の翻訳も送信します。", ["Korean"] = "일반 채팅을 보낼 때 대상 언어 번역도 보냅니다.", ["Russian"] = "При отправке обычного чата также отправляется перевод.", ["Spanish"] = "Al enviar chat normal, también envía una traducción." },
            ["接收目标语言"] = new() { ["English"] = "Receive target language", ["Japanese"] = "受信翻訳先", ["Korean"] = "수신 대상 언어", ["Russian"] = "Язык входящих", ["Spanish"] = "Idioma de recepción" },
            ["收到外语/中文消息后，要翻译成你自己看的语言"] = new() { ["English"] = "Language used for translating messages you receive.", ["Japanese"] = "受信メッセージを自分用に翻訳する言語です。", ["Korean"] = "받은 메시지를 내가 볼 언어로 번역합니다.", ["Russian"] = "Язык, на который переводятся входящие сообщения.", ["Spanish"] = "Idioma al que se traducen los mensajes recibidos." },
            ["发送目标语言"] = new() { ["English"] = "Send target language", ["Japanese"] = "送信翻訳先", ["Korean"] = "발신 대상 언어", ["Russian"] = "Язык отправки", ["Spanish"] = "Idioma de envío" },
            ["你发出的消息要自动翻译给房间看的语言"] = new() { ["English"] = "Language used for translating messages you send to the room.", ["Japanese"] = "部屋に送るメッセージを翻訳する言語です。", ["Korean"] = "방에 보낼 메시지를 번역할 언어입니다.", ["Russian"] = "Язык перевода сообщений, отправляемых в комнату.", ["Spanish"] = "Idioma al que se traducen los mensajes enviados." },
            ["翻译发送方式"] = new() { ["English"] = "Send mode", ["Japanese"] = "送信方式", ["Korean"] = "전송 방식", ["Russian"] = "Режим отправки", ["Spanish"] = "Modo de envío" },
            ["原文+译文"] = new() { ["English"] = "Original+Translation", ["Japanese"] = "原文+翻訳", ["Korean"] = "원문+번역", ["Russian"] = "Оригинал+перевод", ["Spanish"] = "Original+traducción" },
            ["仅译文"] = new() { ["English"] = "Translation only", ["Japanese"] = "翻訳のみ", ["Korean"] = "번역만", ["Russian"] = "Только перевод", ["Spanish"] = "Solo traducción" },
            ["仅原文"] = new() { ["English"] = "Original only", ["Japanese"] = "原文のみ", ["Korean"] = "원문만", ["Russian"] = "Только оригинал", ["Spanish"] = "Solo original" },
            ["当前"] = new() { ["English"] = "Current", ["Japanese"] = "現在", ["Korean"] = "현재", ["Russian"] = "Текущее", ["Spanish"] = "Actual" },
            ["直连"] = new() { ["English"] = "Direct", ["Japanese"] = "直接接続", ["Korean"] = "직접 연결", ["Russian"] = "Напрямую", ["Spanish"] = "Directa" },
            ["中转"] = new() { ["English"] = "Relay", ["Japanese"] = "リレー", ["Korean"] = "릴레이", ["Russian"] = "Ретрансляция", ["Spanish"] = "Relay" },
            ["连接中"] = new() { ["English"] = "Connecting", ["Japanese"] = "接続中", ["Korean"] = "연결 중", ["Russian"] = "Подключение", ["Spanish"] = "Conectando" },
            ["未连接"] = new() { ["English"] = "Disconnected", ["Japanese"] = "未接続", ["Korean"] = "연결 안 됨", ["Russian"] = "Нет соединения", ["Spanish"] = "Sin conexión" },
            ["未知"] = new() { ["English"] = "Unknown", ["Japanese"] = "不明", ["Korean"] = "알 수 없음", ["Russian"] = "Неизвестно", ["Spanish"] = "Desconocido" },
            ["归属地"] = new() { ["English"] = "Location", ["Japanese"] = "地域", ["Korean"] = "지역", ["Russian"] = "Регион", ["Spanish"] = "Ubicación" },
            ["接收"] = new() { ["English"] = "Receive", ["Japanese"] = "受信", ["Korean"] = "수신", ["Russian"] = "Получать", ["Spanish"] = "Recibir" },
            ["发送"] = new() { ["English"] = "Send", ["Japanese"] = "送信", ["Korean"] = "발신", ["Russian"] = "Отправлять", ["Spanish"] = "Enviar" },
            ["方式"] = new() { ["English"] = "Mode", ["Japanese"] = "方式", ["Korean"] = "방식", ["Russian"] = "Режим", ["Spanish"] = "Modo" },
            ["例：你自己说 English，房间主要说中文，就把接收目标语言设为 English，发送目标语言设为 中文。"] = new() { ["English"] = "Example: if you use English and the room mainly uses Chinese, set receive to English and send to 中文.", ["Japanese"] = "例：自分は English、部屋は主に中文なら、受信を English、送信を中文にします。", ["Korean"] = "예: 나는 English를 쓰고 방은 中文 위주면, 수신은 English, 발신은 中文으로 설정합니다.", ["Russian"] = "Пример: если вы пишете English, а комната в основном 中文, поставьте входящие English, отправку 中文.", ["Spanish"] = "Ejemplo: si usas English y la sala usa 中文, recepción English y envío 中文." },
            ["窗口可拖动：按住上方标题栏拖动。"] = new() { ["English"] = "Drag the window by holding the title bar.", ["Japanese"] = "上のタイトルバーを押したままドラッグできます。", ["Korean"] = "위 제목 표시줄을 잡고 창을 드래그할 수 있습니다.", ["Russian"] = "Окно можно перетаскивать за верхнюю панель.", ["Spanish"] = "Arrastra la ventana desde la barra superior." },
            ["当前会话还没有聊天记录。"] = new() { ["English"] = "No chat records in this session yet.", ["Japanese"] = "このセッションにはまだチャット記録がありません。", ["Korean"] = "현재 세션에 채팅 기록이 없습니다.", ["Russian"] = "В этой сессии пока нет записей чата.", ["Spanish"] = "Aún no hay registros de chat en esta sesión." },
            ["无快捷键"] = new() { ["English"] = "Unassigned", ["Japanese"] = "未設定", ["Korean"] = "미설정", ["Russian"] = "Не назначено", ["Spanish"] = "Sin asignar" },
            ["上一关"] = new() { ["English"] = "Prev", ["Korean"] = "이전" },
            ["上一关(PgUp)"] = new() { ["English"] = "Prev(PgUp)", ["Korean"] = "이전(PgUp)" },
            ["下一关"] = new() { ["English"] = "Next", ["Korean"] = "다음" },
            ["下一关(PgDn)"] = new() { ["English"] = "Next(PgDn)", ["Korean"] = "다음(PgDn)" },
            ["传送至"] = new() { ["English"] = "TP To", ["Korean"] = "순간이동" },
            ["传送至(C)"] = new() { ["English"] = "TP To(C)", ["Korean"] = "순간이동(C)" },
            ["分身+1"] = new() { ["English"] = "Clone+1", ["Korean"] = "분신+1" },
            ["分身-1"] = new() { ["English"] = "Clone-1", ["Korean"] = "분신-1" },
            ["召集"] = new() { ["English"] = "Call", ["Korean"] = "소집" },
            ["召集(F2)"] = new() { ["English"] = "Call(F2)", ["Korean"] = "소집(F2)" },
            ["平滑+1"] = new() { ["English"] = "Smooth+1", ["Korean"] = "평활+1" },
            ["平滑-1"] = new() { ["English"] = "Smooth-1", ["Korean"] = "평활-1" },
            ["悬浮于"] = new() { ["English"] = "Float", ["Korean"] = "공중부양" },
            ["悬浮于(X)"] = new() { ["English"] = "Float(X)", ["Korean"] = "공중부양(X)" },
            ["牵手"] = new() { ["English"] = "Hold", ["Korean"] = "손잡기" },
            ["牵手(Z)"] = new() { ["English"] = "Hold(Z)", ["Korean"] = "손잡기(Z)" },
            ["亲亲"] = new() { ["English"] = "Kiss", ["Korean"] = "뽀뽀" },
            ["亲亲(G)"] = new() { ["English"] = "Kiss(G)", ["Korean"] = "뽀뽀(G)" },
            ["离开游戏"] = new() { ["English"] = "Exit", ["Korean"] = "나가기" },
            ["确认离开"] = new() { ["English"] = "Confirm Exit", ["Korean"] = "나가기 확인" },
            ["取消"] = new() { ["English"] = "Cancel", ["Korean"] = "취소" },
            ["设置>>"] = new() { ["English"] = "Settings", ["Korean"] = "설정>>" },
            ["载点"] = new() { ["English"] = "LoadPt", ["Korean"] = "로드점" },
            ["载点(Ctrl+F)"] = new() { ["English"] = "LoadPt(Ctrl+F)", ["Korean"] = "로드점(Ctrl+F)" },
            ["返回大厅"] = new() { ["English"] = "Lobby", ["Korean"] = "로비" },
            ["邀请好友"] = new() { ["English"] = "Invite", ["Korean"] = "친구초대" },
            ["重新开始"] = new() { ["English"] = "Restart", ["Korean"] = "재시작" },
            ["重置动画"] = new() { ["English"] = "ResetAnim", ["Korean"] = "애니리셋" },
            ["重置物品"] = new() { ["English"] = "ResetItems", ["Korean"] = "아이템리셋" },
            ["重置物品(F3)"] = new() { ["English"] = "ResetItems(F3)", ["Korean"] = "아이템리셋(F3)" },
            ["全局灯"] = new() { ["English"] = "GlobalLight", ["Korean"] = "전체조명" },
            ["头灯"] = new() { ["English"] = "Headlight", ["Korean"] = "헤드등" },
            ["存档点显示"] = new() { ["English"] = "SaveVis", ["Korean"] = "세이브표시" },
            ["找不同模式"] = new() { ["English"] = "DiffMode", ["Korean"] = "차이찾기" },
            ["滑冰图"] = new() { ["English"] = "SkateMap", ["Korean"] = "스케이트맵" },
            ["真假剔除"] = new() { ["English"] = "FakeOff", ["Korean"] = "가짜제거" },
            ["自动伸手"] = new() { ["English"] = "AutoReach", ["Korean"] = "자동손뻗기" },
            ["自动海豚跳"] = new() { ["English"] = "AutoBhop", ["Korean"] = "자동버니합" },
            ["自动爬墙"] = new() { ["English"] = "AutoClimb", ["Korean"] = "자동벽타기" },
            ["解密模式"] = new() { ["English"] = "Decrypt", ["Korean"] = "암호해제" },
            ["解锁成就"] = new() { ["English"] = "Unlock", ["Korean"] = "도전과제해제" },
            ["触发器显示"] = new() { ["English"] = "Triggers", ["Korean"] = "트리거표시" },
            ["个人资料"] = new() { ["English"] = "Profile", ["Korean"] = "프로필" },
            ["传送至>>"] = new() { ["English"] = "TP>>", ["Korean"] = "순간이동>>" },
            ["保存皮肤！慎点"] = new() { ["English"] = "SaveSkin!", ["Korean"] = "스킨저장!주의" },
            ["修复所有人皮肤"] = new() { ["English"] = "FixAllSkin", ["Korean"] = "전체스킨복구" },
            ["修复皮肤"] = new() { ["English"] = "FixSkin", ["Korean"] = "스킨복구" },
            ["切换皮肤"] = new() { ["English"] = "SwapSkin", ["Korean"] = "스킨변경" },
            ["刷新皮肤"] = new() { ["English"] = "ReloadSkin", ["Korean"] = "스킨재로드" },
            ["加好友"] = new() { ["English"] = "AddFriend", ["Korean"] = "친구추가" },
            ["悬浮于>>"] = new() { ["English"] = "Float>>", ["Korean"] = "공중부양>>" },
            ["牵手>>"] = new() { ["English"] = "Hold>>", ["Korean"] = "손잡기>>" },
            ["亲亲>>"] = new() { ["English"] = "Kiss>>", ["Korean"] = "뽀뽀>>" },
            ["踢出房间"] = new() { ["English"] = "Kick", ["Korean"] = "강퇴" },
            ["三级跳"] = new() { ["English"] = "TripleJump", ["Korean"] = "삼단점프" },
            ["个人定点"] = new() { ["English"] = "MyPoint", ["Korean"] = "개인지점" },
            ["修改手长"] = new() { ["English"] = "HandLen", ["Korean"] = "팔길이" },
            ["修改速度"] = new() { ["English"] = "Speed", ["Korean"] = "속도" },
            ["倒立"] = new() { ["English"] = "Handstand", ["Korean"] = "손서기" },
            ["冻结"] = new() { ["English"] = "Freeze", ["Korean"] = "프리즈" },
            ["半身不遂"] = new() { ["English"] = "HalfParalysis", ["Korean"] = "반신마비" },
            ["吊死鬼"] = new() { ["English"] = "HangGhost", ["Korean"] = "교수형" },
            ["客机权限"] = new() { ["English"] = "GuestPerm", ["Korean"] = "게스트권한" },
            ["手滑"] = new() { ["English"] = "Slippery", ["Korean"] = "미끄러움" },
            ["拆除"] = new() { ["English"] = "Dismantle", ["Korean"] = "해체" },
            ["无碰撞"] = new() { ["English"] = "NoCollision", ["Korean"] = "충돌무시" },
            ["气球"] = new() { ["English"] = "Balloon", ["Korean"] = "풍선" },
            ["气球戏法"] = new() { ["English"] = "BalloonFX", ["Korean"] = "풍선효과" },
            ["潜水"] = new() { ["English"] = "Dive", ["Korean"] = "다이빙" },
            ["物品挂件"] = new() { ["English"] = "ItemSlot", ["Korean"] = "아이템장식" },
            ["电臀"] = new() { ["English"] = "ElectroButt", ["Korean"] = "전기엉덩이" },
            ["磕头怪"] = new() { ["English"] = "HeadBanger", ["Korean"] = "머리박기" },
            ["头转180"] = new() { ["English"] = "Head180", ["Korean"] = "머리180도" },
            ["空气炮"] = new() { ["English"] = "AirCannon", ["Korean"] = "에어캐논" },
            ["聊天框权限"] = new() { ["English"] = "ChatPerm", ["Korean"] = "채팅권한" },
            ["腿拐"] = new() { ["English"] = "LegTwist", ["Korean"] = "다리꼬기" },
            ["腿瘸"] = new() { ["English"] = "LegLimp", ["Korean"] = "절름발이" },
            ["螃蟹"] = new() { ["English"] = "Crab", ["Korean"] = "게걸음" },
            ["超人"] = new() { ["English"] = "Superman", ["Korean"] = "슈퍼맨" },
            ["超级跳"] = new() { ["English"] = "SuperJump", ["Korean"] = "슈퍼점프" },
            ["蹦迪"] = new() { ["English"] = "Dance", ["Korean"] = "댄스" },
            ["转圈圈"] = new() { ["English"] = "Spin", ["Korean"] = "회전" },
            ["闪现"] = new() { ["English"] = "Blink", ["Korean"] = "점멸" },
            ["陀螺"] = new() { ["English"] = "Gyro", ["Korean"] = "자이로" },
            ["飞天"] = new() { ["English"] = "Fly", ["Korean"] = "비행" },
            ["点击切换"] = new() { ["English"] = "Switch", ["Japanese"] = "切替", ["Korean"] = "전환", ["Russian"] = "Переключить", ["Spanish"] = "Cambiar" },
            ["传送系统"] = new() { ["English"] = "Teleport", ["Korean"] = "순간이동시스템" },
            ["击飞系统"] = new() { ["English"] = "KnockUp", ["Korean"] = "녹업시스템" },
            ["娱乐系统"] = new() { ["English"] = "FunMode", ["Korean"] = "재미시스템" },
            ["定点系统"] = new() { ["English"] = "Waypoint", ["Korean"] = "웨이포인트" },
            ["挂机提醒"] = new() { ["English"] = "AFKAlert", ["Korean"] = "자리비움알림" },
            ["无假死"] = new() { ["English"] = "NoFakeDeath", ["Korean"] = "가짜사망무시" },
            ["无碰撞系统"] = new() { ["English"] = "NoCollision", ["Korean"] = "충돌무시시스템" },
            ["漂浮代码"] = new() { ["English"] = "FloatCode", ["Korean"] = "부유코드" },
            ["爬墙代码"] = new() { ["English"] = "ClimbCode", ["Korean"] = "벽타기코드" },
            ["物体挂件"] = new() { ["English"] = "ItemDeco", ["Korean"] = "오브젝트장식" },
            ["玩家挂件"] = new() { ["English"] = "PlyDeco", ["Korean"] = "플레이어장식" },
            ["牵手系统"] = new() { ["English"] = "HandHold", ["Korean"] = "손잡기시스템" },
            ["亲亲系统"] = new() { ["English"] = "Kiss", ["Korean"] = "뽀뽀시스템" },
            ["闪现系统"] = new() { ["English"] = "Blink", ["Korean"] = "점멸시스템" },
            ["飞天系统"] = new() { ["English"] = "Fly", ["Korean"] = "비행시스템" },
            ["Y7加速"] = new() { ["English"] = "Y7SpeedUp", ["Korean"] = "Y7가속" },
            ["功能开关"] = new() { ["English"] = "Switch", ["Korean"] = "기능" },
            ["功能开关(K)"] = new() { ["English"] = "Switch(K)", ["Korean"] = "기능(K)" },
            ["换图"] = new() { ["English"] = "Map", ["Korean"] = "맵" },
            ["换图(H)"] = new() { ["English"] = "Map(H)", ["Korean"] = "맵(H)" },
            ["物体控制"] = new() { ["English"] = "Obj", ["Korean"] = "물체" },
            ["物体控制(I)"] = new() { ["English"] = "Obj(I)", ["Korean"] = "물체(I)" },
            ["玩家控制"] = new() { ["English"] = "Plyr", ["Korean"] = "플레이어" },
            ["玩家控制(P)"] = new() { ["English"] = "Plyr(P)", ["Korean"] = "플레이어(P)" },
            ["菜单"] = new() { ["English"] = "Menu", ["Korean"] = "메뉴" },
            ["菜单(Tab)"] = new() { ["English"] = "Menu(Tab)", ["Korean"] = "메뉴(Tab)" },
            ["设置"] = new() { ["English"] = "Options", ["Korean"] = "옵션" },
            ["设置(O)"] = new() { ["English"] = "Options(O)", ["Korean"] = "옵션(O)" },
            ["传送界面"] = new() { ["English"] = "TP UI", ["Korean"] = "순간이동창" },
            ["悬浮界面"] = new() { ["English"] = "Float UI", ["Korean"] = "공중부양창" },
            ["牵手界面"] = new() { ["English"] = "Hold UI", ["Korean"] = "손잡기창" },
            ["亲亲界面"] = new() { ["English"] = "Kiss UI", ["Korean"] = "뽀뽀창" },
            ["Q定点"] = new() { ["English"] = "Qpoint", ["Korean"] = "Q지점" },
            ["SE定点"] = new() { ["English"] = "SEpoint", ["Korean"] = "SE지점" },
            ["一直显示名字"] = new() { ["English"] = "AlwaysShowName", ["Korean"] = "이름항상표시" },
            ["仅限邀请"] = new() { ["English"] = "InviteOnly", ["Korean"] = "초대전용" },
            ["保速"] = new() { ["English"] = "KeepSpeed", ["Korean"] = "속도유지" },
            ["关闭大厅下载"] = new() { ["English"] = "DisableLobbyDL", ["Korean"] = "로비다운로드끄기" },
            ["去除没订阅地图文件加载失败"] = new() { ["English"] = "SkipMissingMapError", ["Korean"] = "맵로드에러생략" },
            ["允许工坊地图版本不一致"] = new() { ["English"] = "Allow Workshop Version Mismatch", ["Korean"] = "창작마당 맵 버전 불일치 허용" },
            ["去除游戏启动画面"] = new() { ["English"] = "SkipIntro", ["Korean"] = "인트로생략" },
            ["发Q定点"] = new() { ["English"] = "SendQpoint", ["Korean"] = "Q지점전송" },
            ["发言设置>>"] = new() { ["English"] = "SpeechSettings>>", ["Korean"] = "채팅설정>>" },
            ["发言限制"] = new() { ["English"] = "SpeechLimit", ["Korean"] = "채팅제한" },
            ["超大包保护"] = new() { ["English"] = "Big Packet Guard", ["Korean"] = "대용량 패킷 보호" },
            ["名字设置>>"] = new() { ["English"] = "NameSettings>>", ["Korean"] = "이름설정>>" },
            ["回溯"] = new() { ["English"] = "Rewind", ["Korean"] = "되감기" },
            ["回车聊天"] = new() { ["English"] = "EnterToChat", ["Korean"] = "엔터채팅" },
            ["好友房间(用 @ 标识)"] = new() { ["English"] = "FriendRoom(@)", ["Korean"] = "친구방(@)" },
            ["客机时禁止其他客机控制我"] = new() { ["English"] = "BlockGuestControl", ["Korean"] = "게스트제어차단" },
            ["屏蔽颜色代码"] = new() { ["English"] = "BlockColorCodes", ["Korean"] = "색상코드차단" },
            ["惯性"] = new() { ["English"] = "Inertia", ["Korean"] = "관성" },
            ["房主时不受客机玩家控制"] = new() { ["English"] = "HostBlocksGuestCtrl", ["Korean"] = "호스트제어차단" },
            ["房主时默认打开客机权限"] = new() { ["English"] = "HostGuestRightsOn", ["Korean"] = "게스트권한기본on" },
            ["房间列表单页显示"] = new() { ["English"] = "SinglePageRoomList", ["Korean"] = "방목록단일페이지" },
            ["房间列表按照当前玩家数量降序显示"] = new() { ["English"] = "SortRoomsByPlayers", ["Korean"] = "방목록인원순정렬" },
            ["按Shift键显示鼠标"] = new() { ["English"] = "ShowMouse(Shift)", ["Korean"] = "마우스표시(Shift)" },
            ["自定义UI缩放"] = new() { ["English"] = "CustomUIScale", ["Korean"] = "사용자UI배율" },
            ["斜体"] = new() { ["English"] = "Italic", ["Korean"] = "기울임" },
            ["显示FPS"] = new() { ["English"] = "ShowFPS", ["Korean"] = "FPS표시" },
            ["显示小地图"] = new() { ["English"] = "ShowMiniMap", ["Korean"] = "미니맵표시" },
            ["显示按键信息"] = new() { ["English"] = "ShowKeys", ["Korean"] = "키표시" },
            ["玩家骨骼透视"] = new() { ["English"] = "PlayerSkeletonESP", ["Korean"] = "플레이어골격투시" },
            ["显示私密房间(用 * 标识)"] = new() { ["English"] = "ShowPrivateRoom(*)", ["Korean"] = "비밀방표시(*)" },
            ["显示鼠标时人物不可控"] = new() { ["English"] = "LockCharWMouse", ["Korean"] = "마우스시캐릭잠금" },
            ["清除Bug玩家"] = new() { ["English"] = "ClearBugPlayer", ["Korean"] = "버그플레이어제거" },
            ["拉丝自动救援"] = new() { ["English"] = "AutoStretchFix", ["Korean"] = "늘어남자동복구" },
            ["游戏中禁止加入"] = new() { ["English"] = "NoJoinInGame", ["Korean"] = "게임중참여금지" },
            ["粗体"] = new() { ["English"] = "Bold", ["Korean"] = "굵게" },
            ["自定义代码"] = new() { ["English"] = "CustomCode", ["Korean"] = "커스텀코드" },
            ["菜单颜色>>"] = new() { ["English"] = "MenuColors>>", ["Korean"] = "메뉴색상>>" },
            ["锁定关卡"] = new() { ["English"] = "LockLevel", ["Korean"] = "레벨잠금" },

            ["修改名字"] = new() { ["English"] = "EditName", ["Korean"] = "이름변경" },
            ["大厅名称"] = new() { ["English"] = "LobbyName", ["Korean"] = "로비이름" },
            ["定点提示"] = new() { ["English"] = "WaypointTip", ["Korean"] = "지점팁" },
            ["屏蔽固定词"] = new() { ["English"] = "BlockWords", ["Korean"] = "단어차단" },
            ["房间名称"] = new() { ["English"] = "RoomName", ["Korean"] = "방이름" },
            ["F8视距"] = new() { ["English"] = "F8ViewDist", ["Korean"] = "F8시야거리" },
            ["发言字数限制(个)"] = new() { ["English"] = "ChatCharLimit", ["Korean"] = "채팅글자수제한" },
            ["发言渐变"] = new() { ["English"] = "ChatGradient", ["Korean"] = "채팅색" },
            ["发言重复次数限制(条)"] = new() { ["English"] = "ChatRepeatLimit", ["Korean"] = "채팅반복제한" },
            ["发言间隔限制(秒)"] = new() { ["English"] = "ChatInterval", ["Korean"] = "채팅간격제한" },
            ["名字渐变"] = new() { ["English"] = "NameGradient", ["Korean"] = "이름색" },
            ["字号"] = new() { ["English"] = "FontSize", ["Korean"] = "글꼴크기" },
            ["字号1"] = new() { ["English"] = "FontSize1", ["Korean"] = "글꼴크기1" },
            ["字号2"] = new() { ["English"] = "FontSize2", ["Korean"] = "글꼴크기2" },
            ["存点数量"] = new() { ["English"] = "SaveCount", ["Korean"] = "세이브개수" },
            ["定点高度"] = new() { ["English"] = "PointHeight", ["Korean"] = "지점높이" },
            ["开始"] = new() { ["English"] = "Start", ["Korean"] = "시작" },
            ["无动作进入挂机(分钟)"] = new() { ["English"] = "IdleAFKMin", ["Korean"] = "자리비움분" },
            ["最低亮度"] = new() { ["English"] = "MinBrightness", ["Korean"] = "최소밝기" },
            ["最大"] = new() { ["English"] = "Max", ["Korean"] = "최대" },
            ["最小"] = new() { ["English"] = "Min", ["Korean"] = "최소" },
            ["玩家上限"] = new() { ["English"] = "PlayerLimit", ["Korean"] = "플레이어제한" },
            ["玩家视距"] = new() { ["English"] = "PlayerViewDist", ["Korean"] = "플레이어시야" },
            ["结束"] = new() { ["English"] = "End", ["Korean"] = "종료" },
            ["菜单渐变"] = new() { ["English"] = "MenuGradient", ["Korean"] = "메뉴그라데이션" },
            ["虚假人数"] = new() { ["English"] = "FakePlayer", ["Korean"] = "가짜인원" },
            ["体重"] = new() { ["English"] = "Weight", ["Korean"] = "체중" },
            ["修改重力"] = new() { ["English"] = "ChangeGravity", ["Korean"] = "중력변경" },
            ["重力"] = new() { ["English"] = "Gravity", ["Korean"] = "중력" },
            ["倍速"] = new() { ["English"] = "SpeedMult", ["Korean"] = "속도배율" },
            ["移速"] = new() { ["English"] = "MoveSpeed", ["Korean"] = "이동속도" },
            ["手部力量"] = new() { ["English"] = "HandPow", ["Korean"] = "손힘" },
            ["普通手长"] = new() { ["English"] = "HandLen", ["Korean"] = "일반팔길이" },
            ["伸手手长"] = new() { ["English"] = "HandExt", ["Korean"] = "뻗은팔길이" },
            ["跳跃间距"] = new() { ["English"] = "JumpDist", ["Korean"] = "점프간격" },
            ["阻力"] = new() { ["English"] = "Drag", ["Korean"] = "저항" },
            ["修改快捷键"] = new() { ["English"] = "EditHotkey", ["Korean"] = "단축키변경" },
            ["重新读取快捷键"] = new() { ["English"] = "ReloadHotkey", ["Korean"] = "단축키재로드" },
            ["取消牵手"] = new() { ["English"] = "CancelHold", ["Korean"] = "손잡기취소" },
            ["取消亲亲"] = new() { ["English"] = "CancelKiss", ["Korean"] = "뽀뽀취소" },
            ["还原"] = new() { ["English"] = "Restore", ["Korean"] = "복원" },
            ["取消悬浮"] = new() { ["English"] = "CancelFloat", ["Korean"] = "공중부양취소" },
            ["跌落"] = new() { ["English"] = "Fall", ["Korean"] = "낙하" },
            ["睡觉"] = new() { ["English"] = "Sleep", ["Korean"] = "수면" },

            ["坐下"] = new() { ["English"] = "Sit", ["Korean"] = "앉기" },
            ["挂件"] = new() { ["English"] = "Pendant", ["Korean"] = "펜던트" },
            ["定点设置"] = new() { ["English"] = "WaypointSet", ["Korean"] = "지점설정" },
            ["开房设置"] = new() { ["English"] = "RoomSet", ["Korean"] = "방설정" },
            ["聊天设置"] = new() { ["English"] = "ChatSet", ["Korean"] = "채팅설정" },
            ["快捷键设置"] = new() { ["English"] = "HotkeySet", ["Korean"] = "단축키설정" },
            ["UI显示设置"] = new() { ["English"] = "UISet", ["Korean"] = "UI설정" },
            ["游戏设置"] = new() { ["English"] = "GameSet", ["Korean"] = "게임설정" },
            ["全景图管理"] = new() { ["English"] = "Panorama", ["Korean"] = "파노라마" },
            ["立即截全景图"] = new() { ["English"] = "Capture", ["Korean"] = "촬영" },
            ["刷新列表"] = new() { ["English"] = "Refresh", ["Korean"] = "갱신" },
            ["选择"] = new() { ["English"] = "Select", ["Korean"] = "선택" },
            ["已选"] = new() { ["English"] = "Selected", ["Korean"] = "선택됨" },
            ["F9全景截图"] = new() { ["English"] = "F9 Pano", ["Korean"] = "F9 파노라마" },
            ["全景清晰度"] = new() { ["English"] = "PanoQuality", ["Korean"] = "파노라마품질" },
            ["复制路径"] = new() { ["English"] = "Copy Path", ["Korean"] = "경로복사" },
            ["打开目录"] = new() { ["English"] = "Folder", ["Korean"] = "폴더" },
            ["全景图只保存到本地。需要分享时，请自行选择合适的网站或方式。"] = new() { ["English"] = "Panoramas are saved locally only. Choose your own site or method if you want to share them.", ["Korean"] = "파노라마는 로컬에만 저장됩니다. 공유하려면 원하는 사이트나 방식을 직접 선택하세요." },
            ["YxMod设置"] = new() { ["English"] = "YxModSet", ["Korean"] = "YxMod설정" },
            ["信息显示"] = new() { ["English"] = "Information Display", ["Japanese"] = "情報表示", ["Korean"] = "정보 표시", ["Russian"] = "Информация на экране", ["Spanish"] = "Información en pantalla" },
            ["地图与区域显示"] = new() { ["English"] = "Maps and Areas", ["Japanese"] = "マップとエリア表示", ["Korean"] = "지도 및 영역 표시", ["Russian"] = "Карты и области", ["Spanish"] = "Mapas y áreas" },
            ["按键与鼠标"] = new() { ["English"] = "Keyboard and Mouse", ["Japanese"] = "キーとマウス", ["Korean"] = "키보드 및 마우스", ["Russian"] = "Клавиатура и мышь", ["Spanish"] = "Teclado y ratón" },
            ["界面外观"] = new() { ["English"] = "Appearance", ["Japanese"] = "画面の外観", ["Korean"] = "화면 모양", ["Russian"] = "Внешний вид", ["Spanish"] = "Apariencia" },
            ["权限与控制"] = new() { ["English"] = "Permissions and Control", ["Japanese"] = "権限と操作", ["Korean"] = "권한 및 제어", ["Russian"] = "Права и управление", ["Spanish"] = "Permisos y control" },
            ["性能与网络"] = new() { ["English"] = "Performance and Network", ["Japanese"] = "パフォーマンスとネットワーク", ["Korean"] = "성능 및 네트워크", ["Russian"] = "Производительность и сеть", ["Spanish"] = "Rendimiento y red" },
            ["开发者选项"] = new() { ["English"] = "Developer Options", ["Japanese"] = "開発者向け設定", ["Korean"] = "개발자 옵션", ["Russian"] = "Настройки разработчика", ["Spanish"] = "Opciones de desarrollador" },
            ["权限记忆"] = new() { ["English"] = "PermMem", ["Japanese"] = "権限記憶", ["Korean"] = "권한기억", ["Russian"] = "Память прав", ["Spanish"] = "Permisos" },
            ["娱乐模式"] = new() { ["English"] = "FunModes", ["Japanese"] = "遊びモード", ["Korean"] = "재미모드", ["Russian"] = "Развлечения", ["Spanish"] = "Diversión" },
            ["扩展功能"] = new() { ["English"] = "Extras", ["Japanese"] = "拡張機能", ["Korean"] = "확장기능", ["Russian"] = "Дополнительно", ["Spanish"] = "Extras" },
            ["固定"] = new() { ["English"] = "Fix", ["Korean"] = "고정" },
            ["渐变"] = new() { ["English"] = "Grad", ["Korean"] = "그라데" },
            ["跳跃"] = new() { ["English"] = "Jump", ["Korean"] = "점프" },
            ["随机"] = new() { ["English"] = "Rand", ["Korean"] = "무작위" },
            ["皮肤管理>>"] = new() { ["English"] = "Skins>>", ["Korean"] = "스킨관리>>" },
            ["客户端属性>>"] = new() { ["English"] = "Client>>", ["Korean"] = "클라이언트>>" },
            ["所有人属性>>"] = new() { ["English"] = "All>>", ["Korean"] = "모든사용자>>" },
            ["服务端属性>>"] = new() { ["English"] = "Server>>", ["Korean"] = "서버>>" },
            ["颜色设置"] = new() { ["English"] = "Color", ["Korean"] = "색상" },
            ["大小设置"] = new() { ["English"] = "Size", ["Korean"] = "크기" },
            ["更改"] = new() { ["English"] = "Apply", ["Korean"] = "적용" },
            ["重置"] = new() { ["English"] = "Reset", ["Korean"] = "리셋" },
            ["全员控制"] = new() { ["English"] = "AllPlayers", ["Korean"] = "전원제어" },
            ["分身时分屏显示"] = new() { ["English"] = "splitScreenEnabled", ["Korean"] = "분신시분할화면" },
            ["自定义Y"] = new() { ["English"] = "CustomY", ["Korean"] = "커스텀Y" },
            ["悬浮列队"] = new() { ["English"] = "HoverLine", ["Korean"] = "공중부양대열" },
            ["拍照站位设置"] = new() { ["English"] = "PhotoFormation", ["Korean"] = "사진배치설정" },
            ["拍照参照人"] = new() { ["English"] = "PhotoLeader", ["Korean"] = "사진기준인물" },
            ["拍照模式"] = new() { ["English"] = "PhotoMode", ["Korean"] = "사진모드" },
            ["人物间距"] = new() { ["English"] = "PersonGap", ["Korean"] = "인물간격" },
            ["基础高度"] = new() { ["English"] = "BaseHeight", ["Korean"] = "기본높이" },
            ["每排抬高"] = new() { ["English"] = "RowHeight", ["Korean"] = "줄높이" },
            ["排距"] = new() { ["English"] = "RowGap", ["Korean"] = "줄간격" },
            ["每排人数"] = new() { ["English"] = "PerRow", ["Korean"] = "줄당인원" },
            ["环形占位"] = new() { ["English"] = "RingSlots", ["Korean"] = "원형빈자리" },
            ["朝向偏移"] = new() { ["English"] = "YawOffset", ["Korean"] = "방향오프셋" },
            ["预设"] = new() { ["English"] = "Presets", ["Korean"] = "프리셋" },
            ["三人交错"] = new() { ["English"] = "3-Alt", ["Korean"] = "3인교차" },
            ["三人直线"] = new() { ["English"] = "3-Line", ["Korean"] = "3인직선" },
            ["五人宽排"] = new() { ["English"] = "5-Wide", ["Korean"] = "5인와이드" },
            ["台阶合影"] = new() { ["English"] = "StepPhoto", ["Korean"] = "계단합영" },
            ["环形围拍"] = new() { ["English"] = "RingPhoto", ["Korean"] = "원형촬영" },
            ["身体变形>>"] = new() { ["English"] = "Body Deformation>>", ["Korean"] = "신체 변형>>" },
            ["大头萌"] = new() { ["English"] = "Big Head", ["Korean"] = "큰머리" },
            ["脑袋尖尖"] = new() { ["English"] = "Pointy", ["Korean"] = "뾰족" },
            ["小头高达"] = new() { ["English"] = "Gundam", ["Korean"] = "건담" },
            ["头部缩放"] = new() { ["English"] = "Head", ["Korean"] = "머리" },
            ["躯干缩放"] = new() { ["English"] = "Torso", ["Korean"] = "몸통" },
            ["左手缩放"] = new() { ["English"] = "L Arm", ["Korean"] = "왼팔" },
            ["右手缩放"] = new() { ["English"] = "R Arm", ["Korean"] = "오른팔" },
            ["左腿缩放"] = new() { ["English"] = "L Leg", ["Korean"] = "왼다리" },
            ["右腿缩放"] = new() { ["English"] = "R Leg", ["Korean"] = "오른다리" },
            ["球缩放"] = new() { ["English"] = "Ball", ["Korean"] = "공" },
            // 添加快捷键翻译
            ["存点"] = new() { ["English"] = "Save Point", ["Korean"] = "저장점" },
            ["载入自己"] = new() { ["English"] = "Load Self", ["Korean"] = "자기로드" },
            ["召集玩家"] = new() { ["English"] = "Call Players", ["Korean"] = "플레이어소집" },
            ["重置物品"] = new() { ["English"] = "Reset Items", ["Korean"] = "아이템리셋" },
            ["上一关"] = new() { ["English"] = "Prev Level", ["Korean"] = "이전관" },
            ["下一关"] = new() { ["English"] = "Next Level", ["Korean"] = "다음관" },
            ["创建房间"] = new() { ["English"] = "Create Room", ["Korean"] = "방생성" },
            ["全员飞天"] = new() { ["English"] = "All Fly", ["Korean"] = "전원비행" },
            ["全员超人"] = new() { ["English"] = "All Superman", ["Korean"] = "전원슈퍼맨" },
            ["全员闪现"] = new() { ["English"] = "All Blink", ["Korean"] = "전원점멸" },
            ["拳击姿势"] = new() { ["English"] = "Boxing Pose", ["Korean"] = "복싱포즈" },
            ["控制分身"] = new() { ["English"] = "Control Clone", ["Korean"] = "분신제어" },
            ["切换分身"] = new() { ["English"] = "Switch Clone", ["Korean"] = "분신전환" },
            ["指定飞"] = new() { ["English"] = "Target Fly", ["Korean"] = "지정비행" },
            ["指定飞天"] = new() { ["English"] = "Target Fly", ["Korean"] = "지정비행" },
            ["指定超人"] = new() { ["English"] = "Target Superman", ["Korean"] = "지정슈퍼맨" },
            ["指定闪现"] = new() { ["English"] = "Target Blink", ["Korean"] = "지정점멸" },
            ["传送至"] = new() { ["English"] = "TP To", ["Korean"] = "순간이동" },
            ["悬浮于"] = new() { ["English"] = "Float On", ["Korean"] = "공중부양" },
            ["牵手"] = new() { ["English"] = "Hold Hand", ["Korean"] = "손잡기" },
            ["亲亲"] = new() { ["English"] = "Kiss", ["Korean"] = "뽀뽀" },
            ["背人"] = new() { ["English"] = "Carry", ["Korean"] = "업기" },

            ["继续"] = new() { ["English"] = "Continue", ["Korean"] = "계속" },
            ["邀请链接"] = new() { ["English"] = "InviteURL", ["Korean"] = "초대링크" },
            ["换图"] = new() { ["English"] = "Map", ["Korean"] = "맵변경" },
            ["创意工坊"] = new() { ["English"] = "Workshop", ["Korean"] = "창작마당" },
            ["开房设置>>"] = new() { ["English"] = "Room>>", ["Korean"] = "방설정>>" },
            ["聊天设置>>"] = new() { ["English"] = "Chat>>", ["Korean"] = "채팅설정>>" },
            ["UI显示设置>>"] = new() { ["English"] = "UI>>", ["Korean"] = "UI설정>>" },
            ["游戏设置>>"] = new() { ["English"] = "Game>>", ["Korean"] = "게임설정>>" },
            ["YxMod设置>>"] = new() { ["English"] = "YxMod>>", ["Korean"] = "YxMod설정>>" },
            ["物品控制"] = new() { ["English"] = "ItemCtrl", ["Korean"] = "물품제어" },
            ["黑名单设置"] = new() { ["English"] = "BlkListSet", ["Korean"] = "차단목록설정" },
            ["踢出列表"] = new() { ["English"] = "KickList", ["Korean"] = "강퇴목록" },
            ["躲猫猫模式"] = new() { ["English"] = "HideMode", ["Korean"] = "숨바꼭질모드" },
            ["幻化躲猫猫"] = new() { ["English"] = "PropHide", ["Japanese"] = "変身かくれんぼ", ["Korean"] = "변신숨바꼭질", ["Russian"] = "Прятки-предметы", ["Spanish"] = "PropHide" },
            ["感染者模式"] = new() { ["English"] = "InfectMode", ["Korean"] = "감염자모드" },
            ["聊天等级"] = new() { ["English"] = "ChatLevel", ["Japanese"] = "チャットLv", ["Korean"] = "채팅등급", ["Russian"] = "Уровни чата", ["Spanish"] = "Nivel chat" },
            ["启用聊天等级"] = new() { ["English"] = "ChatLevelOn", ["Japanese"] = "チャットLv有効", ["Korean"] = "채팅등급사용", ["Russian"] = "Уровни чата", ["Spanish"] = "Nivel chat" },
            ["自定义等级"] = new() { ["English"] = "CustomLevel", ["Japanese"] = "カスタムLv", ["Korean"] = "커스텀등급", ["Russian"] = "Свои уровни", ["Spanish"] = "Nivel propio" },
            ["预览"] = new() { ["English"] = "Preview", ["Japanese"] = "プレビュー", ["Korean"] = "미리보기", ["Russian"] = "Просмотр", ["Spanish"] = "Vista previa" },
            ["AiBot设置"] = new() { ["English"] = "AiBotSet", ["Korean"] = "AiBot설정" },
            ["AiBot 未初始化"] = new() { ["English"] = "AiBot not initialized", ["Japanese"] = "AiBot未初期化", ["Korean"] = "AiBot 초기화 안 됨", ["Russian"] = "AiBot не запущен", ["Spanish"] = "AiBot no iniciado" },
            ["AI机器人"] = new() { ["English"] = "AI Bot", ["Korean"] = "AI로봇" },
            ["拉黑"] = new() { ["English"] = "Blacklist", ["Korean"] = "차단" },
            ["被..背>>"] = new() { ["English"] = "CarryMe>>", ["Korean"] = "업기받기>>" },
            ["取消被背"] = new() { ["English"] = "Uncarry", ["Korean"] = "업기취소" },
            ["换肤"] = new() { ["English"] = "Skin", ["Korean"] = "스킨변경" },
            ["刷新订阅"] = new() { ["English"] = "RefreshSub", ["Korean"] = "구독갱신" },
            ["清空列表"] = new() { ["English"] = "Clear List", ["Korean"] = "목록 비우기" },
            ["允许客机换图"] = new() { ["English"] = "ClientMap", ["Korean"] = "클라맵허용" },
            ["地图结束自动换图"] = new() { ["English"] = "AutoMapEnd", ["Korean"] = "종료자동맵" },
            ["地图结束提示玩家换图"] = new() { ["English"] = "PromptMapEnd", ["Korean"] = "종료맵안내" },
            ["订阅地图"] = new() { ["English"] = "Subscribed Maps", ["Korean"] = "구독 맵" },
            ["顺序换图"] = new() { ["English"] = "SeqMap", ["Korean"] = "순차맵" },
            ["随机换图"] = new() { ["English"] = "RandMap", ["Korean"] = "랜덤맵" },
            ["顺序请求"] = new() { ["English"] = "SeqReq", ["Korean"] = "순차요청" },
            ["随机请求"] = new() { ["English"] = "RandReq", ["Korean"] = "랜덤요청" },
            ["100-300M"] = new() { ["English"] = "100-300M", ["Korean"] = "100-300M" },
            ["300-500M"] = new() { ["English"] = "300-500M", ["Korean"] = "300-500M" },
            ["100-500M"] = new() { ["English"] = "100-500M", ["Korean"] = "100-500M" },
            ["500M+"] = new() { ["English"] = "500M+", ["Korean"] = "500M+" },
            ["连跳"] = new() { ["English"] = "Bhop", ["Korean"] = "버니홉" },
            ["解谜"] = new() { ["English"] = "Puzzle", ["Korean"] = "퍼즐" },
            ["躲猫猫"] = new() { ["English"] = "Hide & Seek", ["Korean"] = "숨바꼭질" },
            ["感染"] = new() { ["English"] = "Infection", ["Korean"] = "감염" },
            ["恐怖"] = new() { ["English"] = "Horror", ["Korean"] = "공포" },
            ["听歌识曲"] = new() { ["English"] = "Guess the Song", ["Korean"] = "노래 맞히기" },
            ["普通地图 · 随机订阅10张"] = new() { ["English"] = "Regular maps · Subscribe 10 random maps", ["Korean"] = "일반 맵 · 10개 무작위 구독" },
            ["玩法分类 · 不限地图大小"] = new() { ["English"] = "Game modes · All map sizes", ["Korean"] = "플레이 방식 · 모든 맵 크기" },
            ["清理临时订阅"] = new() { ["English"] = "Clean Temp", ["Korean"] = "임시정리" },
            ["请求"] = new() { ["English"] = "Request", ["Korean"] = "요청" },
            ["请求换图"] = new() { ["English"] = "ReqMap", ["Korean"] = "맵요청" },
            ["添加并记忆"] = new() { ["English"] = "Add+Save", ["Korean"] = "추가저장" },
            ["查看个人资料"] = new() { ["English"] = "Profile", ["Korean"] = "프로필보기" },
            ["查看"] = new() { ["English"] = "View", ["Korean"] = "보기" },
            ["移除"] = new() { ["English"] = "Remove", ["Korean"] = "제거" },
            ["添加"] = new() { ["English"] = "Add", ["Korean"] = "추가" },
            ["已添加"] = new() { ["English"] = "Added", ["Korean"] = "추가됨" },
            ["换图列表"] = new() { ["English"] = "Map List", ["Korean"] = "맵 목록" },
            ["个"] = new() { ["English"] = "", ["Korean"] = "개" },
            ["左边点“添加”后，这里会变成你的常用换图列表。"] = new() { ["English"] = "Click Add on the left to build your favorite map list here.", ["Korean"] = "왼쪽에서 추가를 누르면 여기에 자주 쓰는 맵 목록이 생깁니다." },
            ["当前没有读到订阅地图，点上面的刷新试试。"] = new() { ["English"] = "No subscribed maps were found. Try Refresh above.", ["Korean"] = "구독 맵을 찾지 못했습니다. 위의 갱신을 눌러보세요." },
            ["已订阅"] = new() { ["English"] = "Subscribed", ["Korean"] = "구독됨" },
            ["浏览工坊"] = new() { ["English"] = "Browse Workshop", ["Korean"] = "창작마당 탐색" },
            ["搜索"] = new() { ["English"] = "Search", ["Korean"] = "검색" },
            ["上一页"] = new() { ["English"] = "Prev", ["Korean"] = "이전" },
            ["下一页"] = new() { ["English"] = "Next", ["Korean"] = "다음" },
            ["当前预览"] = new() { ["English"] = "Previewing", ["Korean"] = "미리보기 중" },
            ["设为预览"] = new() { ["English"] = "Preview", ["Korean"] = "미리보기" },
            ["查看详情"] = new() { ["English"] = "Details", ["Korean"] = "상세보기" },
            ["取消订阅"] = new() { ["English"] = "Unsubscribe", ["Korean"] = "구독 취소" },
            ["订阅"] = new() { ["English"] = "Subscribe", ["Korean"] = "구독" },
            ["← 返回列表"] = new() { ["English"] = "← Back", ["Korean"] = "← 목록" },
            ["趋势天数"] = new() { ["English"] = "Trend Days", ["Korean"] = "추세 일수" },
            ["右下角单图预览"] = new() { ["English"] = "Preview", ["Korean"] = "미리보기" },
            ["当前页暂无可预览物品"] = new() { ["English"] = "No previewable item on this page.", ["Korean"] = "현재 페이지에 미리볼 항목이 없습니다." },
            ["加载预览..."] = new() { ["English"] = "Loading preview...", ["Korean"] = "미리보기 로딩..." },
            ["无预览"] = new() { ["English"] = "No preview", ["Korean"] = "미리보기 없음" },
            ["加载中..."] = new() { ["English"] = "Loading...", ["Korean"] = "로딩 중..." },
            ["搜索中..."] = new() { ["English"] = "Searching...", ["Korean"] = "검색 중..." },
            ["未找到符合条件的物品"] = new() { ["English"] = "No matching items found.", ["Korean"] = "조건에 맞는 항목이 없습니다." },
            ["你还没有订阅任何创意工坊物品"] = new() { ["English"] = "You have not subscribed to any Workshop items.", ["Korean"] = "구독한 창작마당 항목이 없습니다." },
            ["Steam 未运行，创意工坊功能不可用"] = new() { ["English"] = "Steam is not running. Workshop is unavailable.", ["Korean"] = "Steam이 실행 중이 아니어서 창작마당을 사용할 수 없습니다." },
            ["按投票排序"] = new() { ["English"] = "Vote Rank", ["Korean"] = "투표순" },
            ["按发布日期"] = new() { ["English"] = "Published", ["Korean"] = "게시일" },
            ["按趋势排序"] = new() { ["English"] = "Trend", ["Korean"] = "추세순" },
            ["好友收藏的"] = new() { ["English"] = "Friends Fav", ["Korean"] = "친구 즐겨찾기" },
            ["好友创建的"] = new() { ["English"] = "Friends Made", ["Korean"] = "친구 제작" },
            ["按举报量"] = new() { ["English"] = "Reports", ["Korean"] = "신고순" },
            ["关注的用户创建"] = new() { ["English"] = "Followed Users", ["Korean"] = "팔로우 유저" },
            ["未评分的"] = new() { ["English"] = "Not Rated", ["Korean"] = "미평가" },
            ["按总投票升序"] = new() { ["English"] = "Votes Asc", ["Korean"] = "총투표 오름차순" },
            ["按点赞数"] = new() { ["English"] = "Upvotes", ["Korean"] = "좋아요순" },
            ["按文本相关性"] = new() { ["English"] = "Text Match", ["Korean"] = "텍스트 관련도" },
            ["按总订阅数"] = new() { ["English"] = "Subscriptions", ["Korean"] = "구독수" },
            ["按游玩趋势"] = new() { ["English"] = "Play Trend", ["Korean"] = "플레이 추세" },
            ["按总游玩时间"] = new() { ["English"] = "Playtime", ["Korean"] = "총 플레이시간" },
            ["按平均游玩趋势"] = new() { ["English"] = "Avg Play Trend", ["Korean"] = "평균 플레이 추세" },
            ["按历史平均游玩"] = new() { ["English"] = "Lifetime Avg", ["Korean"] = "역대 평균 플레이" },
            ["按游玩会话趋势"] = new() { ["English"] = "Session Trend", ["Korean"] = "세션 추세" },
            ["按历史会话数"] = new() { ["English"] = "Lifetime Sessions", ["Korean"] = "역대 세션수" },
            ["当前状态"] = new() { ["English"] = "Status", ["Korean"] = "현재 상태" },
            ["开启"] = new() { ["English"] = "On", ["Korean"] = "켜짐" },
            ["关闭"] = new() { ["English"] = "Off", ["Korean"] = "꺼짐" },
            ["设置猎人出生点"] = new() { ["English"] = "Set Hunter Spawn", ["Korean"] = "술래 스폰 설정" },
            ["当前猎人出生点"] = new() { ["English"] = "Hunter Spawn", ["Korean"] = "현재 술래 스폰" },
            ["当前AiBot"] = new() { ["English"] = "Current AiBot", ["Korean"] = "현재 AiBot" },
            ["切换AiBot"] = new() { ["English"] = "Switch AiBot", ["Korean"] = "AiBot 전환" },
            ["清空全部记忆"] = new() { ["English"] = "ClearMem", ["Korean"] = "기록삭제" },
            ["清空全部踢出记录"] = new() { ["English"] = "ClearKick", ["Korean"] = "강퇴기록삭제" },
            ["显示速度计"] = new() { ["English"] = "Speedo", ["Korean"] = "속도계" },
            ["显示关卡进度"] = new() { ["English"] = "LvProg", ["Korean"] = "레벨진행" },
            ["显示玩家信息"] = new() { ["English"] = "PlyInfo", ["Korean"] = "플정보" },
            ["显示玩家速度"] = new() { ["English"] = "PlySpd", ["Korean"] = "플속도" },
            ["显示时长(秒)"] = new() { ["English"] = "Time(s)", ["Korean"] = "시간(초)" },
            ["步伐速度"] = new() { ["English"] = "StepSpd", ["Korean"] = "보폭속도" },
            ["启用黑名单"] = new() { ["English"] = "BlacklistOn", ["Korean"] = "차단목록사용" },
            ["延迟加载皮肤"] = new() { ["English"] = "DelaySkin", ["Korean"] = "스킨지연" },
            ["自定义Y权限"] = new() { ["English"] = "CustomYPerm", ["Korean"] = "커스텀Y권한" },
            ["时停"] = new() { ["English"] = "Time Stop", ["Korean"] = "시간 정지" },
            ["无限跳"] = new() { ["English"] = "InfJump", ["Korean"] = "무한점프" },
            ["黑砖"] = new() { ["English"] = "Black Brick", ["Korean"] = "검은 벽돌" },
            ["超级闪现"] = new() { ["English"] = "SuperBlink", ["Korean"] = "슈퍼점멸" },
            ["轻功"] = new() { ["English"] = "Lightness", ["Korean"] = "경공" },
            ["电眼逼人"] = new() { ["English"] = "LaserEyes", ["Korean"] = "레이저눈" },
            ["蜘蛛侠"] = new() { ["English"] = "Spider", ["Korean"] = "스파이더" },
            ["地鼠"] = new() { ["English"] = "Mole", ["Korean"] = "두더지" },
            ["刷新物体列表"] = new() { ["English"] = "Refresh Objects", ["Korean"] = "물체 목록 갱신" },
            ["生成缩略图"] = new() { ["English"] = "Make Thumbnail", ["Korean"] = "썸네일 생성" },
            ["更新位置和排序"] = new() { ["English"] = "Update & Sort", ["Korean"] = "위치/정렬 갱신" },
            ["起飞"] = new() { ["English"] = "Fly", ["Korean"] = "이륙" },
            ["拉近"] = new() { ["English"] = "Pull", ["Korean"] = "당기기" },
            ["停止"] = new() { ["English"] = "Stop", ["Korean"] = "정지" },
            ["复制"] = new() { ["English"] = "Copy", ["Korean"] = "복사" },
            ["删除"] = new() { ["English"] = "Delete", ["Korean"] = "삭제" },
            ["复原"] = new() { ["English"] = "Restore", ["Korean"] = "복원" },
            ["重置速度"] = new() { ["English"] = "Reset Speed", ["Korean"] = "속도 초기화" },
            ["解冻"] = new() { ["English"] = "Unfreeze", ["Korean"] = "해제" },
        };
        private static readonly string translationCachePath = Path.Combine(Application.persistentDataPath, "button_translations.bin");

        private static void SaveCacheToFile()
        {
            try
            {
                using (FileStream fs = new FileStream(translationCachePath, FileMode.Create))
                {
                    BinaryFormatter bf = new BinaryFormatter();
                    bf.Serialize(fs, buttonTranslations);
                }
                Debug.Log("翻译缓存二进制保存成功");
            }
            catch (Exception e)
            {
                Debug.LogWarning("保存失败: " + e.Message);
            }
        }

        private static void LoadCacheFromFile()
        {
            try
            {
                if (!File.Exists(translationCachePath))
                    return;

                using (FileStream fs = new FileStream(translationCachePath, FileMode.Open))
                {
                    BinaryFormatter bf = new BinaryFormatter();
                    buttonTranslations = (Dictionary<string, Dictionary<string, string>>)bf.Deserialize(fs);
                }
                Debug.Log("翻译缓存二进制加载成功");
            }
            catch (Exception e)
            {
                Debug.LogWarning("加载失败: " + e.Message);
                buttonTranslations = new Dictionary<string, Dictionary<string, string>>();
            }
        }
    }
}
