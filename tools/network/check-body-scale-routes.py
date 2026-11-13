"""Run real current/3.0 scale send and receive code against the existing game/Steam fixture."""
import os
from datetime import date
from pathlib import Path
import re
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parents[2]
OLD = 'ded373cfa34f0e73b9a41393a242ad154af44f3d'  # Last source revision before the 4.0 version bump.


def method(source, name, signature=None):
    matches = list(re.finditer(r'(?m)^        (?:public|private|internal) static [^\n]*\b' + name + r'\(', source))
    if signature:
        matches = [m for m in matches if signature in source[m.start():source.index('{', m.start())]]
    assert len(matches) == 1, (name, len(matches))
    start = matches[0].start()
    opening = source.index('{', start)
    end = re.search(r'(?m)^        }', source[opening:])
    return source[start:opening + end.end()]


def scale_branch(source, server):
    marker = ('else if' if server else 'if') + ' (nick == YxModMsgStr("scale") && msg.Length != 0)'
    opening = source.index('{', source.index(marker))
    depth, pos = 1, opening + 1
    while depth:
        if source[pos] == '{':
            depth += 1
        elif source[pos] == '}':
            depth -= 1
        pos += 1
    return source[opening:pos]


current = (ROOT / 'YxModDll/Mod/Chat.cs').read_text('utf-8-sig')
ui = (ROOT / 'YxModDll/Mod/UI_WanJia.cs').read_text('utf-8-sig')
old = subprocess.check_output(['git', 'show', OLD + ':YxModDll/Mod/Chat.cs'], cwd=ROOT, text=True, encoding='utf-8')
old_ui = subprocess.check_output(['git', 'show', OLD + ':YxModDll/Mod/UI_WanJia.cs'], cwd=ROOT, text=True, encoding='utf-8')
old_p2p = subprocess.check_output(['git', 'show', '111d967:YxModDll/Mod/ModNetwork.cs'], cwd=ROOT, text=True, encoding='utf-8')
old_p2p = old_p2p.replace('internal sealed class ModNetwork', 'internal sealed class UnupdatedModNetwork')
stubs = 'public sealed class Packet' + (ROOT / 'tools/network/BodyScaleTests.cs').read_text('utf-8-sig').split('public sealed class Packet', 1)[1]
stubs = stubs.replace('public static class Chat', 'public static partial class Chat').replace('public static class UI_WanJia', 'public static partial class UI_WanJia')
stubs = stubs.replace('public static bool YxModServer;', 'public static bool YxModServer, KeJiQuanXian;')
stubs = stubs.replace('public uint hostId;', 'public uint hostId; public string name="fixture";')
stubs = stubs.replace('public object ragdoll = new object();', 'public TestRagdoll ragdoll = new TestRagdoll();')
stubs = stubs.replace('public static void OnReceiveChatServer(NetHost host, NetStream stream) { Deliveries++; }', 'public static void OnReceiveChatServer(NetHost host, NetStream stream) { Deliveries++; ServerScale(host,stream.Texts[0],stream.Texts[1]); }')
stubs = stubs.replace('public static void OnReceiveChatClient(NetStream stream) { Deliveries++; }', 'public static void OnReceiveChatClient(NetStream stream) { Deliveries++; if(stream.Texts[0]=="[YxMod]") YxMod.YxModServer=true; else ClientScale(stream.Texts[0],stream.Texts[1]); }')
stubs = stubs.replace('public class NetStream { public void WriteNetId(uint value) { } public void Write(string text) { } public void Seek(int at) { } public void Release() { } }', 'public class NetStream { public uint From; public List<string> Texts=new List<string>(); public void WriteNetId(uint value) { From=value; } public void Write(string text) { Texts.Add(text); } public void Seek(int at) { } public NetStream Release() { return null; } }')
stubs = stubs.replace('public List<NetPlayer> players = new List<NetPlayer>();\n        public static NetStream', '''public List<NetPlayer> players = new List<NetPlayer>();
        public List<NetHost> readyclients=new List<NetHost>();
        public List<Tuple<NetHost,NetStream>> Legacy=new List<Tuple<NetHost,NetStream>>();
        public void SendReliableToServer(NetStream s) { Legacy.Add(Tuple.Create(server,s)); }
        public void SendReliable(NetHost h,NetStream s) { Legacy.Add(Tuple.Create(h,s)); }
        public NetHost FindReadyHost(uint id) { return players.Where(p=>p.host.hostId==id).Select(p=>p.host).FirstOrDefault(); }
        public static NetStream''')
