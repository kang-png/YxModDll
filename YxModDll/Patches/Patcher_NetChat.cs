using Multiplayer;
using System.Collections;
using System.Reflection;
using UnityEngine;
using YxModDll.Mod;

namespace YxModDll.Patches
{
    public class Patcher_NetChat : MonoBehaviour
    {
        private static FieldInfo _phase;
        private static FieldInfo _speed;
        private static FieldInfo _contents;
        private static FieldInfo _dismissIn;
        private static FieldInfo _serverCommands;
        private static FieldInfo _clientCommands;
        private static MethodInfo _executeCommand;

        public static bool huicheliaotian = true;

        private void Awake()
        {
            EnsureReflection();
            Patcher2.MethodPatch(typeof(NetChat), "Update", null, typeof(Patcher_NetChat), "NetChat_Update", null);
        }

        public void NetChat_Update()
        {
            EnsureReflection();
            NetChat chat = ResolveChatInstance();
            if (chat == null || !HasRequiredReflection())
            {
                return;
            }

            float phase = (float)_phase.GetValue(chat);
            float speed = (float)_speed.GetValue(chat);
            string contents = (string)_contents.GetValue(null);
            float dismissIn = (float)_dismissIn.GetValue(chat);

            phase = Mathf.Clamp01(phase + speed * Time.deltaTime);
            _phase.SetValue(chat, phase);

            CanvasGroup canvasGroup = chat.GetComponent<CanvasGroup>();
            if (canvasGroup != null && canvasGroup.alpha != phase)
            {
                canvasGroup.alpha = phase;
                if (chat.receivedUI != null && phase > 0f != chat.receivedUI.activeSelf)
                {
                    chat.receivedUI.SetActive(phase > 0f);
                }
            }

            NetChat.allowChat = MenuSystem.instance == null || MenuSystem.instance.activeMenu == null || MenuSystem.instance.activeMenu is MultiplayerLobbyMenu;
            if (!NetGame.isNetStarted && !string.IsNullOrEmpty(contents))
            {
                _contents.SetValue(null, string.Empty);
                SafeCropContents();
            }

            if (!NetGame.isNetStarted || !NetChat.allowChat)
            {
                if (NetChat.visible)
                {
                    Show(chat, showMessages: false, showType: false);
                }
                return;
            }

            if (!NetChat.typing && NetChat.visible && dismissIn > 0f)
            {
                dismissIn -= Time.deltaTime;
                _dismissIn.SetValue(chat, dismissIn);
                if (dismissIn <= 0f)
                {
                    Show(chat, showMessages: false, showType: false);
                }
            }

            if (MenuSystem.keyboardState != 0 && MenuSystem.keyboardState != KeyboardState.NetChat)
            {
                return;
            }

            if ((Input.GetKeyDown(KeyCode.T) || (Input.GetKeyDown(KeyCode.Return) && UI_SheZhi.huicheliaotian)) && !NetChat.typing)
            {
                if (Options.parental == 0 && chat.input != null && chat.typeUI != null)
                {
                    Show(chat, showMessages: true, showType: true);
                }
            }
            else if (Input.GetKeyDown(KeyCode.Return) && NetChat.typing && chat.input != null)
            {
                string text = chat.input.text.Trim();
                if (string.IsNullOrEmpty(text))
                {
                    chat.input.text = string.Empty;
                    chat.input.DeactivateInputField();
                    Show(chat, showMessages: false, showType: false);
                    return;
                }

                if (text.StartsWith("/"))
                {
                    object commands = (NetGame.isServer || NetGame.isLocal) ? _serverCommands.GetValue(null) : _clientCommands.GetValue(null);
                    if (_executeCommand != null && commands != null)
                    {
                        _executeCommand.Invoke(commands, new object[] { text.Substring(1) });
                    }
                }
                else
                {
                    Chat.Send(text);
                }

                chat.input.text = string.Empty;
                Show(chat, showMessages: true, showType: false);
            }
            else if (Input.GetKeyDown(KeyCode.Escape) && NetChat.typing && chat.input != null)
            {
                chat.input.text = string.Empty;
                chat.input.DeactivateInputField();
                Show(chat, showMessages: false, showType: false);
            }
        }

