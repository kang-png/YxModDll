using HumanAPI;
using Multiplayer;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using UnityEngine;
using YxModDll.Mod;
using YxModDll.Mod.Features;
using YxModDll.Mod.HumanAnimator;

namespace YxModDll.Patches
{
    /// <summary>
    /// 这个类存放所有扩展的状态字段，专门给Human扩展用。
    /// </summary>
    public class HumanStateExt
    {
        /// <增加的>
        public bool isClient;

        public bool ZiDingYiY;//自定义Y
        public bool heizhuan;//黑砖
        public bool localControlDisabled; // 本地分身单独停止接收操作
        public bool ifgNoGravity; // IFG 的独立无重力状态，退出其他动作时仍需保留
        internal Dictionary<PhysicMaterial, HumanPhysicsState.MaterialState> bounceMaterials;
        internal bool daoliHandStateSaved;
        internal float daoliMaxForce;
        internal float daoliMaxPushForce;

        //屏蔽炸房相关
        public string lastFaYanStr;
        public int lastFaYanCount = 1;
        public float lastFaYanTimer;
        //挂机提醒
        public bool YiGuaJi;
        public float lastCaoZuoTime = Time.time;

        public float cameraPitchAngle;
        public float cameraYawAngle;
        public Human guajiNtpHuman;

        public bool liaotiankuangquanxian;
        public bool kejiquanxian;
        public bool jinzhibeikong;
        public bool wujiasi;
        public bool wupengzhuang;
        public float gatherNoCollisionUntil;
        internal bool collisionStateInitialized;
        internal bool collisionIgnoreRequested;
        internal bool collisionRefreshPending;
        internal UnityEngine.Object collisionRagdoll;
        public DingDian dingdian;//个人定点

        public bool zuoxia;//坐下
        public bool yizuoxia;
        public float zuoxiaTime;
        public bool guixia;//跪下
        public float guixiaTime;
        public bool yizima;//一字马
        public bool titui;//踢腿
        public bool yititui;//
        public float tituiRepeatTimer;
        public bool quanji;//Y5拳击
        public bool chuquan;//出拳
        public bool boxingParticipant;
        public int boxingScore;
        public float boxingHitLockTime;
        public float boxingAttackTime;
        public bool boxingWaitingForDeath;
        public float boxingWaitingForDeathTime;
        public Human boxingBeatBy;
        public int boxingPreviousNumY;
        public bool boxingNumYOverridden;
        public bool fanchibang;
        public bool fanchibangY8;
        public float baibiTime;
        public Vector3 shengkongGaoDu = Vector3.zero;
        public bool ninjarun; //忍者跑
        public bool naosini;
        public float naosini_zhuanquanTime;
        public int numY;//Y   0 晕倒    1 坐下     2 跪下    3 一字马   4 踢腿   5拳王

        public bool serverHandForceEnabled;
        public float serverHandForceValue;
        public bool serverSpeedEnabled;
        public float serverSpeedValue;
        public bool serverJumpEnabled;
        public float serverJumpValue;
        public bool serverJumpUsed;
        public bool serverWeightEnabled;
        public float serverWeightValue;
        public bool serverDragEnabled;
        public float serverDragValue;
        public bool serverMassEnabled;
        public float serverMassValue;

        public float defaultHandLiftForce = 500f;
        public float defaultWeight = 1020.24f;
        internal const float GameplayDefaultDrag = 0.05f;
        internal const float NonGameplayDefaultDrag = 0.1f;

        public float defaultDrag = GameplayDefaultDrag;
        public float defaultMass = 104f;

        public string serverHandForceInput;
        public string serverSpeedInput;
        public string serverJumpInput;
        public string serverWeightInput;
        public string serverDragInput;
        public string serverMassInput;

        public Human ntp_human;
        public bool ntp;
        public bool fzntp;//房主的ntphuman
        public Vector3 ntp_Offset;
        public Vector3 ntp_FormationOffset;
        public bool ntp_UseFormationOffset;

        public bool Fly; //飞天
        public bool shanxian; //闪现
        public bool flowing;
        public bool feitian;
        public float flowing_speed = 300f;
        public float extend_time_rush;
        public bool rush;

        public bool chaoren;//咸蛋超人
        public bool enshan;//咸蛋超人

