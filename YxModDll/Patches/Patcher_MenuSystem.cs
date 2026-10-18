using HumanAPI;
using InControl;
using Multiplayer;
using System;
using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using YxModDll.Mod;
using static UnityEngine.EventSystems.StandaloneInputModule;

namespace YxModDll.Patches

{
    public class Patcher_MenuSystem : MonoBehaviour
    {

        private static FieldInfo _mouseMode;
        private static FieldInfo _controllerLastInput;
        private static FieldInfo _gameMainObject;
        private static FieldInfo _useMenuInput;
        private static FieldInfo _focusOnMouseOver;
        private static FieldInfo _inputModule;
        private static FieldInfo _populatePlayerButtonList;


        public static bool showshubiao;

        private void Awake()
        {
            _mouseMode = typeof(MenuSystem).GetField("mouseMode", BindingFlags.NonPublic | BindingFlags.Instance);
            _controllerLastInput = typeof(MenuSystem).GetField("controllerLastInput", BindingFlags.NonPublic | BindingFlags.Instance);
            _gameMainObject = typeof(MenuSystem).GetField("gameMainObject", BindingFlags.NonPublic | BindingFlags.Instance);
            _useMenuInput = typeof(MenuSystem).GetField("useMenuInput", BindingFlags.NonPublic | BindingFlags.Instance);
            _focusOnMouseOver = typeof(MenuSystem).GetField("focusOnMouseOver", BindingFlags.NonPublic | BindingFlags.Instance);
            _inputModule = typeof(MenuSystem).GetField("inputModule", BindingFlags.NonPublic | BindingFlags.Instance);

            _populatePlayerButtonList = typeof(PopulatePlayer).GetField("m_arButtonList", BindingFlags.NonPublic | BindingFlags.Instance);



            //Patcher2.MethodPatch(typeof(MenuSystem), "BindCursor", new[] { typeof(bool) }, typeof(Patcher_MenuSystem), "BindCursor", new[] { typeof(MenuSystem), typeof(bool) });
            Patcher2.MethodPatch(typeof(PopulatePlayer), "UpdateAllPlayerSlots", null,
                typeof(Patcher_MenuSystem), nameof(UpdateAllPlayerSlots), new[] { typeof(PopulatePlayer) });
        }

        /// <summary>
        /// 原版只创建并刷新 8 个纵向玩家槽位。这里隐藏原槽位，
        /// 改由一个完整文本框显示所有名字并自动换行。
        /// </summary>
        public static void UpdateAllPlayerSlots(PopulatePlayer instance)
        {
            if (instance == null || ChatManager.Instance == null)
                return;

            UpdatePlayerStatus[] slots = _populatePlayerButtonList?.GetValue(instance) as UpdatePlayerStatus[];
            if (slots == null)
                slots = Array.Empty<UpdatePlayerStatus>();

            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null)
                    slots[i].gameObject.SetActive(false);
            }