        public static bool RepairChat()
        {
            EnsureReflection();
            NetChat chat = ResolveChatInstance();
            if (chat == null || !HasRequiredReflection())
            {
                return false;
            }

            if (chat.input != null)
            {
                chat.input.text = string.Empty;
                chat.input.DeactivateInputField();
            }

            if (chat.typeUI != null)
            {
                chat.typeUI.SetActive(false);
            }

            if (chat.receivedUI != null)
            {
                chat.receivedUI.SetActive(true);
            }

            CanvasGroup canvasGroup = chat.GetComponent<CanvasGroup>();
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1f;
            }

            _phase.SetValue(chat, 1f);
            _speed.SetValue(chat, -2f);
            _contents.SetValue(null, string.Empty);
            _dismissIn.SetValue(chat, 3f);
            NetChat.visible = true;
            NetChat.typing = false;
            NetChat.allowChat = true;

            if (MenuSystem.instance != null)
            {
                MenuSystem.instance.FocusOnMouseOver(enable: true);
            }
            MenuSystem.keyboardState = KeyboardState.None;

            SafeCropContents();
            return true;
        }

        private static NetChat ResolveChatInstance()
        {
            if (NetChat.instance != null)
            {
                return NetChat.instance;
            }

            NetChat.instance = Object.FindObjectOfType<NetChat>();
            return NetChat.instance;
        }

        private static void EnsureReflection()
        {
            if (_phase == null)
            {
                _phase = typeof(NetChat).GetField("phase", BindingFlags.NonPublic | BindingFlags.Instance);
            }
            if (_speed == null)
            {
                _speed = typeof(NetChat).GetField("speed", BindingFlags.NonPublic | BindingFlags.Instance);
            }
            if (_contents == null)
            {
                _contents = typeof(NetChat).GetField("contents", BindingFlags.NonPublic | BindingFlags.Static);
            }
            if (_dismissIn == null)
            {
                _dismissIn = typeof(NetChat).GetField("dismissIn", BindingFlags.NonPublic | BindingFlags.Instance);
            }
            if (_serverCommands == null)
            {
                _serverCommands = typeof(NetChat).GetField("serverCommands", BindingFlags.Public | BindingFlags.Static);
            }
            if (_clientCommands == null)
            {
                _clientCommands = typeof(NetChat).GetField("clientCommands", BindingFlags.Public | BindingFlags.Static);
            }
            if (_executeCommand == null)
            {
                _executeCommand = typeof(CommandRegistry).GetMethod("Execute", BindingFlags.NonPublic | BindingFlags.Instance);
            }
        }

        private static bool HasRequiredReflection()
        {
            return _phase != null && _speed != null && _contents != null && _dismissIn != null && _serverCommands != null && _clientCommands != null;
        }

        private static void Show(NetChat chat, bool showMessages, bool showType)
        {
            if (chat == null)
            {
                return;
            }

            _speed.SetValue(chat, (showMessages || showType) ? 10f : -2f);
            if (showType)
            {
                showMessages = true;
            }

            NetChat.visible = showMessages;
            NetChat.typing = showType;
            if (chat.typeUI != null)
            {
                chat.typeUI.SetActive(NetChat.typing);
            }
            if (NetChat.typing && chat.input != null)
            {
                chat.input.ActivateInputField();
            }

            if (NetChat.typing)
            {
                MenuSystem.keyboardState = KeyboardState.NetChat;
                if (MenuSystem.instance != null)
                {
                    MenuSystem.instance.FocusOnMouseOver(enable: false);
                }
            }
            else
            {
                if (MenuSystem.instance != null)
                {
                    MenuSystem.instance.FocusOnMouseOver(enable: true);
                }

                chat.StartCoroutine(UnblockMenu());
            }
        }

        private static IEnumerator UnblockMenu()
        {
            yield return new WaitForSeconds(0.1f);
            MenuSystem.keyboardState = KeyboardState.None;
        }

        private static void SafeCropContents()
        {
            NetChat chat = NetChat.instance;
            if (chat == null || chat.text == null)
            {
                return;
            }

            try
            {
                NetChat.CropContents();
            }
            catch
            {
                chat.text.text = (string)_contents.GetValue(null) ?? string.Empty;
            }
        }
    }
}
