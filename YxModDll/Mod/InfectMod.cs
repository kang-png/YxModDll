using HarmonyLib;
using Multiplayer;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using YxModDll.Mod;

namespace YxModDll
{
    public class InfectMod : MonoBehaviour
    {
        public InfectState state;

        public int countDown;

        public float countTime;

        public int minutes;

        public float skillTime;

        public List<GameObject> iceObjects = new List<GameObject>();

        public InfectState oldState;

        public Dictionary<SkillType, string> skillNames;

        public Dictionary<SkillType, float> skillTimes;

        public Dictionary<Human, byte[]> skins = new Dictionary<Human, byte[]>();
        private bool forceSkillGrantRequested;
        private bool clearCooldownRequested;

        public void Start()
        {
            this.state = InfectState.None;
            this.minutes = 5;
            this.skillNames = new Dictionary<SkillType, string>
            {
                {
                    SkillType.BounceJump,
                    "弹射跳跃"
                },
                {
                    SkillType.ControlVirus,
                    "控制病毒"
                },
                {
                    SkillType.Fly,
                    "飞天"
                },
                {
                    SkillType.FreezeEnemy,
                    "冻结异类"
                },
                {
                    SkillType.GravityDisturb,
                    "重力干扰"
                },
                {
                    SkillType.IceHand,
                    "寒冰掌"
                },
                {
                    SkillType.LightJump,
                    "轻盈跳跃"
                },
                {
                    SkillType.MirrorControl,
                    "镜像控制"
                },
                {
                    SkillType.UnicornArm,
                    "麒麟臂"
                },
                {
                    SkillType.FallDreamland,
                    "坠入幻境"
                }
            };
            this.skillTimes = new Dictionary<SkillType, float>
            {
                {
                    SkillType.BounceJump,
                    5f
                },
                {
                    SkillType.ControlVirus,
                    3f
                },
                {
                    SkillType.Fly,
                    5f
                },
                {
                    SkillType.FreezeEnemy,
                    2f
                },
                {
                    SkillType.GravityDisturb,
                    5f
                },
                {
                    SkillType.IceHand,
                    3f
                },
                {
                    SkillType.LightJump,
                    8f
                },
                {
                    SkillType.MirrorControl,
                    3f
                },
                {
                    SkillType.UnicornArm,
                    10f
                },
                {
                    SkillType.FallDreamland,
                    3f
                }
            };
        }

        public void StartInfect()
        {
            this.InfectHuman(Human.all[UnityEngine.Random.Range(0, Human.all.Count)], true);
            this.countDown = this.minutes;
            this.countTime = 60f;
            this.skillTime = UnityEngine.Random.value * 30f + 30f;
            foreach (Human human in Human.all)
            {
                base.StartCoroutine(this.GetSkill(human));
            }
            this.state = InfectState.Playing;
        }

        public IEnumerator GetSkill(Human human)
        {
            yield return new WaitForSeconds(10f);
            for (; ; )
            {
                yield return new WaitForSeconds(10f);
                bool flag = (double)UnityEngine.Random.value < 0.2;
                if (flag)
                {
                    Skill skill = new Skill((SkillType)UnityEngine.Random.Range(0, Enum.GetValues(typeof(SkillType)).Length), human);
                    YxMod.humans[human].skills.Add(skill);
                    string text = "您已获得技能 " + this.skillNames[skill.type] + "，当前技能：</color>";
                    int num;
                    for (int i = 0; i < Math.Min(6, YxMod.humans[human].skills.Count); i = num + 1)
                    {
                        text += string.Format("{0}.{1} ", i + 1, this.skillNames[YxMod.humans[human].skills[i].type]);
                        num = i;
                    }
                    text += "<color=#000000>";
                    Chat.TiShi(human.player.host, text);
                    skill = null;
                    text = null;
                }
            }
        }

        private void Update()
        {
            if (this.state != InfectState.Playing)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.J))
            {
                this.forceSkillGrantRequested = true;
            }

