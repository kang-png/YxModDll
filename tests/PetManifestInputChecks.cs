using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using HarmonyLib;
using UnityEngine;

public sealed partial class PetRuntimeProbe
{
    static string FixtureJson(object value)
    {
        if (value == null) return "null";
        if (value is string) { var s=new StringBuilder("\""); foreach(char c in (string)value) { if (c=='"'||c=='\\') s.Append('\\').Append(c); else if(c<32) s.Append("\\u").Append(((int)c).ToString("x4")); else s.Append(c); } return s.Append('"').ToString(); }
        if (value is bool) return (bool)value?"true":"false";
        if (value is IDictionary) { var rows=new List<string>(); foreach(DictionaryEntry item in (IDictionary)value) rows.Add(FixtureJson(item.Key)+":"+FixtureJson(item.Value)); return "{"+string.Join(",",rows.ToArray())+"}"; }
        if (value is IEnumerable) { var rows=new List<string>(); foreach(object item in (IEnumerable)value) rows.Add(FixtureJson(item)); return "["+string.Join(",",rows.ToArray())+"]"; }
        return Convert.ToString(value,CultureInfo.InvariantCulture);
    }
    IDictionary JsonObject(string json) => (IDictionary)Call(T("PetJson"),"Parse",json);
    void RejectManifest(string json,string description)
    {
        bool rejected=false; try { Call(T("PetManifest"),"Parse",json,"invalid fixture"); } catch (System.Reflection.TargetInvocationException e) { rejected=e.InnerException is FormatException; }
        Check(rejected,description);
    }
    Event replayEvent;
    Vector2 replayPixels;
    EventType replayKind;
    Action replayAssert;
    static bool replayActive, replayHeld;
    static bool replayProcessing;
    static bool replayWindowCallback;
    static bool WindowDragFixture() => !replayWindowCallback;
    static bool replayConsumed;
    static PetRuntimeProbe inputProbe;
    static Vector2 replayNativePoint, replaySurfaceShift;
    static void VirtualInputSurface()
    {
        if (!replayProcessing) return;
        // Native GUI.Button also reads GUIClip's cached desktop cursor directly.
        // Translate input-only GUI geometry under that cursor; render frames keep
        // their real layout. No cursor motion, button result or handler is mocked.
        replaySurfaceShift=replayNativePoint-inputProbe.replayPixels;
        GUI.matrix=Matrix4x4.Translate(new Vector3(replaySurfaceShift.x,replaySurfaceShift.y,0))*GUI.matrix;
    }
    static void PopupInputCoordinates(ref Vector2 __0) { if (replayProcessing) __0-=replaySurfaceShift; }
    static bool MousePositionFixture(ref Vector2 __result)
    {
        if (!replayProcessing) return true;
        __result=GUIUtility.ScreenToGUIPoint(replayNativePoint); return false;
    }
    static bool EventTypeFixture(ref EventType __result)
    {
        if (!replayProcessing) return true;
        __result=replayConsumed?EventType.Used:inputProbe.replayKind; return false;
    }
    static bool RawTypeFixture(ref EventType __result)
    {
        if (!replayProcessing) return true;
        __result=inputProbe.replayKind; return false;
    }
    static bool ControlEventFixture(int __0,ref EventType __result)
    {
        if (!replayProcessing) return true;
        __result=replayConsumed?EventType.Used:GUIUtility.hotControl==0 || GUIUtility.hotControl==__0?inputProbe.replayKind:EventType.Ignore; return false;
    }
    static void EventUsedFixture() { if (replayProcessing) replayConsumed=true; }
    static void InputButtonTrace(Rect __0,GUIContent __1,bool __result)
    {
        if (replayProcessing && (__1.text??"").Contains("完整管理")) Log("MENU BUTTON type="+Event.current.type+" rect="+__0+" mouse="+Event.current.mousePosition+" hot="+GUIUtility.hotControl+" result="+__result);
    }
    static bool MouseFixture(int __0, ref bool __result) { if (!replayActive || __0!=0) return true; __result=replayHeld; return false; }
    void PumpPetGui()
    {
        Event original=Event.current;
        if (replayEvent == null || original.type!=EventType.Layout) { Invoke(system,"OnGUI"); return; }
        Event next=replayEvent; replayEvent=null;
        replayNativePoint=(Vector2)typeof(GUI).Assembly.GetType("UnityEngine.GUIClip").GetMethod("GetAbsoluteMousePosition",All).Invoke(null,null);
        EventType type=original.type; int button=original.button; Vector2 mouse=original.mousePosition;
        try
        {
            replayProcessing=true; replayConsumed=false; original.type=next.type; original.button=next.button; original.mousePosition=replayPixels;
            if ((bool)hostUI.GetField("petWindowOn",All).GetValue(null))
            {
                // Player has no public native Window event queue. Inject into the
                // actual production callback with native scale/clip conversion;
                // normal render events still exercise GUI.Window itself.
                replayWindowCallback=true;
                Type ui=Doorstop.Entrypoint.Product.GetType(Symbol("YxModDll.Mod.UI"),true);
                using ((IDisposable)Call(ui,"BeginGuiScale"))
                {
                    GUI.BeginGroup((Rect)Get(system,"window"));
                    try { Invoke(system,"DrawWindow",0x594D08); }
                    finally { GUI.EndGroup(); }
                }
            }
            else Invoke(system,"OnGUI");
            replayAssert?.Invoke();
        }
        finally { replayWindowCallback=replayProcessing=false; replayAssert=null; Event.current=original; original.type=type; original.button=button; original.mousePosition=mouse; }
    }
    IEnumerator MouseEvent(EventType type, Vector2 pixels,int button,Action assertion=null)
    {
        replayHeld=button==0 && type!=EventType.MouseUp;
        replayPixels=pixels;
        replayKind=type;
        replayEvent=new Event { type=type, mousePosition=pixels, button=button };
        replayAssert=assertion;
        float end=Time.realtimeSinceStartup+2;
        while (replayEvent!=null && Time.realtimeSinceStartup<end) yield return null;
        if (guiError!=null) throw new Exception("real mouse path failed",guiError);
        Check(replayEvent==null,"native IMGUI receives "+type+" button "+button);
    }
    IEnumerator VerifyManifestAndInput()
    {
        Type manifest=T("PetManifest"), growth=T("PetGrowth"), economy=T("PetEconomy"), catalog=T("PetCatalog"), ui=Doorstop.Entrypoint.Product.GetType(Symbol("YxModDll.Mod.UI"),true);
        string baseline=(string)Call(manifest,"BuiltinJson");
        IDictionary data=JsonObject(baseline); IList petRows=(IList)data["pets"], shop=(IList)data["shop"];
        Check(petRows.Count==7 && shop.Count>20,"managed JSON parser reads all original definitions and shop entries in protected Unity");
        string peer=Path.Combine(Path.GetDirectoryName(Doorstop.Entrypoint.Product.Location),"HumanPeer.dll");
        if (File.Exists(peer))
        {
            var human=System.Reflection.Assembly.LoadFrom(peer); Type hc=human.GetType("Public.PetCatalog",true), hs=human.GetType("Public.ShopCatalog",true);
            foreach(object definition in (Array)Call(catalog,"get_All"))
            {
                string id=(string)Property(definition,"PetId"); object other=Call(hc,"Find",id);
                foreach(string profile in new[]{"Growth","Events","Behavior","Dialogue","Mood"})
                {
                    object expected=Property(other,profile), actual=Property(definition,profile);
                    foreach(var field in expected.GetType().GetFields(All).Where(f=>!f.IsStatic))
                        Check(ProfileValue(Get(actual,field.Name))==ProfileValue(field.GetValue(expected)),"JSON preserves "+id+" "+profile+"."+field.Name);
                }
            }
            foreach(object original in (Array)StaticField(hs,"All"))
            {
                string id=(string)Get(original,"id");
                object current=((Array)Call(T("ShopCatalog"),"get_All")).Cast<object>().Single(x=>(string)Get(x,"id")==id);
                Check((int)Get(current,"price")== (int)Get(original,"price"),"original price preserved: "+id);
            }
        }
        // New entries only change JSON. Their assets intentionally reuse a declared
        // existing directory, proving IDs and folders are independent.
        for(int i=0;i<35;i++)
        {
            IDictionary p=JsonObject(FixtureJson(petRows[6])); p["petId"]="fixture"+i; p["displayName"]="新伙伴"+i; petRows.Add(p);
            shop.Add(new Dictionary<string,object>{{"id","pet_fixture"+i},{"name","新伙伴"+i},{"type","Pet"},{"price",1234},{"targetId","fixture"+i},{"skinAction",null}});
        }
        IList skins=(IList)((IDictionary)petRows[0])["skins"];
        for(int i=0;i<20;i++)
        {
            string action="mature_fixture"+i;
            skins.Add(new Dictionary<string,object>{{"name","新皮肤"+i},{"action",action},{"emoteStage",2},{"unlockBond",0}});
            shop.Add(new Dictionary<string,object>{{"id","skin_fixture"+i},{"name","新皮肤"+i},{"type","Skin"},{"price",100},{"targetId","cupcake"},{"skinAction",action}});
        }
        string expanded=FixtureJson(data); object snapshot=Call(manifest,"Parse",expanded,"expanded fixture");
        IEnumerator humanChecks=VerifyHumanManifest(expanded); while(humanChecks.MoveNext()) yield return humanChecks.Current;
        Call(manifest,"Apply",snapshot); Call(growth,"RebindCatalog");
        Check(((Array)Call(catalog,"get_All")).Length==42,"JSON alone adds more than seven pets");
        object panel=Get(system,"panel"); hostUI.GetField("petWindowOn",All).SetValue(null,true);
        foreach(int index in new[]{1,2}) { Invoke(panel,"Navigate",Enum.ToObject(Get(panel,"currentPage").GetType(),index)); IEnumerator frames=Frames(); while(frames.MoveNext()) yield return frames.Current; }
        Check(((Array)Get(panel,"cachedPetRows")).Length==42 && ((Array)Get(panel,"cachedSkinRows")).Length>16 && ((Array)Get(panel,"cachedShopRows")).Length>30,"UI caches grow with JSON beyond every previous capacity");
        int coins=(int)Call(economy,"get_Coins");
        Check((bool)Call(economy,"TryBuy","pet_fixture0") && (int)Call(economy,"get_Coins")==coins-1234,"new JSON pet uses its configured price and existing wallet");
        Call(growth,"ActivatePet","fixture0");
        Check((string)Property(Call(growth,"get_Def"),"PetId")=="fixture0","new JSON pet switches to its own growth save without code changes");
        Call(growth,"ActivatePet","cupcake");
        string invalid=expanded.Replace("\"schemaVersion\":1","\"schemaVersion\":99"); RejectManifest(invalid,"unsupported schema rejected");
        RejectManifest(expanded.Replace("pets/cat","../outside"),"directory traversal rejected");
        RejectManifest(expanded.Replace("\"price\":1234","\"price\":-1"),"negative price rejected");
        RejectManifest(expanded.Replace("\"petId\":\"fixture0\"","\"petId\":\"cat\""),"duplicate pet ID rejected");
        RejectManifest(expanded.Replace("\"hatchTarget\":1000","\"hatchTarget\":NaN"),"non-finite numeric input rejected");
        RejectManifest(expanded.Replace("\"displayName\":\"纸杯蛋糕\"","\"displayName\":\""+new string('猫',22)+"\""),"display names respect the protocol UTF-8 byte limit");
        object wallet=StaticField(economy,"data"); Set(wallet,"gameStats","game_fixture_best:7,"); Call(economy,"Save"); Call(economy,"Reload"); Call(economy,"get_Coins");
        Check((string)Get(StaticField(economy,"data"),"gameStats")=="game_fixture_best:7,","wallet round-trip retains the new author gamestats extension");
        RejectManifest(baseline.Replace("\"defaults\": {","\"defaults\": null,\"discardedDefaults\": {"),"null defaults rejected without recursive fallback");
        string localFile=(string)Call(manifest,"get_LocalFile"),cacheFile=(string)Call(manifest,"get_CacheFile");
        File.WriteAllText(cacheFile,expanded); File.WriteAllText(localFile,baseline);
        Call(manifest,"LoadLocal"); Check(((Array)Call(catalog,"get_All")).Length==7,"local manifest overrides a newer remote cache");
        File.Delete(localFile); Call(manifest,"LoadLocal"); Check(((Array)Call(catalog,"get_All")).Length==42,"cached JSON loads without any network access");
        File.Delete(cacheFile);
        string missingAssets=expanded.Replace("\"spriteDir\":\"pets/cat\"","\"spriteDir\":\"pets/missingfixture\"");
        Call(manifest,"Apply",Call(manifest,"Parse",missingAssets,"missing assets fixture")); Call(growth,"RebindCatalog");
        coins=(int)Call(economy,"get_Coins");
        Check(!(bool)Call(economy,"TryBuy","pet_fixture1") && (int)Call(economy,"get_Coins")==coins,"missing base sprites prevent a purchase without charging the wallet");
        Type service=T("PetAuthorService"); string oldApi=(string)StaticField(service,"ApiBase"),oldRaw=(string)StaticField(service,"RawBase");
        byte[] png=File.ReadAllBytes(Directory.GetFiles(Path.Combine((string)Call(T("PetPaths"),"get_BepInExRoot"),"pets","cat"),"mature_*.png")[0]);
        using(var http=new PetCloudServer(png))
        {
            service.GetField("ApiBase",All).SetValue(null,http.Base+"api/"); service.GetField("RawBase",All).SetValue(null,http.Base+"raw/");
            try
            {
                http.Manifest=expanded;
                IEnumerator refresh=(IEnumerator)Call(T("PetResources"),"DownloadMissing"); while(refresh.MoveNext()) yield return refresh.Current;
                Invoke(system,"Update");
                Check(((Array)Call(catalog,"get_All")).Length==42 && File.Exists(cacheFile),"real UnityWebRequest downloads, applies and atomically caches a JSON manifest");
                http.Manifest="{invalid"; int revision=(int)Call(manifest,"get_Revision");
                refresh=(IEnumerator)Call(T("PetResources"),"DownloadMissing"); while(refresh.MoveNext()) yield return refresh.Current;
                Check((int)Call(manifest,"get_Revision")==revision,"bad remote JSON preserves the last good snapshot");
                http.Manifest=null;
                refresh=(IEnumerator)Call(T("PetResources"),"DownloadMissing"); while(refresh.MoveNext()) yield return refresh.Current;
                Check(((Array)Call(catalog,"get_All")).Length==42,"HTTP 200 empty listing is treated as a missing manifest");
            }
            finally { service.GetField("ApiBase",All).SetValue(null,oldApi); service.GetField("RawBase",All).SetValue(null,oldRaw); }
        }
        File.Delete(cacheFile);
        Call(manifest,"Apply",Call(manifest,"Parse",baseline,"restored baseline")); Call(growth,"RebindCatalog");
        Invoke(system,"OnPetAssetsDownloaded"); Invoke(system,"Update");

        var harmony=new Harmony("yxmod.pet-real-input");
        harmony.Patch(typeof(Input).GetMethod("GetMouseButton"),prefix:new HarmonyMethod(typeof(PetRuntimeProbe),nameof(MouseFixture)));
        replayActive=true;
        GUIUtility.hotControl=0;
        inputProbe=this;
        // Virtual mouse hardware for a hidden Player: native GUIClip caches the
        // real desktop cursor before OnGUI. Feed event properties through native
        // GUI coordinate conversion, while all production handlers, control IDs,
        // native buttons and their results execute normally.
        harmony.Patch(typeof(Event).GetProperty("mousePosition").GetGetMethod(),prefix:new HarmonyMethod(typeof(PetRuntimeProbe),nameof(MousePositionFixture)));
        harmony.Patch(ui.GetMethod(Member(ui,"m","BeginGuiScale"),All),postfix:new HarmonyMethod(typeof(PetRuntimeProbe),nameof(VirtualInputSurface)));
        harmony.Patch(system.GetType().GetMethod("OpenQuickMenu",All),prefix:new HarmonyMethod(typeof(PetRuntimeProbe),nameof(PopupInputCoordinates)));
        harmony.Patch(typeof(Event).GetProperty("type").GetGetMethod(),prefix:new HarmonyMethod(typeof(PetRuntimeProbe),nameof(EventTypeFixture)));
        harmony.Patch(typeof(Event).GetProperty("rawType").GetGetMethod(),prefix:new HarmonyMethod(typeof(PetRuntimeProbe),nameof(RawTypeFixture)));
        harmony.Patch(typeof(Event).GetMethod("GetTypeForControl"),prefix:new HarmonyMethod(typeof(PetRuntimeProbe),nameof(ControlEventFixture)));
        harmony.Patch(typeof(Event).GetMethod("Use"),postfix:new HarmonyMethod(typeof(PetRuntimeProbe),nameof(EventUsedFixture)));
        harmony.Patch(typeof(GUI).GetMethod("Button",All,null,new[]{typeof(Rect),typeof(GUIContent),typeof(GUIStyle)},null),postfix:new HarmonyMethod(typeof(PetRuntimeProbe),nameof(InputButtonTrace)));
        harmony.Patch(typeof(GUI).GetMethod("DragWindow",All,null,new[]{typeof(Rect)},null),prefix:new HarmonyMethod(typeof(PetRuntimeProbe),nameof(WindowDragFixture)));
        object pet=Get(system,"pet");
        foreach(float scale in new[]{0.5f,1f,1.5f,2f})
        {
            Call(ui,"ApplyCustomGuiScale",scale); float zoom=(float)Call(ui,"get_GuiScale");
            foreach(bool managed in new[]{false,true})
            {
                hostUI.GetField("petDisplayMode",All).SetValue(null,1); hostUI.GetField("petWindowOn",All).SetValue(null,managed);
                Invoke(panel,"Navigate",Enum.ToObject(Get(panel,"currentPage").GetType(),0));
                IEnumerator f=Frames(); while(f.MoveNext()) yield return f.Current;
                Invoke(pet,"ResetPhysicsState"); Set(pet,"pos",managed?new Vector2(264,132):new Vector2(500,320));
                Vector2 local=(Vector2)Get(pet,"pos"); Rect win=(Rect)Get(system,"window");
                Vector2 point=(local+(managed?new Vector2(win.x+16,win.y+136):Vector2.zero))*zoom;
                IEnumerator down=MouseEvent(EventType.MouseDown,point,0,()=>Check((bool)Invoke(pet,"get_IsDragging"),"real left press hits "+(managed?"window":"screen")+" pet at global scale "+scale)); while(down.MoveNext()) yield return down.Current;
                IEnumerator drag=MouseEvent(EventType.MouseDrag,point+new Vector2(70,-20)*zoom,0,()=>Check(((Vector2)Get(pet,"pos")-local).magnitude>20,"real mouse drag moves the actual pet")); while(drag.MoveNext()) yield return drag.Current;
                IEnumerator up=MouseEvent(EventType.MouseUp,point+new Vector2(70,-20)*zoom,0,()=>Check(!(bool)Invoke(pet,"get_IsDragging") && GUIUtility.hotControl==0,"real release frees pet capture")); while(up.MoveNext()) yield return up.Current;
                Invoke(pet,"ResetPhysicsState"); Set(pet,"pos",local);
                IEnumerator tapDown=MouseEvent(EventType.MouseDown,point,0); while(tapDown.MoveNext()) yield return tapDown.Current;
                IEnumerator tapUp=MouseEvent(EventType.MouseUp,point,0,()=>Check(!(bool)Invoke(pet,"get_IsDragging"),"real tap completes interaction")); while(tapUp.MoveNext()) yield return tapUp.Current;
                if(managed && scale==1f)
                {
                    IEnumerator outsideDown=MouseEvent(EventType.MouseDown,point,0); while(outsideDown.MoveNext()) yield return outsideDown.Current;
                    IEnumerator outsideUp=MouseEvent(EventType.MouseUp,new Vector2(win.xMax+40,win.yMax+40)*zoom,0,()=>Check(!(bool)Invoke(pet,"get_IsDragging") && GUIUtility.hotControl==0,"release outside the management window clears capture")); while(outsideUp.MoveNext()) yield return outsideUp.Current;
                }
            }
        }
        Call(ui,"ApplyCustomGuiScale",1f); float finalZoom=(float)Call(ui,"get_GuiScale");
        hostUI.GetField("petWindowOn",All).SetValue(null,false);
        IEnumerator screenReady=Frames(); while(screenReady.MoveNext()) yield return screenReady.Current;
        Invoke(pet,"ResetPhysicsState"); Set(pet,"pos",new Vector2(500,320));
        IEnumerator right=MouseEvent(EventType.MouseDown,new Vector2(500,320)*finalZoom,1,()=>Check((bool)Invoke(Get(system,"quickMenu"),"get_Open"),"real right click opens the pet quick menu")); while(right.MoveNext()) yield return right.Current;
        IEnumerator popupFrame=Frames(); while(popupFrame.MoveNext()) yield return popupFrame.Current; SaveFrame("pet-quick-menu.png");
        Rect popup=(Rect)Get(Get(system,"quickMenu"),"rect");
        Vector2 managePoint=new Vector2(popup.x+146,popup.y+192)*finalZoom;
        IEnumerator manageDown=MouseEvent(EventType.MouseDown,managePoint,0); while(manageDown.MoveNext()) yield return manageDown.Current;
        IEnumerator manageUp=MouseEvent(EventType.MouseUp,managePoint,0,()=>Check((bool)hostUI.GetField("petWindowOn",All).GetValue(null),"native quick-menu button opens complete management")); while(manageUp.MoveNext()) yield return manageUp.Current;
        Rect managedWindow=(Rect)Get(system,"window"); Vector2 closePoint=new Vector2(managedWindow.x+524,managedWindow.y+34)*finalZoom;
        IEnumerator closeDown=MouseEvent(EventType.MouseDown,closePoint,0); while(closeDown.MoveNext()) yield return closeDown.Current;
        IEnumerator closeUp=MouseEvent(EventType.MouseUp,closePoint,0,()=>Check(!(bool)hostUI.GetField("petWindowOn",All).GetValue(null),"native close button returns the single pet to its screen mode")); while(closeUp.MoveNext()) yield return closeUp.Current;
        IEnumerator backToScreen=Frames(); while(backToScreen.MoveNext()) yield return backToScreen.Current;
        Vector2 petPoint=(Vector2)Get(pet,"pos")*finalZoom;
        IEnumerator reopen=MouseEvent(EventType.MouseDown,petPoint,1); while(reopen.MoveNext()) yield return reopen.Current;
        IEnumerator escape=MouseEvent(EventType.MouseDown,new Vector2(8,8),0,()=>Check(!(bool)Invoke(Get(system,"quickMenu"),"get_Open"),"outside click dismisses quick menu")); while(escape.MoveNext()) yield return escape.Current;
        Vector2 holdPoint=(Vector2)Get(pet,"pos")*finalZoom;
        IEnumerator held=MouseEvent(EventType.MouseDown,holdPoint,0,()=>Check((bool)Invoke(pet,"get_IsDragging"),"deferred refresh fixture starts a real drag")); while(held.MoveNext()) yield return held.Current;
        Invoke(system,"OnPetAssetsDownloaded"); Invoke(system,"Update"); Check((bool)Get(system,"pendingAssets"),"resource application waits while a real drag owns input");
        Invoke(system,"OnApplicationFocus",false); Check(!(bool)Invoke(pet,"get_IsDragging"),"loss of focus releases a real pet drag");
        Invoke(system,"Update"); Check(!(bool)Get(system,"pendingAssets"),"deferred resources apply after the drag is released");
        Set(pet,"hatching",true); Invoke(system,"OnPetAssetsDownloaded"); Invoke(system,"Update"); Check((bool)Get(system,"pendingAssets"),"resource application waits during hatching"); Set(pet,"hatching",false);
        Call(T("PetCloudSync"),"set_Busy",true); Invoke(system,"Update"); Check((bool)Get(system,"pendingAssets"),"resource application waits during cloud restore"); Call(T("PetCloudSync"),"set_Busy",false); Invoke(system,"Update");
        Call(hostUI,"SetMode",2);
        IEnumerator footFrames=Frames(); while(footFrames.MoveNext()) yield return footFrames.Current;
        MeshRenderer foot=FindObjectsOfType<MeshRenderer>().Single(r=>r.gameObject.name=="RemotePet_76561198000000001");
        Vector3 projected=Camera.main.WorldToScreenPoint(foot.transform.position);
        Vector2 footPoint=new Vector2(projected.x,Screen.height-projected.y);
        IEnumerator footRight=MouseEvent(EventType.MouseDown,footPoint,1,()=>Check((bool)Invoke(Get(system,"quickMenu"),"get_Open"),"right click on the projected local foot pet opens the same menu")); while(footRight.MoveNext()) yield return footRight.Current;
        Invoke(system,"CloseQuickMenu");
        Call(growth,"ActivatePet","jellyfish"); Check((int)hostUI.GetField("petDisplayMode",All).GetValue(null)==1,"switching to a young pet returns follow mode to the screen"); Call(growth,"ActivatePet","cupcake");
        Call(hostUI,"SetMode",2); Call(hostUI,"Toggle"); Check(!(bool)Call(hostUI,"get_Enabled"),"Tab pet switch disables the feature");
        Call(hostUI,"Toggle"); Check((int)hostUI.GetField("petDisplayMode",All).GetValue(null)==2,"Tab switch restores the last follow mode");
        Call(hostUI,"SetMode",1); replayActive=replayHeld=false;
    }
    string ProfileValue(object value)
    {
        if(value==null) return "null";
        if(value.GetType().IsEnum) return value.ToString();
        if(value is string || value.GetType().IsPrimitive) return Convert.ToString(value,CultureInfo.InvariantCulture);
        if(value is IEnumerable) return "["+string.Join(",",((IEnumerable)value).Cast<object>().Select(ProfileValue).ToArray())+"]";
        return "{"+string.Join(",",value.GetType().GetFields(All).Where(f=>!f.IsStatic).Select(f=>ProfileValue(f.GetValue(value))).ToArray())+"}";
    }

