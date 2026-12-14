using HumanAPI;
using InControl;
using Multiplayer;
using System;
using System.Reflection;
using System.Threading;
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
        private static SynchronizationContext unityContext;


        public static bool showshubiao;

        private void Awake()
        {
            unityContext = SynchronizationContext.Current;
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
        /// 改由带头像、滚动条和玩家操作图标的名单显示。
        /// </summary>
        public static void UpdateAllPlayerSlots(PopulatePlayer instance)
        {
            // 玩家离房通知可能来自 Steam 收包线程。组件、UI 和头像纹理都在 Unity 主线程访问。
            if (SynchronizationContext.Current != unityContext)
            {
                unityContext.Post(state => RefreshPlayerSlots((PopulatePlayer)state), instance);
                return;
            }
            RefreshPlayerSlots(instance);
        }

        private static void RefreshPlayerSlots(PopulatePlayer instance)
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

            PausePlayerList layout = instance.GetComponent<PausePlayerList>();
            if (layout == null)
                layout = instance.gameObject.AddComponent<PausePlayerList>();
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

}