            CompactPlayerListLayout layout = instance.GetComponent<CompactPlayerListLayout>();
            if (layout == null)
                layout = instance.gameObject.AddComponent<CompactPlayerListLayout>();
            layout.Bind(slots);
        }

        //private void OnGUI()
        //{
        //    if (GUILayout.Button("开关"))
        //    {
        //        showshubiao = !showshubiao;
        //        Debug.Log(showshubiao);
        //    }
        //}


        public static void BindCursor(MenuSystem instance, bool force = true)
        {

            var mouseMode = (bool)_mouseMode.GetValue(instance);
            var controllerLastInput = (bool)_controllerLastInput.GetValue(instance);
            var gameMainObject = (Game)_gameMainObject.GetValue(instance);
            var useMenuInput = (bool)_useMenuInput.GetValue(instance);
            var focusOnMouseOver = (bool)_focusOnMouseOver.GetValue(instance);
            var inputModule = (InControlInputModule)_inputModule.GetValue(instance);


            bool flag = Options.controllerBindings.HasInput();
            if (flag)
            {
                mouseMode = false;
            }
            if (InputModuleActionAdapter.actions != null && InputModuleActionAdapter.actions.Move.Value != Vector2.zero)
            {
                mouseMode = false;
            }
            if (Options.keyboardBindings != null)
            {
                if (Options.keyboardBindings.Move.Value != Vector2.zero)
                {
                    mouseMode = false;
                }
                if (Options.keyboardBindings.Look.Value != Vector2.zero)
                {
                    mouseMode = true;
                }
            }
            if (Input.GetAxisRaw("mouse x") != 0f || Input.GetAxisRaw("mouse y") != 0f)
            {
                controllerLastInput = false;
            }
            if (flag)
            {
                controllerLastInput = true;
            }
            if ((gameMainObject.state == GameState.PlayingLevel || gameMainObject.state == GameState.LoadingLevel) && instance.state == MenuSystemState.Inactive)
            {
                mouseMode = useMenuInput && !controllerLastInput;
                //if (useMenuInput && mouseMode)
                if ((useMenuInput && mouseMode) || UI_Main.ShowShuBiao || NetChat.typing)
                {
                    if (force || instance.mouseBlocker.activeSelf)
                    {
                        Cursor.visible = true;
                        Cursor.lockState = CursorLockMode.None;
                        Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
                        instance.mouseBlocker.SetActive(value: false);
                    }
                    if (focusOnMouseOver != inputModule.focusOnMouseHover)
                    {
                        inputModule.focusOnMouseHover = focusOnMouseOver;
                    }
                }
                else
                {
                    if (force || !instance.mouseBlocker.activeSelf)
                    {
                        Cursor.lockState = CursorLockMode.Locked;
                        Cursor.visible = false;
                        Cursor.SetCursor(Texture2D.blackTexture, Vector2.zero, CursorMode.ForceSoftware);
                        instance.mouseBlocker.SetActive(value: true);
                    }
                    inputModule.focusOnMouseHover = false;
                }
            }
            else
            {
                if (force || instance.mouseBlocker.activeSelf)
                {
                    Cursor.visible = true;
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
                    instance.mouseBlocker.SetActive(value: false);
                }
                if (focusOnMouseOver != inputModule.focusOnMouseHover)
                {
                    inputModule.focusOnMouseHover = focusOnMouseOver;
                }
            }
        }
    }

    /// <summary>
    /// 用一个完整 Text 显示玩家名单，绕开原玩家按钮内部各自的偏移、缩放和布局规则。
    /// </summary>
    internal sealed class CompactPlayerListLayout : MonoBehaviour
    {
        private const string NonBreakingSeparator = "\u2060、\u2060";
        private const char SoftBreak = '\u200B';
        private const float HorizontalPadding = 8f;
        private const float VerticalPadding = 4f;

        private UpdatePlayerStatus[] slots = Array.Empty<UpdatePlayerStatus>();
        private Text playerListText;
        private RectTransform container;
        private string lastPlayerList = string.Empty;

        private void Awake()
        {
            container = transform as RectTransform;
            DisableOriginalLayout();
            EnsurePlayerListText();
        }

        public void Bind(UpdatePlayerStatus[] playerSlots)
        {
            slots = playerSlots ?? Array.Empty<UpdatePlayerStatus>();
            HideOriginalSlots();
            EnsurePlayerListText();
            RefreshPlayerList();
        }

        private void LateUpdate()
        {
            HideOriginalSlots();
            RefreshPlayerList();
        }

        private void DisableOriginalLayout()
        {
            LayoutGroup[] layoutGroups = GetComponents<LayoutGroup>();
            for (int i = 0; i < layoutGroups.Length; i++)
            {
                layoutGroups[i].enabled = false;
            }
        }

        private void HideOriginalSlots()
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null && slots[i].gameObject.activeSelf)
                    slots[i].gameObject.SetActive(false);
            }
        }

        private void EnsurePlayerListText()
        {
            if (playerListText != null || container == null)
                return;

            Text template = null;
            UpdatePlayerStatus[] existingSlots = GetComponentsInChildren<UpdatePlayerStatus>(true);
            for (int i = 0; i < existingSlots.Length; i++)
            {
                if (existingSlots[i] != null && existingSlots[i].PlayerSlotText != null)
                {
                    template = existingSlots[i].PlayerSlotText;
                    break;
                }
            }

            // 只使用原版玩家槽位字体，不创建额外字体或备用字体。
            if (template == null)
            {
                Debug.LogWarning("[YxMod] 未找到原版 ESC 玩家列表字体，取消创建紧凑名单");
                return;
            }

            playerListText = UnityEngine.Object.Instantiate(template, transform, false);
            playerListText.name = "YxModCompactPlayerListText";

            RectTransform textRect = playerListText.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.pivot = new Vector2(0f, 1f);
            textRect.offsetMin = new Vector2(HorizontalPadding, VerticalPadding);
            textRect.offsetMax = new Vector2(-HorizontalPadding, -VerticalPadding);
            textRect.localScale = Vector3.one;

            playerListText.horizontalOverflow = HorizontalWrapMode.Wrap;
            playerListText.verticalOverflow = VerticalWrapMode.Overflow;
            playerListText.alignment = TextAnchor.UpperLeft;
            playerListText.resizeTextForBestFit = false;
            playerListText.supportRichText = false;
            playerListText.raycastTarget = false;
            playerListText.gameObject.SetActive(true);
        }

        private void RefreshPlayerList()
        {
            if (playerListText == null || ChatManager.Instance == null)
                return;

            int count = ChatManager.Instance.GetChatUserCount();
            string[] names = new string[count];
            var users = ChatManager.Instance.GetChatUserList();
            for (int i = 0; i < count; i++)
            {
                string name = users[i].GamerTag;
                string numberedName = (i + 1) + "." + (string.IsNullOrEmpty(name) ? "加入中" : name);
                names[i] = AddCharacterBreakOpportunities(numberedName);
            }

            string text = string.Join(NonBreakingSeparator, names);
            if (text == lastPlayerList)
                return;

            lastPlayerList = text;
            playerListText.text = text;
        }

        private static string AddCharacterBreakOpportunities(string text)
        {
            if (string.IsNullOrEmpty(text))
                return string.Empty;

            StringBuilder result = new StringBuilder(text.Length * 2);
            TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(text);
            bool first = true;
            bool previousWasSpace = false;
            while (elements.MoveNext())
            {
                string element = elements.GetTextElement();
                bool isSpace = element == " ";
                if (!first && !isSpace && !previousWasSpace)
                    result.Append(SoftBreak);

                result.Append(isSpace ? '\u00A0' : element);
                first = false;
                previousWasSpace = isSpace;
            }

            return result.ToString();
        }
    }
}