    Action humanGuiChecks;
    static string humanResourceFixture;
    static void RouteHumanResource(ref string __0)
    {
        if (humanResourceFixture==null) return;
        const string api="https://gitee.com/api/v5/repos/hr-test/emojis/contents/", raw="https://gitee.com/hr-test/emojis/raw/master/";
        if (__0.StartsWith(api,StringComparison.Ordinal)) __0=humanResourceFixture+"api/"+__0.Substring(api.Length);
        else if (__0.StartsWith(raw,StringComparison.Ordinal)) __0=humanResourceFixture+"raw/"+__0.Substring(raw.Length);
    }
    IEnumerator VerifyHumanManifest(string expanded)
    {
        var human=System.Reflection.Assembly.LoadFrom(Path.Combine(Path.GetDirectoryName(Doorstop.Entrypoint.Product.Location),"HumanPeer.dll"));
        Type manifest=human.GetType("Public.PetManifest",true), catalog=human.GetType("Public.PetCatalog",true), growth=human.GetType("Public.PetGrowth",true);
        Type economy=human.GetType("Public.PetEconomy",true), resources=human.GetType("Public.PetResources",true), cloud=human.GetType("Public.PetCloudSync",true);
        Type systemType=human.GetType("Public.PetSystem",true);
        string json=(string)Call(manifest,"BuiltinJson"), folder=(string)Call(manifest,"get_Folder");
        object original=Call(manifest,"Parse",json,"original HumanMod"), next=Call(manifest,"Parse",expanded,"dynamic HumanMod");
        string source=(string)Call(T("PetPaths"),"get_BepInExRoot");
        foreach(string file in Directory.GetFiles(Path.Combine(source,"pets"),"*.png",SearchOption.AllDirectories))
        {
            string target=Path.Combine(folder,file.Substring(Path.Combine(source,"pets").Length+1));
            Directory.CreateDirectory(Path.GetDirectoryName(target)); File.Copy(file,target,true);
        }
        var fixture=new GameObject("HumanManifestFixture"); fixture.SetActive(false);
        object instance=fixture.AddComponent(systemType); systemType.GetField("instance",All).SetValue(null,instance);
        object pet=Get(instance,"pet"), panel=Get(instance,"panel");
        Call(growth,"Init"); Call(economy,"get_Coins");
        object wallet=StaticField(economy,"data"), save=StaticField(growth,"data");
        Set(wallet,"coins",100000); Set(save,"stage",2); Set(save,"bondExp",1234f);
        string current=(string)Property(Call(growth,"get_Def"),"PetId");
        string local=(string)Call(manifest,"get_LocalFile"), cache=(string)Call(manifest,"get_CacheFile");
        // Redirect transport while the loopback fixture is active. Do not mutate
        // readonly endpoint fields: Unity Mono can inline their first JIT value.
        var transport=new Harmony("humanmod.pet-resource-fixture");
        var get=typeof(UnityEngine.Networking.UnityWebRequest).GetMethod("Get",All,null,new[]{typeof(string)},null);
        try
        {
            Invoke(instance,"QueueCatalog",next,false,false);
            Set(pet,"state",Enum.ToObject(Get(pet,"state").GetType(),1));
            Invoke(instance,"ApplyPendingCatalog");
            Check(((Array)StaticField(catalog,"All")).Length==7,"HumanMod defers JSON during actual pet drag state");
            Set(pet,"state",Enum.ToObject(Get(pet,"state").GetType(),0)); Set(pet,"hatching",true);
            Invoke(instance,"ApplyPendingCatalog");
            Check(((Array)StaticField(catalog,"All")).Length==7,"HumanMod defers JSON during hatching");
            Set(pet,"hatching",false); cloud.GetField("<Busy>k__BackingField",All).SetValue(null,true);
            Invoke(instance,"ApplyPendingCatalog");
            Check(((Array)StaticField(catalog,"All")).Length==7,"HumanMod defers JSON during cloud transfer");
            cloud.GetField("<Busy>k__BackingField",All).SetValue(null,false); Invoke(instance,"ApplyPendingCatalog");
            Check(((Array)StaticField(catalog,"All")).Length==42 && ReferenceEquals(StaticField(growth,"data"),save)
                && (float)Get(save,"bondExp")==1234f && (int)Call(economy,"get_Coins")==100000,"HumanMod applies JSON without reloading growth or wallet");
            humanGuiChecks=()=>GUI.Window(9992,new Rect(20,20,360,398),id=>Invoke(panel,"DrawWindow",pet),"",GUIStyle.none);
            Set(panel,"currentPage",Enum.ToObject(Get(panel,"currentPage").GetType(),1));
            IEnumerator frame=Frames(); while(frame.MoveNext()) yield return frame.Current;
            Check(((Array)Get(panel,"cachedPetRows")).Length==42 && ((Array)Get(panel,"cachedSkinRows")).Length>16,"actual HumanMod pet UI renders expanded JSON without fixed skin/pet capacity");
            Set(panel,"currentPage",Enum.ToObject(Get(panel,"currentPage").GetType(),2));
            frame=Frames(); while(frame.MoveNext()) yield return frame.Current;
            Check(((Array)Get(panel,"cachedShopRows")).Length>30 && (int)Get(panel,"cachedShopRowCount")>30,"actual HumanMod shop renders more than thirty products");
            humanGuiChecks=null;
            Check((bool)Call(economy,"TryBuy","pet_fixture0") && (int)Call(economy,"get_Coins")==98766,"HumanMod JSON purchase uses configured price");
            Call(growth,"ActivatePet","fixture0");
            Check((string)Property(Call(growth,"get_Def"),"PetId")=="fixture0","HumanMod switches to JSON-added pet");
            Call(growth,"ActivatePet",current);
            var missing=JsonObject(expanded); ((IDictionary)((IList)missing["pets"])[8])["spriteDir"]="pets/missing-fixture";
            object missingSnapshot=Call(manifest,"Parse",FixtureJson(missing),"missing sprites"); Call(manifest,"Apply",missingSnapshot); Call(growth,"RebindCatalog");
            int coins=(int)Call(economy,"get_Coins");
            Check(!(bool)Call(economy,"TryBuy","pet_fixture1") && (int)Call(economy,"get_Coins")==coins,"HumanMod refuses missing-sprite purchase without charging wallet");
            File.WriteAllText(cache,json); File.WriteAllText(local,"{broken"); Call(manifest,"LoadLocal");
            Check(((Array)StaticField(catalog,"All")).Length==7 && ((string)Call(manifest,"get_Status")).Contains("使用"),"HumanMod bad local JSON falls back to valid cache and reports why");
            File.Delete(local); File.Delete(cache);
            using(var http=new PetCloudServer(File.ReadAllBytes(Path.Combine(source,"pets/_shared/stage1_8.png"))))
            {
                http.Manifest=expanded; humanResourceFixture=http.Base;
                transport.Patch(get,prefix:new HarmonyMethod(typeof(PetRuntimeProbe),nameof(RouteHumanResource)));
                IEnumerator download=(IEnumerator)Call(resources,"DownloadMissing"); while(download.MoveNext()) yield return download.Current;
                Invoke(instance,"ApplyPendingCatalog");
                Check(((Array)StaticField(catalog,"All")).Length==42 && File.ReadAllText(cache)==expanded,"actual HumanMod UnityWebRequest validates and caches remote manifest");
                Check(File.Exists(Path.Combine(folder,"_shared/未来_1.png")) && !File.Exists(Path.Combine(folder,"_shared/bad_1.png")) && !File.Exists(Path.Combine(folder,"outside.png")),"HumanMod resource download handles Unicode PNG and rejects bad image/path");
                object valid=Call(manifest,"get_Current"); http.Manifest="{broken";
                download=(IEnumerator)Call(resources,"DownloadMissing"); while(download.MoveNext()) yield return download.Current;
                Check(ReferenceEquals(Call(manifest,"get_Current"),valid) && !(bool)Call(resources,"get_Busy"),"HumanMod bad remote JSON preserves valid catalog and releases refresh state");
            }
        }
        finally
        {
            humanGuiChecks=null; humanResourceFixture=null;
            transport.Unpatch(get,HarmonyPatchType.All,transport.Id);
            cloud.GetField("<Busy>k__BackingField",All).SetValue(null,false);
            if(File.Exists(local)) File.Delete(local); if(File.Exists(cache)) File.Delete(cache);
            Call(manifest,"Apply",original); Call(growth,"RebindCatalog");
            systemType.GetField("instance",All).SetValue(null,null); Destroy(fixture);
        }
    }

}