        public bool qianshui;//潜水
        public bool pangxie;//螃蟹
        public bool tuique;//腿瘸
        public bool tuiguai;//腿拐
        public bool bengdi;//蹦迪
                           //public int tiaowu_i;
                           //public bool camPitch_mode;
        public bool diantun;//电臀
        public int diantun_i;
        public bool Diantun_Mod;
        public bool qiqiu;//气球
        public bool qiqiuxifa;//气球戏法
        public bool sanjitiao;//三级跳
        public bool tiaoing;//正在三级跳
        public int Jump_Times;
        public bool chaojitiao;//超级跳

        // 滑翔相关（基于三级跳的无限跳）
        public bool wuxiantiao;//无限跳开关
        public bool wuxiantiaoing;//正在无限跳状态

        // 超级闪现相关
        public bool chaojishanxian;//超级闪现开关
        public float chaojishanxianDelay;//超级闪现冷却时间







        public float groundDelay2;
        public float jumpDelay2;



        public bool daoli;
        public bool zhuanquan; //转圈圈
        public bool ketouguai;
        public bool touzhuan180; //头转180度
        public float touzhuan180_angle; //当前旋转角度
        public Joint touzhuan180_headJoint;
        public Rigidbody touzhuan180_headJointConnectedBody;
        public bool diaosigui;
        public float diaosiguiTime;

        public bool chaichu;

        public bool kongqipao;//空气炮
        public bool cannon_used;
        public float extend_time;
        public bool tuoluo;  //陀螺
        public float rotationStartTime = -1f;

        public bool dongjie;//冻结

        // 时停相关
        public bool shiting;
        public bool shiting_active;
        public bool shiting_guanxing = true; // 时停是否带物理惯性（默认开启）
        public Vector3[] shiting_velocities; // 存储每个刚体的速度
        public Vector3[] shiting_angularVelocities; // 存储每个刚体的角速度

        //public bool qianshou;//牵手
        public bool qianshou_zuo;//牵手左
                                 //public bool beiqianshou_zuo;//被牵手左 
        public Human qianshou_zuo_human;//牵手左
        public HumanSegment qianshou_zuo_humanHand;//牵手左humanHand



        public bool qianshou_you;//牵手右
                                 //public bool beiqianshou_you;//被牵手左
        public Human qianshou_you_human;//牵手右
        public HumanSegment qianshou_you_humanHand;//牵手左humanHand

        public bool qinqin;//亲亲
        public Human qinqin_human;//亲亲对象
        public ConfigurableJoint qinqin_joint;//亲亲嘴对嘴关节

        public bool banshen;

        public Human human;  // 保存对应Human实例
        internal HumanReflectionAccessor accessor;
        internal bool shouhua;

        public bool wutiguajian;//物体挂件
        public Rigidbody ntp_wuti;
        internal readonly List<WuTiGuaJian.Attachment> wutiGuajian = new List<WuTiGuaJian.Attachment>();
        internal Human wutiCarrier;

        internal bool wheelEmote;
        internal bool layeredY;
        internal int previousEmoteGrabButtons;
        internal bool interruptedHeldY;
        public bool bofangdonghua;
        public SmoothAnimator animator;
        public Human bei_human;
        public bool dishu;
        public float scaleHead = 1f;
        public float scaleTorso = 1f;
        public float scaleLeftArm = 1f;
        public float scaleRightArm = 1f;
        public float scaleLeftLeg = 1f;
        public float scaleRightLeg = 1f;
        public float scaleBall = 1f;
        // public bool PiLiWuDongJie;
        // public bool JiaoChaTiaoYue;
        // public bool YangWoQiZuo;
        // public bool FuWoCheng;
        // public bool XiHaWu;
        // public bool XiHaWu2;
        // public bool XiHaWu3;
        // public bool TouXuan;
        // public bool MuMaTi;
        // public bool KaiHeTiao;
        // public bool YaoBaiWu;
        // public bool SangBaWu;
        // public bool SangBaWu2;
        //public bool DianTunWu;
        // public bool QuanJi;
        // public bool QiMaWu;
        // public bool HeiYingTaoWuBu;

