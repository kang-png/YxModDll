using System;
using System.Collections.Generic;
using System.Globalization;
using HumanAPI;
using Multiplayer;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    /// <summary>
    /// 拳击大赛和踢腿大赛的主机侧规则。
    /// 两个比赛共用计分和击倒流程，但攻击判定完全分开，同一时间只运行一个模式。
    /// </summary>
    internal static class BoxingGame
    {
        internal enum MatchMode
        {
            None,
            Boxing,
            Kicking
        }

        private const int DefaultWinningScore = 10;
        private const float PunchHitDistanceSqr = 0.115f;
        private const float KickHitDistanceSqr = 0.20f;
        private const float HitLockDuration = 1f;
        private const float DeathWaitTimeout = 7f;

        private static readonly List<Human> participants = new List<Human>();
        private static NetGame hookedNetGame;
        private static MatchMode activeMode = MatchMode.None;
        private static bool matchEnding;
        private static int winningScore = DefaultWinningScore;

        internal static void SyncEnabledFromSettings()
        {
            if (UI_SheZhi.quanjiDasai_KaiGuan && UI_SheZhi.tituiDasai_KaiGuan)
            {
                UI_SheZhi.tituiDasai_KaiGuan = false;
            }

            MatchMode requestedMode = GetRequestedMode();
            bool needsHostHook = NetGame.isServer || NetGame.isLocal;
            if (requestedMode != activeMode || (requestedMode != MatchMode.None && needsHostHook && hookedNetGame == null))
            {
                StopMatch();
                if (requestedMode != MatchMode.None)
                {
                    StartMatch(requestedMode);
                }
            }
            else if (requestedMode != MatchMode.None)
            {
                EnsureUpdateHook();
            }
        }

        internal static void EnsureUpdateHook()
        {
            if (activeMode == MatchMode.None || NetGame.instance == null || (!NetGame.isServer && !NetGame.isLocal))
            {
                return;
            }

            if (hookedNetGame == NetGame.instance)
            {
                return;
            }

            if (hookedNetGame != null)
            {
                hookedNetGame.preUpdate -= Refresh;
            }

            hookedNetGame = NetGame.instance;
            hookedNetGame.preUpdate += Refresh;
        }

        internal static bool TryHandleCommand(string msg, NetHost netHost, Human human)
        {
            string command = (msg ?? string.Empty).Trim();
            if (command == "比赛比分" || command == "比分" || command == "score")
            {
                HandleScoreCommand(netHost);
                return true;
            }

            if (command == "拳击大赛" || command.StartsWith("拳击大赛 ", StringComparison.Ordinal))
            {
                HandleMatchCommand(command, netHost, MatchMode.Boxing, "拳击大赛");
                return true;
            }

            if (command == "踢腿大赛" || command.StartsWith("踢腿大赛 ", StringComparison.Ordinal))
            {
                HandleMatchCommand(command, netHost, MatchMode.Kicking, "踢腿大赛");
                return true;
            }

            if (command == "拳击" || command == "enquanji" || command.StartsWith("enquanji ", StringComparison.Ordinal))
            {
                HandleJoinCommand(command, netHost, human, MatchMode.Boxing, "拳击", "enquanji");
                return true;
            }

            if (command == "踢腿" || command == "entitui" || command.StartsWith("entitui ", StringComparison.Ordinal))
            {
                HandleJoinCommand(command, netHost, human, MatchMode.Kicking, "踢腿", "entitui");
                return true;
            }

            return false;
        }

        private static void HandleScoreCommand(NetHost requestHost)
        {
            SyncEnabledFromSettings();
            if (activeMode == MatchMode.None)
            {
                NotifyPlayer(requestHost, "当前没有进行中的比赛");
                return;
            }

            CleanupParticipants();
            if (participants.Count == 0)
            {
                NotifyPlayer(requestHost, $"{GetModeName(activeMode)}还没有参赛者");
                return;
            }

            List<string> scores = new List<string>(participants.Count);
            for (int i = 0; i < participants.Count; i++)
            {
                Human participant = participants[i];
                scores.Add($"{GetPlayerName(participant)} {participant.GetExt().boxingScore}分");
            }

            NotifyPlayer(
                requestHost,
                $"{GetModeName(activeMode)}比分（{winningScore}分获胜）：{string.Join("，", scores)}");
        }

        private static MatchMode GetRequestedMode()
        {
            if (UI_SheZhi.quanjiDasai_KaiGuan)
            {
                return MatchMode.Boxing;
            }

            if (UI_SheZhi.tituiDasai_KaiGuan)
            {
                return MatchMode.Kicking;
            }

            return MatchMode.None;
        }

        private static void HandleMatchCommand(string command, NetHost netHost, MatchMode mode, string commandName)
        {
            if (!IsHost(netHost))
            {
                NotifyPlayer(netHost, "只有房主可以开关比赛或修改获胜分数");
                return;
            }

            string argument = command.Length > commandName.Length
                ? command.Substring(commandName.Length).Trim()
                : string.Empty;
            if (!string.IsNullOrEmpty(argument))
            {
                if (!int.TryParse(argument, NumberStyles.Integer, CultureInfo.InvariantCulture, out int score))
                {
                    NotifyPlayer(netHost, $"格式：{commandName}，或“{commandName} 10”设置获胜分数");
                    return;
                }

                winningScore = Mathf.Clamp(score, 1, 1000);
                Chat.TiShi($"{GetModeName(mode)}获胜分数已设置为 {winningScore} 分", TiShiMsgId.GongNengBianGeng);
                return;
            }

            bool enabled = !IsModeSettingEnabled(mode);
            SetModeSetting(mode, enabled);
            Chat.TiShi(
                enabled
                    ? $"{GetModeName(mode)}已打开，输入“{GetJoinCommand(mode)}”加入比赛"
                    : $"{GetModeName(mode)}已关闭",
                TiShiMsgId.GongNengBianGeng);
        }

        private static void HandleJoinCommand(
            string command,
            NetHost requestHost,
            Human currentHuman,
            MatchMode mode,
            string joinCommand,
            string indexedCommand)
        {
            SyncEnabledFromSettings();
            if (activeMode == MatchMode.None)
            {
                NotifyPlayer(requestHost, $"{GetModeName(mode)}未开启");
                return;
            }

            if (activeMode != mode)
            {
                NotifyPlayer(requestHost, $"当前开启的是{GetModeName(activeMode)}，请输入“{GetJoinCommand(activeMode)}”加入");
                return;
            }

            Human target = currentHuman;
            string indexedPrefix = indexedCommand + " ";
            if (command.StartsWith(indexedPrefix, StringComparison.Ordinal))
            {
                string argument = command.Substring(indexedPrefix.Length).Trim();
                if (!int.TryParse(argument, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
                    || index < 1
                    || Human.all == null
                    || index > Human.all.Count)
                {
                    NotifyPlayer(requestHost, $"格式：{joinCommand}，或“{indexedCommand} 玩家序号”");
                    return;
                }

                target = Human.all[index - 1];
            }

            if (target == null)
            {
                NotifyPlayer(requestHost, "找不到要加入比赛的玩家");
                return;
            }

            CleanupParticipants();
            ToggleParticipant(target);
        }

        private static void SetModeSetting(MatchMode mode, bool enabled)
        {
            if (mode == MatchMode.Boxing)
            {
                UI_SheZhi.quanjiDasai_KaiGuan = enabled;
                if (enabled)
                {
                    UI_SheZhi.tituiDasai_KaiGuan = false;
                }
            }
            else if (mode == MatchMode.Kicking)
            {
                UI_SheZhi.tituiDasai_KaiGuan = enabled;
                if (enabled)
                {
                    UI_SheZhi.quanjiDasai_KaiGuan = false;
                }
            }

            SyncEnabledFromSettings();
        }

        private static bool IsModeSettingEnabled(MatchMode mode)
        {
            return mode == MatchMode.Boxing
                ? UI_SheZhi.quanjiDasai_KaiGuan
                : UI_SheZhi.tituiDasai_KaiGuan;
        }

        private static void StartMatch(MatchMode mode)
        {
            activeMode = mode;
            matchEnding = false;
            EnsureUpdateHook();
        }

        private static void StopMatch()
        {
            activeMode = MatchMode.None;
            matchEnding = false;
            if (hookedNetGame != null)
            {
                hookedNetGame.preUpdate -= Refresh;
                hookedNetGame = null;
            }

            if (Human.all != null)
            {
                foreach (Human human in Human.all)
                {
                    ClearParticipantState(human);
                }
            }
            participants.Clear();
        }

        private static void ToggleParticipant(Human human)
        {
            if (participants.Contains(human))
            {
                participants.Remove(human);
                ClearParticipantState(human);
                Chat.TiShi($"{GetPlayerName(human)} 退出{GetModeName(activeMode)}", TiShiMsgId.Join);
                return;
            }

            HumanStateExt ext = human.GetExt();
            ext.boxingParticipant = true;
            ext.boxingScore = 0;
            ext.boxingHitLockTime = 0f;
            ext.boxingAttackTime = 0f;
            ext.boxingWaitingForDeath = false;
            ext.boxingWaitingForDeathTime = 0f;
            ext.boxingBeatBy = null;
            if (activeMode == MatchMode.Kicking)
            {
                ext.boxingPreviousNumY = ext.numY;
                ext.boxingNumYOverridden = true;
                ext.numY = 4;
            }
            participants.Add(human);
            Chat.TiShi(
                $"{GetPlayerName(human)} 加入{GetModeName(activeMode)}，当前参赛人数：{participants.Count}",
                TiShiMsgId.Join);
        }

        /// <summary>
        /// 把拳击参赛者接入原有的自动收臂动作循环。
        /// 踢腿比赛保留原有的 Y 键触发逻辑，只在加入时临时切换到 Y4。
        /// </summary>
        internal static bool TryApplyAutomaticMode(Human human)
        {
            if (human == null || activeMode != MatchMode.Boxing)
            {
                return false;
            }

            HumanStateExt ext = human.GetExt();
            if (!ext.boxingParticipant)
            {
                return false;
            }

            if (!CanAttack(human))
            {
                ClearAttackState(ext);
                return true;
            }

            if (activeMode == MatchMode.Boxing)
            {
                ext.titui = false;
                ext.yititui = false;
                ext.tituiRepeatTimer = 0f;
                ext.quanji = true;
            }
            return true;
        }

        private static void Refresh()
        {
            if (activeMode == MatchMode.None || (!NetGame.isServer && !NetGame.isLocal))
            {
                return;
            }

            CleanupParticipants();
            float deltaTime = Time.deltaTime > 0f ? Time.deltaTime : 0.02f;
            for (int i = 0; i < participants.Count; i++)
            {
                UpdateParticipant(participants[i], deltaTime);
            }

            if (matchEnding)
            {
                FinishMatch();
                return;
            }

            if (participants.Count < 2)
            {
                return;
            }

            for (int targetIndex = 0; targetIndex < participants.Count; targetIndex++)
            {
                Human target = participants[targetIndex];
                HumanStateExt targetExt = target.GetExt();
                if (!CanBeHit(target) || targetExt.boxingHitLockTime > 0f)
                {
                    continue;
                }

                for (int attackerIndex = 0; attackerIndex < participants.Count; attackerIndex++)
                {
                    Human attacker = participants[attackerIndex];
                    if (attacker == target || !CanAttack(attacker))
                    {
                        continue;
                    }

                    if (!TryGetHitType(attacker, target, out bool uppercut))
                    {
                        continue;
                    }

                    RegisterHit(attacker, target, uppercut);
                    break;
                }

                if (matchEnding)
                {
                    break;
                }
            }

            if (matchEnding)
            {
                FinishMatch();
            }
        }

        private static void UpdateParticipant(Human human, float deltaTime)
        {
            if (human == null)
            {
                return;
            }

            HumanStateExt ext = human.GetExt();
            ApplyBoxingControls(human);
            ext.boxingHitLockTime = Mathf.Max(0f, ext.boxingHitLockTime - deltaTime);

            float extend = Mathf.Max(human.controls.leftExtend, human.controls.rightExtend);
            if (extend > 0f)
            {
                ext.boxingAttackTime = Mathf.Min(2f, ext.boxingAttackTime + deltaTime);
            }
            else
            {
                ext.boxingAttackTime = 0f;
            }

            if (!ext.boxingWaitingForDeath)
            {
                return;
            }

            ext.boxingWaitingForDeathTime += deltaTime;
            if (human.state == HumanState.Spawning && ext.boxingBeatBy != null)
            {
                Human winner = ext.boxingBeatBy;
                ext.boxingWaitingForDeath = false;
                ext.boxingWaitingForDeathTime = 0f;
                ext.boxingBeatBy = null;
                AddScore(winner, 1);
                Chat.TiShi(
                    $"{GetPlayerName(winner)} 通过击杀 {GetPlayerName(human)} 再获得一分，当前总分：{winner.GetExt().boxingScore}",
                    TiShiMsgId.XiTongTiShi);
                return;
            }

            if (ext.boxingWaitingForDeathTime > DeathWaitTimeout)
            {
                ext.boxingWaitingForDeath = false;
                ext.boxingWaitingForDeathTime = 0f;
                ext.boxingBeatBy = null;
            }
        }

        /// <summary>
        /// GoosMod 的拳击姿态做法：在 NetGame.preUpdate 阶段直接改写手臂伸展量，
        /// 让原版 Human/MotionControl 自己完成收臂和出拳，不与原版手部控制器抢写目标位置。
        /// </summary>
        private static void ApplyBoxingControls(Human human)
        {
            if (activeMode != MatchMode.Boxing || human == null)
            {
                return;
            }

            bool canRaiseArms = human.state == HumanState.Climb
                || human.state == HumanState.Idle
                || human.state == HumanState.Jump
                || human.state == HumanState.Slide
                || human.state == HumanState.Walk;

            human.controls.leftExtend = human.controls.leftGrab
                ? 1f
                : (canRaiseArms ? 0.3f : 0f);
            human.controls.rightExtend = human.controls.rightGrab
                ? 1f
                : (canRaiseArms ? 0.3f : 0f);
        }

        private static bool CanAttack(Human human)
        {
            return human != null
                && human.ragdoll != null
                && human.state != HumanState.Dead
                && human.state != HumanState.Spawning
                && human.state != HumanState.Unconscious;
        }

        private static bool CanBeHit(Human human)
        {
            return CanAttack(human);
        }

        private static bool TryGetHitType(Human attacker, Human target, out bool uppercut)
        {
            uppercut = false;
            HumanStateExt attackerExt = attacker.GetExt();

            if (activeMode == MatchMode.Boxing)
            {
                bool punchActive = attackerExt.chuquan
                    || attackerExt.quanji
                    || (attackerExt.boxingAttackTime > 0.25f && attackerExt.boxingAttackTime < 0.8f);
                if (!punchActive)
                {
                    return false;
                }

                Transform targetHead = target.ragdoll.partHead.transform;
                if (!IsNear(targetHead, attacker.ragdoll.partLeftHand.transform, PunchHitDistanceSqr)
                    && !IsNear(targetHead, attacker.ragdoll.partRightHand.transform, PunchHitDistanceSqr))
                {
                    return false;
                }

                uppercut = attacker.controls.targetPitchAngle < -70f;
                return true;
            }

            if (activeMode == MatchMode.Kicking)
            {
                bool kickActive = attackerExt.titui
                    || (attackerExt.numY == 4 && attacker.controls.unconscious);
                if (!kickActive)
                {
                    return false;
                }

                Transform targetChest = target.ragdoll.partChest.transform;
                Transform targetHips = target.ragdoll.partHips.transform;
                return IsNear(targetChest, attacker.ragdoll.partLeftFoot.transform, KickHitDistanceSqr)
                    || IsNear(targetChest, attacker.ragdoll.partRightFoot.transform, KickHitDistanceSqr)
                    || IsNear(targetHips, attacker.ragdoll.partLeftFoot.transform, KickHitDistanceSqr)
                    || IsNear(targetHips, attacker.ragdoll.partRightFoot.transform, KickHitDistanceSqr);
            }

            return false;
        }

        /// <summary>
        /// 踢腿的实际碰撞由 CollisionSensor 提供，这条路径比每帧比较脚和身体位置更可靠。
        /// 返回 true 表示比赛已经处理了这次碰撞，调用方不再重复施加普通击飞力。
        /// </summary>
        internal static bool TryRegisterKickCollision(Human attacker, Human target)
        {
            if (matchEnding
                || activeMode != MatchMode.Kicking
                || attacker == null
                || target == null
                || attacker == target
                || !participants.Contains(attacker)
                || !participants.Contains(target)
                || !CanAttack(attacker)
                || !CanBeHit(target))
            {
                return false;
            }

            HumanStateExt attackerExt = attacker.GetExt();
            bool kickActive = attackerExt.titui
                || (attackerExt.numY == 4 && attacker.controls.unconscious);
            if (!kickActive)
            {
                return false;
            }

            HumanStateExt targetExt = target.GetExt();
            if (targetExt.boxingHitLockTime > 0f || targetExt.boxingWaitingForDeath)
            {
                return false;
            }

            RegisterHit(attacker, target, false);
            return true;
        }

        private static bool IsNear(Transform first, Transform second, float distanceSqr)
        {
            return first != null && second != null && (first.position - second.position).sqrMagnitude < distanceSqr;
        }

        private static void RegisterHit(Human attacker, Human target, bool uppercut)
        {
            HumanStateExt targetExt = target.GetExt();
            targetExt.boxingHitLockTime = HitLockDuration;
            targetExt.boxingWaitingForDeath = true;
            targetExt.boxingWaitingForDeathTime = 0f;
            targetExt.boxingBeatBy = attacker;

            bool critical = UnityEngine.Random.Range(0, 4) == 3;
            int score = critical ? 2 : 1;
            AddScore(attacker, score);
            ApplyForce(attacker, target, critical, activeMode == MatchMode.Kicking, uppercut);

            string action = activeMode == MatchMode.Kicking
                ? "踢腿"
                : (uppercut ? "一记上勾拳" : "拳击");
            string message = critical
                ? $"{GetPlayerName(attacker)} 打出会心一击！{action}击飞 {GetPlayerName(target)}，加两分！当前总分：{attacker.GetExt().boxingScore}"
                : $"{GetPlayerName(attacker)} {action}击飞 {GetPlayerName(target)}，获得一分。当前总分：{attacker.GetExt().boxingScore}";
            Chat.TiShi(message, TiShiMsgId.XiTongTiShi);
        }

        private static void AddScore(Human human, int score)
        {
            if (human == null || !participants.Contains(human))
            {
                return;
            }

            HumanStateExt ext = human.GetExt();
            ext.boxingScore += score;
            if (ext.boxingScore < winningScore)
            {
                return;
            }

            Chat.TiShi($"{GetModeName(activeMode)}已结束", TiShiMsgId.GongNengBianGeng);
            Chat.TiShi($"冠军获得者是：{GetPlayerName(human)}！", TiShiMsgId.JinPaiTiShi);
            matchEnding = true;
        }

        private static void ApplyForce(Human attacker, Human target, bool critical, bool kick, bool uppercut)
        {
            float multiplier = critical ? 20f : 1f;
            Vector3 force;
            if (kick)
            {
                Vector3 direction = Quaternion.Euler(attacker.controls.targetPitchAngle, attacker.controls.targetYawAngle, 0f) * Vector3.forward;
                force = direction * 60f + Vector3.up * 30f + attacker.controls.walkDirection * 15f;
            }
            else if (uppercut)
            {
                Vector3 direction = Quaternion.Euler(attacker.controls.targetPitchAngle, attacker.controls.targetYawAngle, 0f) * Vector3.forward;
                force = direction * 50f + Vector3.up * 15f + attacker.controls.walkDirection * 10f;
            }
            else
            {
                force = Vector3.up * 100f + attacker.controls.walkDirection * 10f;
            }

            force *= multiplier;
            Rigidbody[] rigidbodies = target.rigidbodies;
            for (int i = 0; i < rigidbodies.Length; i++)
            {
                if (rigidbodies[i] != null)
                {
                    rigidbodies[i].AddForce(force, ForceMode.Impulse);
                }
            }

            target.MakeUnconscious();
        }

        private static void CleanupParticipants()
        {
            for (int i = participants.Count - 1; i >= 0; i--)
            {
                Human human = participants[i];
                if (human == null || !IsPresent(human))
                {
                    ClearParticipantState(human);
                    participants.RemoveAt(i);
                }
            }
        }

        private static bool IsPresent(Human candidate)
        {
            if (candidate == null || Human.all == null)
            {
                return false;
            }

            for (int i = 0; i < Human.all.Count; i++)
            {
                if (Human.all[i] == candidate)
                {
                    return true;
                }
            }

            return false;
        }

        private static void ClearParticipantState(Human human)
        {
            if (human == null)
            {
                return;
            }

            HumanStateExt ext = human.GetExt();
            bool wasParticipant = ext.boxingParticipant;
            ext.boxingParticipant = false;
            ext.boxingScore = 0;
            ext.boxingHitLockTime = 0f;
            ext.boxingAttackTime = 0f;
            if (wasParticipant)
            {
                ClearAttackState(ext);
            }
            if (ext.boxingNumYOverridden)
            {
                ext.numY = ext.boxingPreviousNumY;
                ext.boxingPreviousNumY = 0;
                ext.boxingNumYOverridden = false;
            }
            ext.boxingWaitingForDeath = false;
            ext.boxingWaitingForDeathTime = 0f;
            ext.boxingBeatBy = null;
        }

        private static void ClearAttackState(HumanStateExt ext)
        {
            ext.quanji = false;
            ext.chuquan = false;
            ext.titui = false;
            ext.yititui = false;
            ext.tituiRepeatTimer = 0f;
        }

        private static void FinishMatch()
        {
            StopMatch();
            UI_SheZhi.quanjiDasai_KaiGuan = false;
            UI_SheZhi.tituiDasai_KaiGuan = false;
        }

        private static string GetModeName(MatchMode mode)
        {
            return mode == MatchMode.Kicking ? "踢腿大赛" : "拳击大赛";
        }

        private static string GetJoinCommand(MatchMode mode)
        {
            return mode == MatchMode.Kicking ? "踢腿" : "拳击";
        }

        private static bool IsHost(NetHost netHost)
        {
            return NetGame.instance != null && (NetGame.isLocal || netHost == NetGame.instance.local);
        }

        private static void NotifyPlayer(NetHost netHost, string message)
        {
            if (netHost != null)
            {
                Chat.TiShi(netHost, message);
            }
            else
            {
                Chat.TiShi(message, TiShiMsgId.Null);
            }
        }

        private static string GetPlayerName(Human human)
        {
            if (human == null)
            {
                return "未知玩家";
            }

            if (human.player != null && human.player.host != null && !string.IsNullOrEmpty(human.player.host.name))
            {
                return human.player.host.name;
            }

            return human.name;
        }
    }
}
