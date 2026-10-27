using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using YxModDll.Mod.Emoji;

namespace Doorstop
{
    public static class Entrypoint
    {
        internal static string Output;
        public static void Start()
        {
            string runtime = Path.GetDirectoryName(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName);
            Output = Path.GetFullPath(Path.Combine(runtime, ".."));
            File.WriteAllText(Path.Combine(Output, "native-richtext.txt"), "ENTRY\n");
            bool started = false;
            SceneManager.sceneLoaded += (a,b) => { if(started)return;started=true;new GameObject("NativeRichTextProbe").AddComponent<NativeRichTextProbe>(); };
        }
    }
}

public sealed class NativeRichTextProbe : MonoBehaviour
{
    static void Log(string line) { File.AppendAllText(Path.Combine(Doorstop.Entrypoint.Output,"native-richtext.txt"),line+"\n"); }
    IEnumerator Start()
    {
        Application.runInBackground=true;
        try
        {
            foreach(MonoBehaviour other in FindObjectsOfType<MonoBehaviour>())if(other!=this)other.enabled=false;
            var font=Resources.GetBuiltinResource<Font>("Arial.ttf");
            var settings=new TextGenerationSettings { font=font,fontSize=20,fontStyle=FontStyle.Normal,
                color=new Color32(255,165,0,255),richText=true,scaleFactor=1,lineSpacing=1,
                generationExtents=new Vector2(20000,1000),textAnchor=TextAnchor.UpperLeft,
                horizontalOverflow=HorizontalWrapMode.Overflow,verticalOverflow=VerticalWrapMode.Overflow,updateBounds=true };
            using(var generator=new TextGenerator())
            {
                foreach(string color in new[]{"#5BC0E","#5BC0EB","#1234567","#F0A","#F0A8","#GG0000","unknown",""})
                {
                    string sample="A<color="+color+">B</color>C";
                    generator.Populate(sample,settings);
                    var vertices=generator.verts;
                    int[] glyphs=Enumerable.Range(0,Math.Max(0,vertices.Count/4-1)).Where(i=>HasArea(vertices,i)).ToArray();
                    string colors=string.Join(",",glyphs.Select(i=>Hex(vertices[i*4].color)).ToArray());
                    Log("COLOR value="+color+"; glyphs="+glyphs.Length+"; colors="+colors);
                    var custom=EmojiLayout.Build(sample,new EmojiStyle { Size=20,Color=0xFFA500FF },20000,false,true,(text,style)=>10f);
                    string customColors=string.Join(",",custom.Units.Select(unit=>unit.Style.Color.ToString("X8")).ToArray());
                    if(glyphs.Length!=3 || string.Concat(custom.Units.Select(unit=>unit.Text))!="ABC" || colors!=customColors)
                        throw new Exception("Custom/native color mismatch for "+color+": "+customColors+" vs "+colors);
                    Log("PASS custom matches native color="+color);
                }
                string reported="<size=20><color=#5BC0EB>✿</color></size><size=18><b><color=#5BC0E>海</color></b></size><size=22><i><color=#FF1493>带</color></i></size><size=20><color=#FFD700>๑</color></size>";
                generator.Populate(reported,settings);
                int[] reportedGlyphs=Enumerable.Range(0,Math.Max(0,generator.verts.Count/4-1)).Where(i=>HasArea(generator.verts,i)).ToArray();
                Log("REPORTED glyphs="+reportedGlyphs.Length+"; colors="+string.Join(",",reportedGlyphs.Select(i=>Hex(generator.verts[i*4].color)).ToArray()));
                var reportedCustom=EmojiLayout.Build(reported,new EmojiStyle { Size=20,Color=0xFFA500FF },20000,false,true,(text,style)=>10f);
                if(reportedGlyphs.Length!=4 || string.Concat(reportedCustom.Units.Select(unit=>unit.Text))!="✿海带๑" ||
                    !reportedGlyphs.Select(i=>Hex(generator.verts[i*4].color)).SequenceEqual(reportedCustom.Units.Select(unit=>unit.Style.Color.ToString("X8"))))
                    throw new Exception("Reported nickname does not match native glyph colors");
                Log("PASS reported nickname matches native text and colors");
            }
            Log("DONE Unity="+Application.unityVersion);
        }
        catch(Exception error){Log("FAIL "+error);}
        Application.Quit();
        yield break;
    }
    static bool HasArea(System.Collections.Generic.IList<UIVertex> vertices,int quad)
    { var a=vertices[quad*4].position;var b=vertices[quad*4+1].position;var c=vertices[quad*4+2].position;return Vector3.Cross(b-a,c-a).sqrMagnitude>0.001f; }
    static string Hex(Color32 color){return color.r.ToString("X2")+color.g.ToString("X2")+color.b.ToString("X2")+color.a.ToString("X2");}
}
