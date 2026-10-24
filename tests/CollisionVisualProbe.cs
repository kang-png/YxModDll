using System;
using System.Collections;
using System.IO;
using System.Reflection;
using HumanAPI;
using Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Doorstop
{
    public static class Entrypoint
    {
        public static string Output;
        public static void Start()
        {
            Output = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName), ".."));
            File.WriteAllText(Path.Combine(Output,"visual.txt"), "ENTRY\n");
            bool started=false;
            SceneManager.sceneLoaded += (a,b) => {
                if(started)return; started=true;
                var go=new GameObject("CollisionVisualProbe"); UnityEngine.Object.DontDestroyOnLoad(go); go.AddComponent<CollisionVisualProbe>();
            };
        }
    }
}

public sealed class CollisionVisualProbe : MonoBehaviour
{
    static readonly System.Collections.Generic.List<NetBody> Bodies=new System.Collections.Generic.List<NetBody>();
    Action finish;
    static void Log(string s) { File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output,"visual.txt"),s+"\n"); }
    IEnumerator Start()
    {
        Application.runInBackground=true;
        yield return null;
        try { Run(); } catch(Exception ex) { Log("FAIL "+ex); Application.Quit(); yield break; }
        // Unity can reuse the first skinned-mesh result for subsequent Camera.Render calls
        // in the same frame. Let bone changes reach a fresh render frame before capture.
        yield return null;
        yield return null;
        try { finish(); Log("DONE"); } catch(Exception ex) { Log("FAIL "+ex); }
        yield return null;
        Application.Quit();
    }
    void Run()
    {
        foreach(var b in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>()) if(b!=this)b.enabled=false;
        var games=Resources.FindObjectsOfTypeAll<Game>();
        foreach(var g in games) Log("GAME "+g.name+" rig="+(g.ragdollPrefab==null?"null":g.ragdollPrefab.name));
        foreach(var m in Resources.FindObjectsOfTypeAll<RagdollModel>()) Log("MODEL "+m.name);
        Game source=null; foreach(var g in games) if(g.ragdollPrefab!=null){source=g;break;}
        if(source==null)throw new Exception("No game ragdoll prefab");
        var root=new GameObject("DecodedPose");
        root.AddComponent<Rigidbody>().isKinematic=true;
        root.AddComponent<SphereCollider>().radius=.2f;
        root.AddComponent<SpringJoint>();
        var rig=Instantiate(source.ragdollPrefab.gameObject,root.transform).GetComponent<Ragdoll>();
        rig.BindBall(root.transform);
        foreach(var b in rig.GetComponentsInChildren<MonoBehaviour>()) b.enabled=false;
        foreach(var body in rig.GetComponentsInChildren<Rigidbody>())body.isKinematic=true;
        Log("RIG renderers="+rig.GetComponentsInChildren<Renderer>().Length);
        var templates=Resources.FindObjectsOfTypeAll<RagdollTemplate>();
        if(templates.Length>0)templates[0].Initialize();
        RagdollModel model=null;
        foreach(var m in Resources.FindObjectsOfTypeAll<RagdollModel>()) if(m.name.IndexOf("HumanDefaultBody",StringComparison.OrdinalIgnoreCase)>=0){model=m;break;}
        if(model!=null){var skin=Instantiate(model.gameObject).GetComponent<RagdollModel>();skin.BindToRagdoll(rig);Log("BOUND "+model.name);}
        else throw new Exception("No default body model");
        // These are the same body registration rules as NetPlayer.SetupBodies.
        Register(rig.partBall,null,true); Register(rig.partHips,null,true);
        Register(rig.partWaist,rig.partHips,false); Register(rig.partChest,rig.partHips,false);
        Register(rig.partHead,rig.partHips,true);
        Register(rig.partLeftArm,rig.partHips,false);Register(rig.partLeftForearm,rig.partHips,false);
        Register(rig.partLeftThigh,rig.partHips,false);Register(rig.partLeftLeg,rig.partHips,false);
        Register(rig.partRightArm,rig.partHips,false);Register(rig.partRightForearm,rig.partHips,false);
        Register(rig.partRightThigh,rig.partHips,false);Register(rig.partRightLeg,rig.partHips,false);
        foreach(var b in root.GetComponentsInChildren<MonoBehaviour>())b.enabled=false;
        foreach(var r in UnityEngine.Object.FindObjectsOfType<Renderer>()) if(!r.transform.IsChildOf(root.transform))r.enabled=false;
        foreach(var c in UnityEngine.Object.FindObjectsOfType<Camera>())c.enabled=false;
        var camera=new GameObject("ProbeCamera").AddComponent<Camera>();
        camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.16f,.18f,.22f);camera.fieldOfView=35;
        var light=new GameObject("ProbeLight").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.25f;light.transform.rotation=Quaternion.Euler(35,-25,0);
        RenderSettings.ambientLight=new Color(.65f,.65f,.65f);
        Bounds bounds=new Bounds();bool found=false;
        foreach(var r in root.GetComponentsInChildren<Renderer>())if(r.enabled){if(!found){bounds=r.bounds;found=true;}else bounds.Encapsulate(r.bounds);}
        Log("BOUNDS "+bounds+" head="+rig.partHead.transform.position+" hips="+rig.partHips.transform.position);
        Log("NORMAL rotations head="+rig.partHead.transform.rotation+" hips="+rig.partHips.transform.rotation+" chest="+rig.partChest.transform.rotation);
        if(!found)throw new Exception("No visible model renderers");
        float distance=Mathf.Max(bounds.size.magnitude*1.7f,3f);
        Capture(camera,bounds.center+new Vector3(distance*.8f,distance*.4f,-distance*.8f),bounds.center,"normal-oblique.png");
        foreach(var body in Bodies) Apply(body);
        found=false; foreach(var r in root.GetComponentsInChildren<Renderer>())if(r.enabled){if(!found){bounds=r.bounds;found=true;}else bounds.Encapsulate(r.bounds);}
        Log("DECODED bounds="+bounds+" head="+rig.partHead.transform.position+" hips="+rig.partHips.transform.position);
        Log("DECODED rotations head="+rig.partHead.transform.rotation+" hips="+rig.partHips.transform.rotation+" chest="+rig.partChest.transform.rotation);
        finish=()=>{
            Capture(camera,bounds.center+new Vector3(0,.3f,-distance),bounds.center,"decoded-front.png");
            Capture(camera,bounds.center+new Vector3(distance,.3f,0),bounds.center,"decoded-side.png");
            Capture(camera,bounds.center+new Vector3(distance*.8f,distance*.4f,-distance*.8f),bounds.center,"decoded-oblique.png");
        };
    }
    static void Register(HumanSegment part,HumanSegment relative,bool pos)
    {
        var body=part.rigidbody.gameObject.AddComponent<NetBody>();body.enabled=false;body.disableSleep=true;body.manageActive=false;
        body.syncPosition=pos?(relative==null?NetBodySyncPosition.Absolute:NetBodySyncPosition.Relative):NetBodySyncPosition.None;
        body.syncRotation=relative==null?NetBodySyncRotation.Absolute:NetBodySyncRotation.Relative;
        body.relativeTo=relative==null?null:relative.transform;body.Start();
        Bodies.Add(body);
    }
    static void Apply(NetBody body)
    {
        var stream=NetStream.AllocStream();
        if(body.syncPosition!=NetBodySyncPosition.None)NetVector3.Quantize(new Vector3(float.NaN,float.NaN,float.NaN),body.posRange,body.posfull).Write(stream);
        NetQuaternion.Quantize(new Quaternion(float.NaN,float.NaN,float.NaN,float.NaN),body.rotfull).Write(stream);
        stream.Seek(0);body.ApplyState(stream);stream.Release();
    }
    static void Capture(Camera camera,Vector3 from,Vector3 target,string name)
    {
        camera.transform.position=from;camera.transform.LookAt(target);
        var rt=new RenderTexture(1000,800,24);camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
        var tex=new Texture2D(1000,800,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1000,800),0,0);tex.Apply();
        File.WriteAllBytes(Path.Combine(Doorstop.Entrypoint.Output,name),tex.EncodeToPNG());
        RenderTexture.active=null;camera.targetTexture=null;DestroyImmediate(tex);DestroyImmediate(rt);
    }
}
