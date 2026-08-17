using HarmonyLib;
using Multiplayer;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using YxModDll.Mod;

namespace YxModDll.Patches
{
    [HarmonyPatch(typeof(CollisionSensor), "OnCollisionEnter")]
    public class Patcher_CollisionSensor : MonoBehaviour
    {
        [HarmonyPostfix]
        [HarmonyPriority(Priority.High)]
        public static void Postfix(CollisionSensor __instance, Collision collision)
        {
            if (NetGame.isClient)
            {
                return;
            }
            if (collision.contacts.Length != 0)
            {
                if (collision.rigidbody != null)
                {
                    Human componentInParent = collision.rigidbody.GetComponentInParent<Human>();
                    if (componentInParent != __instance.human)
                    {
                        ContactPoint contact = collision.contacts[0];
                        Vector3 pushDir = -contact.normal;

                        float baseForcePerMass = 15f;
                        float mass = collision.rigidbody.mass;
                        float forceMagnitude = baseForcePerMass * mass;

                        bool isFoot = __instance.gameObject.name == "LeftFoot"
                            || __instance.gameObject.name == "RightFoot";
                        if (isFoot
                            && componentInParent != null
                            && BoxingGame.TryRegisterKickCollision(__instance.human, componentInParent))
                        {
                            __instance.human.GetExt().titui = false;
                            return;
                        }

                        if (__instance.gameObject.name == "LeftFoot" && __instance.human.GetExt().titui)
                        {
                            if (!UI_GongNeng.jifeixitong_KaiGuan)
                            {
                                return;
                            }
                            if (componentInParent != null)
                            {
                                Rigidbody[] rigidbodies = componentInParent.GetComponentsInChildren<Rigidbody>();
                                foreach (Rigidbody rigidbody in rigidbodies)
                                {
                                    rigidbody.AddForceAtPosition(pushDir * forceMagnitude, contact.point, ForceMode.Impulse);
                                }
                            }
                            else
                            {
                                collision.rigidbody.AddForceAtPosition(pushDir * forceMagnitude, contact.point, ForceMode.Impulse);
                            }
                            __instance.human.GetExt().titui = false;
                        }

                        if ((__instance.gameObject.name == "LeftHand" || __instance.gameObject.name == "RightHand") && __instance.human.GetExt().quanji && __instance.human.GetExt().chuquan)
                        {
                            if (!UI_GongNeng.jifeixitong_KaiGuan)
                            {
                                return;
                            }
                            if (componentInParent != null)
                            {
                                Rigidbody[] rigidbodies = componentInParent.GetComponentsInChildren<Rigidbody>();
                                foreach (Rigidbody rigidbody in rigidbodies)
                                {
                                    rigidbody.AddForceAtPosition(pushDir * forceMagnitude, contact.point, ForceMode.Impulse);
                                }
                            }
                            else
                            {
                                collision.rigidbody.AddForceAtPosition(pushDir * forceMagnitude, contact.point, ForceMode.Impulse);
                            }
                            __instance.human.GetExt().chuquan = false;
                        }
                    }
                }
            }
        }
    }
}
