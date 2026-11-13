"""Exercise production teleport/head menu and map routing with the Steam fixture."""
import os
from datetime import date
from pathlib import Path
import re
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]


def method(source, name):
    match = re.search(r'(?m)^        (?:public|private) static void ' + name + r'\(string sourceToken,', source)
    assert match, name
    opening = source.index('{', match.start())
    end = re.search(r'(?m)^        }', source[opening:])
    return source[match.start():opening + end.end()]


stubs = 'public sealed class Packet' + (ROOT / 'tools/network/BodyScaleTests.cs').read_text('utf-8-sig').split('public sealed class Packet', 1)[1]
stubs = stubs.replace('public sealed class Human {', 'public sealed class Human { public static List<Human> all = new List<Human>();')
stubs = stubs.replace('public static bool YxModServer;', 'public static bool YxModServer, KeJiQuanXian; public static void ChuanSong(Human a,Human b){} public static void SetGuaJian(Human a,Human b){} public static void QuXiaoGuaJian(Human h){}')
stubs = stubs.replace('public bool wutiguajian, isClient;', 'public bool wutiguajian, isClient; public Human bei_human;')
stubs = stubs.replace('public static class Chat', 'public static partial class Chat').replace('public static class UI {', 'public static partial class UI {')
stubs = stubs.replace('isServer, isNetStarted', 'isServer, isLocal, isNetStarted')
stubs = stubs.replace('public static NetStream BeginMessage', 'public int Legacy; public void SendReliableToServer(NetStream s){Legacy++;} public static NetStream BeginMessage')
stubs = stubs.replace('public class NetHost {', 'public class NetHost { public string name="fixture";')
stubs = stubs.replace('public void Release() { }', 'public NetStream Release() { return null; }')

world = (ROOT / 'YxModDll/Mod/WorldMapInteractions.cs').read_text('utf-8-sig')
world = 'namespace YxModDll.Mod { ' + world[world.index('    internal enum WorldMapAction'):]
chat = (ROOT / 'YxModDll/Mod/Chat.cs').read_text('utf-8-sig')
start = chat.index('        public static void SendYxModMsgClient(string YxModMsg, string humanID)')
opening = chat.index('{', start)
end = re.search(r'(?m)^        }', chat[opening:])
chat = 'namespace YxModDll.Mod { public static partial class Chat {' + chat[start:opening + end.end()] + '} }'
menus = 'namespace YxModDll.Mod {'
for cls, name in [('UI_ChuanSong', 'ChuanSongZhi'), ('UI_XuanFu', 'XuanFuYu')]:
    source = (ROOT / f'YxModDll/Mod/{cls}.cs').read_text('utf-8-sig')
    menus += f'public static class {cls} {{ public static void Request(Human a,Human b) => {name}(Chat.GetHumanTargetToken(a),Chat.GetHumanTargetToken(b),1,2);'
    menus += method(source, name) + '}'