        //public bool BoFangDongHua;
        public float bufasudu = 1.5f;
        public bool wallrun; //轻功
        public bool iceSkate; //滑冰
        internal LegMuscles iceSkateLegs;
        internal float iceSkateBallFriction;
        internal float iceSkateFootFriction;
        internal HumanPhysicsState.MaterialState iceSkateBallMaterialState;
        internal HumanPhysicsState.MaterialState iceSkateFootMaterialState;
        public bool heatVision; //电眼逼人
        internal bool heatVisionVisualPresent;
        internal bool heatVisionSyncPending;
        public bool webs;
        public bool websManual; //是否多个蛛丝
        public Dictionary<LineRenderer, SpringJoint> Webs = new Dictionary<LineRenderer, SpringJoint>();
        public LineRenderer websVisualLeft;
        public LineRenderer websVisualRight;
        public float webStrength = 30000f;
        public bool eChanged;
        public bool ePressed;
        public bool yChanged;
        public bool yPressed;

        public bool flips;
        public bool canFlip;
        public bool jumpChanged;
        public bool jumpPressed;

        public bool controlSword;
        public Rigidbody useControlSword;
        public bool leftCanUse;
        public float currentHumanY = 0;
        public bool isBeControl;

        public DateTime startTime = DateTime.Now; //玩家进入游戏的开始时间

        public bool autoHandEnabled;
        public bool autoHandUp;
        public float autoHandOldYawAngle;
        public float autoHandOldTime;
        public bool autoHandOldLargeYaw;
        public bool autoHandHasSmoothedAim;
        public float autoHandSmoothedPitchAngle;
        public float autoHandSmoothedYawAngle;
        public int autoHandGroundManagerTick;
        public GroundManager autoHandGroundManager;

        public bool isHideAndSeek;
        public bool isSeek;
        public int hideAndSeekScore = 0;
        public bool isDoubleSeek = false;
        public Vector3 becomePosition;

