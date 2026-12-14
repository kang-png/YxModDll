using HumanAPI;
using Multiplayer;
using Steamworks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using YxModDll.Mod.Features;
using YxModDll.Patches;
using Debug = UnityEngine.Debug;



namespace YxModDll.Mod
{
    internal class UI_WanJia
    {
        private static Vector2 wanjia_scrollPosition;
        private static Vector2 thing_scrollPosition;


        private static int wanjialist_kuan = 150;
        internal static float ControlAreaWidth => UI_Main.wanjiaUI_kuan - wanjialist_kuan - UI_Windows.biankuangsize * 3;
        internal static float ControlAreaHeight => UI_Main.wanjiaUI_gao - UI_Windows.biaotiUiheight - UI_Windows.biankuangsize;
        public static int humanID = 99;

        public static bool allkejiquanxian = UI_SheZhi.morenkejiquanxian;
        public static bool allliaotiankuangquanxian = true;
        public static bool alldingdian = true;
        public static bool allZiDingYiY = true;
        public static bool allheizhuan = false;
        public static bool allwujiasi = true;
        public static bool allwupengzhuang;
        public static bool allfeitian;
        public static bool allchaoren;
        public static bool allshanxian;
        public static bool alldongjie;
        public static bool allshiting;
        public static bool allbengdi;
        public static bool allsanjitiao;
        public static bool alldiantun;
        public static bool allqiqiu;

        public static bool allqiqiuxifa;
        public static bool alldaoli;
        public static bool allzhuanquan;
        public static bool alltuoluo;

        public static bool allketouguai;
        public static bool alltouzhuan180;
        public static bool alldiaosigui;
        public static bool allpangxie;
        public static bool allqianshui;

        public static bool alltuique;
        public static bool alltuiguai;
        public static bool allchaichu;
        public static bool allkongqipao;
        public static bool allbanshen;
        public static bool allchaojitiao;
        public static bool allwuxiantiao;
        public static bool allchaojishanxian;
        public static bool allwallrun;
        public static bool allIceSkate;
        public static bool allHeatVision;
        public static bool allzidongshenshou;
        public static bool allWebs;
        public static bool allFlips;
        public static bool allControlSword;

        internal static void ClearEntertainmentSelections()
        {
            allbengdi = allsanjitiao = allqianshui = allpangxie = allzhuanquan = alltuoluo = false;
            allketouguai = alltouzhuan180 = alldiaosigui = alldaoli = allchaichu = allkongqipao = false;
            alltuique = alltuiguai = alldiantun = allqiqiu = allqiqiuxifa = allshouhua = false;
            allchaojitiao = allwuxiantiao = allchaojishanxian = allwallrun = allIceSkate = false;
            allFlips = allControlSword = allWebs = allHeatVision = false;
            YxMod.SuperJumpEnabled = false;
        }

        public static Human human;
        private static bool allshouhua;

        public static float bufasudu = 1.5f;
        private static bool photoSettingsExpanded;
        private static bool photoFormationActive;
        public static int photoLeaderHumanID = PlayerPrefs.GetInt("photoLeaderHumanID", 1);
        public static int photoMode = PlayerPrefs.GetInt("photoMode", 0);
        public static float photoSpacing = PlayerPrefs.GetFloat("photoSpacing", 0.5f);
        public static float photoBaseHeight = PlayerPrefs.GetFloat("photoBaseHeight", -2f);
        public static float photoRowHeightStep = PlayerPrefs.GetFloat("photoRowHeightStep", 0f);
        public static float photoLineSpacing = PlayerPrefs.GetFloat("photoLineSpacing", 1f);
        public static int photoEachLineNum = PlayerPrefs.GetInt("photoEachLineNum", 4);
        public static int photoRingExtraSlots = PlayerPrefs.GetInt("photoRingExtraSlots", 0);
        public static float photoYawOffset = PlayerPrefs.GetFloat("photoYawOffset", 0f);

        private const float NetworkInfoRefreshSeconds = 10f;
        private static string networkInfoSteamId;
        private static string networkInfoType;
        private static string networkInfoIpAddress;
        private static string networkInfoLocation;
        private static bool networkInfoLocationResolved;
        private static bool networkInfoLocationQueryRunning;
        private static float nextNetworkInfoRefreshTime;
        private static string networkInfoDisplayText;
        private static string networkInfoDisplayLanguage;

        private static void ApplyPhotoPreset(int mode, float spacing, float baseHeight, float rowHeightStep, float lineSpacing, int eachLineNum, int ringExtraSlots, float yawOffset)
        {
            photoMode = mode;
            photoSpacing = spacing;
            photoBaseHeight = baseHeight;
            photoRowHeightStep = rowHeightStep;
            photoLineSpacing = lineSpacing;
            photoEachLineNum = eachLineNum;
            photoRingExtraSlots = ringExtraSlots;
            photoYawOffset = yawOffset;
            SavePhotoSettings();
        }

        private static void NormalizePhotoSettings()
        {
            photoLeaderHumanID = Mathf.Max(1, photoLeaderHumanID);
            photoMode = Mathf.Clamp(photoMode, 0, 2);
            photoSpacing = Mathf.Clamp(photoSpacing, 0.1f, 3f);
            photoBaseHeight = Mathf.Clamp(photoBaseHeight, -5f, 5f);
            photoRowHeightStep = Mathf.Clamp(photoRowHeightStep, -3f, 3f);
            photoLineSpacing = Mathf.Clamp(photoLineSpacing, 0.1f, 5f);
            photoEachLineNum = Mathf.Clamp(photoEachLineNum, 1, 20);
            photoRingExtraSlots = Mathf.Clamp(photoRingExtraSlots, 0, 20);
            photoYawOffset = Mathf.Clamp(photoYawOffset, -180f, 180f);
        }

        private static void PersistPhotoSettings()
        {
            PlayerPrefs.SetInt("photoLeaderHumanID", photoLeaderHumanID);
            PlayerPrefs.SetInt("photoMode", photoMode);
            PlayerPrefs.SetFloat("photoSpacing", photoSpacing);
            PlayerPrefs.SetFloat("photoBaseHeight", photoBaseHeight);
            PlayerPrefs.SetFloat("photoRowHeightStep", photoRowHeightStep);
            PlayerPrefs.SetFloat("photoLineSpacing", photoLineSpacing);
            PlayerPrefs.SetInt("photoEachLineNum", photoEachLineNum);
            PlayerPrefs.SetInt("photoRingExtraSlots", photoRingExtraSlots);
            PlayerPrefs.SetFloat("photoYawOffset", photoYawOffset);
            PlayerPrefs.Save();
        }

        private static void SavePhotoSettings()
        {
            NormalizePhotoSettings();
            PersistPhotoSettings();
            if (photoFormationActive)
            {
                ArrangeAllHumansFacing(ResolvePhotoLeader(), false);
            }
        }

        private static Human ResolvePhotoLeader()
        {
            NormalizePhotoSettings();
            Human leader = UI.GetHumanByListIndex(photoLeaderHumanID, true);
            if (leader != null)
            {
                return leader;
            }

            photoLeaderHumanID = UI.GetLocalHumanListIndex(true);
            PersistPhotoSettings();
            return UI.GetHumanByListIndex(photoLeaderHumanID, true) ?? Human.Localplayer;
        }

        private static Vector3 LocalPhotoOffsetToWorld(Human leader, Vector3 localOffset)
        {
            float formationYaw = leader.controls.cameraYawAngle + photoYawOffset;
            Quaternion rotation = Quaternion.Euler(0f, formationYaw, 0f);
            return rotation * localOffset;
        }

        private static List<float> BuildCenteredRowSlots(int totalSlots)
        {
            List<float> slots = new List<float>(Mathf.Max(totalSlots, 0));
            if (totalSlots <= 0)
            {
                return slots;
            }

            slots.Add(0f);
            for (int step = 1; slots.Count < totalSlots; step++)
            {
                slots.Add(step * photoSpacing);
                if (slots.Count < totalSlots)
                {
                    slots.Add(-step * photoSpacing);
                }
            }

            return slots;
        }

        private static List<float> BuildGapCenterRowSlots(int totalSlots)
        {
            List<float> slots = new List<float>(Mathf.Max(totalSlots, 0));
            if (totalSlots <= 0)
            {
                return slots;
            }

            for (int step = 0; slots.Count < totalSlots; step++)
            {
                float offset = (step + 0.5f) * photoSpacing;
                slots.Add(offset);
                if (slots.Count < totalSlots)
                {
                    slots.Add(-offset);
                }
            }

            return slots;
        }

        private static List<Vector3> BuildPhotoFormationOffsets(Human leader, int followerCount)
        {
            List<Vector3> offsets = new List<Vector3>(followerCount);
            if (leader == null || followerCount <= 0)
            {
                return offsets;
            }

            NormalizePhotoSettings();
            if (photoMode == 2)
            {
                for (int l = 0; l < followerCount; l++)
                {
                    Vector3 localOffset = Quaternion.Euler(0f, 360f * l / Mathf.Max(1, followerCount + photoRingExtraSlots), 0f) * (Vector3.forward * (photoSpacing * 10f));
                    localOffset.y = photoBaseHeight;
                    offsets.Add(LocalPhotoOffsetToWorld(leader, localOffset));
                }
                return offsets;
            }

            int firstRowFollowerCount = Mathf.Max(photoEachLineNum - 1, 0);
            if (firstRowFollowerCount > 0)
            {
                List<float> firstRowSlots = BuildCenteredRowSlots(photoEachLineNum);
                firstRowSlots.RemoveAll(x => Mathf.Abs(x) < 0.001f);
                int takeCount = Mathf.Min(firstRowFollowerCount, followerCount);
                for (int i = 0; i < takeCount; i++)
                {
                    Vector3 localOffset = new Vector3(
                        firstRowSlots[i],
                        photoBaseHeight,
                        0f);
                    offsets.Add(LocalPhotoOffsetToWorld(leader, localOffset));
                }
            }

            int assignedCount = offsets.Count;
            int rowIndex = 1;
            while (assignedCount < followerCount)
            {
                List<float> rowSlots = (photoMode == 0 && rowIndex % 2 == 1)
                    ? BuildGapCenterRowSlots(photoEachLineNum)
                    : BuildCenteredRowSlots(photoEachLineNum);

                int rowCount = Mathf.Min(photoEachLineNum, followerCount - assignedCount);
                for (int slotIndex = 0; slotIndex < rowCount; slotIndex++)
                {
                    Vector3 localOffset = new Vector3(
                        rowSlots[slotIndex],
                        photoBaseHeight + rowIndex * photoRowHeightStep,
                        -rowIndex * photoLineSpacing);
                    offsets.Add(LocalPhotoOffsetToWorld(leader, localOffset));
                    assignedCount++;
                }

                rowIndex++;
            }

            return offsets;
        }

        private static void DisablePhotoFormation()
        {
            photoFormationActive = false;
            if (Human.all == null)
            {
                return;
            }

            foreach (Human currentHuman in Human.all)
            {
                if (currentHuman == null)
                {
                    continue;
                }

                currentHuman.GetExt().ntp_FormationOffset = Vector3.zero;
                currentHuman.GetExt().ntp_UseFormationOffset = false;
            }
        }

        private static bool IsDeveloperClient()
        {
            return NetGame.isClient && YxMod.YxModServer && UI_SheZhi.HasDeveloperUiPrivileges();
        }

        private static void DrawSelectedPlayerNetworkInfo(Human targetHuman)
        {
            if ((!NetGame.isServer && !NetGame.isClient) || NetGame.isLocal ||
                targetHuman == null || targetHuman.player == null || targetHuman.player.host == null ||
                targetHuman.player.host.isLocal || targetHuman.player.isLocalPlayer)
            {
                return;
            }

            string steamId = targetHuman.player.skinUserId;
            if (string.IsNullOrEmpty(steamId))
            {
                return;
            }

            if (!string.Equals(networkInfoSteamId, steamId, StringComparison.Ordinal))
            {
                networkInfoSteamId = steamId;
                networkInfoType = null;
                networkInfoIpAddress = null;
                networkInfoLocation = null;
                networkInfoLocationResolved = false;
                networkInfoLocationQueryRunning = false;
                nextNetworkInfoRefreshTime = 0f;
                InvalidateNetworkInfoDisplay();
            }

            if (Time.unscaledTime >= nextNetworkInfoRefreshTime)
            {
                RefreshSelectedPlayerNetworkInfo(steamId, targetHuman.player.host);
            }

            string displayText = GetNetworkInfoDisplayText();
            if (!string.IsNullOrEmpty(displayText))
            {
                UI.Label(displayText, UI.styleLabel(), GUILayout.ExpandWidth(true));
                GUILayout.Space(4f);
            }
        }

        private static void RefreshSelectedPlayerNetworkInfo(string steamId, NetHost targetHost)
        {
            nextNetworkInfoRefreshTime = Time.unscaledTime + NetworkInfoRefreshSeconds;

            P2PSessionState_t sessionState;
            string ipAddress;
            bool hasSession = IPUtils.TryGetPlayerP2PSessionState(targetHost, out sessionState, out ipAddress);
            string newType;
            if (!hasSession)
            {
                newType = "未知";
            }
            else if (sessionState.m_bConnectionActive != 0)
            {
                newType = sessionState.m_bUsingRelay != 0 ? "中转" : "直连";
            }
            else if (sessionState.m_bConnecting != 0)
            {
                newType = "连接中";
            }
            else
            {
                newType = "未连接";
            }

            bool canUseRemoteIp = hasSession && sessionState.m_bConnectionActive != 0 && sessionState.m_bUsingRelay == 0 && !string.IsNullOrEmpty(ipAddress);
            string newIpAddress = canUseRemoteIp ? ipAddress : null;
            bool ipChanged = !string.Equals(networkInfoIpAddress, newIpAddress, StringComparison.Ordinal);
            if (!string.Equals(networkInfoType, newType, StringComparison.Ordinal) || ipChanged)
            {
                networkInfoType = newType;
                networkInfoIpAddress = newIpAddress;
                InvalidateNetworkInfoDisplay();
            }

            if (ipChanged)
            {
                networkInfoLocation = null;
                networkInfoLocationResolved = false;
                networkInfoLocationQueryRunning = false;
            }

            if (!string.IsNullOrEmpty(networkInfoIpAddress) && !networkInfoLocationResolved && !networkInfoLocationQueryRunning && NetGame.instance != null)
            {
                networkInfoLocationQueryRunning = true;
                NetGame.instance.StartCoroutine(QuerySelectedPlayerLocation(steamId, networkInfoIpAddress));
            }
        }

        private static IEnumerator QuerySelectedPlayerLocation(string steamId, string ipAddress)
        {
            string location = null;
            yield return IPUtils.GetRemoteLocationAsync(ipAddress, result => location = result);

            if (!string.Equals(networkInfoSteamId, steamId, StringComparison.Ordinal) ||
                !string.Equals(networkInfoIpAddress, ipAddress, StringComparison.Ordinal))
            {
                yield break;
            }

            networkInfoLocation = location;
            networkInfoLocationResolved = true;
            networkInfoLocationQueryRunning = false;
            InvalidateNetworkInfoDisplay();
        }

