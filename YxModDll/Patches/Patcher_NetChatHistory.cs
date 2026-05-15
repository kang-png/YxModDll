using HarmonyLib;
using Multiplayer;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using YxModDll.Mod;

namespace YxModDll.Patches
{
    [HarmonyPatch(typeof(NetChat), nameof(NetChat.OnReceive), new[] { typeof(uint), typeof(string), typeof(string) })]
    public static class Patcher_NetChatHistory_OnReceive
    {
        [HarmonyPrefix]
        public static bool Prefix(uint clientId, ref string nick, ref string msg, out bool __state)
        {
            nick = NetChatRichTextGuard.Clean(nick);
            msg = NetChatRichTextGuard.Clean(msg);
            if (NetChatMainThreadQueue.TryEnqueueReceive(clientId, nick, msg))
            {
                __state = false;
                return false;
            }

            __state = true;
            return true;
        }

        [HarmonyPostfix]
        public static void Postfix(uint clientId, string nick, string msg, bool __state)
        {
            if (!__state)
            {
                return;
            }

            ChatRecordManager.RecordChatLine(clientId, nick, msg);
        }
    }

    [HarmonyPatch(typeof(NetChat), nameof(NetChat.Print), new[] { typeof(string) })]
    public static class Patcher_NetChatHistory_Print
    {
        [HarmonyPrefix]
        public static bool Prefix(ref string __0, out bool __state)
        {
            __0 = NetChatRichTextGuard.Clean(__0);
            if (NetChatMainThreadQueue.TryEnqueuePrint(__0))
            {
                __state = false;
                return false;
            }

            __state = true;
            return true;
        }

        [HarmonyPostfix]
        public static void Postfix(string __0, bool __state)
        {
            if (!__state)
            {
                return;
            }

            ChatRecordManager.RecordPrintedLine(__0);
        }
    }

    internal static class NetChatMainThreadQueue
    {
        private static readonly object sync = new object();
        private static readonly Queue<Action> pending = new Queue<Action>();
        private static int mainThreadId;
        private static bool isReplaying;

        public static void InitializeMainThread()
        {
            mainThreadId = Thread.CurrentThread.ManagedThreadId;
        }

        public static bool TryEnqueueReceive(uint clientId, string nick, string msg)
        {
            if (!ShouldQueue())
            {
                return false;
            }

            lock (sync)
            {
                pending.Enqueue(delegate
                {
                    NetChat.OnReceive(clientId, nick, msg);
                });
            }

            return true;
        }

        public static bool TryEnqueuePrint(string text)
        {
            if (!ShouldQueue())
            {
                return false;
            }

            lock (sync)
            {
                pending.Enqueue(delegate
                {
                    NetChat.Print(text);
                });
            }

            return true;
        }

        public static void Drain()
        {
            InitializeMainThread();
            while (true)
            {
                Action action;
                lock (sync)
                {
                    if (pending.Count == 0)
                    {
                        return;
                    }

                    action = pending.Dequeue();
                }

                try
                {
                    isReplaying = true;
                    action();
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogWarning("[YxMod][NetChat] 主线程回放聊天失败: " + ex.Message);
                }
                finally
                {
                    isReplaying = false;
                }
            }
        }

        private static bool ShouldQueue()
        {
            return mainThreadId != 0 && !isReplaying && Thread.CurrentThread.ManagedThreadId != mainThreadId;
        }
    }

    internal static class NetChatRichTextGuard
    {
        private const int MaxTagLength = 64;

        public static string Clean(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            bool needsClean = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '<' || c == '>' || IsUnsafeControl(c))
                {
                    needsClean = true;
                    break;
                }
            }

            if (!needsClean)
            {
                return text;
            }

            StringBuilder builder = new StringBuilder(text.Length);
            List<string> tagStack = new List<string>(4);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (IsUnsafeControl(c))
                {
                    builder.Append(' ');
                    continue;
                }

                if (c == '<')
                {
                    int end = FindTagEnd(text, i);
                    if (end < 0)
                    {
                        break;
                    }

                    string tag = text.Substring(i + 1, end - i - 1).Trim();
                    string safeTag;
                    string tagName;
                    bool isClosing;
                    if (TryNormalizeAllowedTag(tag, out safeTag, out tagName, out isClosing))
                    {
                        if (isClosing)
                        {
                            int stackIndex = tagStack.LastIndexOf(tagName);
                            if (stackIndex >= 0)
                            {
                                for (int closeIndex = tagStack.Count - 1; closeIndex >= stackIndex; closeIndex--)
                                {
                                    builder.Append("</");
                                    builder.Append(tagStack[closeIndex]);
                                    builder.Append(">");
                                    tagStack.RemoveAt(closeIndex);
                                }
                            }
                        }
                        else
                        {
                            builder.Append("<");
                            builder.Append(safeTag);
                            builder.Append(">");
                            tagStack.Add(tagName);
                        }
                    }

                    i = end;
                    continue;
                }

                if (c == '>')
                {
                    continue;
                }

                builder.Append(c);
            }

            for (int i = tagStack.Count - 1; i >= 0; i--)
            {
                builder.Append("</");
                builder.Append(tagStack[i]);
                builder.Append(">");
            }

            return builder.ToString();
        }

        private static int FindTagEnd(string text, int start)
        {
            int maxEnd = System.Math.Min(text.Length - 1, start + MaxTagLength);
            for (int i = start + 1; i <= maxEnd; i++)
            {
                if (text[i] == '<')
                {
                    return -1;
                }

                if (text[i] == '>')
                {
                    return i;
                }
            }

            return -1;
        }

        private static bool TryNormalizeAllowedTag(string tag, out string safeTag, out string tagName, out bool isClosing)
        {
            safeTag = null;
            tagName = null;
            isClosing = false;

            if (string.IsNullOrEmpty(tag))
            {
                return false;
            }

            string lower = tag.ToLowerInvariant();
            if (lower == "b" || lower == "i")
            {
                safeTag = lower;
                tagName = lower;
                return true;
            }

            if (lower == "/b" || lower == "/i" || lower == "/color" || lower == "/size")
            {
                safeTag = lower;
                tagName = lower.Substring(1);
                isClosing = true;
                return true;
            }

            if (lower.StartsWith("size="))
            {
                int size;
                if (int.TryParse(lower.Substring(5), out size) && size >= 8 && size <= 32)
                {
                    safeTag = "size=" + size;
                    tagName = "size";
                    return true;
                }

                return false;
            }

            if (lower.StartsWith("color="))
            {
                string value = lower.Substring(6).Trim();
                if (IsSafeColor(value))
                {
                    safeTag = "color=" + value;
                    tagName = "color";
                    return true;
                }

                return false;
            }

            return false;
        }

        private static bool IsSafeColor(string value)
        {
            if (string.IsNullOrEmpty(value) || value[0] != '#')
            {
                return false;
            }

            int digits = value.Length - 1;
            if (digits != 3 && digits != 6 && digits != 8)
            {
                return false;
            }

            for (int i = 1; i < value.Length; i++)
            {
                char c = value[i];
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
                if (!isHex)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsUnsafeControl(char c)
        {
            return char.IsControl(c) && c != '\t';
        }
    }
}
