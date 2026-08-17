using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using YxModDll.Patches;

namespace YxModDll.Mod
{
    public class HideAndSeekChange : MonoBehaviour
    {
        public static bool hideAndSeekMod; //躲猫猫游戏模式开关

        public static int allPlayerNum = 0; //房间总人数
        public static int currentPlayerNum = 0; //加入游戏的人数

        public static Human zhuaHuman; // 找人
        public static Human firstBeiZhuaHuman; //第一个被抓
        public static List<Human> humans; //参加游戏的所有人

        public static bool trueHideAndSeekFlag; //躲猫猫实际玩法开关

        public static bool hideOrSeek = true; //躲藏还是找人（true 躲，false 藏）

        public static float hideAllDuration = 60f; //躲藏总时间
        public static float seekAllDuration = 300f; //找人总时间
        public static float timer = 0f; //计时时间
        public static float intervalTimer = 0f; //间隔计时

        // 触发标记，防止重复触发
        public static bool halfTimeTriggered = false;
        public static bool lastTenSecondsStarted = false;

        public static bool isNext = false; //是否下一回合

        public static Vector3 seekPosition;

        private static readonly HashSet<Human> acknowledgedHumans = new HashSet<Human>();
        private static bool waitingForStart;

        public static void StartGamePre()
        {
            YxMod.IsHideAndSeek = true;
            if (YxMod.IsHideAndSeek && UI_CaiDan.ZhenJiaTiChu)
            {
                UI_CaiDan.ZhenJiaTiChu = false;
                UI_CaiDan.ZhenJiaTiChu_Mod();
            }
            List<Human> liveHumans = GetLiveHumans();
            allPlayerNum = liveHumans.Count;
            currentPlayerNum = 0;
            acknowledgedHumans.Clear();
            humans = new List<Human>(liveHumans);
            waitingForStart = true;
            //foreach (Human human in Human.all)
            //{
            //    if (human != null && human.player != null)
            //    {
            //        Chat.SendYxModMsgServer(human.player.host, Chat.YxModMsgStr("hideandseek"), "1");
            //    }
            //}

            for (int i = 0; i < liveHumans.Count; i++)
            {
                Human human = liveHumans[i];
                human.GetExt().isHideAndSeek = true;
                if (i != 0)
                {
                    if (human.player != null && human.player.host != null)
                    {
                        Chat.SendYxModMsgServer(human.player.host, Chat.YxModMsgStr("hideandseek"), "1");
                    }
                }
                else
                {
                    acknowledgedHumans.Add(human);
                }
            }

            currentPlayerNum = acknowledgedHumans.Count;
            TryStartGame();
        }

        public static void StartGame()
        {
            RefreshHumans();
            if (humans == null || humans.Count == 0)
            {
                waitingForStart = false;
                return;
            }

            waitingForStart = false;
            int zhuaHumanNum = Chat._random.Next(0, humans.Count);
            Debug.Log($"随机数： {zhuaHumanNum}，总人数： {humans.Count}");
            zhuaHuman = humans[zhuaHumanNum];
            trueHideAndSeekFlag = true;
            timer = 0f;
            zhuaHuman.GetExt().heizhuan = true;
            zhuaHuman.GetExt().isSeek = true;
            zhuaHuman.GetExt().hideAndSeekScore = 0;
            List<Human> hideHumans = humans.Where(h => !h.GetExt().isSeek).ToList();
            foreach (Human human in hideHumans)
            {
                human.GetExt().hideAndSeekScore = hideHumans.Count;
            }
            Game.instance.RestartLevel();
            Game.instance.Resume();
            zhuaHuman.transform.position = seekPosition;
            Chat.TiShi($"随机抽中 寻找者： {zhuaHuman.player.host.name}", TiShiMsgId.XiTongTiShi);
            Chat.TiShi($"躲藏时间为 {hideAllDuration} 秒，赶快躲起来！");
        }

        public static bool IsHasHide()
        {
            RefreshHumans();
            return humans != null && humans.Any(h => h != null && !h.GetExt().isSeek);
        }

        public static void SetSeekPosition()
        {
            List<Human> liveHumans = GetLiveHumans();
            if (liveHumans.Count > 0)
            {
                seekPosition = liveHumans[0].transform.position + new Vector3(0, 0.3f, 0);
            }
        }

