using System;
using System.Reflection;
using UnityEngine;
using Steamworks;
namespace CandyPark {
 public sealed class PetButton : MonoBehaviour {
  const string Site="https://aaa3e5f30ecf335c9.app.workbuddy.host/?sharecode=OY3Q5I3MPW";
  static bool attached;
  FieldInfo visible;
  float retry;
  bool shown;
  public static void Attach(){
   if(attached) return;
   attached=true;
   try {
    var host=new GameObject("CandyPark.PetButton");
    UnityEngine.Object.DontDestroyOnLoad(host);
    host.AddComponent(typeof(PetButton));
   } catch(Exception e){ Debug.LogWarning(e.Message); }
  }
  void Update(){
   if(Time.unscaledTime<retry) return;
   retry=Time.unscaledTime+.1f;
   try {
    if(visible==null){
     retry=Time.unscaledTime+3;
     foreach(var a in AppDomain.CurrentDomain.GetAssemblies()){
      if(a.GetName().Name!="YxModDll-x64") continue;
      var t=a.GetType("YxModDll.Mod.Pets.PetHostUI");
      if(t!=null) visible=t.GetField("petWindowOn",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic);
      break;
     }
     if(visible==null) return;
     retry=0;
    }
    shown=(bool)visible.GetValue(null);
   } catch(Exception){shown=false;retry=Time.unscaledTime+10;}
  }
  void OnGUI(){
   if(!shown) return;
   var area=new Rect(Screen.width-146,18,128,38);
   if(!GUI.Button(area,"小游戏  |  联机"))return;
   try {
    if(SteamUtils.IsOverlayEnabled()) SteamFriends.ActivateGameOverlayToWebPage(Site);
    else Application.OpenURL(Site);
   } catch(Exception e){Debug.LogWarning(e.Message);}
  }
 }
}