        private static string GetNetworkInfoDisplayText()
        {
            if (string.IsNullOrEmpty(networkInfoType))
            {
                return null;
            }

            string language = UI.GetCurrentLanguageCode();
            if (!string.IsNullOrEmpty(networkInfoDisplayText) && string.Equals(networkInfoDisplayLanguage, language, StringComparison.Ordinal))
            {
                return networkInfoDisplayText;
            }

            StringBuilder builder = new StringBuilder(80);
            builder.Append("P2P: ");
            builder.Append(UI.TranslateButtonText(networkInfoType));
            if (!string.IsNullOrEmpty(networkInfoLocation))
            {
                builder.Append('\n');
                builder.Append(UI.TranslateButtonText("归属地"));
                builder.Append(": ");
                builder.Append(networkInfoLocation);
            }
            if (Chat.IsLocalDeveloper() && !string.IsNullOrEmpty(networkInfoIpAddress))
            {
                builder.Append("\nIP: ");
                builder.Append(networkInfoIpAddress);
            }

            networkInfoDisplayLanguage = language;
            networkInfoDisplayText = builder.ToString();
            return networkInfoDisplayText;
        }

        private static void InvalidateNetworkInfoDisplay()
        {
            networkInfoDisplayText = null;
            networkInfoDisplayLanguage = null;
        }

        private static bool SendDeveloperPlayerControl(string action, string targetToken, bool enabled)
        {
            if (!IsDeveloperClient())
            {
                return false;
            }

            Chat.SendYxModMsgClient(Chat.YxModMsgStr("devwanjia"), $"{action}|{targetToken}|{(enabled ? "1" : "0")}");
            return true;
        }

        private static bool SendDeveloperPlayerValue(string action, string targetToken, float value)
        {
            if (!IsDeveloperClient())
            {
                return false;
            }

            Chat.SendYxModMsgClient(Chat.YxModMsgStr("devwanjia"), $"{action}|{targetToken}|{value.ToString(CultureInfo.InvariantCulture)}");
            return true;
        }

        private static void SendDeveloperPhotoFormation()
        {
            if (!IsDeveloperClient())
            {
                return;
            }

            NormalizePhotoSettings();
            Human leader = ResolvePhotoLeader();
            string leaderToken = GetTargetToken(leader);
            string payload = string.Join("|", new[]
            {
                "photo",
                leaderToken,
                photoMode.ToString(CultureInfo.InvariantCulture),
                photoSpacing.ToString(CultureInfo.InvariantCulture),
                photoBaseHeight.ToString(CultureInfo.InvariantCulture),
                photoRowHeightStep.ToString(CultureInfo.InvariantCulture),
                photoLineSpacing.ToString(CultureInfo.InvariantCulture),
                photoEachLineNum.ToString(CultureInfo.InvariantCulture),
                photoRingExtraSlots.ToString(CultureInfo.InvariantCulture),
                photoYawOffset.ToString(CultureInfo.InvariantCulture)
            });
            Chat.SendYxModMsgClient(Chat.YxModMsgStr("devwanjia"), payload);
        }

        internal static bool TryApplyDeveloperPlayerControl(string action, List<Human> targets, bool enabled)
        {
            if (targets == null)
            {
                return false;
            }

            switch (action)
            {
                case "permission":
                    HashSet<uint> notifiedHosts = new HashSet<uint>();
                    foreach (Human target in targets)
                    {
                        if (target == null || target.player == null || !target.GetExt().isClient)
                        {
                            continue;
                        }

                        target.GetExt().kejiquanxian = enabled;
                        KeJiQuanXianJiYi.SetPlayerEnabled(target.player.skinUserId, enabled);
                        if (target.player.host != null)
                        {
                            SendKeJiQuanXianToClient(target, enabled, notifiedHosts.Add(target.player.host.hostId));
                        }
                    }
                    UI_SheZhi.RefreshKeJiQuanXianJiYiList();
                    return true;
                case "chatpermission":
                    foreach (Human target in targets)
                    {
                        if (target != null)
                        {
                            target.GetExt().liaotiankuangquanxian = enabled;
                        }
                    }
                    return true;
                case "customy":
                    foreach (Human target in targets)
                    {
                        if (target != null)
                        {
                            target.GetExt().ZiDingYiY = enabled;
                        }
                    }
                    return true;
                case "modifyspeed":
                    FeatureManager.modifySpeed = enabled;
                    return true;
                default:
                    return false;
            }
        }

        internal static bool TryApplyDeveloperPlayerValue(string action, List<Human> targets, string valueText)
        {
            if (targets == null || !float.TryParse(valueText, NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
            {
                return false;
            }

            switch (action)
            {
                case "bufasudu":
                    value = Mathf.Clamp(value, 1f, 3f);
                    foreach (Human target in targets)
                    {
                        if (target == null)
                        {
                            continue;
                        }
                        target.GetExt().bufasudu = value;
                        if (target.GetExt().isClient && target.player != null && target.player.host != null)
                        {
                            Chat.SendYxModMsgServer(target.player.host, Chat.YxModMsgStr("bufasudu"), value.ToString(CultureInfo.InvariantCulture));
                        }
                    }
                    return true;
                case "gravity":
                    Physics.gravity = new Vector3(0f, Mathf.Clamp(value, -50f, 0f), 0f);
                    return true;
                case "speed":
                    FeatureManager.curSpeed = Mathf.Clamp(value, 0f, 5f).ToString("0.00", CultureInfo.InvariantCulture);
                    return true;
                default:
                    return false;
            }
        }

        internal static bool TryApplyDeveloperPhotoMessage(string[] parts, Human leader)
        {
            if (parts == null || parts.Length != 10 || leader == null ||
                !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int mode) ||
                !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float spacing) ||
                !float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float baseHeight) ||
                !float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float rowHeightStep) ||
                !float.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float lineSpacing) ||
                !int.TryParse(parts[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out int eachLineNum) ||
                !int.TryParse(parts[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out int ringExtraSlots) ||
                !float.TryParse(parts[9], NumberStyles.Float, CultureInfo.InvariantCulture, out float yawOffset))
            {
                return false;
            }

            photoMode = mode;
            photoSpacing = spacing;
            photoBaseHeight = baseHeight;
            photoRowHeightStep = rowHeightStep;
            photoLineSpacing = lineSpacing;
            photoEachLineNum = eachLineNum;
            photoRingExtraSlots = ringExtraSlots;
            photoYawOffset = yawOffset;
            photoLeaderHumanID = UI.GetHumanListIndex(leader, true);
            NormalizePhotoSettings();
            ArrangeAllHumansFacing(leader, true);
            return true;
        }

        internal static void CancelDeveloperPhotoFormation()
        {
            DisablePhotoFormation();
            if (Human.all == null)
            {
                return;
            }

            foreach (Human target in Human.all)
            {
                if (target != null)
                {
                    YxMod.QuXiaoGuaJian(target);
                }
            }
        }

        private static string GetSelectedTargetToken()
        {
            if (humanID == 0)
            {
                return Chat.AllTargetsToken;
            }
            return Chat.GetHumanTargetToken(human);
        }

        private static string GetTargetToken(Human targetHuman)
        {
            return Chat.GetHumanTargetToken(targetHuman);
        }

