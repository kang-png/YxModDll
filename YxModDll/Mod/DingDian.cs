using Multiplayer;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;

using YxModDll.Patches;

namespace YxModDll.Mod
{
    public class DingDian
    {
        public bool q = true;
        public bool se = true;
        public bool kaiguan = true;
        public bool huisu;
        public bool guanxing;
        public bool baoLiuDangQianSuDu;
        public float gaodu = 0.1f;
        public int geshu = 1;
        public string tishiStr = "已存点";
        //public int globalgeshu = 2;
        //public string globaltishiStr = "已存点";

        private int m_geshu = 0;
        private int cundianId;
        private int cundianCount;
        private int qudianId;

        private bool E_anxia;
        private bool A_anxia;
        private bool D_anxia;

        private Dictionary<int, Vector3> now_positions = new Dictionary<int, Vector3>();
        private Dictionary<int, Vector3[]> now_rigi_speeds = new Dictionary<int, Vector3[]>();
        private Dictionary<int, Vector3[]> now_rigi_inertiaTensors = new Dictionary<int, Vector3[]>();
        private Dictionary<int, Vector3[]> now_rigi_positions = new Dictionary<int, Vector3[]>();
        private Dictionary<int, Quaternion[]> now_rigi_rotations = new Dictionary<int, Quaternion[]>();
        private Dictionary<int, float> now_cameraPitchAngles = new Dictionary<int, float>();
        private Dictionary<int, float> now_cameraYawAngles = new Dictionary<int, float>();

        public DingDian()
        {
            if (NetGame.isServer || NetGame.isLocal)
            {
                DuQuSheZhi();
            }
            else if (NetGame.isClient)
            {
                UI_SheZhi.KeJiChuShiHua();
            }
        }
        private void DuQuSheZhi()
        {
            tishiStr = UI_SheZhi.tishiStr;
            geshu = UI_SheZhi.geshu; 
            //Debug.Log("DuQuSheZhi");
        }


        private static Human GetCurrentLocalHuman()
        {
            if (NetGame.instance != null && NetGame.instance.local != null && NetGame.instance.local.players != null)
            {
                for (int i = 0; i < NetGame.instance.local.players.Count; i++)
                {
                    NetPlayer player = NetGame.instance.local.players[i];
                    if (player != null && player.human != null)
                    {
                        return player.human;
                    }
                }
            }

            if (Human.all != null)
            {
                for (int i = 0; i < Human.all.Count; i++)
                {
                    Human human = Human.all[i];
                    if (human != null && human.player != null && human.player.isLocalPlayer)
                    {
                        return human;
                    }
                }
            }

            return null;
        }

        public void ChuShiHuaUpdata()
        {
            if (m_geshu == geshu)
            {
                return;
            }
            m_geshu = geshu;
            cundianId = qudianId = cundianCount = 0;
            now_positions.Clear();
            now_rigi_speeds.Clear();
            now_rigi_inertiaTensors.Clear();
            now_rigi_positions.Clear();
            now_rigi_rotations.Clear();
            now_cameraPitchAngles.Clear();
            now_cameraYawAngles.Clear();

            for (int i = 1; i <= geshu; i++)
            {
                now_positions.Add(i, Vector3.zero);
                now_rigi_speeds.Add(i, new Vector3[30]);
                now_rigi_inertiaTensors.Add(i, new Vector3[30]);
                now_rigi_positions.Add(i, new Vector3[30]);
                now_rigi_rotations.Add(i, new Quaternion[30]);
                now_cameraPitchAngles.Add(i, 0f);
                now_cameraYawAngles.Add(i, 0f);
            }
            //Debug.Log("定点数改变,所有定点已清空");
            //Chat.TiShi(NetGame.instance.local,"定点数改变,所有定点已清空");
        }

        private void RestoreCameraAngles(Human human, int id)
        {
            if (human == null || human.controls == null)
            {
                return;
            }

            if (!now_cameraPitchAngles.ContainsKey(id) || !now_cameraYawAngles.ContainsKey(id))
            {
                return;
            }

            float cameraPitchAngle = now_cameraPitchAngles[id];
            float cameraYawAngle = now_cameraYawAngles[id];
            human.controls.cameraPitchAngle = cameraPitchAngle;
            human.controls.cameraYawAngle = cameraYawAngle;
            human.controls.targetPitchAngle = cameraPitchAngle;
            human.controls.targetYawAngle = cameraYawAngle;
        }

        public static void Update()
        {
            if ((!NetGame.isServer && !NetGame.isLocal && !NetGame.isClient) || NetChat.typing || Shell.visible)
            {
                return;
            }

            //if (Input.GetKeyDown(KeyCode.Q))
            if (HotKey.Is(HotKey.CunDian))
            {
                if (NetGame.isServer || NetGame.isLocal)
                {
                    Human localHuman = GetCurrentLocalHuman();
                    if (localHuman == null)
                    {
                        return;
                    }

                    if (!UI_GongNeng.dingdian_KaiGuan)
                    {
                        //Chat.TiShi(localHuman.player.host, $"定点系统已关闭");
                        return;
                    }

                    var ext = localHuman.GetExt();
                    if (ext == null || ext.dingdian == null)
                    {
                        return;
                    }

                    if (!ext.dingdian.kaiguan)
                    {
                        //Chat.TiShi(localHuman.player.host, $"你的个人定点已关闭");
                        return;
                    }

                    if (ext.dingdian.q)
                    {
                        ext.dingdian.CunDian(localHuman, true);
                    }
                }
                else if (NetGame.isClient)
                {
                    if (UI_SheZhi.faq) 
                    { 
                        if(!YxMod.YxModServer)
                        {
                            Chat.Send("q", false);
                            
                        }
                        else
                        {
                            Chat.SendYxModMsgClient(Chat.YxModMsgStr("q"));
                        }
                        return;
                    }
                    Human human2 = NetGame.instance.local.players[0].human;
                    human2.player.SendMove(-1f, human2.controls.walkLocalDirection.x, human2.controls.cameraPitchAngle, human2.controls.cameraYawAngle, human2.controls.leftExtend, human2.controls.rightExtend, human2.controls.jump, false, false);
                    human2.player.SendMove(-1f, human2.controls.walkLocalDirection.x, human2.controls.cameraPitchAngle, human2.controls.cameraYawAngle, human2.controls.leftExtend, human2.controls.rightExtend, human2.controls.jump, false, true);
                    human2.player.SendMove(-1f, human2.controls.walkLocalDirection.x, human2.controls.cameraPitchAngle, human2.controls.cameraYawAngle, human2.controls.leftExtend, human2.controls.rightExtend, human2.controls.jump, false, false);
                }

            }
        }