        public static void OnParticipantStateChanged(Human human, bool participating)
        {
            if (human == null)
            {
                return;
            }

            HumanStateExt ext = human.GetExt();
            if (ext == null)
            {
                return;
            }

            ext.isHideAndSeek = participating;
            if (participating)
            {
                if (humans == null)
                {
                    humans = new List<Human>();
                }
                if (!humans.Contains(human))
                {
                    humans.Add(human);
                }

                if (waitingForStart)
                {
                    acknowledgedHumans.Add(human);
                    currentPlayerNum = acknowledgedHumans.Count;
                    TryStartGame();
                }
            }
            else
            {
                humans?.Remove(human);
                acknowledgedHumans.Remove(human);
                if (waitingForStart)
                {
                    currentPlayerNum = acknowledgedHumans.Count;
                }
                if (zhuaHuman == human)
                {
                    zhuaHuman = null;
                }
                if (firstBeiZhuaHuman == human)
                {
                    firstBeiZhuaHuman = null;
                }
            }
        }

        private static List<Human> GetLiveHumans()
        {
            if (Human.all == null)
            {
                return new List<Human>();
            }

            return Human.all.Where(IsLiveHuman).ToList();
        }

        private static bool IsLiveHuman(Human human)
        {
            return human != null;
        }

        private static void RefreshHumans()
        {
            List<Human> currentHumans = GetLiveHumans()
                .Where(h => h.GetExt() != null && h.GetExt().isHideAndSeek)
                .ToList();

            if (humans == null)
            {
                humans = new List<Human>();
            }

            humans.RemoveAll(h => !IsLiveHuman(h) || !currentHumans.Contains(h));
            foreach (Human human in currentHumans)
            {
                if (!humans.Contains(human))
                {
                    humans.Add(human);
                }
            }

            if (firstBeiZhuaHuman != null && !humans.Contains(firstBeiZhuaHuman))
            {
                firstBeiZhuaHuman = null;
            }
            if (zhuaHuman != null && !humans.Contains(zhuaHuman))
            {
                zhuaHuman = null;
            }

            if (waitingForStart)
            {
                acknowledgedHumans.RemoveWhere(h => !currentHumans.Contains(h));
                allPlayerNum = currentHumans.Count;
                currentPlayerNum = acknowledgedHumans.Count;
            }
        }

        private static void TryStartGame()
        {
            if (hideAndSeekMod && waitingForStart && !trueHideAndSeekFlag && !isNext &&
                allPlayerNum > 0 && currentPlayerNum >= allPlayerNum)
            {
                StartGame();
            }
        }

        private static bool EnsureCurrentSeeker()
        {
            RefreshHumans();
            if (humans == null || humans.Count == 0)
            {
                zhuaHuman = null;
                firstBeiZhuaHuman = null;
                return false;
            }

            if (zhuaHuman != null && humans.Contains(zhuaHuman))
            {
                return true;
            }

            zhuaHuman = humans.FirstOrDefault(h => h != null && h.GetExt().isSeek) ?? humans[0];
            zhuaHuman.GetExt().isSeek = true;
            zhuaHuman.GetExt().heizhuan = hideOrSeek;
            return true;
        }

        private static void StartNextRound()
        {
            if (!EnsureCurrentSeeker())
            {
                isNext = false;
                trueHideAndSeekFlag = false;
                return;
            }

            Game.instance.RestartLevel();
            Game.instance.Resume();
            zhuaHuman.GetExt().heizhuan = true;
            zhuaHuman.transform.position = seekPosition;
            Chat.TiShi($"新的寻找者： {zhuaHuman.player.host.name}", TiShiMsgId.XiTongTiShi);
            Chat.TiShi($"躲藏时间为 {hideAllDuration} 秒，赶快躲起来！");
            trueHideAndSeekFlag = true;
            hideOrSeek = true;
            intervalTimer = 0f;
            timer = 0f;
            isNext = false;
        }