menus += '}'
extras = r'''
namespace YxModDll.Mod {
public static partial class Chat {
 public static List<string> Lines=new List<string>();
 public static void Send(string s,bool b){Lines.Add(s);}
 public static void TiShi(string s){}
 public static bool IsLocalDeveloper()=>false;
 public static string YxModMsgStr(string s)=>"[YxMod]["+s+"]";
 public static string GetHumanTargetToken(Human h)=>h.player.skinUserId+"#"+h.player.localCoopIndex;
 private static bool IsGListDebugNick(string s)=>false;
 private static string PreviewForGListLog(string s)=>s;
}
public static partial class UI {
 public static Human GetHumanByTargetTokenOrListIndex(string s,int i,bool b)=>Human.all.FirstOrDefault(h=>Chat.GetHumanTargetToken(h)==s);
 public static int GetHumanListIndex(Human h,bool b)=>Human.all.IndexOf(h)+1;
}
public static class IPUtils {public static void LogTrace(string s){}}
public static class UI_SheZhi {public static bool developerNormalPlayerUi;}
public static class UI_GongNeng {public static bool chuansongxitong_KaiGuan,guajianxitong_KaiGuan; public static void ChuanSongXiTong(){} public static void GuaJianXiTong(){}}
public static class UI_Main {public static bool ShowChuanSongUI,ShowXuanFuUI;}
public static class UI_CaiDan {public static void JiXu(){}}
public enum UiState {ChuanSong,XuanFu}
public static class MiniMap {public static bool TryCompletePlayerSubMenu(UiState s)=>false;}
public static class c_BeiRen {public static void BeiRen(Human a,Human b){} public static void QuXiaoBeiRen(Human h){}}
public static class ShadowFollowManager {public static void StartFollow(Human a,Human b,float f){} public static void StopFollow(Human h){}}
}
'''
main = r'''
public static class ControlRoutes {
 static int checks; static NetGame game; static Human a,b;
 static void Check(bool ok,string s){if(!ok)throw new Exception(s);checks++;Console.WriteLine("PASS "+s);}
 static NetHost Add(ulong id,uint hostId,uint coop=0){var h=new NetHost{hostId=hostId}; var p=new NetPlayer{host=h,skinUserId=id.ToString(),localCoopIndex=coop}; p.human=new Human{player=p}; h.players.Add(p); game.players.Add(p); Human.all.Add(p.human); return h;}
 static void Clear(){SteamNetworking.Sent.Clear();Chat.Lines.Clear();game.Legacy=0;}
 static void Hello(string mod,ModCaps caps){ModChannel.Reset();ModChannel.Initialize("YxMod","test",ModCaps.Controls|ModCaps.YxMessages);ModChannel.Tick();SteamNetworking.Inbox.Enqueue(new Packet{Id=1,Data=ModWire.Pack("1",ModWire.Hello,ModWire.Description(mod,"test",caps,101))});ModChannel.Tick();Clear();}
 static void Packet(byte command){Check(Chat.Lines.Count==0&&game.Legacy==0,"no chat transport");Check(SteamNetworking.Sent.Count==1&&SteamNetworking.Sent[0].Id==1,"one request only to host");var data=SteamNetworking.Sent[0].Data;int p=2+data[1];Check(data[p++]==command,"correct control opcode");string from,to;Check(ModWire.ReadText(data,ref p,data.Length,32,out from)&&ModWire.ReadText(data,ref p,data.Length,32,out to)&&p==data.Length&&from=="10#1"&&to=="20#0","stable player and split-screen tokens");}
 public static void Main(){
 game=NetGame.instance=new NetGame();game.server=Add(1,1);game.local=Add(10,2,1);a=game.local.players[0].human;b=Add(20,3).players[0].human;
 Hello("HumanMod",ModCaps.Controls);
 Check(ModNetwork.HumanHostControls&&!WorldMapActions.UseChatCommands,"negotiated HumanMod bypasses chat compatibility");
 Check(WorldMapActions.CanRequest(out var reason),"HumanMod request allowed without Yx-only permission flag");
 UI_ChuanSong.Request(a,b);Packet(ModWire.Teleport);Clear();
 UI_XuanFu.Request(a,b);Packet(ModWire.Levitate);Clear();
 Check(WorldMapActions.TryExecute(WorldMapAction.Teleport,a,b,out reason),"map teleport accepted");Packet(ModWire.Teleport);Clear();
 Check(WorldMapActions.TryExecute(WorldMapAction.Head,a,b,out reason),"map head accepted");Packet(ModWire.Levitate);Clear();
 Check(!WorldMapActions.TryExecute(WorldMapAction.Head,a,a,out reason)&&SteamNetworking.Sent.Count==0,"invalid target rejected");
 ModChannel.Reset();Clear();Check(WorldMapActions.UseChatCommands,"unrecognized host retains chat compatibility");
 UI_ChuanSong.Request(a,b);Check(Chat.Lines.SequenceEqual(new[]{"tp 2 3"})&&SteamNetworking.Sent.Count==0,"ordinary host teleport remains chat");Clear();
 UI_XuanFu.Request(a,b);Check(Chat.Lines.SequenceEqual(new[]{"ntp 2 3"})&&SteamNetworking.Sent.Count==0,"ordinary host head remains chat");Clear();
 YxMod.YxModServer=true;YxMod.KeJiQuanXian=true;
 UI_ChuanSong.Request(a,b);Check(game.Legacy==1&&Chat.Lines.Count==0&&SteamNetworking.Sent.Count==0,"old Yx host retains legacy functional request");Clear();
 Hello("YxMod",ModCaps.YxMessages|ModCaps.Controls);UI_XuanFu.Request(a,b);
 Check(SteamNetworking.Sent.Count==1&&SteamNetworking.Sent[0].Data[2+SteamNetworking.Sent[0].Data[1]]==ModWire.YxMessage&&game.Legacy==0&&Chat.Lines.Count==0,"new Yx host retains P2P YxMessage route");
 Console.WriteLine("Passed "+checks+" production control routing checks.");
 }
}
'''
panel = (ROOT / 'YxModDll/Mod/UI_WanJia.cs').read_text('utf-8-sig')
assert 'if (canControl || ModNetwork.HumanHostControls || WorldMapActions.UseChatCommands)' in panel, 'HumanMod menu buttons must remain visible'
header = 'using System; using System.Linq; using System.Reflection; using System.Collections.Generic; using HffMod.Interop; using Multiplayer; using Steamworks; using UnityEngine; using YxModDll.Mod; using YxModDll.Patches;\n'
vswhere = Path(os.environ['ProgramFiles(x86)']) / 'Microsoft Visual Studio/Installer/vswhere.exe'
csc = subprocess.check_output([str(vswhere), '-latest', '-products', '*', '-find', 'MSBuild/**/Bin/Roslyn/csc.exe'], encoding='utf-8').splitlines()[0]
cleanup = Path(os.environ['USERPROFILE']) / 'Documents/Codex/_cleanup' / date.today().isoformat()
cleanup.mkdir(parents=True, exist_ok=True)
with tempfile.TemporaryDirectory(prefix='control-routes-', dir=cleanup) as temp:
    source, exe = Path(temp) / 'Routes.cs', Path(temp) / 'Routes.exe'
    source.write_text(header + stubs + extras + world + chat + menus + main, encoding='utf-8')
    result = subprocess.run([csc, '/nologo', '/target:exe', '/optimize+', '/main:ControlRoutes', '/out:' + str(exe),
                             str(ROOT / 'shared/ModChannel.cs'), str(ROOT / 'YxModDll/Mod/ModNetwork.cs'),
                             str(ROOT / 'YxModDll/Mod/BodyScaleSync.cs'), str(source)], stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    print(result.stdout.decode('utf-8', errors='replace'), end='')
    result.check_returncode()
    subprocess.run([str(exe)], check=True)