        public void DingDian_Fun(Human human)
        {
            if (!UI_GongNeng.dingdian_KaiGuan || !human.GetExt().dingdian.kaiguan)
            {
                return;//Chat.TiShi(human.player.host, $"定点系统已关闭");
            }

            ChuShiHuaUpdata();

            if (human.controls.walkLocalDirection.x >= 0f && human.GetExt().dingdian.A_anxia)
            {
                human.GetExt().dingdian.A_anxia = false;
            }
            if (human.controls.walkLocalDirection.x <= 0f && human.GetExt().dingdian.D_anxia)
            {
                human.GetExt().dingdian.D_anxia = false;
            }
            if (!human.controls.shootingFirework && human.GetExt().dingdian.E_anxia)
            {
                human.GetExt().dingdian.E_anxia = false;
            }

            if (human.controls.shootingFirework)
            {
                //S+E
                if (human.controls.walkLocalDirection.z < 0f && !human.GetExt().dingdian.E_anxia)
                {
                    human.GetExt().dingdian.E_anxia = true;
                    if (human.GetExt().dingdian.se)
                    {
                        CunDian(human, true);
                    }
                }
                //A+E
                else if (human.controls.walkLocalDirection.x < 0f && !human.GetExt().dingdian.A_anxia && !human.GetExt().dingdian.E_anxia)//&& !human_ShuXing.A_anxia
                {
                    human.GetExt().dingdian.A_anxia = true;
                    CunDian(human, false, -1);
                }
                //D+E
                else if (human.controls.walkLocalDirection.x > 0f && !human.GetExt().dingdian.D_anxia && !human.GetExt().dingdian.E_anxia)// && !human_ShuXing.D_anxia
                {
                    human.GetExt().dingdian.D_anxia = true;
                    CunDian(human, false, 1);
                }
                //取点
                else if (!human.GetExt().dingdian.E_anxia)
                {
                    CunDian(human, false);
                }
            }
        }

        public void CunDian(Human human, bool isCunDian, int add = 0)//时空回溯
        {
            if (isCunDian)
            {
                cundianId += 1;
                if (cundianId > geshu)
                {
                    cundianId = 1;
                }
                cundianCount = Math.Max(cundianCount, cundianId);
                qudianId = cundianId;

                now_positions[cundianId] = human.transform.position;
                now_cameraPitchAngles[cundianId] = human.controls.cameraPitchAngle;
                now_cameraYawAngles[cundianId] = human.controls.cameraYawAngle;
                for (int i = 0; i < human.rigidbodies.Length; i++)
                {
                    //now_rigi_speed[i] = human.rigidbodies[i].velocity;
                    now_rigi_speeds[cundianId][i] = human.rigidbodies[i].velocity;
                    now_rigi_positions[cundianId][i] = human.rigidbodies[i].transform.position;

                    now_rigi_rotations[cundianId][i] = human.rigidbodies[i].transform.rotation;

                    now_rigi_inertiaTensors[cundianId][i] = human.rigidbodies[i].inertiaTensor;

                }
                string msg = (geshu == 1) ? tishiStr : $"{cundianId}:{tishiStr}";
                Chat.TiShi(human.player.host, msg, TiShiMsgId.GeRenTiShi);
                return;
            }

            if (cundianCount == 0)
            {
                return;
            }
            if (add == -1)
            {
                qudianId -= 1;
                if (qudianId == 0)
                {
                    qudianId = cundianCount; //geshu;
                }
            }
            else if (add == 1)
            {
                qudianId += 1;
                if (qudianId == cundianCount + 1)
                {
                    qudianId = 1; //geshu;
                }
            }

            //if (!now_positions.ContainsKey(qudianId))//now_positions[qudianId] == Vector3.zero
            //{
            //    return;
            //}


            if (!huisu)
            {
                human.transform.position = now_positions[qudianId] + new Vector3(0, gaodu, 0);

                for (int j = 0; j < human.rigidbodies.Length; j++)
                {
                    if (!baoLiuDangQianSuDu)
                    {
                        human.rigidbodies[j].velocity = guanxing ? (now_rigi_speeds[qudianId][j]) : Vector3.zero;
                    }
                }
                return;
            }


            for (int j = 0; j < human.rigidbodies.Length; j++)
            {
                human.rigidbodies[j].transform.position = now_rigi_positions[qudianId][j];
                human.rigidbodies[j].transform.rotation = now_rigi_rotations[qudianId][j];
                human.rigidbodies[j].inertiaTensor = now_rigi_inertiaTensors[qudianId][j];
                if (!baoLiuDangQianSuDu)
                {
                    human.rigidbodies[j].velocity = guanxing ? (now_rigi_speeds[qudianId][j]) : Vector3.zero;
                }
            }
            RestoreCameraAngles(human, qudianId);
        }
    }
}