        public void Update()
        {
            if (waitingForStart)
            {
                RefreshHumans();
                TryStartGame();
            }

            if (trueHideAndSeekFlag)
            {
                if (!EnsureCurrentSeeker())
                {
                    trueHideAndSeekFlag = false;
                    isNext = false;
                    return;
                }

                if (hideOrSeek)
                {
                    float remainingTime = hideAllDuration - timer;

                    timer += Time.deltaTime;
                    intervalTimer += Time.deltaTime;
                    if (!halfTimeTriggered && timer >= hideAllDuration / 2f)
                    {
                        Chat.TiShi($"躲藏时间剩余： {Mathf.RoundToInt(hideAllDuration / 2f)} 秒", TiShiMsgId.XiTongTiShi);
                        halfTimeTriggered = true;
                        intervalTimer = 0f;
                    }
                    if (!lastTenSecondsStarted && remainingTime <= 10f)
                    {
                        Chat.TiShi($"躲藏时间剩余： {10} 秒", TiShiMsgId.XiTongTiShi);
                        lastTenSecondsStarted = true;
                        intervalTimer = 0f;
                    }
                    if (lastTenSecondsStarted)
                    {
                        // 每秒触发一次
                        if (intervalTimer >= 1f)
                        {
                            Chat.TiShi($"躲藏时间剩余： {Mathf.RoundToInt(remainingTime)} 秒", TiShiMsgId.XiTongTiShi);
                            intervalTimer = 0f;
                        }
                    }

                    if (timer >= hideAllDuration)
                    {
                        Chat.TiShi($"躲藏时间结束，寻找者出动！！！", TiShiMsgId.XiTongTiShi);
                        Chat.TiShi($"寻找时间开始，时长为 {Mathf.RoundToInt(seekAllDuration)} 秒", TiShiMsgId.XiTongTiShi);
                        hideOrSeek = false;
                        intervalTimer = 0f;
                        timer = 0f;
                        zhuaHuman.GetExt().heizhuan = false;
                        halfTimeTriggered = false;
                        lastTenSecondsStarted = false;
                    }
                }
                else
                {
                    float remainingTime = seekAllDuration - timer;

                    timer += Time.deltaTime;
                    intervalTimer += Time.deltaTime;

                    if (intervalTimer >= 60f)
                    {
                        Chat.TiShi($"寻找时间剩余： {Mathf.RoundToInt(remainingTime)} 秒", TiShiMsgId.XiTongTiShi);
                        List<Human> hideHumans = Human.all.Where(h => h.GetExt().isHideAndSeek && !h.GetExt().isSeek).ToList();
                        string playerNames = string.Join("，", hideHumans.Select(h => h.player.host.name));
                        Chat.TiShi($"剩余幸存者名单：{playerNames}");
                        intervalTimer = 0f;
                    }
                    if (timer >= seekAllDuration)
                    {
                        Chat.TiShi($"寻找时间结束，躲藏者胜利，游戏结算！！！", TiShiMsgId.XiTongTiShi);
                        List<Human> hideHumans = Human.all.Where(h => h.GetExt().isHideAndSeek && !h.GetExt().isSeek).ToList();
                        Settlement();
                    }
                }
            }

            if (isNext)
            {
                if (!EnsureCurrentSeeker())
                {
                    isNext = false;
                    return;
                }

                float remainingTime = 10f - timer;

                timer += Time.deltaTime;
                intervalTimer += Time.deltaTime;
                if (intervalTimer >= 1f)
                {
                    Chat.TiShi($"距离下回合开始还剩： {Mathf.RoundToInt(remainingTime)} 秒", TiShiMsgId.XiTongTiShi);
                    intervalTimer = 0f;
                }
                if (timer >= 10f)
                {
                    StartNextRound();
                }
            }
        }