            if (Input.GetKeyDown(KeyCode.K))
            {
                this.clearCooldownRequested = true;
            }
        }

        public void FixedUpdate()
        {
            bool forceSkillGrant = this.forceSkillGrantRequested;
            bool clearCooldown = this.clearCooldownRequested;
            this.forceSkillGrantRequested = false;
            this.clearCooldownRequested = false;

            bool flag = this.state == InfectState.Starting;
            if (flag)
            {
                this.countTime -= Time.fixedDeltaTime;
                bool flag2 = this.countTime <= 0f;
                if (flag2)
                {
                    this.countTime = 1f;
                    this.countDown--;
                    bool flag3 = this.countDown <= 0;
                    if (flag3)
                    {
                        this.state = InfectState.Playing;
                        this.StartInfect();
                        return;
                    }
                    Chat.TiShi(string.Format("距离游戏开始还有{0}秒", this.countDown), TiShiMsgId.HongSeTiShi);
                }
            }
            else
            {
                bool flag4 = this.state == InfectState.Playing;
                if (flag4)
                {
                    this.countTime -= Time.fixedDeltaTime;
                    this.skillTime -= Time.fixedDeltaTime;
                    bool flag5 = this.countTime <= 0f;
                    if (flag5)
                    {
                        this.countTime = 60f;
                        this.countDown--;
                        bool flag6 = this.countDown <= 0;
                        if (flag6)
                        {
                            this.state = InfectState.Win;
                            Chat.TiShi($"幸存者胜利！", TiShiMsgId.HongSeTiShi);
                        }
                        else
                        {
                            Chat.TiShi($"{string.Format("还剩{0}分钟后结束游戏！", this.countDown)}", TiShiMsgId.HongSeTiShi);
                            List<Human> list = new List<Human>();
                            string text = "";
                            foreach (Human human in Human.all)
                            {
                                bool flag7 = !YxMod.humans[human].infected;
                                if (flag7)
                                {
                                    list.Add(human);
                                    text = text + human.player.host.name + " ";
                                }
                            }
                            Chat.TiShi($"{string.Format("当前存活者{0}名：", list.Count)}", TiShiMsgId.HongSeTiShi);
                            Chat.TiShi($"{text}");
                        }
                    }

                    bool flag8 = this.skillTime <= 0f || forceSkillGrant;
                    if (flag8)
                    {
                        Human human2 = Human.all[UnityEngine.Random.Range(0, Human.all.Count)];
                        Skill skill = new Skill((SkillType)UnityEngine.Random.Range(0, Enum.GetValues(typeof(SkillType)).Length), human2);
                        YxMod.humans[human2].skills.Add(skill);
                        string text2 = "您已获得技能 " + this.skillNames[skill.type] + "，当前技能：</color>";
                        for (int i = 0; i < YxMod.humans[human2].skills.Count; i++)
                        {
                            text2 += string.Format("{0}.{1} ", i + 1, this.skillNames[YxMod.humans[human2].skills[i].type]);
                        }
                        text2 += "<color=#000000>";
                        Chat.TiShi(human2.player.host, text2);
                        this.skillTime = UnityEngine.Random.value * 30f + 30f;
                    }
                    for (int j = 0; j < Human.all.Count; j++)
                    {
                        Human human3 = Human.all[j];
                        bool flag9 = YxMod.humans[human3].cd > 0f;
                        if (flag9)
                        {
                            YxMod.humans[human3].cd -= Time.fixedDeltaTime;
                            bool keyDown = clearCooldown;
                            if (keyDown)
                            {
                                YxMod.humans[human3].cd = 0f;
                            }
                            bool flag10 = YxMod.humans[human3].cd <= 0f;
                            if (flag10)
                            {
                                Chat.TiShi(human3.player.host, "冷却完成！");
                            }
                        }
                        bool flag11 = human3.grabbedByHuman != null && YxMod.humans[human3.grabbedByHuman].infected && !YxMod.humans[human3].infected;
                        if (flag11)
                        {
                            this.InfectHuman(human3, false);
                        }
                        bool flag12 = YxMod.humans[human3].eState == 0 && human3.controls.shootingFirework;
                        if (flag12)
                        {
                            YxMod.humans[human3].eState = 1;
                        }
                        else
                        {
                            bool flag13 = YxMod.humans[human3].eState == 1 && human3.controls.shootingFirework;
                            if (flag13)
                            {
                                YxMod.humans[human3].eTime += Time.fixedDeltaTime;
                            }
                        }
                        bool flag14 = YxMod.humans[human3].eState == 1 && YxMod.humans[human3].eTime >= 2f;
                        if (flag14)
                        {
                            YxMod.humans[human3].eState = 2;
                            bool flag15 = YxMod.humans[human3].skills.Count > 0;
                            if (flag15)
                            {
                                Chat.TiShi(human3.player.host, string.Format("您已丢弃技能{0}！", this.skillNames[YxMod.humans[human3].skills[0].type]));
                                YxMod.humans[human3].skills.RemoveAt(0);
                            }
                        }
                        else
                        {
                            bool flag16 = YxMod.humans[human3].eState == 1 && !human3.controls.shootingFirework;
                            if (flag16)
                            {
                                YxMod.humans[human3].eState = 0;
                                YxMod.humans[human3].eTime = 0f;
                                bool flag17 = YxMod.humans[human3].skills.Count > 0;
                                if (flag17)
                                {
                                    Skill skill2 = YxMod.humans[human3].skills[0];
                                    bool flag18 = YxMod.humans[human3].cd <= 0f;
                                    if (flag18)
                                    {
                                        bool flag19 = this.HandleSkill(human3, skill2.type);
                                        if (flag19)
                                        {
                                            YxMod.humans[human3].cd = (float)(20 + this.minutes);
                                            skill2.time = this.skillTimes[skill2.type];
                                            Chat.TiShi(string.Format("<color={0}>{1}</color>使用了技能{2}！持续时间{3}秒", new object[]
                                            {
                                                YxMod.humans[human3].infected ? "#FF0000" : "#00FFFF",
                                                human3.player.host.name,
                                                this.skillNames[skill2.type],
                                                (int)this.skillTimes[skill2.type]
                                            }), TiShiMsgId.HongSeTiShi);
                                        }
                                        else
                                        {
                                            Chat.TiShi(human3.player.host, string.Format("您的技能{0}使用失败！", this.skillNames[skill2.type]));
                                        }
                                    }
                                }
                            }
                        }
                        bool flag20 = YxMod.humans[human3].eState == 2 && !human3.controls.shootingFirework;
                        if (flag20)
                        {
                            YxMod.humans[human3].eState = 0;
                            YxMod.humans[human3].eTime = 0f;
                        }
                    }
                    List<Skill> allSkills = InfectMod.AllSkills;
                    for (int k = 0; k < allSkills.Count; k++)
                    {
                        Skill skill3 = allSkills[k];
                        bool flag21 = skill3.time > 0f;
                        if (flag21)
                        {
                            skill3.time -= Time.fixedDeltaTime;
                            bool flag22 = skill3.time <= 0f;
                            if (flag22)
                            {
                                Chat.TiShi(skill3.human.player.host, string.Format("您的技能{0}使用完成开始冷却！", this.skillNames[skill3.type]));
                                YxMod.humans[skill3.human].skills.RemoveAt(0);
                            }
                        }
                    }
                }
            }
            bool flag23 = true;
            foreach (Human human4 in Human.all)
            {
                if (human4 == null)
                    continue;

                if (this.state != InfectState.None && human4.transform != null && human4.transform.position.y < -50f)
                {
                    Game.instance.Fall(human4, false, true);
                }

                if (!YxMod.humans.TryGetValue(human4, out var attr) || attr == null || !attr.infected)
                {
                    flag23 = false;
                }
            }
            bool flag26 = flag23 && this.state == InfectState.Playing;
            if (flag26)
            {
                this.state = InfectState.Lose;
                Chat.TiShi($"感染者胜利！", TiShiMsgId.HongSeTiShi);
            }
            this.UpdateSkill();
        }

        public void StopInfect()
        {
            base.StopAllCoroutines();
            foreach (GameObject gameObject in this.iceObjects)
            {
                bool flag = gameObject != null;
                if (flag)
                {
                    gameObject.GetComponent<Rigidbody>().isKinematic = false;
                }
            }
            this.iceObjects.Clear();
            foreach (Human human in Human.all)
            {
                YxMod.humans[human].infected = false;
                YxMod.humans[human].cd = 0f;
                YxMod.humans[human].skills.Clear();
                bool isServer = NetGame.isServer;
                if (isServer)
                {
                    //NetStream netStream = NetGame.BeginMessage(NetMsgId.SendSkin);
                    try
                    {
                        //byte[] array;
                        //bool flag2 = this.skins.TryGetValue(human, out array);
                        //if (flag2)
                        //{
                        //    netStream.WriteNetId(human.player.localCoopIndex);
                        //    netStream.Write(human.player.skinUserId);
                        //    netStream.WriteArray(array, 32);
                        //    human.player.ApplySkin(array);
                        //    foreach (NetPlayer netPlayer in NetGame.instance.players)
                        //    {
                        //        bool flag3 = netPlayer != Human.Localplayer.player;
                        //        if (flag3)
                        //        {
                        //            NetGame.instance.SendReliable(netPlayer.host, netStream);
                        //        }
                        //    }
                        //}
                    }
                    finally
                    {
                        //bool flag4 = netStream != null;
                        //if (flag4)
                        //{
                        //    netStream = netStream.Release();
                        //}
                    }
                }
            }
            this.skins.Clear();
            //Main.SendChatMessage_("病毒感染模式已关闭", "");
            Chat.TiShi($"病毒感染模式已关闭", TiShiMsgId.HongSeTiShi);
            this.state = InfectState.None;
            Game.instance.RestartLevel();
            Game.instance.Resume();
        }

        public void PreStartInfect()
        {
            this.countDown = 30;
            this.countTime = 0f;
            Game.instance.RestartLevel();
            Game.instance.Resume();
            foreach (Human human in Human.all)
            {
                bool flag = YxMod.humans[human].skills == null;
                if (flag)
                {
                    YxMod.humans[human].skills = new List<Skill>();
                }
                YxMod.humans[human].cd = 0f;
                bool flag2 = human.player.skin != null;
                if (flag2)
                {
                    this.skins[human] = human.player.skin.GetSerialized();
                }
            }
            this.state = InfectState.Starting;
            Chat.TiShi($"{string.Format("病毒感染模式已开启", this.minutes)}", TiShiMsgId.HongSeTiShi);
        }

        public static bool UsingSkill(Human human, SkillType skill)
        {
            return YxMod.humans[human].skills.Count > 0 && YxMod.humans[human].skills[0].type == skill && YxMod.humans[human].skills[0].time > 0f;
        }

        public static bool SkillActive(SkillType skill)
        {
            for (int i = 0; i < Human.all.Count; i++)
            {
                bool flag = YxMod.humans.ContainsKey(Human.all[i]) && YxMod.humans[Human.all[i]].skills.Count > 0 && YxMod.humans[Human.all[i]].skills[0].type == skill && YxMod.humans[Human.all[i]].skills[0].time > 0f;
                if (flag)
                {
                    return true;
                }
            }
            return false;
        }

        public void UpdateSkill()
        {
            bool flag = this.oldState == InfectState.None && this.state == InfectState.None;
            if (!flag)
            {
                Physics.gravity = new Vector3(0f, InfectMod.SkillActive(SkillType.GravityDisturb) ? -2f : -9.81f, 0f);
                bool flag2 = false;
                bool flag3 = false;
                foreach (Human human in Human.all)
                {
                    bool flag4 = InfectMod.UsingSkill(human, SkillType.FreezeEnemy);
                    if (flag4)
                    {
                        bool infected = YxMod.humans[human].infected;
                        if (infected)
                        {
                            flag2 = true;
                        }
                        else
                        {
                            flag3 = true;
                        }
                    }
                }
                foreach (Human human2 in Human.all)
                {
                    bool flag5 = InfectMod.UsingSkill(human2, SkillType.LightJump);
                    if (flag5)
                    {
                        human2.gameObject.GetComponent<Rigidbody>().AddForce(50f * Vector3.up, ForceMode.Acceleration);
                    }
                    human2.mass = (float)(InfectMod.UsingSkill(human2, SkillType.BounceJump) ? 300 : 104);
                    bool flag6 = (YxMod.humans[human2].infected && flag3) || (!YxMod.humans[human2].infected && flag2);
                    if (flag6)
                    {
                        human2.gameObject.GetComponent<Rigidbody>().isKinematic = true;
                    }
                    else
                    {
                        human2.gameObject.GetComponent<Rigidbody>().isKinematic = false;
                    }
                    bool flag7 = InfectMod.UsingSkill(human2, SkillType.UnicornArm);
                    if (flag7)
                    {
                        human2.motionControl2.hands.maxLiftForce = 10000f;
                        human2.motionControl2.hands.maxPushForce = 5000f;
                        Rigidbody grabBody = human2.ragdoll.partLeftHand.sensor.grabBody;
                        bool flag8 = grabBody != null;
                        if (flag8)
                        {
                            grabBody.isKinematic = false;
                            bool flag9 = grabBody.GetComponentInParent<Joint>() != null && grabBody.transform.root == Game.currentLevel.transform.root;
                            if (flag9)
                            {
                                UnityEngine.Object.Destroy(grabBody.GetComponentInParent<Joint>());
                            }
                        }
                        grabBody = human2.ragdoll.partRightHand.sensor.grabBody;
                        bool flag10 = grabBody != null;
                        if (flag10)
                        {
                            grabBody.isKinematic = false;
                            bool flag11 = grabBody.GetComponentInParent<Joint>() != null && grabBody.transform.root == Game.currentLevel.transform.root;
                            if (flag11)
                            {
                                UnityEngine.Object.Destroy(grabBody.GetComponentInParent<Joint>());
                            }
                        }
                    }
                    else
                    {
                        human2.motionControl2.hands.maxLiftForce = 500f;
                        human2.motionControl2.hands.maxPushForce = 250f;
                    }
                    bool flag12 = InfectMod.SkillActive(SkillType.MirrorControl);
                    if (flag12)
                    {
                        human2.controls.walkDirection = -human2.controls.walkDirection;
                    }
                }
                this.oldState = this.state;
            }
        }

        public unsafe bool HandleSkill(Human human, SkillType type)
        {
            bool result;
            switch (type)
            {
                case SkillType.GravityDisturb:
                case SkillType.MirrorControl:
                case SkillType.UnicornArm:
                case SkillType.FreezeEnemy:
                case SkillType.Fly:
                case SkillType.BounceJump:
                case SkillType.LightJump:
                    result = true;
                    break;
                case SkillType.IceHand:
                    {
                        GrabManager grabManager = Traverse.Create(human).Field("grabManager").GetValue<GrabManager>();
                        bool flag = grabManager.grabbedObjects.Count > 0;
                        if (flag)
                        {
                            Rigidbody component = grabManager.grabbedObjects[0].GetComponent<Rigidbody>();
                            while (component.transform.parent != null)
                            {
                                bool flag2 = component != null;
                                if (flag2)
                                {
                                    component.isKinematic = true;
                                    this.iceObjects.Add(grabManager.grabbedObjects[0]);
                                    return true;
                                }
                                component = component.transform.parent.gameObject.GetComponent<Rigidbody>();
                            }
                            result = false;
                        }
                        else
                        {
                            result = false;
                        }
                        break;
                    }
                case SkillType.ControlVirus:
                    {
                        bool infected = YxMod.humans[human].infected;
                        if (infected)
                        {
                            List<Human> list = new List<Human>();
                            for (int i = 0; i < Human.all.Count; i++)
                            {
                                bool flag3 = !YxMod.humans[Human.all[i]].infected;
                                if (flag3)
                                {
                                    list.Add(Human.all[i]);
                                }
                            }
                            bool flag4 = list.Count > 1;
                            if (flag4)
                            {
                                this.InfectHuman(list[UnityEngine.Random.Range(0, list.Count)], false);
                                result = true;
                            }
                            else
                            {
                                result = false;
                            }
                        }
                        else
                        {
                            result = false;
                        }
                        break;
                    }
                case SkillType.FallDreamland:
                    {
                        Human human2 = InfectMod.NearestHuman(human);
                        bool flag5 = human2 == null;
                        if (flag5)
                        {
                            result = false;
                        }
                        else
                        {
                            human2.state = HumanState.Unconscious;
                            human2.ReleaseGrab(3f);
                            result = true;
                        }
                        break;
                    }
                default:
                    result = false;
                    break;
            }
            return result;
        }

        public void InfectHuman(Human human, bool start)
        {
            YxMod.humans[human].infected = true;
            //uint localCoopIndex = human.player.localCoopIndex;
            //NetStream netStream = NetGame.BeginMessage(NetMsgId.SendSkin);
            //byte[] serialized = NetPlayer.GetLocalSkin(1U).GetSerialized();
            //human.player.ApplySkin(serialized);
            //string skinUserId = human.player.skinUserId;
            //netStream.WriteNetId(human.player.localCoopIndex);
            //netStream.Write(skinUserId);
            //netStream.WriteArray(serialized, 32);
            string format = start ? "超级感染者{0}已出现！" : "玩家{0}已被感染！";
            //for (int i = 0; i < NetGame.instance.readyclients.Count; i++)
            //{
            //    NetGame.instance.SendReliable(NetGame.instance.readyclients[i], netStream);
            //}
            Chat.TiShi(string.Format(format, human.player.host.name), TiShiMsgId.HongSeTiShi);
        }

        public static List<Skill> AllSkills
        {
            get
            {
                List<Skill> list = new List<Skill>();
                for (int i = 0; i < Human.all.Count; i++)
                {
                    bool flag = YxMod.humans[Human.all[i]].skills.Count > 0;
                    if (flag)
                    {
                        list.Add(YxMod.humans[Human.all[i]].skills[0]);
                    }
                }
                return list;
            }
        }

        public static Human NearestHuman(Human human)
        {
            Human human2 = null;
            float? num = null;
            foreach (Human human3 in Human.all)
            {
                bool flag = human3 == human;
                if (!flag)
                {
                    float num2 = Vector3.Distance(human.transform.position, human3.transform.position);
                    bool flag2 = human2 == null;
                    if (flag2)
                    {
                        human2 = human3;
                        num = new float?(num2);
                    }
                    else
                    {
                        float num3 = num2;
                        float? num4 = num;
                        bool flag3 = num3 < num4.GetValueOrDefault() & num4 != null;
                        if (flag3)
                        {
                            human2 = human3;
                            num = new float?(num2);
                        }
                    }
                }
            }
            return human2;
        }
    }
}