        private static string FormatServerAttributeValue(float value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static bool TryParseServerAttributeFloat(string input, out float value)
        {
            input = (input ?? string.Empty).Trim();
            return float.TryParse(input, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || float.TryParse(input, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
        }

        private static bool IsHostOrLocalServerAttributeEditing()
        {
            return NetGame.isServer || NetGame.isLocal;
        }

        private static bool CanEditServerAttributes()
        {
            return IsHostOrLocalServerAttributeEditing()
                || (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()));
        }

        internal static string GetServerAttributeLabel(string key)
        {
            switch (key)
            {
                case "handforce":
                    return "手部力量";
                case "movespeed":
                    return "移速";
                case "jump":
                    return "跳跃";
                case "weight":
                    return "重力";
                case "drag":
                    return "阻力";
                case "mass":
                    return "跳跃间距";
                default:
                    return key;
            }
        }

        private static bool TryNormalizeServerAttributeValue(string key, string rawValue, out string normalizedValue, out string error)
        {
            normalizedValue = null;
            error = null;

            if (!TryParseServerAttributeFloat(rawValue, out float value))
            {
                error = $"{GetServerAttributeLabel(key)} 输入无效";
                return false;
            }

            switch (key)
            {
                case "handforce":
                case "movespeed":
                case "jump":
                case "weight":
                case "drag":
                    if (value < 0f)
                    {
                        error = $"{GetServerAttributeLabel(key)} 输入无效";
                        return false;
                    }
                    break;
                case "mass":
                    if (value <= 0f)
                    {
                        error = $"{GetServerAttributeLabel(key)} 输入无效";
                        return false;
                    }
                    break;
                default:
                    error = "未知服务端属性";
                    return false;
            }

            normalizedValue = FormatServerAttributeValue(value);
            return true;
        }

        private static void EnsureServerAttributeInputs(Human targetHuman)
        {
            HumanStateExt ext = targetHuman.GetExt();

            if (string.IsNullOrEmpty(ext.serverHandForceInput))
            {
                ext.serverHandForceInput = FormatServerAttributeValue(ext.serverHandForceEnabled ? ext.serverHandForceValue : ext.defaultHandLiftForce);
            }
            if (string.IsNullOrEmpty(ext.serverSpeedInput))
            {
                ext.serverSpeedInput = FormatServerAttributeValue(ext.serverSpeedEnabled ? ext.serverSpeedValue : 0f);
            }
            if (string.IsNullOrEmpty(ext.serverJumpInput))
            {
                ext.serverJumpInput = FormatServerAttributeValue(ext.serverJumpEnabled ? ext.serverJumpValue : 0f);
            }
            if (string.IsNullOrEmpty(ext.serverWeightInput))
            {
                ext.serverWeightInput = FormatServerAttributeValue(ext.serverWeightEnabled ? ext.serverWeightValue : ext.defaultWeight);
            }
            bool hasCurrentDrag = targetHuman.rigidbodies != null && targetHuman.rigidbodies.Length > 0 && targetHuman.rigidbodies[0] != null;
            float currentDrag = hasCurrentDrag ? targetHuman.rigidbodies[0].drag : ext.defaultDrag;
            if (!ext.serverDragEnabled && (string.IsNullOrEmpty(ext.serverDragInput) || ext.serverDragInput == FormatServerAttributeValue(ext.defaultDrag)))
            {
                ext.defaultDrag = HumanStateExt.GameplayDefaultDrag;
                ext.serverDragValue = ext.defaultDrag;
                ext.serverDragInput = FormatServerAttributeValue(ext.defaultDrag);
            }
            else if (string.IsNullOrEmpty(ext.serverDragInput))
            {
                ext.serverDragInput = FormatServerAttributeValue(ext.serverDragEnabled ? ext.serverDragValue : currentDrag);
            }
            if (string.IsNullOrEmpty(ext.serverMassInput))
            {
                ext.serverMassInput = FormatServerAttributeValue(ext.serverMassEnabled ? ext.serverMassValue : ext.defaultMass);
            }
        }

        private static string GetServerAttributeResetInput(Human targetHuman, string key)
        {
            HumanStateExt ext = targetHuman.GetExt();
            EnsureServerAttributeInputs(targetHuman);

            switch (key)
            {
                case "handforce":
                    return FormatServerAttributeValue(ext.defaultHandLiftForce);
                case "movespeed":
                case "jump":
                    return "0";
                case "weight":
                    return FormatServerAttributeValue(ext.defaultWeight);
                case "drag":
                    return FormatServerAttributeValue(ext.defaultDrag);
                case "mass":
                    return FormatServerAttributeValue(ext.defaultMass);
                default:
                    return "0";
            }
        }

        internal static bool TryApplyServerAttributeValue(Human targetHuman, string key, string normalizedValue, out string displayValue, out string error)
        {
            displayValue = null;
            error = null;

            HumanStateExt ext = targetHuman.GetExt();
            EnsureServerAttributeInputs(targetHuman);

            if (!TryParseServerAttributeFloat(normalizedValue, out float value))
            {
                error = $"{GetServerAttributeLabel(key)} 输入无效";
                return false;
            }

            switch (key)
            {
                case "handforce":
                    ext.serverHandForceEnabled = true;
                    ext.serverHandForceValue = value;
                    if (targetHuman.motionControl2?.hands != null)
                    {
                        targetHuman.motionControl2.hands.maxLiftForce = value;
                    }
                    ext.serverHandForceInput = FormatServerAttributeValue(value);
                    displayValue = ext.serverHandForceInput;
                    return true;
                case "movespeed":
                    ext.serverSpeedEnabled = value > 0f;
                    ext.serverSpeedValue = ext.serverSpeedEnabled ? value : 0f;
                    ext.serverSpeedInput = FormatServerAttributeValue(ext.serverSpeedValue);
                    displayValue = ext.serverSpeedInput;
                    return true;
                case "jump":
                    ext.serverJumpEnabled = value > 0f;
                    ext.serverJumpValue = ext.serverJumpEnabled ? value : 0f;
                    ext.serverJumpUsed = false;
                    ext.serverJumpInput = FormatServerAttributeValue(ext.serverJumpValue);
                    displayValue = ext.serverJumpInput;
                    return true;
                case "weight":
                    ext.serverWeightEnabled = value > 0f;
                    ext.serverWeightValue = ext.serverWeightEnabled ? value : ext.defaultWeight;
                    targetHuman.weight = ext.serverWeightValue;
                    ext.serverWeightInput = FormatServerAttributeValue(ext.serverWeightValue);
                    displayValue = ext.serverWeightInput;
                    return true;
                case "drag":
                    if (value <= 0f)
                    {
                        ext.serverDragEnabled = false;
                        ext.defaultDrag = HumanStateExt.GameplayDefaultDrag;
                        ext.serverDragValue = ext.defaultDrag;
                        HumanStateExt.RestoreGameplayDrag(targetHuman);
                        ext.serverDragInput = FormatServerAttributeValue(ext.defaultDrag);
                    }
                    else
                    {
                        ext.serverDragEnabled = true;
                        ext.serverDragValue = value;
                        targetHuman.SetDrag(value, true);
                        ext.accessor.overridenDrag = true;
                        ext.serverDragInput = FormatServerAttributeValue(value);
                    }
                    displayValue = ext.serverDragInput;
                    return true;
                case "mass":
                    ext.serverMassEnabled = true;
                    ext.serverMassValue = value;
                    targetHuman.mass = value;
                    ext.serverMassInput = FormatServerAttributeValue(value);
                    displayValue = ext.serverMassInput;
                    return true;
                default:
                    error = "未知服务端属性";
                    return false;
            }
        }

        internal static string ResetServerAttributeValue(Human targetHuman, string key)
        {
            HumanStateExt ext = targetHuman.GetExt();
            EnsureServerAttributeInputs(targetHuman);

            switch (key)
            {
                case "handforce":
                    ext.serverHandForceEnabled = false;
                    ext.serverHandForceValue = ext.defaultHandLiftForce;
                    if (targetHuman.motionControl2?.hands != null)
                    {
                        targetHuman.motionControl2.hands.maxLiftForce = ext.defaultHandLiftForce;
                    }
                    ext.serverHandForceInput = FormatServerAttributeValue(ext.defaultHandLiftForce);
                    return ext.serverHandForceInput;
                case "movespeed":
                    ext.serverSpeedEnabled = false;
                    ext.serverSpeedValue = 0f;
                    ext.serverSpeedInput = "0";
                    return ext.serverSpeedInput;
                case "jump":
                    ext.serverJumpEnabled = false;
                    ext.serverJumpValue = 0f;
                    ext.serverJumpUsed = false;
                    ext.serverJumpInput = "0";
                    return ext.serverJumpInput;
                case "weight":
                    ext.serverWeightEnabled = false;
                    ext.serverWeightValue = ext.defaultWeight;
                    targetHuman.weight = ext.defaultWeight;
                    ext.serverWeightInput = FormatServerAttributeValue(ext.defaultWeight);
                    return ext.serverWeightInput;
                case "drag":
                    ext.serverDragEnabled = false;
                    ext.defaultDrag = HumanStateExt.GameplayDefaultDrag;
                    ext.serverDragValue = ext.defaultDrag;
                    HumanStateExt.RestoreGameplayDrag(targetHuman);
                    ext.serverDragInput = FormatServerAttributeValue(ext.defaultDrag);
                    return ext.serverDragInput;
                case "mass":
                    ext.serverMassEnabled = false;
                    ext.serverMassValue = ext.defaultMass;
                    targetHuman.mass = ext.defaultMass;
                    ext.serverMassInput = FormatServerAttributeValue(ext.defaultMass);
                    return ext.serverMassInput;
                default:
                    return "0";
            }
        }

        private static void SendServerAttributeClientCommand(string key, string action, string value = null)
        {
            string targetToken = GetSelectedTargetToken();
            if (string.IsNullOrEmpty(targetToken))
            {
                return;
            }

            string payload = value == null
                ? $"{key}|{action}|{targetToken}"
                : $"{key}|{action}|{targetToken}|{value}";
            Chat.SendYxModMsgClient(Chat.YxModMsgStr("serverattr"), payload);
        }

        private static void DrawSingleServerAttributeInput(Human targetHuman, string key, Func<string> getInput, Action<string> setInput)
        {
            string label = GetServerAttributeLabel(key);
            string inputValue = getInput();

            UI.CreatShuRuShuZhi(label, ref inputValue, 16, () =>
            {
                if (!TryNormalizeServerAttributeValue(key, inputValue, out string normalizedValue, out string error))
                {
                    Chat.TiShi(error);
                    return;
                }

                if (IsHostOrLocalServerAttributeEditing())
                {
                    if (!TryApplyServerAttributeValue(targetHuman, key, normalizedValue, out string displayValue, out error))
                    {
                        Chat.TiShi(error);
                        return;
                    }

                    inputValue = displayValue;
                    Chat.TiShi($"{targetHuman.player.host.name} 的{label}变更为 {displayValue}");
                }
                else
                {
                    inputValue = normalizedValue;
                    SendServerAttributeClientCommand(key, "set", normalizedValue);
                }
            }, () =>
            {
                if (IsHostOrLocalServerAttributeEditing())
                {
                    string displayValue = ResetServerAttributeValue(targetHuman, key);
                    inputValue = displayValue;
                    Chat.TiShi($"{targetHuman.player.host.name} 的{label}重置为 {displayValue}");
                }
                else
                {
                    inputValue = GetServerAttributeResetInput(targetHuman, key);
                    SendServerAttributeClientCommand(key, "reset");
                }
            });

            setInput(inputValue);
        }

        private static void DrawServerAttributeInputs(Human targetHuman)
        {
            HumanStateExt ext = targetHuman.GetExt();
            EnsureServerAttributeInputs(targetHuman);

            DrawSingleServerAttributeInput(targetHuman, "handforce", () => ext.serverHandForceInput, value => ext.serverHandForceInput = value);
            DrawSingleServerAttributeInput(targetHuman, "movespeed", () => ext.serverSpeedInput, value => ext.serverSpeedInput = value);
            DrawSingleServerAttributeInput(targetHuman, "jump", () => ext.serverJumpInput, value => ext.serverJumpInput = value);
            DrawSingleServerAttributeInput(targetHuman, "weight", () => ext.serverWeightInput, value => ext.serverWeightInput = value);
            DrawSingleServerAttributeInput(targetHuman, "drag", () => ext.serverDragInput, value => ext.serverDragInput = value);
            DrawSingleServerAttributeInput(targetHuman, "mass", () => ext.serverMassInput, value => ext.serverMassInput = value);
        }

        public static void CreatUI()//创建菜单功能区
        {
            float kehuquHeight = ControlAreaHeight;
            Rect wanjialist = new Rect(0, 0, wanjialist_kuan, kehuquHeight);
            UI.CreatUiBox(wanjialist, UI_Windows.gongnengquTexture2);

            Rect thinglist = new Rect(wanjialist_kuan + UI_Windows.biankuangsize, 0, ControlAreaWidth, kehuquHeight);
            UI.CreatUiBox(thinglist, UI_Windows.gongnengquTexture2);

            GUILayout.BeginArea(wanjialist);
            wanjia_scrollPosition = GUILayout.BeginScrollView(wanjia_scrollPosition, GUILayout.ExpandWidth(true)); //开始滚动视图区域

            int i = UI.CreatHumanList(humanID);
            humanID = i;

            GUILayout.EndScrollView();
            GUILayout.EndArea();

            GUILayout.BeginArea(thinglist);
            thing_scrollPosition = GUILayout.BeginScrollView(thing_scrollPosition, GUILayout.ExpandWidth(true)); //开始滚动视图区域

            DrawPlayerControls();

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        internal static void DrawContextControls(Human target)
        {
            int previousId = humanID;
            Human previousHuman = human;
            try
            {
                humanID = UI.GetHumanListIndex(target, true);
                human = target;
                if (humanID > 0) DrawPlayerControls();
            }
            finally
            {
                humanID = previousId;
                human = previousHuman;
            }
        }

        private static void DrawPlayerControls()
        {
            if (humanID > 0) ModNetwork.DrawPlayer(UI.GetHumanByListIndex(humanID)?.player);

            if (humanID == 0)
            {
                bool developerClient = IsDeveloperClient();
                if (NetGame.isServer || NetGame.isLocal || developerClient)
                {
                    if (NetGame.isServer || developerClient)
                    {
                        GUILayout.BeginHorizontal();
                        UI.CreatAnNiu_AnXia("客机权限", ref allkejiquanxian, false, KeJiQuanXian);
                        UI.CreatAnNiu_AnXia("聊天框权限", ref allliaotiankuangquanxian, false, AllLiaoTianKuangQuanXian);
                        GUILayout.EndHorizontal();

                        GUILayout.BeginHorizontal();
                        UI.CreatAnNiu_AnXia("自定义Y权限", ref allZiDingYiY, false, ZiDingYiY);
                        GUILayout.EndHorizontal();
                    }

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("个人定点", ref alldingdian, false, GeRenDingDian);
                    UI.CreatAnNiu_AnXia("无假死", ref allwujiasi, false, WuJiaSi);
                    UI.CreatAnNiu_AnXia("无碰撞", ref allwupengzhuang, false, WuPengZhuang);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("飞天", ref allfeitian, false, FeiTian);
                    UI.CreatAnNiu_AnXia("超人", ref allchaoren, false, ChaoRen);
                    UI.CreatAnNiu_AnXia("闪现", ref allshanxian, false, ShanXian);
                    GUILayout.EndHorizontal();
                    
                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("冻结", ref alldongjie, false, DongJie);
                    UI.CreatAnNiu_AnXia("时停", ref allshiting, false, ShiTing);
                    UI.CreatAnNiu_AnXia("半身不遂", ref allbanshen, false, BanShen);
                    UI.CreatAnNiu_AnXia("超级跳", ref allchaojitiao, false, chaojitiao);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("手滑", ref allshouhua, false, ShouHua);
                    UI.CreatAnNiu_AnXia("蹦迪", ref allbengdi, false, BengDi);
                    UI.CreatAnNiu_AnXia("三级跳", ref allsanjitiao, false, SanJiTiao);
                    UI.CreatAnNiu_AnXia("无限跳", ref allwuxiantiao, false, WuXianTiao);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("电臀", ref alldiantun, false, DianTun);
                    UI.CreatAnNiu_AnXia("气球", ref allqiqiu, false, QiQiu);
                    UI.CreatAnNiu_AnXia("气球戏法", ref allqiqiuxifa, false, QiQiuXiFa);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("倒立", ref alldaoli, false, DaoLi);
                    UI.CreatAnNiu_AnXia("转圈圈", ref allzhuanquan, false, ZhuanQuan);
                    UI.CreatAnNiu_AnXia("陀螺", ref alltuoluo, false, TuoLuo);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("磕头怪", ref allketouguai, false, KeTouGuai);
                    UI.CreatAnNiu_AnXia("吊死鬼", ref alldiaosigui, false, DiaoSiGui);
                    UI.CreatAnNiu_AnXia("螃蟹", ref allpangxie, false, PangXie);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("转头", ref alltouzhuan180, false, TouZhuan180);
                    UI.CreatAnNiu_AnXia("潜水", ref allqianshui, false, QianShui);
                    UI.CreatAnNiu_AnXia("腿瘸", ref alltuique, false, TuiQue);
                    UI.CreatAnNiu_AnXia("腿拐", ref alltuiguai, false, TuiGuai);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("拆除", ref allchaichu, false, ChaiChu);
                    UI.CreatAnNiu_AnXia("空气炮", ref allkongqipao, false, KongQiPao);
                    UI.CreatAnNiu_AnXia("黑砖", ref allheizhuan, false, HeiZhuan);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("自动伸手", ref allzidongshenshou, false, ZiDongShenShou, UI.Tip.HostAutoReach);
                    UI.CreatAnNiu_AnXia("超级闪现", ref allchaojishanxian, false, ChaoJiShanXian);
                    UI.CreatAnNiu_AnXia("轻功", ref allwallrun, false, WallRun);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("电眼逼人", ref allHeatVision, false, HeatVision);
                    UI.CreatAnNiu_AnXia("蜘蛛侠", ref allWebs, false, Webs);
                    UI.CreatAnNiu_AnXia("空翻", ref allFlips, false, Flips);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("御剑飞行", ref allControlSword, false, ControlSword);
                    UI.CreatAnNiu("重生", false, () => CollisionRecovery.Instance?.RespawnAll(),
                        "删除所有玩家的旧身体并重新生成，保留原皮肤。重生过程中会白屏一段时间。");
                    UI.CreatAnNiu_AnXia("滑冰", ref allIceSkate, false, IceSkate,
                        "只清除玩家球体和双脚的摩擦力，关闭后恢复原值。");
                    GUILayout.EndHorizontal();

                    if (NetGame.isServer || developerClient)
                    {
                        GUILayout.Space(5);
                        UI.CreatFenGeXian();//分割线
                        GUILayout.Space(5);

                        UI.CreatAnNiu_AnXia("拍照站位设置", ref photoSettingsExpanded, false);
                        if (photoSettingsExpanded)
                        {
                            int maxPhotoLeaderId = Mathf.Max(1, Human.all == null ? 1 : Human.all.Count);
                            UI.CreatShuZhi("拍照参照人", ref photoLeaderHumanID, 1, maxPhotoLeaderId, 1, SavePhotoSettings, yuan: 1);
                            UI.CreatShuZhi("拍照模式", ref photoMode, 0, 2, 1, SavePhotoSettings, yuan: 0);
                            UI.Label("模式 0=交错双排 1=多排直线 2=环形站位");
                            UI.CreatShuZhi("人物间距", ref photoSpacing, 0.1f, 3f, 0.1f, SavePhotoSettings, yuan: 0.5f);
                            UI.CreatShuZhi("基础高度", ref photoBaseHeight, -5f, 5f, 0.1f, SavePhotoSettings, yuan: -2f);
                            UI.CreatShuZhi("每排抬高", ref photoRowHeightStep, -3f, 3f, 0.1f, SavePhotoSettings, yuan: 0f);
                            UI.CreatShuZhi("排距", ref photoLineSpacing, 0.1f, 5f, 0.1f, SavePhotoSettings, yuan: 1f);
                            UI.CreatShuZhi("每排人数", ref photoEachLineNum, 1, 20, 1, SavePhotoSettings, yuan: 4);
                            UI.CreatShuZhi("环形占位", ref photoRingExtraSlots, 0, 20, 1, SavePhotoSettings, yuan: 0);
                            UI.CreatShuZhi("朝向偏移", ref photoYawOffset, -180f, 180f, 5f, SavePhotoSettings, yuan: 0f);

                            UI.Label("预设");
                            GUILayout.BeginHorizontal();
                            UI.CreatAnNiu("三人交错", false, () => ApplyPhotoPreset(0, 0.6f, -2f, 0.4f, 0.8f, 3, 0, 0f), UI.Tip.PhotoThreeAlt);
                            UI.CreatAnNiu("三人直线", false, () => ApplyPhotoPreset(1, 0.6f, -2f, 0.4f, 0.8f, 3, 0, 0f), UI.Tip.PhotoThreeLine);
                            GUILayout.EndHorizontal();

                            GUILayout.BeginHorizontal();
                            UI.CreatAnNiu("五人宽排", false, () => ApplyPhotoPreset(0, 0.8f, -2f, 0.3f, 0.9f, 5, 0, 0f), UI.Tip.PhotoFiveWide);
                            UI.CreatAnNiu("台阶合影", false, () => ApplyPhotoPreset(0, 0.6f, -2f, 0.6f, 0.8f, 3, 0, 0f), UI.Tip.PhotoStep);
                            GUILayout.EndHorizontal();

                            GUILayout.BeginHorizontal();
                            UI.CreatAnNiu("环形围拍", false, () => ApplyPhotoPreset(2, 0.2f, -2f, 0f, 1f, 4, 0, 0f), UI.Tip.PhotoCircle);
                            GUILayout.EndHorizontal();
                        }

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu("悬浮列队", false, () =>
                    {
                        if (IsDeveloperClient())
                        {
                            SendDeveloperPhotoFormation();
                            return;
                        }
                        if (!(NetGame.isServer || NetGame.isLocal))
                        {
                            Chat.TiShi(NetGame.instance.local, "拍照站位仅房主有效");
                            return;
                        }

                        photoFormationActive = true;
                        ArrangeAllHumansFacing(ResolvePhotoLeader(), true);
                    }, UI.Tip.HostPhotoLineup);
                    UI.CreatAnNiu("取消悬浮", false, () =>
                    {
                        if (IsDeveloperClient())
                        {
                            Chat.SendYxModMsgClient(Chat.YxModMsgStr("devwanjia"), "photocancel|*");
                            return;
                        }
                        DisablePhotoFormation();
                        foreach (Human human in Human.all)
                        {
                            YxMod.QuXiaoGuaJian(human);
                        }
                        //Chat.TiShi("已取消悬浮列队，玩家恢复自由状态。");
                    });
                    GUILayout.EndHorizontal();

                    GUILayout.Space(5);
                    UI.CreatFenGeXian();//分割线
                    GUILayout.Space(5);

                    UI.Label("所有人属性>>");
                    float gravityY = Physics.gravity.y;
                    UI.CreatShuZhi("修改重力", ref gravityY, -50f, 0f, 0.5f, () => {
                        if (SendDeveloperPlayerValue("gravity", Chat.AllTargetsToken, gravityY))
                        {
                            return;
                        }
                        Physics.gravity = new Vector3(0f, gravityY, 0f);
                    }, yuan: -9.81f);

                    UI.CreatAnNiu_AnXia("修改速度", ref FeatureManager.modifySpeed, false,
                        () => SendDeveloperPlayerControl("modifyspeed", Chat.AllTargetsToken, FeatureManager.modifySpeed), UI.Tip.Toggle);
                    if (FeatureManager.modifySpeed)
                    {
                        float tempSpeed = 1f;
                        float.TryParse(FeatureManager.curSpeed, out tempSpeed);

                        UI.CreatShuZhi("倍速", ref tempSpeed, 0f, 5f, 0.1f, () =>
                        {
                            if (SendDeveloperPlayerValue("speed", Chat.AllTargetsToken, tempSpeed))
                            {
                                return;
                            }
                            FeatureManager.curSpeed = tempSpeed.ToString("0.00");
                        }, yuan: 1f);
                    }

                    GUILayout.Space(5);
                    UI.CreatFenGeXian();//分割线
                    GUILayout.Space(5);

                    UI.Label("身体变形>>");

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu("大头萌", false, () =>
                    {
                        foreach (Human human in Human.all)
                        {
                            ScaleSync(human, head: 1.7f, torso: 1.0f, leftArm: 1.2f, rightArm: 1.2f, leftLeg: 1.2f, rightLeg: 1.2f, ball: 1.2f);
                        }
                    });
                    UI.CreatAnNiu("脑袋尖尖", false, () =>
                    {
                        foreach (Human human in Human.all)
                        {
                            ScaleSync(human, head: 0.7f, torso: 1.1f, leftArm: 1.4f, rightArm: 1.4f, leftLeg: 1.0f, rightLeg: 1.0f, ball: 1.0f);
                        }
                    });
                    UI.CreatAnNiu("小头高达", false, () =>
                    {
                        foreach (Human human in Human.all)
                        {
                            ScaleSync(human, head: 0.4f, torso: 1.0f, leftArm: 1.0f, rightArm: 1.0f, leftLeg: 1.0f, rightLeg: 1.0f, ball: 1.0f);
                        }
                    });
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu("肥嘟嘟", false, () =>
                    {
                        foreach (Human human in Human.all)
                        {
                            ScaleSync(human, head: 1.3f, torso: 1.0f, leftArm: 0.7f, rightArm: 0.7f, leftLeg: 0.7f, rightLeg: 0.7f, ball: 1.3f);
                        }
                    }, "由泡总提供");
                    UI.CreatAnNiu("重置", false, () =>
                    {
                        foreach (Human human in Human.all)
                        {
                            ScaleSync(human, head: 1.0f, torso: 1.0f, leftArm: 1.0f, rightArm: 1.0f, leftLeg: 1.0f, rightLeg: 1.0f, ball: 1.0f);
                        }
                    });
                    GUILayout.EndHorizontal();
                    }

                }

                GUILayout.Space(5);
                UI.CreatFenGeXian();//分割线
                GUILayout.Space(5);

                UI.CreatAnNiu("修复所有人皮肤", false, () => {
                    foreach (NetPlayer player in NetGame.instance.players)
                    {
                        if (!player.isLocalPlayer)
                        {
                            (FeatureManager.instance).StartCoroutine(FeatureManager.instance.OnReceiveSkinCoroutine(player));
                        }
                    }
                }, "重新加载所有人的皮肤，异步执行不会卡。慎点！会占大量内存可能蹦，优先用个人皮肤修复");
            }
            else
            {
                human = UI.GetHumanByListIndex(humanID, true);
                if (human == null)
                {
                    humanID = 0;
                    return;
                }

                DrawSelectedPlayerNetworkInfo(human);

                GUILayout.BeginHorizontal();
                if ((NetGame.isServer && humanID != 1) || (NetGame.isClient && !KeJiZiJi())) //不是自己
                {
                    UI.CreatAnNiu("个人资料", false, GeRenZiLiao);
                    UI.CreatAnNiu("加好友", false, JiaHaoYou);
                    UI.CreatAnNiu("拉黑", false, JiaRuHeiMingDan);
                }
                if (CanShowKickButton(human)) //不是自己/房主/
                {
                    UI.CreatAnNiu("踢出房间", false, TiChuFangJian);
                }
                GUILayout.EndHorizontal();

                if ((NetGame.isServer) || (NetGame.isClient && YxMod.YxModServer && (KeJiZiJi() || IsDeveloperClient())))
                {
                    if (NetGame.isServer)
                    {
                        UI.CreatShuZhi("步伐速度", ref human.GetExt().bufasudu, 1f, 3f, 0.1f, () =>
                        {
                            //human.GetExt().bufasudu = bufasudu;
                            if(humanID != 1 && human.GetExt().isClient)
                            {
                                Chat.SendYxModMsgServer(human.player.host, Chat.YxModMsgStr("bufasudu"), $"{human.GetExt().bufasudu}");
                            }
                            
                        }, yuan: 1.5f);
                    }
                    else if (IsDeveloperClient())
                    {
                        UI.CreatShuZhi("步伐速度", ref human.GetExt().bufasudu, 1f, 3f, 0.1f, () =>
                        {
                            SendDeveloperPlayerValue("bufasudu", GetSelectedTargetToken(), human.GetExt().bufasudu);
                        }, yuan: 1.5f);
                    }
                    else if(NetGame.isClient)
                    {
                        UI.CreatShuZhi("步伐速度", ref bufasudu, 1f, 3f, 0.1f, () =>
                        {
                            Chat.SendYxModMsgClient(Chat.YxModMsgStr("bufasudu"), $"{bufasudu}");
                        }, yuan: 1.5f);
                    }

                }


                GUILayout.BeginHorizontal();
                if (NetGame.isServer || NetGame.isLocal || (NetGame.isClient && KeJiZiJi())) //是自己
                {
                    UI.CreatAnNiu_AnXia("物品挂件", ref human.GetExt().wutiguajian, false, WuTiGuaJian2, UI.Tip.ItemPendant);
                    
                }
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                if (NetGame.isServer || IsDeveloperClient())
                {
                    if (human.GetExt().isClient && humanID != 1)
                    {
                        UI.CreatAnNiu_AnXia("客机权限", ref human.GetExt().kejiquanxian, false, KeJiQuanXian);
                    }
                    UI.CreatAnNiu_AnXia("聊天框权限", ref human.GetExt().liaotiankuangquanxian, false, LiaoTianKuangQuanXian);
                    UI.CreatAnNiu_AnXia("自定义Y权限", ref human.GetExt().ZiDingYiY, false, ZiDingYiY);
                }
                GUILayout.EndHorizontal();


                bool canControl = NetGame.isServer || NetGame.isLocal || (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()));
                if (canControl)
                {
                    GUILayout.BeginHorizontal();
                    if (UI.TabButton("个人定点", human.GetExt().dingdian.kaiguan))
                    {
                        human.GetExt().dingdian.kaiguan = !human.GetExt().dingdian.kaiguan;
                        GeRenDingDian();
                    }
                    UI.CreatAnNiu_AnXia("无假死", ref human.GetExt().wujiasi, false, WuJiaSi);
                    UI.CreatAnNiu_AnXia("无碰撞", ref human.GetExt().wupengzhuang, false, WuPengZhuang);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("飞天", ref human.GetExt().feitian, false, FeiTian);
                    UI.CreatAnNiu_AnXia("超人", ref human.GetExt().chaoren, false, ChaoRen);
                    UI.CreatAnNiu_AnXia("闪现", ref human.GetExt().shanxian, false, ShanXian);
                    GUILayout.EndHorizontal();
                }

                // 普通房主仍沿用地图原有的 tp / ntp 聊天命令兼容。
                if (canControl || ModNetwork.HumanHostControls || WorldMapActions.UseChatCommands)
                {
                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu("传送至>>", false, ChuanSongZhi);
                    UI.CreatAnNiu("悬浮于>>", false, XuanFuYu);
                    if (canControl) UI.CreatAnNiu("影子跟随>>", false, YinZiGenSui);
                    GUILayout.EndHorizontal();
                }
                if (canControl)
                {
                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu("牵手>>", false, QianShou);
                    UI.CreatAnNiu("亲亲>>", false, QinQin);
                    UI.CreatAnNiu("被..背>>", false, Bei);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("冻结", ref human.GetExt().dongjie, false, DongJie);
                    UI.CreatAnNiu_AnXia("时停", ref human.GetExt().shiting, false, ShiTing);
                    UI.CreatAnNiu_AnXia("半身不遂", ref human.GetExt().banshen, false, BanShen);
                    UI.CreatAnNiu_AnXia("超级跳", ref human.GetExt().chaojitiao, false, chaojitiao);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("手滑", ref human.GetExt().shouhua, false, ShouHua);
                    UI.CreatAnNiu_AnXia("蹦迪", ref human.GetExt().bengdi, false, BengDi);
                    UI.CreatAnNiu_AnXia("三级跳", ref human.GetExt().sanjitiao, false, SanJiTiao);
                    UI.CreatAnNiu_AnXia("无限跳", ref human.GetExt().wuxiantiao, false, WuXianTiao);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("电臀", ref human.GetExt().diantun, false, DianTun);
                    UI.CreatAnNiu_AnXia("气球", ref human.GetExt().qiqiu, false, QiQiu);
                    UI.CreatAnNiu_AnXia("气球戏法", ref human.GetExt().qiqiuxifa, false, QiQiuXiFa);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("倒立", ref human.GetExt().daoli, false, DaoLi);
                    UI.CreatAnNiu_AnXia("转圈圈", ref human.GetExt().zhuanquan, false, ZhuanQuan);
                    UI.CreatAnNiu_AnXia("陀螺", ref human.GetExt().tuoluo, false, TuoLuo);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("磕头怪", ref human.GetExt().ketouguai, false, KeTouGuai);
                    UI.CreatAnNiu_AnXia("吊死鬼", ref human.GetExt().diaosigui, false, DiaoSiGui);
                    UI.CreatAnNiu_AnXia("螃蟹", ref human.GetExt().pangxie, false, PangXie);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("转头", ref human.GetExt().touzhuan180, false, TouZhuan180);
                    UI.CreatAnNiu_AnXia("潜水", ref human.GetExt().qianshui, false, QianShui);
                    UI.CreatAnNiu_AnXia("腿瘸", ref human.GetExt().tuique, false, TuiQue);
                    UI.CreatAnNiu_AnXia("腿拐", ref human.GetExt().tuiguai, false, TuiGuai);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("拆除", ref human.GetExt().chaichu, false, ChaiChu);
                    UI.CreatAnNiu_AnXia("空气炮", ref human.GetExt().kongqipao, false, KongQiPao);

                    UI.CreatAnNiu_AnXia("地鼠", ref human.GetExt().dishu, false, ()=>
                    {
                        if (NetGame.isServer || NetGame.isLocal)
                        {
                            if (!UI_GongNeng.yulexitong_KaiGuan)
                            {
                                UI_GongNeng.yulexitong_KaiGuan = true;
                                UI_GongNeng.YuLeXiTong();
                            }

                            YxMod.DiShu(human);
                        }
                        else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
                        {
                            Chat.SendYxModMsgClient(Chat.YxModMsgStr("dishu"), GetSelectedTargetToken());
                        }
                    });
                    UI.CreatAnNiu_AnXia("黑砖", ref human.GetExt().heizhuan, false, HeiZhuan);
					
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("自动伸手", ref human.GetExt().autoHandEnabled, false, ZiDongShenShou, UI.Tip.HostAutoReach);
                    UI.CreatAnNiu_AnXia("超级闪现", ref human.GetExt().chaojishanxian, false, ChaoJiShanXian);
                    UI.CreatAnNiu_AnXia("轻功", ref human.GetExt().wallrun, false, WallRun);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("电眼逼人", ref human.GetExt().heatVision, false, HeatVision);
                    UI.CreatAnNiu_AnXia("蜘蛛侠", ref human.GetExt().webs, false, Webs);
                    UI.CreatAnNiu_AnXia("空翻", ref human.GetExt().flips, false, Flips);
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu_AnXia("御剑飞行", ref human.GetExt().controlSword, false, ControlSword);
                    UI.CreatAnNiu("重生", false, () => CollisionRecovery.Instance?.Respawn(human),
                        "删除这个玩家的旧身体并重新生成，保留原皮肤。重生过程中会白屏一段时间。");
                    UI.CreatAnNiu_AnXia("滑冰", ref human.GetExt().iceSkate, false, IceSkate,
                        "只清除这个玩家球体和双脚的摩擦力，关闭后恢复原值。");
                    GUILayout.EndHorizontal();
                }


                if (CanEditServerAttributes())
                {
                    GUILayout.Space(5);
                    UI.CreatFenGeXian();//分割线
                    GUILayout.Space(5);

                    UI.Label("服务端属性>>");

                    UI.CreatShuZhi("自定义Y", ref human.GetExt().numY, 0, HumanAnimator.PeakEmotes.LastNumber, 1, null, yuan: 0);
                    DrawServerAttributeInputs(human);

                }
                if (NetGame.isServer || NetGame.isLocal || (NetGame.isClient && KeJiZiJi()))
                {
                    GUILayout.Space(5);
                    UI.CreatFenGeXian();//分割线
                    GUILayout.Space(5);
                    UI.Label("客户端属性>>");

                    UI.CreatAnNiu_AnXia("修改手长", ref FeatureManager.modifyHand, false, null, UI.Tip.Toggle);
                    if (FeatureManager.modifyHand)
                    {
                        // 普通手长
                        float curHandVal = 0f;
                        float.TryParse(FeatureManager.curHand, out curHandVal);
                        UI.CreatShuZhi("普通手长", ref curHandVal, 0f, 100f, 0.1f, () =>
                        {
                            FeatureManager.curHand = curHandVal.ToString("0.00");
                        }, yuan: 0f);

                        // 伸手手长
                        float curExtendedHandVal = 1f;
                        float.TryParse(FeatureManager.curExtendedHand, out curExtendedHandVal);
                        UI.CreatShuZhi("伸手手长", ref curExtendedHandVal, 0f, 100f, 0.1f, () =>
                        {
                            FeatureManager.curExtendedHand = curExtendedHandVal.ToString("0.00");
                        }, yuan: 1f);
                    }

                }

                GUILayout.Space(5);
                UI.CreatFenGeXian();//分割线
                GUILayout.Space(5);

                UI.Label("皮肤管理>>");
                if (SkinModule.Instance != null)
                {
                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu("修复皮肤", false, () => {
                        if (human?.player != null && !human.player.isLocalPlayer)
                        {
                            (FeatureManager.instance).StartCoroutine(FeatureManager.instance.OnReceiveSkinCoroutine(human.player));
                        }
                    }, "如果本地无皮肤数据，会向服务器请求一次");
                    UI.CreatAnNiu("清除缓存", false, () => {
                        ClearPlayerSkinCache(human);
                    }, "只清除这个玩家的压缩皮肤贴图缓存，不影响其他玩家。清完后可点修复皮肤重新生成");
                    GUILayout.EndHorizontal();

                    if (SkinModule.CanLocalChangeSkin())
                    {
                        GUILayout.BeginHorizontal();
                        UI.CreatAnNiu("刷新皮肤", false, () =>
                        {
                            SkinModule.Instance.RefreshSkins();
                        }, "清除皮肤缓存，重新加载所有皮肤");
                        //UI.CreatAnNiu("切换皮肤", false, () =>
                        //{
                        //    var netPlayer = Human.Localplayer?.player;
                        //    if (netPlayer != null)
                        //    {
                        //        int curIndex = PlayerPrefs.GetInt("MainSkinIndex", 0);
                        //        int newIndex = (curIndex + 1) % 2;
                        //        var newSkin = WorkshopRepository.instance.presetRepo.GetPlayerSkin(newIndex);
                        //        if (newSkin != null)
                        //        {
                        //            HuanFu(netPlayer, newSkin);
                        //            PlayerPrefs.SetInt("MainSkinIndex", newIndex);
                        //            Chat.TiShi(NetGame.instance.local, $"皮肤已切换为玩家{newIndex + 1}");
                        //        }
                        //        else
                        //        {
                        //            Chat.TiShi(NetGame.instance.local, "皮肤切换失败，目标皮肤不存在");
                        //        }
                        //    }
                        //    else
                        //    {
                        //        Chat.TiShi(NetGame.instance.local, "本地玩家未加载");
                        //    }
                        //}, "换皮肤会发送给所有人，请勿频繁切换");
                        GUILayout.EndHorizontal();

                        SkinModule.Instance.DrawEmbeddedSkinManager(human);
                    }
                }

                if (NetGame.isServer || NetGame.isLocal || (NetGame.isClient && (KeJiZiJi() || IsDeveloperClient())))
                {

                    GUILayout.Space(5);
                    UI.CreatFenGeXian();//分割线
                    GUILayout.Space(5);

                    UI.Label("身体变形>>");
                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu("大头萌", false, () =>
                    {
                        human.GetExt().scaleHead = 1.7f;
                        human.GetExt().scaleTorso = 1.0f;
                        human.GetExt().scaleLeftArm = 1.2f;
                        human.GetExt().scaleRightArm = 1.2f;
                        human.GetExt().scaleLeftLeg = 1.2f;
                        human.GetExt().scaleRightLeg = 1.2f;
                        human.GetExt().scaleBall = 1.2f;
                        ScaleSync(human, head: human.GetExt().scaleHead, torso: human.GetExt().scaleTorso, leftArm: human.GetExt().scaleLeftArm, rightArm: human.GetExt().scaleRightArm, leftLeg: human.GetExt().scaleLeftLeg, rightLeg: human.GetExt().scaleRightLeg, ball: human.GetExt().scaleBall);
                    });
                    UI.CreatAnNiu("脑袋尖尖", false, () =>
                    {
                        human.GetExt().scaleHead = 0.7f;
                        human.GetExt().scaleTorso = 1.1f;
                        human.GetExt().scaleLeftArm = 1.4f;
                        human.GetExt().scaleRightArm = 1.4f;
                        human.GetExt().scaleLeftLeg = 1.0f;
                        human.GetExt().scaleRightLeg = 1.0f;
                        human.GetExt().scaleBall = 1.0f;
                        ScaleSync(human, head: human.GetExt().scaleHead, torso: human.GetExt().scaleTorso, leftArm: human.GetExt().scaleLeftArm, rightArm: human.GetExt().scaleRightArm, leftLeg: human.GetExt().scaleLeftLeg, rightLeg: human.GetExt().scaleRightLeg, ball: human.GetExt().scaleBall);
                    });
                    UI.CreatAnNiu("小头高达", false, () =>
                    {
                        human.GetExt().scaleHead = 0.4f;
                        human.GetExt().scaleTorso = 1.0f;
                        human.GetExt().scaleLeftArm = 1.0f;
                        human.GetExt().scaleRightArm = 1.0f;
                        human.GetExt().scaleLeftLeg = 1.0f;
                        human.GetExt().scaleRightLeg = 1.0f;
                        human.GetExt().scaleBall = 1.0f; 
                        ScaleSync(human, head: human.GetExt().scaleHead, torso: human.GetExt().scaleTorso, leftArm: human.GetExt().scaleLeftArm, rightArm: human.GetExt().scaleRightArm, leftLeg: human.GetExt().scaleLeftLeg, rightLeg: human.GetExt().scaleRightLeg, ball: human.GetExt().scaleBall);
                    });
                    GUILayout.EndHorizontal();

                    GUILayout.BeginHorizontal();
                    UI.CreatAnNiu("肥嘟嘟", false, () =>
                    {
                        ScaleSync(human, head: 1.3f, torso: 1.0f, leftArm: 0.7f, rightArm: 0.7f, leftLeg: 0.7f, rightLeg: 0.7f, ball: 1.3f);
                    }, "由泡总提供");
                    UI.CreatAnNiu("重置", false, () =>
                    {
                        human.GetExt().scaleHead = 1.0f;
                        human.GetExt().scaleTorso = 1.0f;
                        human.GetExt().scaleLeftArm = 1.0f;
                        human.GetExt().scaleRightArm = 1.0f;
                        human.GetExt().scaleLeftLeg = 1.0f;
                        human.GetExt().scaleRightLeg = 1.0f;
                        human.GetExt().scaleBall = 1.0f; 
                        ScaleSync(human, head: human.GetExt().scaleHead, torso: human.GetExt().scaleTorso, leftArm: human.GetExt().scaleLeftArm, rightArm: human.GetExt().scaleRightArm, leftLeg: human.GetExt().scaleLeftLeg, rightLeg: human.GetExt().scaleRightLeg, ball: human.GetExt().scaleBall);
                    });
                    GUILayout.EndHorizontal();


                    UI.CreatShuZhi("头部缩放", ref human.GetExt().scaleHead, 0.1f, 5f, 0.1f,
                        () => ScaleSync(human, head: human.GetExt().scaleHead), 1f);

                    UI.CreatShuZhi("躯干缩放", ref human.GetExt().scaleTorso, 0.1f, 5f, 0.1f,
                        () => ScaleSync(human, torso: human.GetExt().scaleTorso), 1f);

                    UI.CreatShuZhi("左手缩放", ref human.GetExt().scaleLeftArm, 0.1f, 5f, 0.1f,
                        () => ScaleSync(human, leftArm: human.GetExt().scaleLeftArm), 1f);

                    UI.CreatShuZhi("右手缩放", ref human.GetExt().scaleRightArm, 0.1f, 5f, 0.1f,
                        () => ScaleSync(human, rightArm: human.GetExt().scaleRightArm), 1f);

                    UI.CreatShuZhi("左腿缩放", ref human.GetExt().scaleLeftLeg, 0.1f, 5f, 0.1f,
                        () => ScaleSync(human, leftLeg: human.GetExt().scaleLeftLeg), 1f);

                    UI.CreatShuZhi("右腿缩放", ref human.GetExt().scaleRightLeg, 0.1f, 5f, 0.1f,
                        () => ScaleSync(human, rightLeg: human.GetExt().scaleRightLeg), 1f);

                    UI.CreatShuZhi("球缩放", ref human.GetExt().scaleBall, 0.1f, 5f, 0.1f,
                        () => ScaleSync(human, ball: human.GetExt().scaleBall), 1f);
                }
            }
        }
        private static bool KeJiZiJi()
        {
            return human != null
                && human.player != null
                && human.player.host != null
                && NetGame.instance != null
                && NetGame.instance.local != null
                && human.player.host.hostId == NetGame.instance.local.hostId;
        }
        public static int GetClientHumanID()
        {
            if (!NetGame.isClient)
            {
                return 0;
            }

            return UI.GetLocalHumanListIndex(true);
        }
        private static void ChuanSongZhi()
        {
            UI_ChuanSong.SetSourceHuman(human, humanID);
            if (MiniMap.TryOpenPlayerSubMenu(UiState.ChuanSong)) return;
            UI_Main.ShowChuanSongUI = true;
            if (UI_Main.ShowChuanSongUI)
            {
                UI_Main.ShowXuanFuUI = UI_Main.ShowQianShouUI = UI_Main.ShowQinQinUI = UI_Main.ShowBeiUI = false;
                UI_Main.chuansongUiRect.xMin = UI_Main.wanjiaUiRect.xMin + 100;
                UI_Main.chuansongUiRect.yMin = UI_Main.wanjiaUiRect.yMin ;
            }

        }

        private static void XuanFuYu()//悬浮于
        {
            UI_XuanFu.SetSourceHuman(human, humanID);
            if (MiniMap.TryOpenPlayerSubMenu(UiState.XuanFu)) return;
            UI_Main.ShowXuanFuUI = true;
            if (UI_Main.ShowXuanFuUI)
            {
                UI_Main.ShowChuanSongUI = UI_Main.ShowQianShouUI = UI_Main.ShowQinQinUI = UI_Main.ShowBeiUI = false;
                UI_Main.xuanfuUiRect.xMin = UI_Main.wanjiaUiRect.xMin + 150;
                UI_Main.xuanfuUiRect.yMin = UI_Main.wanjiaUiRect.yMin;
            }
        }
        private static void YinZiGenSui()//影子跟随
        {
            UI_ShadowFollow.SetSourceHuman(human, humanID);
            if (MiniMap.TryOpenPlayerSubMenu(UiState.ShadowFollow)) return;
            UI_Main.ShowShadowFollowUI = true;
            if (UI_Main.ShowShadowFollowUI)
            {
                UI_Main.ShowChuanSongUI = UI_Main.ShowQianShouUI = UI_Main.ShowQinQinUI = UI_Main.ShowBeiUI = UI_Main.ShowXuanFuUI = false;
                UI_Main.shadowFollowUiRect.xMin = UI_Main.wanjiaUiRect.xMin + 150;
                UI_Main.shadowFollowUiRect.yMin = UI_Main.wanjiaUiRect.yMin;
            }
        }
        private static void QianShou()//牵手
        {
            UI_QianShou.SetSourceHuman(human, humanID);
            if (MiniMap.TryOpenPlayerSubMenu(UiState.QianShou)) return;
            UI_Main.ShowQianShouUI = true;
            if (UI_Main.ShowQianShouUI)
            {
                UI_Main.ShowChuanSongUI = UI_Main.ShowXuanFuUI = UI_Main.ShowQinQinUI = UI_Main.ShowBeiUI = false;
                UI_Main.qianshouUiRect.xMin = UI_Main.wanjiaUiRect.xMin + 150;
                UI_Main.qianshouUiRect.yMin = UI_Main.wanjiaUiRect.yMin;
            }
        }
        private static void QinQin()
        {
            UI_QinQin.SetSourceHuman(human, humanID);
            if (MiniMap.TryOpenPlayerSubMenu(UiState.QinQin)) return;
            UI_Main.ShowQinQinUI = true;
            if (UI_Main.ShowQinQinUI)
            {
                UI_Main.ShowChuanSongUI = UI_Main.ShowXuanFuUI = UI_Main.ShowQianShouUI = UI_Main.ShowBeiUI = false;
                UI_Main.qinqinUiRect.xMin = UI_Main.wanjiaUiRect.xMin + 150;
                UI_Main.qinqinUiRect.yMin = UI_Main.wanjiaUiRect.yMin;
            }
        }
        private static void Bei()//背
        {
            UI_Bei.SetSourceHuman(human, humanID);
            if (MiniMap.TryOpenPlayerSubMenu(UiState.Bei)) return;
            UI_Main.ShowBeiUI = true;
            if (UI_Main.ShowBeiUI)
            {
                UI_Main.ShowQianShouUI = UI_Main.ShowQinQinUI = UI_Main.ShowChuanSongUI = UI_Main.ShowXuanFuUI = false;
                UI_Main.beiUiRect.xMin = UI_Main.wanjiaUiRect.xMin + 150;
                UI_Main.beiUiRect.yMin = UI_Main.wanjiaUiRect.yMin;
            }
        }
        private static void GeRenZiLiao()
        {
            ulong ulSteamID = 0UL;
            ulong.TryParse(human.player.skinUserId, out ulSteamID);
            OpenSteamProfile(ulSteamID);
        }
        private static void JiaHaoYou()
        {
            ulong ulSteamID2 = 0UL;
            ulong.TryParse(human.player.skinUserId, out ulSteamID2);
            OpenSteamFriendAdd(ulSteamID2);
        }

        internal static bool IsSteamOverlayAvailable()
        {
            try
            {
                return SteamAPI.IsSteamRunning() && SteamUtils.IsOverlayEnabled();
            }
            catch
            {
                return false;
            }
        }

        internal static void OpenSteamProfile(ulong steamId)
        {
            if (steamId == 0UL)
            {
                if (NetGame.instance != null && NetGame.instance.local != null)
                {
                    Chat.TiShi(NetGame.instance.local, "打开资料失败：SteamID无效");
                }
                return;
            }

            if (IsSteamOverlayAvailable())
            {
                SteamFriends.ActivateGameOverlayToUser("steamid", new CSteamID(steamId));
                return;
            }

            OpenSteamUrl("steam://url/SteamIDPage/" + steamId, "https://steamcommunity.com/profiles/" + steamId);
        }

        internal static void OpenSteamFriendAdd(ulong steamId)
        {
            if (steamId == 0UL)
            {
                if (NetGame.instance != null && NetGame.instance.local != null)
                {
                    Chat.TiShi(NetGame.instance.local, "加好友失败：SteamID无效");
                }
                return;
            }

            if (IsSteamOverlayAvailable())
            {
                SteamFriends.ActivateGameOverlayToUser("friendadd", new CSteamID(steamId));
                return;
            }

            OpenSteamUrl("steam://friends/add/" + steamId, "https://steamcommunity.com/profiles/" + steamId);
        }

        private static void OpenSteamUrl(string steamUrl, string fallbackUrl)
        {
            try
            {
                Application.OpenURL(steamUrl);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[YxMod] 打开Steam链接失败: " + ex.Message);
                try
                {
                    Application.OpenURL(fallbackUrl);
                }
                catch (Exception fallbackEx)
                {
                    Debug.LogWarning("[YxMod] 打开Steam网页失败: " + fallbackEx.Message);
                    if (NetGame.instance != null && NetGame.instance.local != null)
                    {
                        Chat.TiShi(NetGame.instance.local, "Steam链接打开失败");
                    }
                }
            }
        }

        private static void JiaRuHeiMingDan()
        {
            if (human == null || human.player == null) return;
            string steamID = human.player.skinUserId;
            if (HeiMingDan.AddPlayer(steamID))
            {
                UI_SheZhi.RefreshSteamPersonaName(steamID);
                UI_SheZhi.RefreshHeiMingDanList();

                Chat.TiShi($"已将玩家 {human.player.host.name} (SteamID: {steamID}) 加入黑名单", TiShiMsgId.XiTongTiShi);
                
                // 如果黑名单已启用，立即踢出该玩家
                if (HeiMingDan.Enabled)
                {
                    // 直接对该玩家执行踢出操作
                    HeiMingDan.KickBannedPlayer(human);
                    Chat.TiShi("已立即踢出该黑名单玩家", TiShiMsgId.XiTongTiShi);
                }
                else
                {
                    Chat.TiShi(NetGame.instance.local, "黑名单未启用，添加后不会拦截入房");
                }
            }
            else
            {
                Chat.TiShi(NetGame.instance.local, "加入黑名单失败：SteamID无效或已存在");
            }
        }
        private static void TiChuFangJian()//有效果
        {
            TiChuFangJian(human);
        }

        private static bool IsManualForceKickTarget(Human target)
        {
            if (target == null || target.player == null)
            {
                return false;
            }

            string steamId = target.player.skinUserId;
            return Chat.Isblacklist(steamId)
                || (HeiMingDan.Enabled && HeiMingDan.IsPlayerBanned(steamId));
        }

        private static bool CanShowKickButton(Human target)
        {
            if (target == null || target.player == null || target.player.host == null || humanID == 1)
            {
                return false;
            }

            if (NetGame.isServer)
            {
                return true;
            }

            if (!NetGame.isClient || KeJiZiJi())
            {
                return false;
            }

            if (YxMod.YxModServer)
            {
                return YxMod.KeJiQuanXian;
            }

            return IsManualForceKickTarget(target);
        }

        private static bool TryForceKickBlacklistTargetWithoutYxMod(Human target, bool announce)
        {
            if (!IsManualForceKickTarget(target) || target.player.host == null)
            {
                return false;
            }

            if (!ulong.TryParse(target.player.skinUserId, out ulong targetSteamId))
            {
                return false;
            }

            if (announce)
            {
                string actorSteamId = SteamUser.GetSteamID().m_SteamID.ToString();
                string targetName = target.player.host.name;
                string targetSteamIdText = target.player.skinUserId;
                Chat.SendSingleLine($"我({actorSteamId}) 尝试踢出黑名单玩家 {targetName}({targetSteamIdText})", false, ChatRecordEntryKind.PlayerChat, false);
            }

            NetHost host = new NetHost(new CSteamID(targetSteamId), string.Empty);
            for (uint hostId = 0u; hostId < 12; hostId++)
            {
                NetStream netStream = NetGame.BeginMessage(NetMsgId.RemoveHost);
                try
                {
                    netStream.WriteNetId(hostId);
                    NetGame.instance.SendReliable(host, netStream);
                }
                finally
                {
                    if (netStream != null)
                    {
                        netStream = netStream.Release();
                    }
                }
            }

            return true;
        }

        public static void TiChuFangJian(Human human0,bool tishi =true)//有效果
        {
            if (human0 != null && human0.player != null && human0.player.host != null)
            {
                UI_SheZhi.RefreshSteamPersonaName(human0.player.skinUserId);
            }

            if (NetGame.isServer)
            {
                NetGame.instance.Kick(human0.player.host);
                NetGame.instance.OnDisconnect(human0.player.host.connection, false);
            }
            else if (NetGame.isClient)
            {
                if (YxMod.YxModServer)//如果房主有文件 并且有权限
                {
                    if (YxMod.KeJiQuanXian && !Chat.Isblacklist(SteamUser.GetSteamID().m_SteamID.ToString()))
                    {
                        Chat.SendYxModMsgClient(Chat.YxModMsgStr("kick"), GetTargetToken(human0));
                    }
                    else if (tishi)
                    {
                        Chat.TiShi(NetGame.instance.local, "你没有客机权限，不能踢人");
                    }
                }
                else
                {
                    if (TryForceKickBlacklistTargetWithoutYxMod(human0, tishi))
                    {
                        if(tishi)
                        {
                            Chat.TiShi(NetGame.instance.local, $"已尝试踢出黑名单玩家 {human0.player.host.name}");
                        }
                        return;
                    }

                    if (tishi)
                    {
                        Chat.TiShi(NetGame.instance.local, "房主未安装 YxMod，只有黑名单玩家可以尝试客机踢出");
                    }
                }
            }
        }
        private static void WuTiGuaJian2()//物体挂件
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (human.GetExt().ntp_wuti == null)
                {
                    human.GetExt().wutiguajian = false;
                    return;
                }
                WuTiGuaJian.QuXiaoWuTiGuaJian(human);
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("quxiaowutiguajian"), GetSelectedTargetToken());
            }
        }

        private static string GetKeJiQuanXianTargetName(Human targetHuman)
        {
            if (targetHuman == null || targetHuman.player == null)
            {
                return "目标玩家";
            }

            if (targetHuman.player.host != null && !string.IsNullOrEmpty(targetHuman.player.host.name))
            {
                return targetHuman.player.host.name;
            }

            if (!string.IsNullOrEmpty(targetHuman.player.skinUserId))
            {
                return UI_SheZhi.GetPlayerDisplayLabel(targetHuman.player.skinUserId);
            }

            return string.IsNullOrEmpty(targetHuman.name) ? "目标玩家" : targetHuman.name;
        }

        private static void ClearPlayerSkinCache(Human human)
        {
            if (human == null || human.player == null)
            {
                NotifyLocalHostKeJiQuanXian("目标玩家未加载");
                return;
            }

            int deletedCount = FeatureManager.ClearPlayerSkinTextureDiskCache(human.player);
            string targetName = GetKeJiQuanXianTargetName(human);

            if (deletedCount > 0)
            {
                NotifyLocalHostKeJiQuanXian($"{targetName} 的皮肤缓存已清理: {deletedCount} 个文件");
            }
            else
            {
                NotifyLocalHostKeJiQuanXian($"{targetName} 没有找到可清理的皮肤缓存");
            }
        }

        private static void NotifyLocalHostKeJiQuanXian(string message)
        {
            if (NetGame.instance != null && NetGame.instance.local != null)
            {
                Chat.TiShi(NetGame.instance.local, message);
            }
            else
            {
                Chat.TiShi(message);
            }
        }

        private static void SendKeJiQuanXianToClient(Human targetHuman, bool enabled, bool notifyTarget)
        {
            if (targetHuman == null || targetHuman.player == null || targetHuman.player.host == null)
            {
                return;
            }

            Chat.SendYxModMsgServer(targetHuman.player.host, Chat.YxModMsgStr("kejiquanxian"), enabled ? "1" : "0");
            if (notifyTarget)
            {
                Chat.TiShi(targetHuman.player.host, $"房主已{(enabled ? "打开" : "关闭")}你的客机权限");
            }
        }

        private static void KeJiQuanXian()//客机权限
        {
            if (SendDeveloperPlayerControl("permission", GetSelectedTargetToken(), humanID == 0 ? allkejiquanxian : human.GetExt().kejiquanxian))
            {
                return;
            }

            if (NetGame.isServer)
            {
                if(humanID ==0)
                {
                    HashSet<uint> notifiedHosts = new HashSet<uint>();
                    for(int i = 0; i < Human.all.Count;i++ )
                    {
                        Human targetHuman = Human.all[i];
                        if (targetHuman == null || targetHuman.player == null) continue;
                        if (targetHuman.GetExt().isClient)
                        {
                            UI_SheZhi.RefreshSteamPersonaName(targetHuman);
                            targetHuman.GetExt().kejiquanxian = allkejiquanxian;
                            KeJiQuanXianJiYi.SetPlayerEnabled(targetHuman.player.skinUserId, allkejiquanxian);

                            if (targetHuman.player.host != null)
                            {
                                bool notifyTarget = notifiedHosts.Add(targetHuman.player.host.hostId);
                                SendKeJiQuanXianToClient(targetHuman, allkejiquanxian, notifyTarget);
                            }
                        }
                    }
                    UI_SheZhi.RefreshKeJiQuanXianJiYiList();
                    NotifyLocalHostKeJiQuanXian($"已{(allkejiquanxian ? "打开" : "关闭")}所有客机的客机权限");
                }
                else
                {
                    if (human != null && human.player != null)
                    {
                        UI_SheZhi.RefreshSteamPersonaName(human);
                        KeJiQuanXianJiYi.SetPlayerEnabled(human.player.skinUserId, human.GetExt().kejiquanxian);
                        UI_SheZhi.RefreshKeJiQuanXianJiYiList();
                        if (human.player.host != null)
                        {
                            SendKeJiQuanXianToClient(human, human.GetExt().kejiquanxian, true);
                        }
                        NotifyLocalHostKeJiQuanXian($"已{(human.GetExt().kejiquanxian ? "打开" : "关闭")} {GetKeJiQuanXianTargetName(human)} 的客机权限");
                    }
                }
            }
        }

        private static void AllLiaoTianKuangQuanXian()
        {
            if (SendDeveloperPlayerControl("chatpermission", Chat.AllTargetsToken, allliaotiankuangquanxian))
            {
                return;
            }

            if (NetGame.isServer)
            {
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().liaotiankuangquanxian = allliaotiankuangquanxian ;
                    }
                    Chat.TiShi($"所有玩家 的 聊天框权限 已 {(allliaotiankuangquanxian ? "打开" : "关闭")}");
                }
            }
        }

        private static void LiaoTianKuangQuanXian()
        {
            if (human != null)
            {
                SendDeveloperPlayerControl("chatpermission", GetSelectedTargetToken(), human.GetExt().liaotiankuangquanxian);
            }
        }


        private static void GeRenDingDian()//个人定点
        {

            if (NetGame.isServer)
            {
                if(!UI_GongNeng.dingdian_KaiGuan)
                {

                    UI_GongNeng.dingdian_KaiGuan = true;
                    UI_GongNeng.DingDian();
                }

                if(humanID==0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().dingdian.kaiguan = alldingdian ;
                    }
                    Chat.TiShi($"所有玩家 的 个人定点 已 {(alldingdian ? "打开" : "关闭")}");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().dingdian.kaiguan ? "打开" : "关闭")}了 {human.player.host.name} 的个人定点");
                }
            
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("gerendingdian"), GetSelectedTargetToken());
            }
        }

        private static void ZiDingYiY() //自定义Y
        {
            if (SendDeveloperPlayerControl("customy", GetSelectedTargetToken(), humanID == 0 ? allZiDingYiY : human.GetExt().ZiDingYiY))
            {
                return;
            }

            if (NetGame.isServer)
            {
                if (!UI_GongNeng.Y_KaiGuan)
                {

                    UI_GongNeng.Y_KaiGuan = true;
                    UI_GongNeng.YXiTong();
                }

                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().ZiDingYiY = allZiDingYiY;
                    }
                    Chat.TiShi($"所有玩家 的 自定义Y 已 {(allZiDingYiY ? "打开" : "关闭")}");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().ZiDingYiY ? "打开" : "关闭")}了 {human.player.host.name} 的自定义Y");
                }

            }
        }
        private static void WuJiaSi()//无假死
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.wujiasi_KaiGuan)
                {
                    UI_GongNeng.wujiasi_KaiGuan = true;
                    UI_GongNeng.WuJiaSi();
                }

                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().wujiasi = allwujiasi;
                    }
                    Chat.TiShi($"所有玩家 的 无假死 已 {(allwujiasi ? "打开" : "关闭")}");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().wujiasi ? "打开" : "关闭")}了 {human.player.host.name} 的无假死");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("wujiasi"), GetSelectedTargetToken());
            }
        }

        private static void ZiDongShenShou()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human target = Human.all[i];
                        if (target == null)
                        {
                            continue;
                        }

                    target.GetExt().autoHandEnabled = allzidongshenshou;
                    if (allzidongshenshou)
                    {
                        AutomaticHand.Add(target);
                    }
                    else
                    {
                        AutomaticHand.Remove(target);
                    }
                }

                Chat.TiShi($"所有玩家 的 自动伸手 已 {(allzidongshenshou ? "打开" : "关闭")}");
            }
            else
            {
                if (human == null)
                {
                    return;
                }

                if (human.GetExt().autoHandEnabled)
                {
                    AutomaticHand.Add(human);
                }
                else
                {
                    AutomaticHand.Remove(human);
                }

                Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().autoHandEnabled ? "打开" : "关闭")}了 {human.player.host.name} 的自动伸手");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || (humanID != 0 && KeJiZiJi())))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("zidongshenshou"), GetSelectedTargetToken());
            }
        }

        private static void HeiZhuan()//黑砖
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().heizhuan = allheizhuan;
                    }
                    Chat.TiShi($"所有玩家 都被 {(allheizhuan ? "给了一块黑砖" : "送去医院，并无大碍")}");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().heizhuan ? "给了" : "好心将")} {human.player.host.name} {(human.GetExt().heizhuan ? "一块黑砖" : "送去医院，并无大碍")}");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("heizhuan"), GetSelectedTargetToken());
            }
        }
        private static void WuPengZhuang()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.wupengzhuang_KaiGuan)
                {
                    UI_GongNeng.wupengzhuang_KaiGuan = true;
                    UI_GongNeng.WuPengZhuang();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().wupengzhuang = allwupengzhuang;
                    }
                    Chat.TiShi($"所有玩家 的 无碰撞 已 {(allwupengzhuang ? "打开" : "关闭")}");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().wupengzhuang ? "打开" : "关闭")}了 {human.player.host.name} 的无碰撞");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("wupengzhuang"), GetSelectedTargetToken());
            }
        }
        public static void FeiTian()//飞天
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.feitianxitong_KaiGuan)
                {
                    UI_GongNeng.feitianxitong_KaiGuan = true;
                    UI_GongNeng.FeiTianXiTong();
                }

                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().feitian = allfeitian;
                        YxMod.SetFeiTian(Human.all[i]);
                        if (Human.all[i].GetExt().feitian)
                        {
                            Chat.TiShi(Human.all[i].player.host, "普通情况下是正常飞天。按住左键，W，空格，保持两秒，可进入超人状态。");
                        }
                    }
                    Chat.TiShi($"所有玩家 都 {(allfeitian ? "学会了" : "忘记了")} 飞天");
                }
                else
                {
                    YxMod.SetFeiTian(human);
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().feitian ? "赋予" : "取消了")} {human.player.host.name} 飞天能力");
                    if (human.GetExt().feitian)
                    {
                        Chat.TiShi(human.player.host, "普通情况下是正常飞天。按住左键，W，空格，保持两秒，可进入超人状态。");
                    }
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("feitian"), GetSelectedTargetToken());
            }
        }
        private static void ChaoRen()//超人
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.feitianxitong_KaiGuan)
                {
                    UI_GongNeng.feitianxitong_KaiGuan = true;
                    UI_GongNeng.FeiTianXiTong();
                }

                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().chaoren = allchaoren;
                    }
                    Chat.TiShi($"所有玩家 都 {(allchaoren ? "变成了 超人" : "恢复为人类")}");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().chaoren ? "赋予" : "取消了")} {human.player.host.name} 超人能力");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("chaoren"), GetSelectedTargetToken());
            }
        }
        private static void ShanXian()//闪现
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.shanxianxitong_KaiGuan)
                {
                    UI_GongNeng.shanxianxitong_KaiGuan = true;
                    UI_GongNeng.ShanXianXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().shanxian = allshanxian;
                    }
                    Chat.TiShi($"所有玩家 都 {(allshanxian ? "学会了" : "忘记了")} 闪现");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().shanxian ? "赋予" : "取消了")} {human.player.host.name} 闪现能力");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("shanxian"), GetSelectedTargetToken());
            }
        }

        private static void DongJie()//冻结
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }

                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                    
                        Human.all[i].GetExt().dongjie = alldongjie;
                        YxMod.DongJie(Human.all[i]);
                    }
                    Chat.TiShi($"所有玩家 都被 {(alldongjie ? "冻结" : "解冻")} 了");
                }
                else
                {
                    YxMod.DongJie(human);
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} 把 {human.player.host.name} {(human.GetExt().dongjie ? "冻结了" : "解冻了")}");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("dongjie"), GetSelectedTargetToken());
            }
        }
        private static void ShiTing()//时停
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().shiting = allshiting;
                        YxMod.ShiTing(Human.all[i], allshiting);
                    }
                    Chat.TiShi($"所有玩家 的 时停 已 {(allshiting ? "开启" : "关闭")}");
                }
                else
                {
                    YxMod.ShiTing(human, human.GetExt().shiting);
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().shiting ? "开启" : "关闭")}了 {human.player.host.name} 的时停");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("shiting"), GetSelectedTargetToken());
            }
        }
        private static void ShiTingGuanXing()//时停惯性
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().shiting_guanxing = human.GetExt().shiting_guanxing;
                    }
                    Chat.TiShi($"所有玩家 的 时停惯性 已 {(human.GetExt().shiting_guanxing ? "开启" : "关闭")}");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().shiting_guanxing ? "开启" : "关闭")}了 {human.player.host.name} 的时停惯性");
                }
            }
        }
        private static void BanShen()//半身不遂
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }

                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().banshen = allbanshen;
                        YxMod.BanShen(Human.all[i]);
                    }
                    Chat.TiShi($"所有玩家 都 {(allbanshen ? "学会" : "忘记")} 了 半身不遂");
                }
                else
                {
                    YxMod.BanShen(human);
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().banshen ? "赋予了" : "取消了")} {human.player.host.name} 半身不遂");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("banshen"), GetSelectedTargetToken());
            }
        }

        private static void BengDi()//蹦迪
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {

                        Human.all[i].GetExt().bengdi = allbengdi;
                        YxMod.BengDi(Human.all[i]);
                    }
                    Chat.TiShi($"所有玩家 都 {(allbengdi ? "学会了" : "忘记了")} 蹦迪");
                }
                else
                {
                    YxMod.BengDi(human);
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().bengdi ? "赋予" : "取消了")} {human.player.host.name} 蹦迪能力");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("bengdi"), GetSelectedTargetToken());
            }
        }
        private static void SanJiTiao()//三级跳
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().sanjitiao = allsanjitiao;
                    }
                    Chat.TiShi($"所有玩家 都 {(allsanjitiao ? "学会了" : "忘记了")} 三级跳");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().sanjitiao ? "赋予" : "取消了")} {human.player.host.name} 三级跳能力");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("sanjitiao"), GetSelectedTargetToken());
            }
        }
        private static void WuXianTiao()//无限跳
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().wuxiantiao = allwuxiantiao;
                    }
                    Chat.TiShi($"所有玩家 都 {(allwuxiantiao ? "学会了" : "忘记了")} 无限跳");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().wuxiantiao ? "赋予" : "取消了")} {human.player.host.name} 无限跳能力");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("wuxiantiao"), GetSelectedTargetToken());
            }
        }
        private static void ChaoJiShanXian()//超级闪现
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().chaojishanxian = allchaojishanxian;
                    }
                    Chat.TiShi($"所有玩家 都 {(allchaojishanxian ? "学会了" : "忘记了")} 超级闪现");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().chaojishanxian ? "赋予" : "取消了")} {human.player.host.name} 超级闪现能力");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("chaojishanxian"), GetSelectedTargetToken());
            }
        }

        private static void IceSkate()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    foreach (Human target in Human.all)
                    {
                        PlayerIceSkate.SetEnabled(target, allIceSkate);
                    }
                    Chat.TiShi($"所有玩家 {(allIceSkate ? "开启了" : "关闭了")} 滑冰");
                }
                else
                {
                    PlayerIceSkate.SetEnabled(human, human.GetExt().iceSkate);
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} 为 {human.player.host.name} {(human.GetExt().iceSkate ? "开启了" : "关闭了")} 滑冰");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("huabing"), GetSelectedTargetToken());
            }
        }

        private static void WallRun()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().wallrun = allwallrun;
                    }
                    Chat.TiShi($"所有玩家 都 {(allwallrun ? "学会了" : "忘记了")} 轻功");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().wallrun ? "教会了" : "废除了")} {human.player.host.name} 轻功");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("wallrun"), GetSelectedTargetToken());
            }
        }

        private static void HeatVision()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().heatVision = allHeatVision;
                    }
                    Chat.TiShi($"所有玩家 都 {(allHeatVision ? "学会了" : "忘记了")} 电眼逼人");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().heatVision ? "赋予" : "取消了")} {human.player.host.name} 电眼逼人");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("heatVision"), GetSelectedTargetToken());
            }
        }

        private static void Webs()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().webs = allWebs;
                    }
                    Chat.TiShi($"所有玩家 都 {(allWebs ? "变成蜘蛛侠" : "恢复常人")}");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} 将 {human.player.host.name} {(human.GetExt().webs ? "变成蜘蛛侠" : "恢复常人")}");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("webs"), GetSelectedTargetToken());
            }
        }

        private static void Flips()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().flips = allFlips;
                    }
                    Chat.TiShi($"所有玩家 都 {(allFlips ? "学会" : "忘记")} 空翻");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().flips ? "教会了" : "废除了")} {human.player.host.name} 空翻");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("flips"), GetSelectedTargetToken());
            }
        }

        private static void ControlSword()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().controlSword = allControlSword;
                    }
                    Chat.TiShi($"所有玩家 都 {(allControlSword ? "学会" : "忘记")} 御剑飞行");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().controlSword ? "教会了" : "废除了")} {human.player.host.name} 御剑飞行");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("controlSword"), GetSelectedTargetToken());
            }
        }

        private static void DianTun()//电臀
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }

                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().diantun = alldiantun;
                        YxMod.DianTun(Human.all[i]);
                    }
                    Chat.TiShi($"所有玩家 都 {(alldiantun ? "学会了" : "忘记了")} 电臀");
                }
                else
                {
                    YxMod.DianTun(human);
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().diantun ? "赋予" : "取消了")} {human.player.host.name} 电臀能力");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("diantun"), GetSelectedTargetToken());
            }
        }
        private static void QiQiu()//气球
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {

                        Human.all[i].GetExt().qiqiu = allqiqiu;
                        YxMod.QiQiu(Human.all[i]);
                    }
                    Chat.TiShi($"所有玩家 都 {(allqiqiu ? "变成了 气球" : "恢复了")}");
                }
                else
                {
                    YxMod.QiQiu(human);
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} 把 {human.player.host.name} {(human.GetExt().qiqiu ? "变成了气球" : "恢复正常")}");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("qiqiu"), GetSelectedTargetToken());
            }
        }
        private static void QiQiuXiFa()//气球戏法
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().qiqiuxifa = allqiqiuxifa;
                    }
                    Chat.TiShi($"所有玩家 都 {(allqiqiuxifa ? "学会了" : "忘记了")} 左键抓住物品可以起飞的气球戏法");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().qiqiuxifa ? "赋予" : "取消了")} {human.player.host.name} 左键抓住物品可以起飞的气球戏法能力");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("qiqiuxifa"), GetSelectedTargetToken());
            }
        }
        private static void DaoLi()//倒立
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().daoli = alldaoli;
                        YxMod.DaoLi(Human.all[i]);
                    }
                    Chat.TiShi($"所有玩家 都 {(alldaoli ? "学会了" : "忘记了")} 双手抓地使用倒立");
                }
                else
                {
                    YxMod.DaoLi(human);
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().daoli ? "赋予" : "取消了")} {human.player.host.name} 双手抓地使用倒立能力");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("daoli"), GetSelectedTargetToken());
            }
        }
        private static void ZhuanQuan()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().zhuanquan = allzhuanquan;
                    }
                    Chat.TiShi($"所有玩家 都 {(allzhuanquan ? "学会了" : "忘记了")} 按住空格可以转圈圈");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().zhuanquan ? "赋予" : "取消了")} {human.player.host.name} 按住空格可以转圈圈能力");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("zhuanquan"), GetSelectedTargetToken());
            }
        }
        private static void TuoLuo()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().tuoluo = alltuoluo;
                    }
                    Chat.TiShi($"所有玩家 都 {(alltuoluo ? "变成了 小陀螺" : "恢复了")} ");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} 把 {human.player.host.name} {(human.GetExt().tuoluo ? "变成了小陀螺" : "恢复正常")}");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("tuoluo"), GetSelectedTargetToken());
            }
        }
        private static void KeTouGuai()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().ketouguai = allketouguai;
                    }
                    Chat.TiShi($"所有玩家 都 {(allketouguai ? "变成了 磕头怪" : "恢复了")}");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} 把 {human.player.host.name} {(human.GetExt().ketouguai ? "变成了磕头怪" : "恢复正常")}");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("ketouguai"), GetSelectedTargetToken());
            }
        }
        private static void TouZhuan180()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().touzhuan180 = alltouzhuan180;
                    }
                    Chat.TiShi($"所有玩家 都 {(alltouzhuan180 ? "头转了180度" : "恢复了")}");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} 把 {human.player.host.name} {(human.GetExt().touzhuan180 ? "头转了180度" : "恢复正常")}");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("touzhuan180"), GetSelectedTargetToken());
            }
        }
        private static void DiaoSiGui()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().diaosigui = alldiaosigui;
                        YxMod.DiaoSiGui(Human.all[i]);
                    }
                    Chat.TiShi($"所有玩家 都 {(alldiaosigui ? "变成了 吊死鬼" : "恢复了")}");
                }
                else
                {
                    YxMod.DiaoSiGui(human);
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} 把 {human.player.host.name} {(human.GetExt().diaosigui ? "变成了吊死鬼" : "恢复正常")}");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("diaosigui"), GetSelectedTargetToken());
            }
        }
        private static void PangXie()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().pangxie = allpangxie;
                    }
                    Chat.TiShi($"所有玩家 都 {(allpangxie ? "变成了 大闸蟹" : "恢复了")}");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} 把 {human.player.host.name} {(human.GetExt().pangxie ? "变成了大闸蟹" : "恢复正常")}");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("pangxie"), GetSelectedTargetToken());
            }
        }
        private static void ShouHua()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }

                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().shouhua = allshouhua;
                    }
                    Chat.TiShi($"所有玩家 都 {(allshouhua ? "手滑了！东西拿不稳" : "恢复了正常抓握")}");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} 让 {human.player.host.name} {(human.GetExt().shouhua ? "手滑啦！" : "重新稳住了")}");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("shouhua"), GetSelectedTargetToken());
            }
        }

        private static void QianShui()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().qianshui = allqianshui;
                    }
                    Chat.TiShi($"所有玩家 都 {(allqianshui ? "学会了" : "忘记了")} 潜水");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().qianshui ? "赋予" : "取消了")} {human.player.host.name} 潜水能力");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("qianshui"), GetSelectedTargetToken());
            }
        }
        private static void TuiQue()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }

                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().tuique = alltuique;
                        YxMod.TuiQue(Human.all[i]);
                    }
                    Chat.TiShi($"所有玩家 都 {(alltuique ? "瘸了一条腿" : "被治好了")}");
                }
                else
                {
                    YxMod.TuiQue(human);
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().tuique ? "打瘸了" : "治好了")} {human.player.host.name} 一条腿");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("tuique"), GetSelectedTargetToken());
            }
        }
        private static void TuiGuai()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().tuiguai = alltuiguai;
                        YxMod.TuiGuai(Human.all[i]);
                    }
                    Chat.TiShi($"所有玩家 都 {(alltuiguai ? "获得了" : "丢掉了")} 拐杖");
                }
                else
                {
                    YxMod.TuiGuai(human);
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().tuiguai ? "送给" : "收回了")} {human.player.host.name} 一支拐杖");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("tuiguai"), GetSelectedTargetToken());
            }
        }
        private static void ChaiChu()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().chaichu = allchaichu;
                        if (Human.all[i].GetExt().chaichu)
                        {
                            Chat.TiShi(Human.all[i].player.host, "开启拆除,左手抓住目标，即可拆卸。");
                        }
                    }
                    Chat.TiShi($"所有玩家 都 {(allchaichu ? "学会了" : "忘记了")} 拆除");
                }
                else
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().chaichu ? "赋予" : "取消了")} {human.player.host.name} 拆除能力");
                    if (human.GetExt().chaichu)
                    {
                        Chat.TiShi(human.player.host, "开启拆除,左手抓住目标，即可拆卸。");
                    }
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("chaichu"), GetSelectedTargetToken());
            }
        }
        private static void KongQiPao()//空气炮
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0)// 全员控制
                {
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().kongqipao = allkongqipao;
                        if (Human.all[i].GetExt().kongqipao)
                        {
                            Chat.TiShi(Human.all[i].player.host, "长按 鼠标左键 向前方打出空气炮，被击中的物体会被击飞。");
                        }
                    }
                    Chat.TiShi($"所有玩家 都 {(allkongqipao ? "获得了" : "丢掉了")} 空气炮");
                }
                else// 单个玩家控制
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().kongqipao ? "赋予" : "取消了")} {human.player.host.name} 空气炮能力");
                    if (human.GetExt().kongqipao)
                    {
                        Chat.TiShi(human.player.host, "长按 鼠标左键 向前方打出空气炮，被击中的物体会被击飞。");
                    }
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("kongqipao"), GetSelectedTargetToken());
            }
        }

        private static void chaojitiao()//超级跳
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                if (!UI_GongNeng.yulexitong_KaiGuan)
                {
                    UI_GongNeng.yulexitong_KaiGuan = true;
                    UI_GongNeng.YuLeXiTong();
                }
                if (humanID == 0) // 全员控制
                {
                    YxMod.SuperJumpEnabled = allchaojitiao; // 同步全局状态
                    for (int i = 0; i < Human.all.Count; i++)
                    {
                        Human.all[i].GetExt().chaojitiao = allchaojitiao;
                        YxMod.chaojitiao(Human.all[i]); // 为每个玩家应用超级跳效果
                    }
                    Chat.TiShi($"所有玩家 都 {(allchaojitiao ? "学会了" : "忘记了")} 超级跳");
                }
                else // 单个玩家控制
                {
                    Chat.TiShi($"玩家 {NetGame.instance.local.name} {(human.GetExt().chaojitiao ? "赋予" : "取消了")} {human.player.host.name} 超级跳能力");
                }
            }
            else if (NetGame.isClient && YxMod.YxModServer && (YxMod.KeJiQuanXian || KeJiZiJi()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("chaojitiao"), GetSelectedTargetToken());
            }
        }
        //public static void HuanFu(NetPlayer netPlayer, RagdollPresetMetadata skin)
        //{
        //    if (NetGame.instance == null || NetGame.instance.local == null)
        //    {
        //        Debug.LogError("[YxMod Skin Relay] HuanFu failed: NetGame.instance 或 local 为空");
        //        return;
        //    }
        //    if (netPlayer == null)
        //    {
        //        Chat.TiShi(NetGame.instance.local, "本地玩家未加载");
        //        return;
        //    }
        //    if (skin == null)
        //    {
        //        Chat.TiShi(NetGame.instance.local, "原皮肤未加载");
        //        return;
        //    }
        //    if (NetGame.isClient && !netPlayer.isLocalPlayer)
        //    {
        //        Chat.TiShi(NetGame.instance.local, "客机只能更换自己的皮肤");
        //        Debug.LogWarning($"[YxMod Skin Relay] 已拦截客机给非本地玩家换肤。targetSkinUserId={netPlayer.skinUserId}, targetLocalCoopIndex={netPlayer.localCoopIndex}");
        //        return;
        //    }

        //    byte[] array = skin.GetSerialized();
        //    netPlayer.skin = skin;
        //    netPlayer.ApplyPreset(skin, bake: false);

        //    NetStream netStream = NetGame.BeginMessage(NetMsgId.SendSkin);
        //    try
        //    {
        //        netStream.WriteNetId(netPlayer.localCoopIndex);
        //        netStream.Write(netPlayer.skinUserId);
        //        netStream.WriteArray(array, 32);

        //        if (NetGame.isClient)
        //        {
        //            NetGame.instance.SendReliableToServer(netStream);
        //            Debug.Log($"[YxMod Skin Relay] 客机已发送原版 SendSkin 到主机。targetSkinUserId={netPlayer.skinUserId}, targetLocalCoopIndex={netPlayer.localCoopIndex}, bytes={array.Length}");

        //            if (YxMod.YxModServer)
        //            {
        //                Chat.SendSkinRelayRequest(netPlayer, skin);
        //            }
        //            else
        //            {
        //                Debug.Log("[YxMod Skin Relay] 主机未安装 YxMod，跳过额外皮肤转发协议");
        //            }
        //        }
        //        else
        //        {
        //            int sentCount = 0;
        //            List<string> sentClients = new List<string>();
        //            for (int i = 0; i < NetGame.instance.readyclients.Count; i++)
        //            {
        //                NetHost netHost = NetGame.instance.readyclients[i];
        //                if (netHost == null || netHost == NetGame.instance.local)
        //                {
        //                    continue;
        //                }
        //                if (netHost.connection == null)
        //                {
        //                    Debug.LogWarning($"[YxMod Skin Relay] 主机换肤广播跳过 connection=null 的客户端：{netHost.name}(hostId={netHost.hostId})");
        //                    continue;
        //                }

        //                NetGame.instance.SendReliable(netHost, netStream);
        //                sentCount++;
        //                sentClients.Add($"{(string.IsNullOrEmpty(netHost.name) ? "<unnamed>" : netHost.name)}(hostId={netHost.hostId})");
        //            }

        //            Debug.Log($"[YxMod Skin Relay] 主机换肤已广播。targetSkinUserId={netPlayer.skinUserId}, targetLocalCoopIndex={netPlayer.localCoopIndex}, clients={sentCount}, clients=[{string.Join(", ", sentClients.ToArray())}]");
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        Debug.LogError($"[YxMod Skin Relay] HuanFu failed: {ex}");
        //        Chat.TiShi(NetGame.instance.local, "皮肤改变失败");
        //    }
        //    finally
        //    {
        //        if (netStream != null)
        //        {
        //            netStream = netStream.Release();
        //        }
        //    }
        //}
        public static void ArrangeAllHumansFacing(Human leader, bool announce = true)
        {
            List<Human> allHumans = Human.all;
            if (allHumans == null || leader == null) return;

            List<Human> followers = new List<Human>(allHumans);
            followers.Remove(leader);
            List<Vector3> formationOffsets = BuildPhotoFormationOffsets(leader, followers.Count);
            photoFormationActive = true;

            for (int i = 0; i < followers.Count; i++)
            {
                Human follower = followers[i];
                if (!follower.GetExt().ntp || follower.GetExt().ntp_human != leader)
                {
                    YxMod.SetGuaJian(leader, follower);
                }
                follower.GetExt().ntp_Offset = Vector3.zero;
                follower.GetExt().ntp_FormationOffset = formationOffsets[i];
                follower.GetExt().ntp_UseFormationOffset = true;
            }

            leader.GetExt().ntp_FormationOffset = Vector3.zero;
            leader.GetExt().ntp_UseFormationOffset = false;

            if (announce)
            {
                Chat.TiShi($"已按拍照模式 {photoMode} 完成站位，参照玩家编号 {photoLeaderHumanID}");
            }
        }
        private void SuoFang(Human human)
        {
            //if (suofang)
            {
                if (human.ragdoll.partLeftHand.sensor.grabBody != null)
                {

                    if (Input.GetAxis("Mouse ScrollWheel") < 0f)
                    {

                        Transform transform = human.ragdoll.partLeftHand.sensor.grabBody.transform;
                        transform.localScale = transform.localScale / 1.2f;
                        return;
                    }
                    if (Input.GetAxis("Mouse ScrollWheel") > 0f)
                    {
                        Transform transform2 = human.ragdoll.partLeftHand.sensor.grabBody.transform;
                        transform2.localScale = transform2.localScale * 1.2f;

                    }
                }
            }
        }
        public static void SetHumanScaleByPart(
            Human human,
            float? head = null,
            float? torso = null,
            float? leftArm = null,
            float? rightArm = null,
            float? leftLeg = null,
            float? rightLeg = null,
            float? ball = null)
        {
            if (human == null) return;
            var ext = human.GetExt();

            // 头
            if (head.HasValue)
            {
                ext.scaleHead = head.Value;
                human.ragdoll.partHead.transform.localScale = Vector3.one * head.Value;
            }

            // 躯干
            if (torso.HasValue)
            {
                ext.scaleTorso = torso.Value;
                human.ragdoll.partChest.transform.localScale = Vector3.one * torso.Value;
                human.ragdoll.partWaist.transform.localScale = Vector3.one * torso.Value;
                human.ragdoll.partHips.transform.localScale = Vector3.one * torso.Value;
            }

            // 左手
            if (leftArm.HasValue)
            {
                ext.scaleLeftArm = leftArm.Value;
                human.ragdoll.partLeftArm.transform.localScale = Vector3.one * leftArm.Value;
                human.ragdoll.partLeftForearm.transform.localScale = Vector3.one * leftArm.Value;
                human.ragdoll.partLeftHand.transform.localScale = Vector3.one * leftArm.Value;
            }

            // 右手
            if (rightArm.HasValue)
            {
                ext.scaleRightArm = rightArm.Value;
                human.ragdoll.partRightArm.transform.localScale = Vector3.one * rightArm.Value;
                human.ragdoll.partRightForearm.transform.localScale = Vector3.one * rightArm.Value;
                human.ragdoll.partRightHand.transform.localScale = Vector3.one * rightArm.Value;
            }

            // 左腿
            if (leftLeg.HasValue)
            {
                ext.scaleLeftLeg = leftLeg.Value;
                human.ragdoll.partLeftThigh.transform.localScale = Vector3.one * leftLeg.Value;
                human.ragdoll.partLeftLeg.transform.localScale = Vector3.one * leftLeg.Value;
                human.ragdoll.partLeftFoot.transform.localScale = Vector3.one * leftLeg.Value;
            }

            // 右腿
            if (rightLeg.HasValue)
            {
                ext.scaleRightLeg = rightLeg.Value;
                human.ragdoll.partRightThigh.transform.localScale = Vector3.one * rightLeg.Value;
                human.ragdoll.partRightLeg.transform.localScale = Vector3.one * rightLeg.Value;
                human.ragdoll.partRightFoot.transform.localScale = Vector3.one * rightLeg.Value;
            }

            // 球
            if (ball.HasValue)
            {
                ext.scaleBall = ball.Value;
                human.ragdoll.partBall.transform.localScale = Vector3.one * ball.Value;
            }

            BodyScaleVisual.Sync(human);
        }

        private static string BuildHumanScaleMessage(Human human)
        {
            var ext = human.GetExt();
            return $"{human.player.host.hostId};{ext.scaleHead}|{ext.scaleTorso}|{ext.scaleLeftArm}|{ext.scaleRightArm}|{ext.scaleLeftLeg}|{ext.scaleRightLeg}|{ext.scaleBall}";
        }

        public static void SyncCurrentScaleStatesToClient(NetHost client)
        {
            if (!NetGame.isServer || client == null ||
                !client.players.Any(p => p.human != null && p.human.GetExt().isClient))
            {
                return;
            }

            // 握手确认装有 Mod 后，只向这个新客机补发当前仍生效的变形。
            foreach (NetPlayer player in NetGame.instance.players)
            {
                Human human = player.human;
                if (human == null) continue;
                var ext = human.GetExt();
                if (ext.scaleHead == 1f && ext.scaleTorso == 1f &&
                    ext.scaleLeftArm == 1f && ext.scaleRightArm == 1f &&
                    ext.scaleLeftLeg == 1f && ext.scaleRightLeg == 1f && ext.scaleBall == 1f)
                {
                    continue;
                }

                Chat.SendYxModMsgServer(client, Chat.YxModMsgStr("scale"), BuildHumanScaleMessage(human));
            }
        }

        internal static void ScaleSync(Human human,
    float? head = null, float? torso = null, float? leftArm = null, float? rightArm = null,
    float? leftLeg = null, float? rightLeg = null, float? ball = null)
        {
            // 先本地应用一次（所有情况都需要）
            UI_WanJia.SetHumanScaleByPart(human,
                head ?? human.GetExt().scaleHead,
                torso ?? human.GetExt().scaleTorso,
                leftArm ?? human.GetExt().scaleLeftArm,
                rightArm ?? human.GetExt().scaleRightArm,
                leftLeg ?? human.GetExt().scaleLeftLeg,
                rightLeg ?? human.GetExt().scaleRightLeg,
                ball ?? human.GetExt().scaleBall);

            BodyScaleSync.Publish(human);

            // 主机 → 广播
            if (NetGame.isServer)
            {
                string msg = BuildHumanScaleMessage(human);
                foreach (var host in NetGame.instance.readyclients)
                {
                    if (host.players.Count > 0)
                    {
                        Human h = host.players[0].human;
                        if (h != null && h.GetExt().isClient) // 只发给装了 Mod 的
                        {
                            Chat.SendYxModMsgServer(host, Chat.YxModMsgStr("scale"), msg);
                        }
                    }
                }
            }
            // 客机 → 请求主机转发
            else if (NetGame.isClient && YxMod.YxModServer &&
                (YxMod.KeJiQuanXian || human.player?.host == NetGame.instance.local || IsDeveloperClient()))
            {
                Chat.SendYxModMsgClient(Chat.YxModMsgStr("scale"), BuildHumanScaleMessage(human));
            }
        }

        public static void DebugHumanRigidbodySync(Human human)
        {
            if (human == null || human.ragdoll == null)
            {
                UnityEngine.Debug.Log("Human 或 ragdoll 为 null");
                return;
            }

            void PrintPart(string name, HumanSegment segment)
            {
                if (segment == null)
                {
                    UnityEngine.Debug.Log($"{name}: segment is null");
                    return;
                }

                Rigidbody rb = segment.rigidbody;
                NetBody netBody = rb.GetComponent<NetBody>();
                string sync = netBody != null ? netBody.syncLocalScale.ToString() : "NetBody missing";

                UnityEngine.Debug.Log($"{name}: Rigidbody = {(rb != null ? "存在" : "null")}, syncLocalScale = {sync}");
            }

            PrintPart("Head", human.ragdoll.partHead);
            PrintPart("Chest", human.ragdoll.partChest);
            PrintPart("Waist", human.ragdoll.partWaist);
            PrintPart("Hips", human.ragdoll.partHips);

            PrintPart("LeftArm", human.ragdoll.partLeftArm);
            PrintPart("LeftForearm", human.ragdoll.partLeftForearm);
            PrintPart("LeftHand", human.ragdoll.partLeftHand);

            PrintPart("RightArm", human.ragdoll.partRightArm);
            PrintPart("RightForearm", human.ragdoll.partRightForearm);
            PrintPart("RightHand", human.ragdoll.partRightHand);

            PrintPart("LeftThigh", human.ragdoll.partLeftThigh);
            PrintPart("LeftLeg", human.ragdoll.partLeftLeg);
            PrintPart("LeftFoot", human.ragdoll.partLeftFoot);

            PrintPart("RightThigh", human.ragdoll.partRightThigh);
            PrintPart("RightLeg", human.ragdoll.partRightLeg);
            PrintPart("RightFoot", human.ragdoll.partRightFoot);

            PrintPart("Ball", human.ragdoll.partBall);
        }

    }
}
