using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Multiplayer;
using Steamworks;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Doorstop
{
    public static class Entrypoint
    {
        internal static Assembly Product;
        internal static string Output;
        public static void Start()
        {
            string game=Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName);
            Output=File.ReadAllText(Path.Combine(game,"YxModBodyRebuildProbePath.txt")).Trim();
            File.WriteAllText(Path.Combine(Output,"body-rebuild-game.txt"),"ENTRY\n");
            Product=Assembly.LoadFrom(Path.Combine(Output,"BodyRebuildProduct.dll"));
            Product.GetType("Doorstop.Entrypoint",true).GetMethod("Start").Invoke(null,null);
            bool started=false;
            SceneManager.sceneLoaded+=(a,b)=>{
                if(started)return;started=true;
                var go=new GameObject("BodyRebuildGameProbe");UnityEngine.Object.DontDestroyOnLoad(go);go.AddComponent<BodyRebuildGameProbe>();
            };
        }
    }
}

public sealed class BodyRebuildGameProbe:MonoBehaviour
{
    const BindingFlags Flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    int checks;
    bool done;
    readonly List<string> errors=new List<string>();
    static void Log(string text){File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output,"body-rebuild-game.txt"),text+"\n");}
    void Check(bool value,string message){if(!value)throw new Exception(message);checks++;Log("PASS "+message);}
    IEnumerator Start()
    {
        Application.runInBackground=true;
        Application.logMessageReceived+=(text,stack,kind)=>{if(!done && kind==LogType.Exception)errors.Add(text+" "+stack);};
        var work=Run();
        while(true){bool more;try{more=work.MoveNext();}catch(Exception ex){Log("FAIL "+ex);Application.Quit();yield break;}if(!more)break;yield return work.Current;}
        done=true;Log("DONE checks="+checks);Application.Quit();
    }
    IEnumerator Run()
    {
        float deadline=Time.realtimeSinceStartup+65f;bool skipped=false;
        while(App.state!=AppSate.Menu || NetGame.instance==null || NetGame.instance.local==null || NetGame.instance.local.players.Count==0)
        {
            if(Time.realtimeSinceStartup>deadline)throw new TimeoutException("Ready menu");
            if(!skipped && App.state==AppSate.Startup && Game.instance!=null && StartupExperienceController.instance!=null && UnityEngine.Object.FindObjectOfType<Human>()!=null)
            {skipped=true;StartupExperienceController.instance.SkipStartupExperience(null);}
            yield return null;
        }
        var game=NetGame.instance;
        Check(NetGame.isLocal && !NetGame.isServer && !NetGame.isClient,"offline local game; no multiplayer room");
        // Reactor renames types and methods. Locate the component by its public API signatures.
        Type recoveryType=null;MethodInfo one=null,all=null,instance=null;
        foreach(var type in Doorstop.Entrypoint.Product.GetTypes())
        {
            if(!typeof(MonoBehaviour).IsAssignableFrom(type))continue;
            var methods=type.GetMethods(BindingFlags.Public|BindingFlags.Instance|BindingFlags.DeclaredOnly);
            if(methods.Length!=2)continue;
            MethodInfo candidateOne=null,candidateAll=null;
            foreach(var m in methods){var args=m.GetParameters();if(m.ReturnType!=typeof(void))continue;if(args.Length==1 && args[0].ParameterType==typeof(Human))candidateOne=m;if(args.Length==0)candidateAll=m;}
            if(candidateOne==null || candidateAll==null)continue;
            foreach(var getter in type.GetMethods(BindingFlags.Static|BindingFlags.Public|BindingFlags.DeclaredOnly))
                if(getter.ReturnType==type && getter.GetParameters().Length==0){recoveryType=type;one=candidateOne;all=candidateAll;instance=getter;break;}
            if(recoveryType!=null)break;
        }
        Check(recoveryType!=null,"protected recovery API located by signatures");
        var recovery=instance.Invoke(null,null);
        Check(recovery!=null,"protected product recovery component available");
        var paths=(string[])PresetRepository.skinPaths.Clone();
        var first=game.local.players[0];var oldHuman=first.human;var oldRig=oldHuman.ragdoll;
        uint slot=first.localCoopIndex;string skin=Convert.ToBase64String(first.skin.GetCRC());uint oldId=first.netId;
        game.AddLocalPlayer(123u);yield return null;
        Check(game.local.players.Count>=2,"second real local clone created");
        var other=game.local.players[game.local.players.Count-1];int count=game.players.Count;
        other.human.transform.SetParent(first.human.ragdoll.partChest.transform,true);
        first.human.ragdoll.partHead.rigidbody.position+=Vector3.up*3f;
        one.Invoke(recovery,new object[]{first.human});yield return null;yield return null;
        Check(first==null && oldHuman==null && oldRig==null,"old player, Human and physical ragdoll destroyed");
        NetPlayer fresh=null;foreach(var p in game.local.players)if(p.localCoopIndex==slot)fresh=p;
        Check(fresh!=null && fresh.netId!=oldId,"fresh network player with original co-op slot");
        Check(game.players.Count==count && game.local.players.Contains(other),"individual rebuild preserves other local clone and player count");
        Check(other.human!=null && other.human.transform.IsChildOf(other.transform),"carried non-target player survives old body's destruction");
        Check(Convert.ToBase64String(fresh.skin.GetCRC())==skin,"skin preserved across physical rebuild");
        Check((fresh.human.ragdoll.partHead.transform.position-fresh.human.ragdoll.partHips.transform.position).magnitude<2f,"new ragdoll no longer has stretched head");
        for(int i=0;i<paths.Length;i++)Check(paths[i]==PresetRepository.skinPaths[i],"temporary skin path restored slot "+i);
        var peer=new NetHost(new CSteamID(999999),"synthetic-body-test"){hostId=999,isReady=true};
        var add=typeof(NetGame).GetMethod("AddServerPlayer",Flags);
        var remote=(NetPlayer)add.Invoke(game,new object[]{peer,false,"0",7u,new byte[0]});yield return null;
        Check(remote!=null && !remote.isLocalPlayer,"real remote-owned player in offline synthetic roster");
        var before=game.players.ToArray();int total=before.Length;
        all.Invoke(recovery,null);yield return null;yield return null;
        foreach(var p in before)Check(p==null,"all-player rebuild destroys old player object");
        Check(game.players.Count==total && game.local.players.Count==2 && peer.players.Count==1,"all local and synthetic remote slots rebuilt exactly once");
        Check(peer.players[0].host==peer && peer.players[0].localCoopIndex==7u,"remote owner and co-op slot preserved");
        foreach(var p in game.players)foreach(var rb in p.human.rigidbodies)Check(!float.IsNaN(rb.position.x) && !float.IsInfinity(rb.position.x),"replacement body has finite position");
        one.Invoke(recovery,new object[]{null});yield return null;
        Check(game.players.Count==total,"null individual target cannot rebuild whole room");
        Check(errors.Count==0,"no managed runtime exceptions before shutdown: "+string.Join(";",errors.ToArray()));
    }
}