        private static string FormatServerAttributeValue(float value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        internal static void RestoreGameplayDrag(Human human)
        {
            if (human == null)
            {
                return;
            }

            HumanStateExt ext = HumanStateExtHelper.GetExt(human);
            if (ext.serverDragEnabled)
            {
                human.SetDrag(ext.serverDragValue, true);
                ext.accessor.overridenDrag = true;
                return;
            }

            float drag = Game.instance != null && Game.instance.state != GameState.PlayingLevel
                ? NonGameplayDefaultDrag
                : GameplayDefaultDrag;

            ext.defaultDrag = GameplayDefaultDrag;
            ext.serverDragValue = GameplayDefaultDrag;
            ext.accessor.overridenDrag = false;
            human.SetDrag(drag, external: false);
            HumanPhysicsState.ApplyDragOverrides(human);
        }

        private void InitializeServerAttributeDefaults()
        {
            if (human?.motionControl2?.hands != null)
            {
                defaultHandLiftForce = human.motionControl2.hands.maxLiftForce;
            }

            if (human != null)
            {
                defaultWeight = human.weight;
                defaultMass = human.mass;
                defaultDrag = GameplayDefaultDrag;
            }

            serverHandForceValue = defaultHandLiftForce;
            serverSpeedValue = 0f;
            serverJumpValue = 0f;
            serverWeightValue = defaultWeight;
            serverDragValue = defaultDrag;
            serverMassValue = defaultMass;

            serverHandForceInput = FormatServerAttributeValue(serverHandForceValue);
            serverSpeedInput = FormatServerAttributeValue(serverSpeedValue);
            serverJumpInput = FormatServerAttributeValue(serverJumpValue);
            serverWeightInput = FormatServerAttributeValue(serverWeightValue);
            serverDragInput = FormatServerAttributeValue(serverDragValue);
            serverMassInput = FormatServerAttributeValue(serverMassValue);
        }


        public HumanStateExt(Human human)
        {
            this.human = human;
            accessor = new HumanReflectionAccessor(human);
        }

        internal void YxModChuShiHua()
        {
            dingdian = new DingDian(this);
            var ext = HumanStateExtHelper.GetExt(human);
            if (human == Human.all[0])
            {
                ext.dingdian.huisu = UI_SheZhi.huisu;
                ext.dingdian.guanxing = UI_SheZhi.guanxing;
                ext.dingdian.baoLiuDangQianSuDu = UI_SheZhi.baoLiuDangQianSuDu;
                ext.dingdian.q = UI_SheZhi.q;
                ext.dingdian.se = UI_SheZhi.se;
                ext.dingdian.gaodu = UI_SheZhi.gaodu;
                ext.dingdian.geshu = UI_SheZhi.geshu;//m_geshu = geshu;
                ext.dingdian.tishiStr = UI_SheZhi.tishiStr;
            }

            ZiDingYiY = true;
            lastCaoZuoTime = Time.time;
            qianshou_zuo_humanHand = new HumanSegment();
            qianshou_you_humanHand = new HumanSegment();
            InitializeServerAttributeDefaults();

            kejiquanxian = UI_WanJia.allkejiquanxian;
            liaotiankuangquanxian = UI_WanJia.allliaotiankuangquanxian;
            dingdian.kaiguan = UI_WanJia.alldingdian;
            wujiasi = UI_WanJia.allwujiasi;
            wupengzhuang = UI_WanJia.allwupengzhuang;
            feitian = UI_WanJia.allfeitian;
            if (feitian)
            {
                YxMod.SetFeiTian(human);
            }
            chaoren = UI_WanJia.allchaoren;
            shanxian = UI_WanJia.allshanxian;
            dongjie = UI_WanJia.alldongjie;
            if (dongjie)
            {
                YxMod.DongJie(human);
            }
            shiting = UI_WanJia.allshiting;
            if (shiting)
            {
                YxMod.ShiTing(human, true);
            }
            banshen = UI_WanJia.allbanshen;
            YxMod.BanShen(human);

            bengdi = UI_WanJia.allbengdi;
            if (bengdi)
            {
                YxMod.BengDi(human);
            }
            sanjitiao = UI_WanJia.allsanjitiao;
            diantun = UI_WanJia.alldiantun;
            if (diantun)
            {
                YxMod.DianTun(human);
            }
            chaojitiao = UI_WanJia.allchaojitiao;
            if (chaojitiao)
            {
                YxMod.chaojitiao(human);

            }
            qiqiu = UI_WanJia.allqiqiu;
            if (qiqiu)
            {
                YxMod.QiQiu(human);
            }
            qiqiuxifa = UI_WanJia.allqiqiuxifa;
            daoli = UI_WanJia.alldaoli;
            if (daoli)
            {
                YxMod.DaoLi(human);
            }
            zhuanquan = UI_WanJia.allzhuanquan;
            tuoluo = UI_WanJia.alltuoluo;

            ketouguai = UI_WanJia.allketouguai;
            touzhuan180 = UI_WanJia.alltouzhuan180;
            diaosigui = UI_WanJia.alldiaosigui;
            if (diaosigui)
            {
                YxMod.DiaoSiGui(human);
            }
            pangxie = UI_WanJia.allpangxie;
            qianshui = UI_WanJia.allqianshui;

            tuique = UI_WanJia.alltuique;
            if (tuique)
            {
                YxMod.TuiQue(human);
            }
            tuiguai = UI_WanJia.alltuiguai;
            if (tuiguai)
            {
                YxMod.TuiGuai(human);
            }
            chaichu = UI_WanJia.allchaichu;
            kongqipao = UI_WanJia.allkongqipao;

            iceSkate = UI_WanJia.allIceSkate;
            autoHandEnabled = UI_WanJia.allzidongshenshou;
            if (autoHandEnabled)
            {
                AutomaticHand.Add(human);
            }
        }
    }

    /// <summary>
    /// 这个静态类负责关联 Human 实例和 HumanStateExt 的状态。
    /// 通过 ConditionalWeakTable 实现扩展字段，避免修改原类。
    /// </summary>
    public static class HumanStateExtHelper
    {
        // 通过 ConditionalWeakTable 把 Human 和扩展状态关联起来
        private static readonly ConditionalWeakTable<Human, HumanStateExt> table = new ConditionalWeakTable<Human, HumanStateExt>();

        internal static bool TryGetExt(Human human, out HumanStateExt ext)
        {
            ext = null;
            return human != null && table.TryGetValue(human, out ext);
        }

        /// <summary>
        /// 获取指定 Human 实例对应的扩展状态对象，如果没有则自动创建
        /// </summary>
        public static HumanStateExt GetExt(this Human human)
        {
            if (human == null)
            {
                Debug.LogError("[YxMod] GetExt: human 是 null");
                return null;
            }

            var ext = table.GetValue(human, h => {
                Debug.Log("[YxMod] 创建 HumanStateExt 实例: " + h.name);
                return new HumanStateExt(h);
            });

            if (ext.human == null || ext.dingdian == null)
            {
                Debug.LogWarning("[YxMod] ext.human 或 dingdian 未初始化，在 GetExt 内懒加载初始化");
                ext.human = human;
                ext.YxModChuShiHua();
            }

            return ext;
        }

    }

}
