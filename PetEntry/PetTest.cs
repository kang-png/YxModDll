using System;
using System.Reflection;
namespace YxModDll.Mod.Pets {public class PetHostUI {internal static bool petWindowOn;}}
namespace UnityEngine {
 public class MonoBehaviour{}
 public class GameObject{public GameObject(string name){} public void AddComponent(Type t){}}
 public class Object{public static void DontDestroyOnLoad(object o){}}
 public class Debug{public static void LogWarning(string msg){throw new Exception(msg);}}
 public class Time{public static float unscaledTime;}
 public class Rect{public Rect(int a,int b,int c,int d){}}
 public class Screen{public static int width=1920;}
 public class GUI{public static int count;public static bool click; public static bool Button(Rect r,string label){count++;return click;}}
 public class Application{public static void OpenURL(string s){Test.web++;}}
}
namespace Steamworks {public class SteamUtils{public static bool enabled; public static bool IsOverlayEnabled(){return enabled;}}public class SteamFriends{public static void ActivateGameOverlayToWebPage(string s){Test.steam++;}}}
class Test{
 public static int web,steam;
 static void Main(){var obj=new CandyPark.PetButton();foreach(var i in new[]{0,1,2,3,4}){UnityEngine.Time.unscaledTime=i;YxModDll.Mod.Pets.PetHostUI.petWindowOn=i>0&&i<4;UnityEngine.GUI.click=i>=2;Steamworks.SteamUtils.enabled=i==2;foreach(var n in new[]{"Update","OnGUI"})obj.GetType().GetMethod(n,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(obj,null);}
 if(UnityEngine.GUI.count!=3||web!=1||steam!=1)throw new Exception();Console.WriteLine("PASS closed, open, Steam, browser, close");}
}