        public static void Settlement()
        {
            RefreshHumans();
            if (humans == null || humans.Count == 0)
            {
                trueHideAndSeekFlag = false;
                isNext = false;
                return;
            }

            intervalTimer = 0f;
            timer = 0f;
            trueHideAndSeekFlag = false;
            List<Human> topThree = humans
                                        .Where(IsLiveHuman)
                                        .OrderByDescending(h => h.GetExt().hideAndSeekScore)
                                        .Take(3)
                                        .ToList();

            for (int i = 0; i < topThree.Count; i++)
            {
                if (i == 0)
                {
                    Chat.TiShi($"冠军 {topThree[i].player.host.name} 分数 {topThree[i].GetExt().hideAndSeekScore}", TiShiMsgId.JinPaiTiShi);
                }
                else if (i == 1)
                {
                    Chat.TiShi($"亚军 {topThree[i].player.host.name} 分数 {topThree[i].GetExt().hideAndSeekScore}", TiShiMsgId.YinPaiTiShi);
                }
                else
                {
                    Chat.TiShi($"季军 {topThree[i].player.host.name} 分数 {topThree[i].GetExt().hideAndSeekScore}", TiShiMsgId.TongPaiTiShi);

                }
            }

            Chat.TiShi($"10 秒后开启下一回合", TiShiMsgId.XiTongTiShi);
            Human previousSeeker = zhuaHuman != null && humans.Contains(zhuaHuman) ? zhuaHuman : null;
            bool previousSeekerWasDouble = previousSeeker != null && previousSeeker.GetExt().isDoubleSeek;
            List<Human> liveHumans = GetLiveHumans();
            for (int i = 0; i < liveHumans.Count; i++)
            {
                Human human = liveHumans[i];
                human.GetExt().isSeek = false;
                human.GetExt().dongjie = false;
                if (human.GetExt().becomePosition != Vector3.zero)
                {
                    human.transform.position = human.GetExt().becomePosition;
                    human.GetExt().becomePosition = Vector3.zero;
                }
                if (i != 0)
                {
                    Chat.SendYxModMsgServer(human.player.host, Chat.YxModMsgStr("hideandseekChangeFalse"), "1");
                }
                else
                {
                    WutiChange.CleanUp();
                }
            }
            YxMod.wutiHuman.Clear();

            Human nextSeeker = firstBeiZhuaHuman != null && humans.Contains(firstBeiZhuaHuman)
                ? firstBeiZhuaHuman
                : null;
            if (nextSeeker != null)
            {
                if (previousSeeker != null && previousSeekerWasDouble)
                {
                    previousSeeker.GetExt().isDoubleSeek = false;
                }
            }
            else if (previousSeeker != null && !previousSeekerWasDouble)
            {
                nextSeeker = previousSeeker;
                nextSeeker.GetExt().isDoubleSeek = true;
            }
            else
            {
                if (previousSeekerWasDouble && previousSeeker != null)
                {
                    Chat.TiShi($"玩家：{previousSeeker.player.host.name}，连续两回合没抓到人，太惨了！！！");
                }
                Chat.TiShi($"开始随机抽取新的寻找者！");
                int zhuaHumanNum = Chat._random.Next(0, humans.Count);
                Debug.Log($"随机数： {zhuaHumanNum}，总人数： {humans.Count}");
                nextSeeker = humans[zhuaHumanNum];
                Chat.TiShi($"随机抽中 寻找者： {nextSeeker.player.host.name}", TiShiMsgId.XiTongTiShi);
            }

            if (previousSeeker != null && previousSeekerWasDouble && nextSeeker != previousSeeker)
            {
                previousSeeker.GetExt().isDoubleSeek = false;
            }
            zhuaHuman = nextSeeker;
            firstBeiZhuaHuman = null;
            zhuaHuman.GetExt().isSeek = true;
            zhuaHuman.GetExt().hideAndSeekScore = 0;

            List<Human> hideHumans = humans.Where(h => !h.GetExt().isSeek).ToList();
            foreach (Human human in hideHumans)
            {
                human.GetExt().hideAndSeekScore = hideHumans.Count;
            }
            isNext = true;

        }

        public static void CloseGame()
        {
            allPlayerNum = 0;
            currentPlayerNum = 0;
            zhuaHuman = null;
            humans = null;
            firstBeiZhuaHuman = null;
            timer = 0f;
            intervalTimer = 0f;
            hideOrSeek = true;
            trueHideAndSeekFlag = false;
            halfTimeTriggered = false;
            lastTenSecondsStarted = false;
            YxMod.IsHideAndSeek = false;
            isNext = false;
            waitingForStart = false;
            acknowledgedHumans.Clear();
            YxMod.wutiHuman.Clear();
            //foreach (Human human in Human.all)
            //{
            //    if (human != null && human.player != null)
            //    {
            //        Chat.SendYxModMsgServer(human.player.host, Chat.YxModMsgStr("hideandseek"), "0");
            //    }
            //}
            List<Human> liveHumans = GetLiveHumans();
            for (int i = 0; i < liveHumans.Count; i++)
            {
                Human human = liveHumans[i];
                human.GetExt().heizhuan = false;
                human.GetExt().isSeek = false;
                human.GetExt().isDoubleSeek = false;
                human.GetExt().dongjie = false;
                human.GetExt().becomePosition = Vector3.zero;
                if (i != 0)
                {
                    if (human.player != null && human.player.host != null)
                    {
                        Chat.SendYxModMsgServer(human.player.host, Chat.YxModMsgStr("hideandseek"), "0");
                    }
                    human.GetExt().isHideAndSeek = false;
                    if (human.player != null && human.player.host != null)
                    {
                        Chat.SendYxModMsgServer(human.player.host, Chat.YxModMsgStr("hideandseekChangeFalse"), "1");
                    }
                }
                else
                {
                    human.GetExt().isHideAndSeek = false;
                    WutiChange.CleanUp();
                }
            }
            Game.instance.RestartLevel();
            Game.instance.Resume();
        }
    }
}
