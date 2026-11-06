using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using HumanAPI;
using HarmonyLib;
using Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Doorstop
{
    public static class Entrypoint
    {
        internal static Assembly Product;
        internal static string Output;
        internal static string Mode;
        public static void Start()
        {
            string game=Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName);
            string[] config=File.ReadAllLines(Path.Combine(game,"YxModBodyShapeProbePath.txt"));
            Output=config[0]; Directory.CreateDirectory(Output);
            Mode=config.Length>2?config[2]:"all";
            File.WriteAllText(Path.Combine(Output,"probe.txt"),"ENTRY\n");
            Product=Assembly.LoadFrom(config[1]);
            Product.GetType("Doorstop.Entrypoint",true).GetMethod("Start").Invoke(null,null);
            bool started=false;
            SceneManager.sceneLoaded+=(a,b)=>{
                if(started)return;started=true;
                var go=new GameObject("BodyShapeGameProbe");UnityEngine.Object.DontDestroyOnLoad(go);go.AddComponent<BodyShapeGameProbe>();
            };
        }
    }
}

public sealed class BodyShapeGameProbe:MonoBehaviour
{
    const BindingFlags All=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    MethodInfo scale;
    Camera capture;
    static HumanControls drivenControls;
    static readonly float[] Preset={1.3f,1f,.7f,.7f,.7f,.7f,1.3f};
    static void Log(string value){File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output,"probe.txt"),value+"\n");}
    static string V(Vector3 v){return v.x.ToString("F5",CultureInfo.InvariantCulture)+","+v.y.ToString("F5",CultureInfo.InvariantCulture)+","+v.z.ToString("F5",CultureInfo.InvariantCulture);}
    IEnumerator Start()
    {
        Application.runInBackground=true;
        var stack=new Stack<IEnumerator>();stack.Push(Run());
        while(stack.Count>0){bool more;var run=stack.Peek();try{more=run.MoveNext();}catch(Exception e){Log("FAIL "+e);Application.Quit();yield break;}if(!more){stack.Pop();continue;}if(run.Current is IEnumerator){stack.Push((IEnumerator)run.Current);continue;}yield return run.Current;}
        Log("DONE");Application.Quit();
    }
    IEnumerator Run()
    {
        float deadline=Time.realtimeSinceStartup+65f;bool skipped=false;
        while(App.state!=AppSate.Menu || NetGame.instance?.local?.players.Count==0 || NetGame.instance?.local==null)
        {
            if(Time.realtimeSinceStartup>deadline)throw new TimeoutException("Main menu");
            if(!skipped && App.state==AppSate.Startup && Game.instance!=null && StartupExperienceController.instance!=null && UnityEngine.Object.FindObjectOfType<Human>()!=null)
            {skipped=true;StartupExperienceController.instance.SkipStartupExperience(null);}
            yield return null;
        }
        scale=Doorstop.Entrypoint.Product.GetTypes().SelectMany(t=>t.GetMethods(BindingFlags.Static|BindingFlags.Public|BindingFlags.DeclaredOnly))
            .Single(m=>m.ReturnType==typeof(void) && m.GetParameters().Length==8 && m.GetParameters()[0].ParameterType==typeof(Human) && m.GetParameters().Skip(1).All(p=>p.ParameterType==typeof(float?)));
        Log("API "+scale.DeclaringType.FullName+"."+scale.Name);
        Log("OFFLINE "+NetGame.isLocal+" server="+NetGame.isServer+" client="+NetGame.isClient);
        if(!NetGame.isLocal || NetGame.isClient || NetGame.isServer)throw new Exception("Probe requires an offline game");
        var player=NetGame.instance.local.players[0];
        Log("SKIN "+player.skin?.title+" main="+player.skin?.main?.modelPath+" head="+player.skin?.head?.modelPath+" upper="+player.skin?.upperBody?.modelPath);
        foreach(string name in Doorstop.Entrypoint.Mode!="all"?new string[0]:new[]{"menu-bulk","menu-manual","menu-ball-first"})
        {
            yield return Fresh();
            yield return ApplyCase(name);
        }
        App.instance.LaunchSinglePlayer(0,WorkshopItemSource.BuiltIn,0,0);
        deadline=Time.realtimeSinceStartup+60f;
        while(App.state!=AppSate.PlayLevel || Game.instance==null || Game.instance.state!=GameState.PlayingLevel)
        {if(Time.realtimeSinceStartup>deadline)throw new TimeoutException("Offline level");yield return null;}
        yield return new WaitForSecondsRealtime(3f);
        foreach(string name in Doorstop.Entrypoint.Mode!="all"?new[]{"play-bulk"}:new[]{"play-bulk","play-manual","play-ball-first"})
        {
            yield return Fresh();
            yield return ApplyCase(name);
        }
        if(Doorstop.Entrypoint.Mode!="all")yield return NetworkView();
    }
    IEnumerator Fresh()
    {
        if(capture!=null){Destroy(capture.gameObject);capture=null;}
        var game=NetGame.instance;var old=game.local.players[0];uint slot=old.localCoopIndex;
        string crc=Convert.ToBase64String(old.skin.GetCRC());
        game.RemoveLocalPlayer(old);game.AddLocalPlayer(slot);
        yield return null;yield return null;
        var player=game.local.players.First(p=>p.localCoopIndex==slot);
        if(Convert.ToBase64String(player.skin.GetCRC())!=crc)throw new Exception("Fresh body changed selected main-menu skin");
        player.human.disableInput=true;
        foreach(string field in new[]{"leftExtend","rightExtend","walkForward","walkRight","cameraPitch","cameraYaw"})typeof(NetPlayer).GetField(field,All).SetValue(player,0f);
        yield return new WaitForSecondsRealtime(.8f);
    }
    void Apply(Human h,float[] values)
    {
        object[] args=new object[8];args[0]=h;for(int i=0;i<7;i++)args[i+1]=values[i];scale.Invoke(null,args);
    }
    IEnumerator ApplyCase(string name)
    {
        var h=NetGame.instance.local.players[0].human;
        Dump(name+"-before",h);
        if(name.EndsWith("bulk"))Apply(h,Preset);
        else
        {
            float[] values={1,1,1,1,1,1,1};int[] order=name.EndsWith("ball-first")?new[]{6,0,1,2,3,4,5}:new[]{0,1,2,3,4,5,6};
            foreach(int part in order)
                while(Math.Abs(values[part]-Preset[part])>.001f)
                {
                    values[part]=(float)Math.Round(Mathf.MoveTowards(values[part],Preset[part],.1f),1);
                    Apply(h,values);yield return new WaitForSecondsRealtime(.15f);
                }
        }
        Dump(name+"-immediate",h);
        yield return new WaitForSecondsRealtime(2f);
        Dump(name,h);
        yield return null;yield return null;
        Capture(h,name+".png");
    }
    void Dump(string name,Human h)
    {
        var r=h.ragdoll;
        Log("POSE "+name+" timeScale="+Time.timeScale+" state="+h.state+" headChest="+(r.partHead.transform.position-r.partChest.transform.position).magnitude.ToString("F5",CultureInfo.InvariantCulture)+" headHips="+(r.partHead.transform.position-r.partHips.transform.position).magnitude.ToString("F5",CultureInfo.InvariantCulture));
        Log("RENDER "+name+" headChest="+VisualDistance(h).ToString("F5",CultureInfo.InvariantCulture));
        var parts=new[]{r.partHead,r.partChest,r.partHips,r.partBall,r.partLeftArm,r.partLeftThigh};
        foreach(var part in parts)
        {
            Log("PART "+name+" "+part.transform.name+" scale="+V(part.transform.localScale)+" relativeHips="+V(part.transform.position-r.partHips.transform.position)+" parent="+part.transform.parent?.name+" kinematic="+part.rigidbody.isKinematic);
            foreach(var joint in part.rigidbody.GetComponents<Joint>())
                Log("JOINT "+name+" "+part.transform.name+" "+joint.GetType().Name+" anchor="+V(joint.anchor)+" connected="+V(joint.connectedAnchor)+" auto="+joint.autoConfigureConnectedAnchor+" body="+joint.connectedBody?.name);
        }
    }
    void Capture(Human h,string name)
    {
        var r=h.ragdoll;Vector3 up=Vector3.up;
        Vector3 forward=r.partChest.transform.forward;forward.y=0;forward.Normalize();
        Vector3 target=(r.partHead.transform.position+r.partHips.transform.position)*.5f-up*.3f;
        capture=new GameObject("BodyShapeCapture").AddComponent<Camera>();
        capture.enabled=false;capture.clearFlags=CameraClearFlags.SolidColor;capture.backgroundColor=new Color(.76f,.81f,.84f);
        capture.orthographic=true;capture.orthographicSize=1.6f;capture.nearClipPlane=.01f;capture.farClipPlane=60;
        capture.transform.position=target+forward*5f;capture.transform.LookAt(target);
        var targetTexture=new RenderTexture(1000,1200,24);capture.targetTexture=targetTexture;
        var hidden=new List<Renderer>();
        foreach(var renderer in FindObjectsOfType<Renderer>())if(renderer.enabled && !renderer.transform.IsChildOf(h.transform)){renderer.enabled=false;hidden.Add(renderer);}
        capture.Render();foreach(var renderer in hidden)if(renderer!=null)renderer.enabled=true;
        var previous=RenderTexture.active;RenderTexture.active=targetTexture;
        var texture=new Texture2D(1000,1200,TextureFormat.RGB24,false);texture.ReadPixels(new Rect(0,0,1000,1200),0,0);texture.Apply();
        File.WriteAllBytes(Path.Combine(Doorstop.Entrypoint.Output,name),texture.EncodeToPNG());
        RenderTexture.active=previous;capture.targetTexture=null;Destroy(texture);Destroy(targetTexture);
        Log("IMAGE "+name);
    }
    IEnumerator NetworkView()
    {
        var source=NetGame.instance.local.players[0];
        bool[] kinematic=source.human.rigidbodies.Select(b=>b.isKinematic).ToArray();
        bool[] collisions=source.human.rigidbodies.Select(b=>b.detectCollisions).ToArray();
        foreach(var rb in source.human.rigidbodies){rb.velocity=Vector3.zero;rb.angularVelocity=Vector3.zero;rb.isKinematic=true;rb.detectCollisions=false;}
        var owner=new NetHost(new Steamworks.CSteamID(999998),"offline-decoder"){hostId=999998,isReady=true};
        var receiver=(NetPlayer)typeof(NetGame).GetMethod("AddServerPlayer",All).Invoke(NetGame.instance,new object[]{owner,false,"0",0u,new byte[0]});
        receiver.ApplyPreset(source.skin,true,false);
        receiver.human.disableInput=true;
        foreach(var rb in receiver.human.rigidbodies){rb.velocity=Vector3.zero;rb.angularVelocity=Vector3.zero;rb.isKinematic=true;rb.detectCollisions=false;}
        yield return null;yield return null;
        Apply(receiver.human,Preset);
        foreach(var component in receiver.human.GetComponents<MonoBehaviour>())
            if(component.GetType().GetCustomAttributes(typeof(DefaultExecutionOrder),true).Cast<DefaultExecutionOrder>().Any(a=>a.order==1000))component.enabled=false;
        var sourceBodies=source.human.GetComponentsInChildren<NetBody>().ToDictionary(b=>b.name);
        var targetBodies=receiver.human.GetComponentsInChildren<NetBody>().ToDictionary(b=>b.name);
        string[] order={"Ball","Hips","Waist","Chest","Head","LeftArm","LeftForearm","LeftThigh","LeftLeg","RightArm","RightForearm","RightThigh","RightLeg"};
        for(int frame=0;frame<5;frame++)
        {
            foreach(string name in order)
            {
                var stream=NetStream.AllocStream();
                try{sourceBodies[name].CollectState(stream);stream.Seek(0);targetBodies[name].ApplyState(stream);}
                finally{stream.Release();}
            }
            yield return null;
        }
        Dump("network-source",source.human);Dump("network-decoded",receiver.human);
        if(Doorstop.Entrypoint.Mode=="verify" && Math.Abs(VisualDistance(source.human)-VisualDistance(receiver.human))>.004f)throw new Exception("Host and decoded client render skeletons disagree");
        Capture(source.human,"network-source.png");yield return null;
        Capture(receiver.human,"network-decoded.png");
        if(Doorstop.Entrypoint.Mode=="verify")
        {
            var physical=source.human.ragdoll.bones.Select(b=>b.position).ToArray();
            Apply(source.human,Preset);
            if(source.human.ragdoll.bones.Where((b,i)=>(b.position-physical[i]).sqrMagnitude>1e-10f).Any())throw new Exception("Render correction moved physical bones");
            Log("PASS render correction leaves physical bone positions unchanged");
            var cases=new[]{new float[]{1.7f,1,1.2f,1.2f,1.2f,1.2f,1.2f},new float[]{.7f,1.1f,1.4f,1.4f,1,1,1},new float[]{.4f,1,1,1,1,1,1},new float[]{1.2f,.9f,.6f,1.4f,.8f,1.1f,1.1f},Preset};
            foreach(var values in cases)
            {
                Apply(source.human,values);Apply(receiver.human,values);
                foreach(var component in receiver.human.GetComponents<MonoBehaviour>())
                    if(component.GetType().GetCustomAttributes(typeof(DefaultExecutionOrder),true).Cast<DefaultExecutionOrder>().Any(a=>a.order==1000))component.enabled=false;
                for(int frame=0;frame<3;frame++)
                {
                    foreach(string name in order){var stream=NetStream.AllocStream();try{sourceBodies[name].CollectState(stream);stream.Seek(0);targetBodies[name].ApplyState(stream);}finally{stream.Release();}}
                    yield return null;
                }
                float error=VisualError(source.human,receiver.human);
                // Limb rotations use the original low-bit quaternion codec;
                // allow its accumulated millimetre-scale position error.
                if(error>.01f)throw new Exception("Preset render skeleton mismatch: "+string.Join(",",values.Select(v=>v.ToString(CultureInfo.InvariantCulture)).ToArray())+" max="+error);
                Log("PASS preset host/client complete render skeleton matches; maxError="+error.ToString("F6",CultureInfo.InvariantCulture));
            }
            Apply(source.human,new float[]{1,1,1,1,1,1,1});yield return null;yield return null;
            if(source.human.transform.Find("Ragdoll(Clone)/YxModBodyScaleVisual")!=null)throw new Exception("Reset retained visual skeleton");
            var body=source.customization.main.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(m=>m.bones.Length==source.human.ragdoll.bones.Length);
            if(!body.bones.SequenceEqual(source.human.ragdoll.bones))throw new Exception("Reset did not restore original renderer bones");
            Log("PASS reset restores original renderer bones and removes render skeleton");
            Apply(source.human,Preset);yield return null;yield return null;
            float before=VisualDistance(source.human);
            source.ApplyPreset(source.skin,true,false);yield return null;yield return null;
            if(Math.Abs(VisualDistance(source.human)-before)>.004f)throw new Exception("Skin rebuild lost visual correction");
            Log("PASS skin rebuild retains corrected render skeleton");
            Capture(source.human,"fixed-skin-rebuild.png");
        }
        typeof(NetGame).GetMethod("RemoveServerPlayer",All).Invoke(NetGame.instance,new object[]{receiver});
        if(Doorstop.Entrypoint.Mode=="verify")
        {
            var platform=GameObject.CreatePrimitive(PrimitiveType.Cube);
            platform.name="BodyShapeWalkPlatform";platform.transform.position=new Vector3(400,59.5f,400);platform.transform.localScale=new Vector3(40,1,40);
            float bottom=source.human.GetComponentsInChildren<Collider>().Where(c=>c.enabled && !c.isTrigger).Min(c=>c.bounds.min.y);
            Vector3 offset=new Vector3(400-source.human.transform.position.x,60.05f-bottom,400-source.human.transform.position.z);
            var positions=source.human.rigidbodies.Select(b=>b.position).ToArray();
            for(int i=0;i<positions.Length;i++)source.human.rigidbodies[i].position=positions[i]+offset;
            for(int i=0;i<source.human.rigidbodies.Length;i++){source.human.rigidbodies[i].isKinematic=kinematic[i];source.human.rigidbodies[i].detectCollisions=collisions[i];}
            yield return new WaitForSecondsRealtime(1.5f);
            Vector3 start=source.human.transform.position;
            var inputPatch=new Harmony("yxmod.body-shape-walk-probe");
            var inputMethod=AccessTools.Method(typeof(HumanControls),"HandleInput");
            var prefix=typeof(BodyShapeGameProbe).GetMethod("DriveInput",All);
            inputPatch.Patch(inputMethod,new HarmonyMethod(prefix));
            drivenControls=source.controls;source.human.disableInput=false;
            yield return new WaitForSecondsRealtime(4f);
            drivenControls=null;inputPatch.Unpatch(inputMethod,prefix);
            yield return new WaitForSecondsRealtime(1f);
            float distance=Vector3.Distance(start,source.human.transform.position);
            if(distance<.3f || float.IsNaN(distance) || float.IsInfinity(distance) || Vector3.Distance(source.human.ragdoll.partHead.transform.position,source.human.ragdoll.partHips.transform.position)>3f)throw new Exception("Scaled player movement invalid: "+distance);
            Log("PASS real scaled player movement; distance="+distance.ToString("F4",CultureInfo.InvariantCulture));
            Dump("after-walk",source.human);yield return null;Capture(source.human,"fixed-after-walk.png");
            Destroy(platform);
        }
    }
    static float VisualDistance(Human human)
    {
        foreach(var mesh in human.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            Transform head=null,chest=null;
            foreach(var bone in mesh.bones){if(bone==null)continue;if(bone.name==human.ragdoll.partHead.transform.name)head=bone;if(bone.name==human.ragdoll.partChest.transform.name)chest=bone;}
            if(head!=null && chest!=null)return Vector3.Distance(head.position,chest.position);
        }
        throw new Exception("No body renderer with head and chest bones");
    }
    static float VisualError(Human first,Human second)
    {
        var a=first.player.customization.main.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(m=>m.bones.Length==first.ragdoll.bones.Length).bones;
        var b=second.player.customization.main.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(m=>m.bones.Length==second.ragdoll.bones.Length).bones;
        if(a.Length!=b.Length)throw new Exception("Render bone counts differ");
        float error=0;for(int i=0;i<a.Length;i++)error=Mathf.Max(error,Vector3.Distance(a[i].position,b[i].position));return error;
    }
    static void DriveInput(HumanControls __instance,ref float __0,ref float __1,ref float __2,ref float __3)
    {
        if(__instance!=drivenControls)return;
        __0=1f;__1=0f;__2=0f;__3=0f;
    }
}