helpers = '''private static bool IsGListDebugNick(string n)=>false;
private static string PreviewForGListLog(string s)=>s;
public static string YxModMsgStr(string s)=>"[YxMod]["+s+"]";
'''
chat = 'namespace YxModDll.Mod { public static partial class Chat { ' + helpers
chat += method(current, 'SendYxModMsgClient', 'string YxModMsg, string humanID') + method(current, 'SendYxModMsgServer', 'string YxModMsg, string msg')
chat += 'public static void ServerScale(NetHost client,string nick,string msg,bool isDev=false){' + scale_branch(current, True) + '}'
chat += 'public static void ClientScale(string nick,string msg){' + scale_branch(current, False) + '}'
chat += '} public static class IPUtils { public static void LogTrace(string text){} } }'
legacy = 'namespace YxModDll.Mod { public static class OldChat { ' + helpers
legacy += method(old, 'SendYxModMsgClient', 'string YxModMsg, string humanID') + method(old, 'SendYxModMsgServer', 'string YxModMsg, string msg')
legacy += 'public static void ServerScale(NetHost client,string nick,string msg,bool isDev=false){' + scale_branch(old, True).replace('Chat.SendYxModMsgServer', 'OldChat.SendYxModMsgServer') + '}'
legacy += 'public static void ClientScale(string nick,string msg){' + scale_branch(old, False) + '}'
legacy += '} }'
uis = 'namespace YxModDll.Mod { public static partial class UI_WanJia { public static Human human; private static bool KeJiZiJi()=>human!=null && human.player.host==NetGame.instance.local; private static bool IsDeveloperClient()=>false;'
uis += method(ui, 'ScaleSync') + method(ui, 'BuildHumanScaleMessage')
uis += 'public static void Change(Human h,float value){human=h; ScaleSync(h,head:value);} } }'
old_setter = method(old_ui, 'SetHumanScaleByPart')
parts = sorted(set(re.findall(r'human\.ragdoll\.(\w+)\.transform', old_setter)))
old_ui_code = 'namespace YxModDll.Mod { public static class OldUI { private static bool KeJiZiJi()=>true; private static bool IsDeveloperClient()=>false;'
old_ui_code += old_setter + method(old_ui, 'ScaleSync').replace('UI_WanJia.', 'OldUI.').replace('Chat.', 'OldChat.')
old_ui_code += 'public static void Change(Human h,float value){ScaleSync(h,head:value);} } }'
old_ui_code += 'public sealed class TestRagdoll { ' + ''.join('public TestPart ' + part + '=new TestPart();' for part in parts) + '}'
old_ui_code += '''public sealed class TestPart { public TestTransform transform=new TestTransform(); }
public sealed class TestTransform { public Vector3 localScale=Vector3.one; }
namespace UnityEngine { public struct Vector3 { public float x; public static Vector3 one=>new Vector3{x=1}; public static Vector3 operator*(Vector3 v,float s)=>new Vector3{x=v.x*s}; } }
'''
MAIN = r'''
public static class RouteChecks {
static int checks; static void Check(bool b,string s){if(!b)throw new Exception(s);checks++;Console.WriteLine("PASS "+s);}
static NetGame game; static NetHost host,local,peer,old;
static NetHost Add(ulong steam,uint id){var h=new NetHost{hostId=id};var p=new NetPlayer{host=h,skinUserId=steam.ToString()};p.human=new Human{player=p};h.players.Add(p);game.players.Add(p);return h;}
static void Hello(ulong id){Steamworks.SteamNetworking.Inbox.Enqueue(new Packet{Id=id,Data=ModWire.Pack(id.ToString(),ModWire.Hello,ModWire.Description("YxMod","test",ModCaps.YxMessages,(uint)id+100))});ModChannel.Tick();}
static void Clear(){game.Legacy.Clear();Steamworks.SteamNetworking.Sent.Clear();}
static int P2P(ulong target)=>Steamworks.SteamNetworking.Sent.Count(p=>p.Id==target && p.Data[2+p.Data[1]]==ModWire.YxMessage);
public static void Main(){
game=NetGame.instance=new NetGame();host=Add(1,1);local=Add(10,2);peer=Add(20,3);old=Add(40,4);game.local=local;game.server=host;
var network=new ModNetwork();typeof(ModNetwork).GetMethod("Awake",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(network,null);ModChannel.Tick();Hello(20);
YxMod.YxModServer=true;Clear();UI_WanJia.Change(local.players[0].human,1.7f);
Check(game.Legacy.Count==1&&P2P(20)==0,"3.0 host: current UI sends one legacy request and zero peer broadcasts");
var request=game.Legacy[0].Item2;Check(request.Texts[0]=="[YxMod][scale]"&&request.Texts[1].StartsWith("2;1.7|"),"current request retains legacy wire layout");
NetGame.isClient=false;NetGame.isServer=true;game.local=host;game.readyclients.AddRange(new[]{local,peer,old});foreach(var h in game.readyclients)h.players[0].human.Ext.isClient=true;
Clear();OldChat.ServerScale(local,request.Texts[0],request.Texts[1]);
Check(game.Legacy.Count==3&&game.readyclients.All(h=>game.Legacy.Count(s=>s.Item1==h)==1),"actual 3.0 host branch relays once to each Mod client");
Check(local.players[0].human.Ext.scaleHead==1.7f,"3.0 host parses current client's scale");
local.players[0].human.Ext.scaleHead=1;Chat.ClientScale(request.Texts[0],request.Texts[1]);Check(local.players[0].human.Ext.scaleHead==1.7f,"current client receives 3.0 host's legacy state");
local.players[0].human.Ext.scaleHead=1;OldChat.ClientScale(request.Texts[0],request.Texts[1]);Check(local.players[0].human.Ext.scaleHead==1.7f,"3.0 client receives legacy state");
Clear();UI_WanJia.Change(host.players[0].human,1.8f);
Check(P2P(20)==1&&game.Legacy.Count==2&&!game.Legacy.Any(s=>s.Item1==peer),"current host: one P2P send to capable client, one Chat send per old client, no dual send");
Clear();Chat.ServerScale(local,request.Texts[0],request.Texts[1]);
Check(P2P(20)==1&&game.Legacy.Count==2,"current host relay: each observer receives once by its supported transport");
NetGame.isServer=false;NetGame.isClient=true;game.local=local;Hello(1);Clear();UI_WanJia.Change(local.players[0].human,1.9f);BodyScaleSync.Tick();
Check(P2P(1)==1&&P2P(20)==0&&game.Legacy.Count==0,"current YxMod host: one P2P request to host, zero Chat fallback and zero direct peer messages");
Clear();OldChat.SendYxModMsgClient("[YxMod][scale]","2;2|1|1|1|1|1|1");
Check(game.Legacy.Count==1&&Steamworks.SteamNetworking.Sent.Count==0,"actual 3.0 sender uses Chat only");
NetGame.isClient=false;NetGame.isServer=true;game.local=host;Clear();Chat.ServerScale(local,"[YxMod][scale]","2;2|1|1|1|1|1|1");
Check(local.players[0].human.Ext.scaleHead==2&&P2P(20)==1,"current host accepts 3.0 sender and relays to P2P observers");
Clear();host.players[0].human.Ext.scaleHead=1;OldUI.Change(host.players[0].human,1.7f);
Check(host.players[0].human.ragdoll.partHead.transform.localScale.x==1.7f&&game.Legacy.All(s=>s.Item2.Texts[1].StartsWith("1;1|")),"existing 3.0 preset bug: explicit scale changes the host bone but old sender serializes stale extension state");
NetGame.isServer=false;NetGame.isClient=true;game.local=local;YxMod.YxModServer=false;Clear();OldUI.Change(local.players[0].human,1.8f);
Check(local.players[0].human.ragdoll.partHead.transform.localScale.x==1.8f&&game.Legacy.Count==0&&Steamworks.SteamNetworking.Sent.Count==0,"vanilla host: actual 3.0 UI changes locally without any outgoing scale message");
var originalReceive=typeof(UnupdatedModNetwork).GetMethod("Receive",BindingFlags.NonPublic|BindingFlags.Static);
var scaleMessage=ModWire.Message(0,"[YxMod][scale]","3;2|1|1|1|1|1|1");
peer.players[0].human.Ext.scaleHead=1;
originalReceive.Invoke(null,new object[]{ModChannel.Get(20),ModWire.YxMessage,scaleMessage});
Check(peer.players[0].human.Ext.scaleHead==1,"unupdated 4.0 ignores direct peer scale even with original nickname and payload");
originalReceive.Invoke(null,new object[]{ModChannel.Get(1),ModWire.YxMessage,scaleMessage});
Check(peer.players[0].human.Ext.scaleHead==2,"unupdated 4.0 accepts the same scale payload when delivered by the host");
peer.players[0].human.Ext.scaleHead=1;
typeof(ModNetwork).GetMethod("Receive",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{ModChannel.Get(20),ModWire.YxMessage,scaleMessage});
Check(peer.players[0].human.Ext.scaleHead==2,"updated receiver accepts direct peer scale using the original protocol");
Console.WriteLine("Passed "+checks+" production routing checks against pre-4.0 source ded373cf.");
}
}
'''
HEADER = 'using System; using System.Linq; using System.Reflection; using System.Collections.Generic; using HffMod.Interop; using Multiplayer; using Steamworks; using UnityEngine; using YxModDll.Mod; using YxModDll.Patches;\n'
vswhere = Path(os.environ['ProgramFiles(x86)']) / 'Microsoft Visual Studio/Installer/vswhere.exe'
csc = subprocess.check_output([str(vswhere), '-latest', '-products', '*', '-find', 'MSBuild/**/Bin/Roslyn/csc.exe'], encoding='utf-8').splitlines()[0]
cleanup = Path(os.environ['USERPROFILE']) / 'Documents/Codex/_cleanup' / date.today().isoformat()
cleanup.mkdir(parents=True, exist_ok=True)
with tempfile.TemporaryDirectory(prefix='body-routes-', dir=cleanup) as temp:
    temp = Path(temp)
    source, exe = temp / 'Routes.cs', temp / 'Routes.exe'
    old_receiver = temp / 'UnupdatedModNetwork.cs'
    old_receiver.write_text(old_p2p, encoding='utf-8')
    source.write_text(HEADER + stubs + chat + legacy + uis + old_ui_code + MAIN, encoding='utf-8')
    result = subprocess.run([csc, '/nologo', '/target:exe', '/optimize+', '/main:RouteChecks', '/out:' + str(exe),
                             str(ROOT / 'shared/ModChannel.cs'), str(ROOT / 'YxModDll/Mod/ModNetwork.cs'),
                             str(ROOT / 'YxModDll/Mod/BodyScaleSync.cs'), str(source), str(old_receiver)], stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    print(result.stdout.decode('mbcs', errors='replace'), end='')
    result.check_returncode()
    subprocess.run([str(exe)], check=True)
