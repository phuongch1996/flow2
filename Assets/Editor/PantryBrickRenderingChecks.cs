using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Focused texture checks; no campaign progression or gameplay simulation.
public static class PantryBrickRenderingChecks
{
    const BindingFlags F=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    [Serializable] public class Entry {public string name,file,overlay;public int size,screenWidth,width,height,owner,ownerWidth,ownerHeight;public float pitch;public Rect view;public Color32 face;}
    [Serializable] public class Report {public bool legacy;public int assertions;public List<Entry> textures=new List<Entry>();}
    static int assertions;static string output;static bool legacy;
    static object Get(object o,string n)=>o.GetType().GetField(n,F)?.GetValue(o)??o.GetType().GetProperty(n,F)?.GetValue(o);
    static void Set(object o,string n,object v){var field=o.GetType().GetField(n,F);if(field!=null)field.SetValue(o,v);else o.GetType().GetProperty(n,F).SetValue(o,v);}
    static object Call(object o,string n,params object[]a)=>o.GetType().GetMethod(n,F).Invoke(o,a);
    static void Check(bool ok,string message){assertions++;if(!ok)throw new Exception(message);}
    static void Style(PantryGameplay game,float pitch){var method=game.GetType().GetMethod("UpdateBrickTileStyle",F);if(method!=null)method.Invoke(game,new object[]{pitch});}
    static Texture2D Texture(PantryGameplay game){Call(game,"UpdateBoardTexture");return (Texture2D)Get(game,"boardTexture");}
    static void Export(Texture2D texture,string name){File.WriteAllBytes(Path.Combine(output,name+".png"),texture.EncodeToPNG());var colors=texture.GetPixels32();var bytes=new byte[colors.Length*4];for(int i=0;i<colors.Length;i++){bytes[i*4]=colors[i].r;bytes[i*4+1]=colors[i].g;bytes[i*4+2]=colors[i].b;bytes[i*4+3]=colors[i].a;}File.WriteAllBytes(Path.Combine(output,name+".rgba"),bytes);}
    static void FullRebuild(PantryGameplay game){UnityEngine.Object.DestroyImmediate((Texture2D)Get(game,"boardTexture"));Set(game,"boardTexture",null);Set(game,"boardTextureDirty",true);Texture(game);}
    static void CheckIncremental(PantryGameplay game,int cell,int color,string label)
    {
        ((int[])Get(game,"board"))[cell]=color;((int[])Get(game,"pixelHp"))[cell]=color<0?0:1;Set(game,"boardTextureDirty",true);
        var incremental=Texture(game).GetPixels32();FullRebuild(game);
        Check(incremental.SequenceEqual(Texture(game).GetPixels32()),label+" incremental pixels differ from full rebuild");
    }
    static void Ordinary(PantryGameplay game,int size,int screenWidth,Report report)
    {
        var board=(int[])Get(game,"board");Array.Fill(board,0);Array.Fill((int[])Get(game,"pixelHp"),1);Set(game,"boardTextureDirty",true);
        Call(game,"UpdateBoardView");var view=(Rect)Get(game,"boardView");float pitch=304f*(screenWidth/400f)/view.width;
        Style(game,pitch);var texture=Texture(game);var pixels=texture.GetPixels32();
        Check(texture.width==size*16&&texture.height==size*16+5,"Texture geometry changed");
        if(!legacy)Check(texture.filterMode==FilterMode.Bilinear,"Board texture must use bilinear sampling");
        if(!legacy){texture.filterMode=FilterMode.Point;Set(game,"boardTextureDirty",true);Check(Texture(game).filterMode==FilterMode.Bilinear,"Existing point-filtered texture did not adopt the new sampling");}
        Check(texture.wrapMode==TextureWrapMode.Clamp,"Texture must clamp its outer edges");
        Check(pixels.All(c=>c.a==255),"Filled neighbors or exposed bottom front contain transparent gaps");
        var face=(Color32)(Color)Call(game,"BlockColor",0);
        Check(pixels[texture.width/2].b<face.b&&pixels[texture.width/2].a==255,"Exposed bottom front lost its dark depth");
        string name="ordinary-"+size+"-"+screenWidth;Export(texture,name);
        report.textures.Add(new Entry{name=name,file=name,size=size,screenWidth=screenWidth,width=texture.width,height=texture.height,pitch=pitch,view=view,face=face,owner=-1});
        int hole=(size/2)*size+size/2;
        CheckIncremental(game,hole,-1,name+" remove");
        CheckIncremental(game,hole-size,1,name+" recolor projected front");
        CheckIncremental(game,hole,0,name+" refill");
        CheckIncremental(game,(size-1)*size+size/2,-1,name+" remove bottom front");
        CheckIncremental(game,(size-1)*size+size/2,0,name+" refill bottom front");
        CheckIncremental(game,hole-size,0,name+" restore color");
        if(!legacy)
        {
            var before=Texture(game).GetPixels32();Style(game,pitch*.55f);var changed=Texture(game).GetPixels32();
            FullRebuild(game);Check(changed.SequenceEqual(Texture(game).GetPixels32()),name+" style refresh differs from full rebuild");
            if(pitch>3&&pitch<20)Check(!before.SequenceEqual(changed),name+" same-color style refresh did not restamp");
            Style(game,pitch);Texture(game);
        }
    }
    static void OwnerCase(PantryGameplay game,int size,string rule,int width,int height,string asset,Report report)
    {
        var board=(int[])Get(game,"board");Array.Fill(board,0);var rules=(Array)Get(game,"pixelRules");Array.Clear(rules,0,rules.Length);
        var owners=Enumerable.Repeat(-1,board.Length).ToArray();var widths=new int[board.Length];var heights=new int[board.Length];
        int owner=(size/2)*size+size/2;board[owner]=1;rules.SetValue(Enum.Parse(rules.GetType().GetElementType(),rule),owner);widths[owner]=width;heights[owner]=height;
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)owners[owner+y*size+x]=owner;
        Set(game,"pixelOwners",owners);Set(game,"bigWidths",widths);Set(game,"bigHeights",heights);Set(game,"boardTextureDirty",true);
        Style(game,304f*.9f/(size+5f/16f));var texture=Texture(game);var overlays=((IEnumerable)Get(game,"boardOverlays")).Cast<int>().ToArray();
        Check(overlays.SequenceEqual(new[]{owner}),rule+" duplicated owner overlays");
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)Check((int)Call(game,"PixelOwner",owner+y*size+x)==owner,rule+" ownership changed");
        var overlay=(Texture2D)game.GetType().GetMethod("MechanicTexture",F,null,new[]{typeof(string)},null).Invoke(null,new object[]{asset});
        Check(overlay!=null,rule+" actual overlay PNG unavailable");
        Check(overlay.GetPixel(overlay.width/2,overlay.height/2).a>.99f,rule+" overlay center does not cover underlying cell borders");
        string name="owner-"+rule;Export(texture,name);Export(overlay,name+"-overlay");
        report.textures.Add(new Entry{name=name,file=name,overlay=name+"-overlay",size=size,screenWidth=360,width=texture.width,height=texture.height,pitch=304f*.9f/(size+5f/16f),view=(Rect)Get(game,"boardView"),face=(Color32)(Color)Call(game,"BlockColor",0),owner=owner,ownerWidth=width,ownerHeight=height});
        Set(game,"pixelOwners",null);Set(game,"bigWidths",null);Set(game,"bigHeights",null);Array.Clear(rules,0,rules.Length);
    }
    public static void Run()
    {
        string root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));output=Path.Combine(root,"brick-textures");Directory.CreateDirectory(output);legacy=File.Exists(Path.Combine(root,"legacy-export"));var report=new Report{legacy=legacy};int code=0;
        try
        {
            foreach(int size in new[]{32,64,80,100,120})
            {
                var host=new GameObject("brick rendering checks");host.SetActive(false);var game=host.AddComponent<PantryGameplay>();
                try
                {
                    Set(game,"practice",true);Set(game,"Size",size);Set(game,"board",new int[size*size]);Set(game,"artworkPalette",new[]{new Color32(72,166,220,255),new Color32(237,160,75,255)});Call(game,"InitializeLesson");
                    foreach(int screenWidth in new[]{360,390,720,1080})Ordinary(game,size,screenWidth,report);
                    if(size==64){OwnerCase(game,size,"Big",2,2,"7",report);OwnerCase(game,size,"FortressCore",3,2,"33.1",report);}
                }
                finally{UnityEngine.Object.DestroyImmediate(host);}
            }
            var actualHost=new GameObject("actual painting rendering");actualHost.SetActive(false);var actual=actualHost.AddComponent<PantryGameplay>();
            try
            {
                Call(actual,"OpenLevel",55);int size=(int)Get(actual,"Size");var view=(Rect)Get(actual,"boardView");
                foreach(int width in new[]{360,1080})
                {
                    float pitch=304f*(width/400f)/view.width;Style(actual,pitch);var texture=Texture(actual);string name="actual55-"+width;Export(texture,name);
                    report.textures.Add(new Entry{name=name,file=name,size=size,screenWidth=width,width=texture.width,height=texture.height,pitch=pitch,view=view,owner=-1});
                }
            }
            finally{UnityEngine.Object.DestroyImmediate(actualHost);}
            report.assertions=assertions;File.WriteAllText(Path.Combine(root,"brick-rendering.json"),JsonUtility.ToJson(report));Debug.Log("BRICK_RENDER_CHECK PASS "+assertions+" assertions;20 actual texture/scales,incremental remove/recolor/refill/style rebuilds,opaque neighbors,front depth,Big/Fortress owner overlays.");
        }
        catch(Exception e){code=1;Debug.LogError("BRICK_RENDER_CHECK FAIL "+e);}
        EditorApplication.Exit(code);
    }
}
