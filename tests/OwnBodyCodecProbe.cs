using System;
using System.IO;
using System.Reflection;
using Multiplayer;
using UnityEngine;

namespace YxModDiagnostics
{
    public static class OwnBodyEntry
    {
        internal static readonly string Output=Path.GetDirectoryName(typeof(OwnBodyEntry).Assembly.Location);
        static bool queued;
        // Invoked by a Mono-attached thread. Unity API calls are deferred to NetGame's main-thread event.
        public static void Start()
        {
            if(queued)return;queued=true;
            File.WriteAllText(Path.Combine(Output,"own-body-codec.txt"),"QUEUED\n");
            if(NetGame.instance==null)throw new InvalidOperationException("No active game");
            NetGame.instance.preUpdate+=BeginMainThread;
        }
        static void BeginMainThread()
        {
            NetGame.instance.preUpdate-=BeginMainThread;
            try { NetGame.instance.gameObject.AddComponent<OwnBodyCodecProbe>(); }
            catch(Exception ex){File.AppendAllText(Path.Combine(Output,"own-body-codec.txt"),"FAIL "+ex+"\n");}
        }
    }

    public sealed class OwnBodyCodecProbe:MonoBehaviour
    {
        Human human; NetPlayer player; Camera preview,originalCamera;
        Rigidbody[] bodies;bool[] kinematic,collisions;
        Transform[] transforms;int[] layers;bool wasInputDisabled,wasEnabled,wasCameraEnabled,finished;
        NetBody[] networkBodies;float until;int frames;MethodInfo rebuild;object recovery;
        static void Log(string text){File.AppendAllText(Path.Combine(OwnBodyEntry.Output,"own-body-codec.txt"),text+"\n");}
        void Start()
        {
            try { Begin(); } catch(Exception ex){Log("FAIL "+ex);Finish();}
        }
        void Begin()
        {
            var game=NetGame.instance;
            if(game==null || game.local==null || game.local.players.Count!=1 || game.players.Count!=1 ||
                Game.currentLevel==null || ReplayRecorder.isPlaying)throw new InvalidOperationException("Requires a loaded level with exactly your one local player");
            player=game.local.players[0];human=player.human;
            if(human==null || !player.isLocalPlayer)throw new InvalidOperationException("Local player not ready");
            FindRecovery();
            bodies=human.rigidbodies;kinematic=new bool[bodies.Length];collisions=new bool[bodies.Length];
            wasInputDisabled=human.disableInput;wasEnabled=human.enabled;
            human.disableInput=true;human.enabled=false;
            for(int i=0;i<bodies.Length;i++){kinematic[i]=bodies[i].isKinematic;collisions[i]=bodies[i].detectCollisions;bodies[i].velocity=Vector3.zero;bodies[i].angularVelocity=Vector3.zero;bodies[i].detectCollisions=false;bodies[i].isKinematic=true;}
            transforms=human.GetComponentsInChildren<Transform>(true);layers=new int[transforms.Length];
            int isolatedLayer=-1;for(int i=31;i>=24;i--)if(string.IsNullOrEmpty(LayerMask.LayerToName(i))){isolatedLayer=i;break;}
            if(isolatedLayer<0)throw new InvalidOperationException("No spare preview layer");
            for(int i=0;i<transforms.Length;i++){layers[i]=transforms[i].gameObject.layer;transforms[i].gameObject.layer=isolatedLayer;}
            originalCamera=player.cameraController.gameCam;wasCameraEnabled=originalCamera.enabled;originalCamera.enabled=false;
            preview=new GameObject("OwnBodyDecodedPreview").AddComponent<Camera>();preview.CopyFrom(originalCamera);
            preview.targetTexture=null;preview.depth=100;preview.enabled=true;preview.cullingMask=1<<isolatedLayer;
            preview.clearFlags=CameraClearFlags.SolidColor;preview.backgroundColor=new Color(.16f,.18f,.22f);preview.fieldOfView=40f;
            networkBodies=human.GetComponentsInChildren<NetBody>();
            if(networkBodies.Length<3)throw new InvalidOperationException("Actual player NetBody components missing");
            foreach(var skin in human.GetComponentsInChildren<SkinnedMeshRenderer>())skin.updateWhenOffscreen=true;
            until=Time.unscaledTime+45f;
            Log("ACTIVE player="+player.skinUserId+" coop="+player.localCoopIndex+" netId="+player.netId+" bodies="+networkBodies.Length+"; duration=45s; own collision disabled");
        }
        void LateUpdate()
        {
            if(finished)return;
            if(human==null || Game.currentLevel==null || Time.unscaledTime>=until || Input.GetKeyDown(KeyCode.F10)){Finish();return;}
            try
            {
                // Raw NaN is supplied only to the serializers. Unity receives finite decoded results.
                foreach(NetBody body in networkBodies)
                {
                    var stream=NetStream.AllocStream();
                    try
                    {
                        bool pos=body.syncPosition==NetBodySyncPosition.Relative || body.syncPosition==NetBodySyncPosition.Absolute || body.syncPosition==NetBodySyncPosition.Local || body.syncPosition==NetBodySyncPosition.World;
                        bool rot=body.syncRotation==NetBodySyncRotation.Relative || body.syncRotation==NetBodySyncRotation.Absolute || body.syncRotation==NetBodySyncRotation.Local || body.syncRotation==NetBodySyncRotation.World;
                        if(!rot || body.syncLocalScale)continue;
                        if(pos)NetVector3.Quantize(new Vector3(float.NaN,float.NaN,float.NaN),body.posRange,body.posfull).Write(stream);
                        NetQuaternion.Quantize(new Quaternion(float.NaN,float.NaN,float.NaN,float.NaN),body.rotfull).Write(stream);
                        stream.Seek(0);body.ApplyState(stream);
                    }
                    finally{stream.Release();}
                }
                Vector3 center=(human.ragdoll.partHead.transform.position+human.ragdoll.partHips.transform.position)*.5f;
                preview.transform.position=center+new Vector3(2.4f,1.1f,-3.8f);preview.transform.LookAt(center);
                if(++frames==10)Capture();
            }
            catch(Exception ex){Log("FAIL applying decoded state: "+ex);Finish();}
        }
        void OnGUI()
        {
            if(finished || preview==null)return;
            GUI.Box(new Rect(20,20,600,75),"本人解码结果测试："+Mathf.CeilToInt(until-Time.unscaledTime)+" 秒后自动恢复\n按 F10 结束测试并重新生成身体");
        }
        void FindRecovery()
        {
            foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if(assembly.GetName().Name!="YxModDll-x64")continue;
                foreach(var type in assembly.GetTypes())
                {
                    if(!typeof(MonoBehaviour).IsAssignableFrom(type))continue;
                    var methods=type.GetMethods(BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly);
                    if(methods.Length!=2)continue;
                    foreach(var method in methods)
                    {
                        var args=method.GetParameters();
                        if(method.ReturnType!=typeof(void) || args.Length!=1 || args[0].ParameterType!=typeof(Human))continue;
                        foreach(var getter in type.GetMethods(BindingFlags.Public|BindingFlags.Static|BindingFlags.DeclaredOnly))
                            if(getter.ReturnType==type && getter.GetParameters().Length==0){recovery=getter.Invoke(null,null);rebuild=method;return;}
                    }
                }
            }
            throw new MissingMethodException("Installed physical body rebuild API not found");
        }
        void Capture()
        {
            var rt=new RenderTexture(1280,900,24);var old=preview.targetTexture;var active=RenderTexture.active;
            preview.targetTexture=rt;preview.Render();RenderTexture.active=rt;
            var texture=new Texture2D(1280,900,TextureFormat.RGB24,false);texture.ReadPixels(new Rect(0,0,1280,900),0,0);texture.Apply();
            File.WriteAllBytes(Path.Combine(OwnBodyEntry.Output,"own-decoded-body.png"),texture.EncodeToPNG());
            preview.targetTexture=old;RenderTexture.active=active;Destroy(texture);Destroy(rt);
            Log("CAPTURED head="+human.ragdoll.partHead.transform.position+" hips="+human.ragdoll.partHips.transform.position);
        }
        void Finish()
        {
            if(finished)return;finished=true;
            if(preview!=null){preview.enabled=false;Destroy(preview.gameObject);}
            if(originalCamera!=null)originalCamera.enabled=wasCameraEnabled;
            if(transforms!=null)for(int i=0;i<transforms.Length;i++)if(transforms[i]!=null)transforms[i].gameObject.layer=layers[i];
            if(human!=null)
            {
                human.disableInput=wasInputDisabled;human.enabled=wasEnabled;
                if(bodies!=null)for(int i=0;i<bodies.Length;i++)if(bodies[i]!=null){bodies[i].isKinematic=kinematic[i];bodies[i].detectCollisions=collisions[i];}
                try {if(rebuild!=null){rebuild.Invoke(recovery,new object[]{human});Log("RESTORED by physical body rebuild");}}
                catch(Exception ex){Log("RESTORE FAILED "+ex);}
            }
            Log("DONE");Destroy(this);
        }
        void OnDestroy(){if(!finished)Finish();}
    }
}
