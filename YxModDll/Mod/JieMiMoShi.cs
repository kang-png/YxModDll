using HumanAPI;
using Multiplayer;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace YxModDll.Mod
{
    public class JieMi_ZhaoBuTong : MonoBehaviour
    {

        //[CompilerGenerated]

        private GameObject gameObject_0;

        private List<GameObject> list_0 = new List<GameObject>();

        private List<GameObject> list_1 = new List<GameObject>();

        private List<GameObject> list_2 = new List<GameObject>();

        public static bool IsDecrypt;

        public static bool FindDifferent;

        public static JieMi_ZhaoBuTong instance;

        private float decryptHoldTime;

        private bool decryptTargetsCaptured;

        private void Awake()
        {
            JieMi_ZhaoBuTong.instance = this;
        }


        public static bool IsInView(Vector3 worldPos)
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                return false;
            }

            Transform transform = camera.transform;
            Vector2 vector = camera.WorldToViewportPoint(worldPos);
            Vector3 normalized = (worldPos - transform.position).normalized;
            return Vector3.Dot(transform.forward, normalized) > 0f && vector.x >= 0f && vector.x <= 1f && vector.y >= 0f && vector.y <= 1f;
        }

        private static Human GetLocalHuman()
        {
            if (NetGame.instance?.local?.players == null || NetGame.instance.local.players.Count == 0)
            {
                return null;
            }

            return NetGame.instance.local.players[NetGame.instance.local.players.Count - 1]?.human;
        }

        private static void DrawLabel(Vector3 worldPos, string text, float distance, bool active, bool brackets)
        {
            Camera camera = Camera.main;
            if (camera == null)
            {
                return;
            }

            Vector3 screenPos = camera.WorldToScreenPoint(worldPos);
            Vector2 guiPos = UI.ScreenToGuiPoint(screenPos);
            string color = active ? "#00EC00" : "#FF0000";
            string labelText = brackets ? $"<{text}>" : text;
            GUI.Label(
                new Rect(guiPos.x - 50f, guiPos.y, 200f, 35f),
                $"<size=10><color={color}>{labelText} 距离:{Convert.ToInt32(Math.Round(distance, 2))}m</color></size>");
        }

        private void OnGUI()
        {
            using (UI.BeginGuiScale())
            {
                if ((NetGame.isServer || NetGame.isClient) && gameObject_0 != null && (this.list_0.Count != 0 || this.list_1.Count != 0 || this.list_2.Count != 0))
                {
                    Human human = GetLocalHuman();
                    if (human == null)
                    {
                        return;
                    }

                if (FindDifferent)
                {
                    float num = 8f;
                    for (int i = 0; i < this.list_0.Count; i++)
                    {
                        NodeGraph component = list_0[i].transform.GetComponent<NodeGraph>();
                        if (component != null && component.outputs.Count != 0)
                        {
                            float num2 = Vector3.Distance(human.transform.position, component.transform.position);
                            if (IsInView(component.transform.position) && Math.Round((double)num2, 2) < (double)num)
                            {
                                if (component != null && component.outputs.Count != 0 && component.outputs[0].output.value != 0f)
                                {
                                    DrawLabel(component.transform.position, component.name, num2, true, true);
                                }
                                else if (component != null && component.outputs.Count != 0 && component.outputs[0].output.value == 0f)
                                {
                                    DrawLabel(component.transform.position, component.name, num2, false, true);
                                }
                            }
                        }
                    }
                }
                if (IsDecrypt)
                {
                    for (int j = 0; j < this.list_1.Count; j++)
                    {
                        float num3 = 5f;
                        TriggerVolume component2 = this.list_1[j].transform.GetComponent<TriggerVolume>();
                        if (component2 != null)
                        {
                            float num4 = Vector3.Distance(human.transform.position, component2.transform.position);
                            if (IsInView(component2.transform.position) && Math.Round((double)num4, 2) < (double)num3)
                            {
                                if (component2.colliderToCheckFor != null && component2.output != null && component2.output.value != 0f)
                                {
                                    DrawLabel(component2.transform.position, component2.colliderToCheckFor.name, num4, true, true);
                                }
                                else if (component2.colliderToCheckFor != null)
                                {
                                    DrawLabel(component2.transform.position, component2.colliderToCheckFor.name, num4, false, true);
                                }
                            }
                        }
                    }
                    for (int k = 0; k < this.list_2.Count; k++)
                    {
                        TriggerVolume component3 = this.list_2[k].transform.GetComponent<TriggerVolume>();
                        if (component3 != null && component3.colliderToCheckFor != null)
                        {
                            float num5 = Vector3.Distance(human.transform.position, component3.colliderToCheckFor.transform.position);
                            if (IsInView(component3.colliderToCheckFor.transform.position) && Math.Round((double)num5, 2) < 150.0)
                            {
                                if (component3 != null && component3.colliderToCheckFor != null && component3.output != null && component3.output.value != 0f)
                                {
                                    DrawLabel(component3.colliderToCheckFor.transform.position, component3.colliderToCheckFor.transform.name, num5, true, false);
                                }
                                else if (component3 != null && component3.colliderToCheckFor != null)
                                {
                                    DrawLabel(component3.colliderToCheckFor.transform.position, component3.colliderToCheckFor.transform.name, num5, false, false);
                                }
                            }
                        }
                    }
                }
            }
            }
        }


        private void FixedUpdate()
        {
            if (!NetGame.isServer && !NetGame.isClient)
            {
                FindDifferent = false;
                IsDecrypt = false;
            }
            this.UpdateObj2();
            this.UpdateDecryptTargetCapture();
        }

        private void UpdateDecryptTargetCapture()
        {
            if (!Input.GetKey(KeyCode.Z) || (!NetGame.isServer && !NetGame.isClient) || !IsDecrypt)
            {
                decryptHoldTime = 0f;
                decryptTargetsCaptured = false;
                return;
            }

            decryptHoldTime += Time.fixedDeltaTime;
            if (decryptHoldTime <= 2f || decryptTargetsCaptured)
            {
                return;
            }

            Human human = GetLocalHuman();
            if (human == null)
            {
                return;
            }

            decryptTargetsCaptured = true;
            list_2.Clear();

            for (int i = 0; i < list_1.Count; i++)
            {
                TriggerVolume trigger = list_1[i]?.transform.GetComponent<TriggerVolume>();
                if (trigger == null || trigger.colliderToCheckFor == null)
                {
                    continue;
                }

                float distance = Vector3.Distance(human.transform.position, trigger.transform.position);
                if (IsInView(trigger.transform.position) && Math.Round((double)distance, 2) < 5.0)
                {
                    list_2.Add(trigger.transform.gameObject);
                }
            }

            Chat.TiShi(NetGame.instance.local, $"已获取视野内 {list_2.Count} 个解密目标");
        }


        private void UpdateObj2()
        {
            if (!NetGame.isClient && !NetGame.isServer)
            {
                this.gameObject_0 = null;
                if (!FindDifferent)
                {
                    this.list_0.Clear();
                }
                if (!IsDecrypt)
                {
                    this.list_2.Clear();
                    this.list_1.Clear();
                }
                return;
            }
            if (this.gameObject_0 == null)
            {
                this.gameObject_0 = GameObject.Find("Level");
                this.list_0.Clear();
                this.list_1.Clear();
                this.list_2.Clear();
            }
            if (this.gameObject_0 != null)
            {
                Human human = GetLocalHuman();
                if (human == null)
                {
                    return;
                }

                if (FindDifferent)
                {
                    this.list_0.Clear();
                    NodeGraph[] componentsInChildren = this.gameObject_0.transform.GetComponentsInChildren<NodeGraph>();
                    for (int i = 0; i < componentsInChildren.Length; i++)
                    {
                        if (componentsInChildren[i].outputs.Count != 0 && Vector3.Distance(human.transform.position, componentsInChildren[i].transform.position) < 8f)
                        {
                            this.list_0.Add(componentsInChildren[i].transform.gameObject);
                        }
                    }
                }
                if (IsDecrypt)
                {
                    this.list_1.Clear();
                    TriggerVolume[] componentsInChildren2 = this.gameObject_0.transform.GetComponentsInChildren<TriggerVolume>();
                    for (int j = 0; j < componentsInChildren2.Length; j++)
                    {
                        if (Vector3.Distance(human.transform.position, componentsInChildren2[j].transform.position) < 8f)
                        {
                            this.list_1.Add(componentsInChildren2[j].transform.gameObject);
                        }
                    }
                }
            }
        }
    }
}
