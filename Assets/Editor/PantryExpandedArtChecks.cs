using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

// All numerical and untouched-board expectations are a read-only runtime
// snapshot taken before the 1101-level art expansion, not current generation output.
public static class PantryExpandedArtChecks
{
    private const BindingFlags F=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    [Serializable]public class Baseline {public Row[] levels;}
    [Serializable]public class Row {public int level,size,total;public string aircraftSignature,pointsSignature,boardSignature;}
    [Serializable]public class Scope {public Selection selection;}
    [Serializable]public class Selection {public int count;public int[] ids;}
    [Serializable]public class PlaybackBaseline {public Playback[] playbacks;}
    [Serializable]public class Playback {public int level,strategy,remaining;public string error,signature;}
    [Serializable]public class KeyBaseline {public KeyRow[] levels;}
    [Serializable]public class KeyRow {public int level;public string[] markers;public int[] coveredCodes,coveredCounts,protectedSources,protectedMaxHP;public int woodWidth,woodHeight,woodHP,hammers;}
    [Serializable]public class Picture {public int level,size;public Rect view;public Color32[] pixels;}
    [Serializable]public class Gallery {public List<Picture> pictures=new List<Picture>();}
    private static readonly int[] Samples={35,75,92,151,242,365,407,651,746,905,1248,1402,1702};
    private static readonly int[] GameplaySamples=Samples.Concat(new[]{382,523,781,1128,1515}).ToArray();
    private static int assertions;
    private static object Get(object o,string n)=>o.GetType().GetField(n,F)?.GetValue(o)??o.GetType().GetProperty(n,F)?.GetValue(o);
    private static object Call(object o,string n,params object[]a)=>o.GetType().GetMethod(n,F).Invoke(o,a);
    private static void Set(object o,string n,object v)=>o.GetType().GetField(n,F).SetValue(o,v);
    private static string Hash(string s){using var sha=SHA256.Create();return string.Concat(sha.ComputeHash(Encoding.UTF8.GetBytes(s)).Select(b=>b.ToString("x2")));}
    private static void Check(bool value,string message){assertions++;if(!value)throw new Exception(message);}
    public static void Run()
    {
        const string progressKey="Pantry.Campaign.CurrentLevel";
        int? saved=PlayerPrefs.HasKey(progressKey)?PlayerPrefs.GetInt(progressKey):(int?)null;
        var host=new GameObject("Expanded art checks");host.SetActive(false);var game=host.AddComponent<PantryGameplay>();int code=0;
        try
        {
            string root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            var baseline=JsonUtility.FromJson<Baseline>(File.ReadAllText(Path.Combine(root,"pre-expanded-baseline.json")));
            var scope=JsonUtility.FromJson<Scope>(File.ReadAllText(Path.Combine(root,"fullframe-scope.json")));
            var playbackBaseline=JsonUtility.FromJson<PlaybackBaseline>(File.ReadAllText(Path.Combine(root,"baseline-playbacks.json")));
            var keyBaseline=JsonUtility.FromJson<KeyBaseline>(File.ReadAllText(Path.Combine(root,"baseline-key-relocation.json")));
            var keyRows=keyBaseline.levels.ToDictionary(r=>r.level);
            var selected=new HashSet<int>(scope.selection.ids);
            Check(baseline.levels.Length==2000&&selected.Count==1101,"Scope/baseline must cover2000/1101 levels");
            var manifest=Resources.Load<TextAsset>("PantryLargeSpaceLevels");
            Check(manifest!=null,"Large-space manifest missing");
            var actualManifest=new HashSet<int>(manifest.text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(int.Parse));
            Check(actualManifest.SetEquals(selected),"Published large-space IDs differ from independently audited APK scope");
            var keyWoodScope=Resources.Load<TextAsset>("FoodHuntMechanics064").text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)
                .Select(line=>line.Split('|')).Where(fields=>selected.Contains(int.Parse(fields[0]))&&
                    new[]{"Wood","KeyPixel","QueueLock"}.All(tag=>fields[1].Split(',').Contains(tag))).Select(fields=>int.Parse(fields[0])).ToHashSet();
            Check(keyRows.Count==51&&keyWoodScope.SetEquals(keyRows.Keys),"Frozen key/wood preservation fixture does not cover all51 selected combinations");
            var type=typeof(PantryGameplay).Assembly.GetType("PantryLargeSpaceLevels",true);
            var contains=type.GetMethod("Contains",F);
            var gallery=new Gallery();int targetCount=0,untouched=0;
            var issues=new List<string>();
            for(int level=1;level<=2000;level++)
            {
                try
                {
                    Check((bool)contains.Invoke(null,new object[]{level})==selected.Contains(level),"Scope flag mismatch at"+level);
                    Call(game,"OpenLevel",level);
                    if(selected.Contains(level))targetCount++;else untouched++;
                    var expected=baseline.levels[level-1];
                    var sources=((Array)Get(Get(game,"referenceProfile"),"Colors")).Cast<object>().Select(c=>(int)Get(c,"SourceColor")).ToArray();
                    var points=(int[])Get(game,"counts");
                    var planes=((Array)Get(game,"pending")).Cast<IList>().SelectMany(l=>l.Cast<object>()).Where(p=>(int)Get(p,"Remaining")>0)
                        .Select(p=>(Color:sources[(int)Get(p,"Color")],Capacity:(int)Get(p,"Remaining"))).OrderBy(p=>p.Color).ThenBy(p=>p.Capacity);
                    var aircraft=string.Join(",",planes.Select(p=>p.Color+":"+p.Capacity));
                    Check(Hash(aircraft)==expected.aircraftSignature,"Aircraft color/capacity inventory changed at"+level);
                    Check(Hash(string.Join(",",sources)+"|"+string.Join(",",points))==expected.pointsSignature,"Per-color HP budget changed at"+level);
                    Check(TargetBudget(game).SequenceEqual(points),"Actual board/stored-target HP differs from the aircraft budget at"+level);
                    Check((int)Get(game,"total")==expected.total,"Logical-target count changed at"+level);
                    var board=(int[])Get(game,"board");var hp=(int[])Get(game,"pixelHp");var rules=(Array)Get(game,"pixelRules");
                    if(keyRows.TryGetValue(level,out var expectedKeys))CheckKeyPreservation(game,expectedKeys,sources,board,hp);
                    if(level==151)
                    {
                        var keys=(int[])Get(game,"campaignKeyColors");
                        var required=Enumerable.Range(0,board.Length).Where(i=>keys[i]>=0&&(bool)Call(game,"IsRequiredCampaignKey",i)).ToArray();
                        Check(required.Length==3,"Level151 required key count changed");
                        Check(required.Select(i=>keys[i]+":"+sources[board[i]]+":"+hp[i]).OrderBy(v=>v,StringComparer.Ordinal)
                            .SequenceEqual(new[]{"12:14:1","14:14:1","14:14:1"}),"Level151 key code/color/HP inventory changed");
                        Check(required.All(i=>!(bool)Call(game,"IsWoodCovered",i)&&(bool)Call(game,"IsExposed",i)),"Level151 opening keys are blocked by wood or other pixels");
                    }
                    if(!selected.Contains(level))
                    {
                        Check((int)Get(game,"Size")==expected.size,"Untouched level grid changed at"+level);
                        Check(Hash(string.Join(",",board)+"|"+string.Join(",",hp)+"|"+string.Join(",",rules.Cast<object>().Select(r=>r.ToString())))==expected.boardSignature,"Untouched board/HP/mechanics changed at"+level);
                    }
                    else
                    {
                        Check((bool)Get(game,"LargeSpaceArtwork"),"Selected level did not activate large-picture rendering at"+level);
                        var name=(string)Get(Get(game,"missionArt"),"Name");
                        Check(!string.IsNullOrWhiteSpace(name)&&name!="Golden Gate","Selected level has invalid/non-space title at"+level);
                        var occupied=Enumerable.Range(0,board.Length).Where(i=>board[i]>=0).ToArray();int size=(int)Get(game,"Size");
                        Check(occupied.Length>0,"Selected art has no visible targets at"+level);
                        var view=(Rect)Get(game,"boardView");
                        int w=occupied.Max(i=>i%size)-occupied.Min(i=>i%size)+1,h=occupied.Max(i=>i/size)-occupied.Min(i=>i/size)+1;
                        Check(Math.Max(w,h)/view.width>=.85f,"Selected main picture is too small in its frame at"+level);
                        if(Samples.Contains(level))
                        {
                            Call(game,"UpdateBoardTexture");
                            var overlays=((IEnumerable)Get(game,"boardOverlays")).Cast<int>().ToHashSet();
                            Check(occupied.Where(i=>hp[i]>1&&rules.GetValue(i).ToString()=="Normal").All(i=>!overlays.Contains(i)),"Ordinary HP digits clutter selected art at"+level);
                            gallery.pictures.Add(new Picture{level=level,size=size,view=view,pixels=(Color32[])((Color32[])Get(game,"previewPixels")).Clone()});
                        }
                    }
                }
                catch(Exception e){issues.Add(level+":"+(e.InnerException??e).Message);if(issues.Count<=20)Debug.LogError("EXPANDED_ART_CHECK level"+level+":"+(e.InnerException??e).Message);}
                if(level%250==0)Debug.Log("EXPANDED_ART_CHECK scanned"+level);
            }
            File.WriteAllLines(Path.Combine(root,"expanded-art-errors.txt"),issues);
            File.WriteAllText(Path.Combine(root,"expanded-art-previews.json"),JsonUtility.ToJson(gallery));
            Check(targetCount==1101&&untouched==899,"Not all intended/untouched levels were scanned; inspect expanded-art-errors.txt");
            if(issues.Count>0)throw new Exception(issues.Count+" level invariant failures: "+string.Join(";",issues.Take(20)));
            PlayerPrefs.SetInt(progressKey,2000);
            foreach(int level in GameplaySamples)
            {
                try
                {
                    // This legacy switch/freeze combination already blocks on
                    // the saved runtime. Preserve ordered blocked heads plus
                    // every remaining aircraft field; later ordinary tail order
                    // may adapt to the changed artwork.
                    if(level==746)CheckBaselinePlayback(game,playbackBaseline);
                    else PlaySample(game,level);
                }
                catch(Exception e){issues.Add(level+":"+(e.InnerException??e).Message);Debug.LogError("EXPANDED_ART_CHECK gameplay"+level+":"+(e.InnerException??e).Message);}
            }
            File.WriteAllLines(Path.Combine(root,"expanded-art-errors.txt"),issues);
            if(issues.Count>0)throw new Exception(issues.Count+" gameplay sample failures: "+string.Join(";",issues));
            Debug.Log("EXPANDED_ART_CHECK PASS "+assertions+" assertions: all2000 levels open,1101 selected large space pictures,899 untouched boards, exact aircraft/HP budgets,17 real clears and exact baseline746 blocked-frontier/inventory compatibility across both strategies.");
        }
        catch(Exception e){code=1;Debug.LogError("EXPANDED_ART_CHECK FAIL "+e);}
        finally{if(saved.HasValue)PlayerPrefs.SetInt(progressKey,saved.Value);else PlayerPrefs.DeleteKey(progressKey);PlayerPrefs.Save();UnityEngine.Object.DestroyImmediate(host);}
        EditorApplication.Exit(code);
    }
    private static int[] TargetBudget(PantryGameplay game)
    {
        var result=new int[((int[])Get(game,"counts")).Length];
        var board=(int[])Get(game,"board");var hp=(int[])Get(game,"pixelHp");
        for(int cell=0;cell<board.Length;cell++)
            if(board[cell]>=0&&(int)Call(game,"PixelOwner",cell)==cell)result[board[cell]]+=hp[cell];
        foreach(var cave in (IEnumerable)Get(game,"pixelCaves"))
            if(!(bool)Get(cave,"Open"))
                foreach(var pixel in (IEnumerable)Get(cave,"Pixels"))result[(int)Get(pixel,"Color")]+=(int)Get(pixel,"Hp");
        return result;
    }
    private static void CheckKeyPreservation(PantryGameplay game,KeyRow expected,int[] sources,int[] board,int[] hp)
    {
        var codes=(int[])Get(game,"campaignKeyColors");
        var required=Enumerable.Range(0,board.Length).Where(i=>(bool)Call(game,"IsRequiredCampaignKey",i)).ToArray();
        Check(required.Select(i=>codes[i]+":"+sources[board[i]]+":"+hp[i]).OrderBy(s=>s,StringComparer.Ordinal)
            .SequenceEqual(expected.markers),"Key code/source-color/HP/count changed during wood relocation at"+expected.level);
        var covered=required.Where(i=>(bool)Call(game,"IsWoodCovered",i)).GroupBy(i=>codes[i]);
        Check(covered.All(g=>{int index=Array.IndexOf(expected.coveredCodes,g.Key);return index>=0&&g.Count()<=expected.coveredCounts[index];}),
            "Required wood-covered key codes/counts exceed the original runtime's allowances at"+expected.level);
        if(expected.protectedSources!=null&&expected.protectedSources.Length>0)
        {
            var protection=new int[sources.Length];
            foreach(int cell in Enumerable.Range(0,board.Length))
                if(board[cell]>=0&&(int)Call(game,"PixelOwner",cell)==cell&&(bool)Call(game,"IsWoodCovered",cell))protection[board[cell]]+=hp[cell];
            Check(protection.Sum()>0,"Wood no longer covers any target HP at"+expected.level);
            Check(expected.protectedSources.Select((source,index)=>protection[Array.IndexOf(sources,source)]<=expected.protectedMaxHP[index]).All(ok=>ok),
                "Wood protects more HP of a source color than the original runtime at"+expected.level);
            var barriers=((IEnumerable)Get(game,"woodBarriers")).Cast<object>().ToArray();
            Check(barriers.Length==1&&(int)Get(barriers[0],"Width")==expected.woodWidth&&(int)Get(barriers[0],"Height")==expected.woodHeight&&
                (int)Get(barriers[0],"Hp")==expected.woodHP,"Original wood count/dimensions/HP changed at"+expected.level);
            Check(((Array)Get(game,"pending")).Cast<IList>().SelectMany(l=>l.Cast<object>()).Count(p=>Get(p,"Rule").ToString()=="Hammer")==expected.hammers,
                "Original hammer count changed at"+expected.level);
        }
    }
    private static string PlaybackBlock(object block)=>string.Join(",",block.GetType().GetFields(F)
        .Where(f=>!f.IsStatic&&(f.FieldType.IsPrimitive||f.FieldType.IsEnum))
        .OrderBy(f=>f.Name,StringComparer.Ordinal).Select(f=>f.Name+"="+f.GetValue(block)));
    private static string PlaybackState(PantryGameplay game)=>
        "remaining="+Get(game,"remaining")+";counts="+string.Join(",",(int[])Get(game,"counts"))+
        ";clamp="+Get(game,"lockedClampBays")+";frozen="+Get(game,"frozenPicks")+";lesson="+Get(game,"lessonUnlocked")+
        ";heads="+string.Join("|",((Array)Get(game,"pending")).Cast<IList>().Select(l=>l.Count==0?"":PlaybackBlock(l[0])))+
        ";pending="+string.Join(";",((Array)Get(game,"pending")).Cast<IList>().SelectMany(l=>l.Cast<object>()).Select(PlaybackBlock).OrderBy(p=>p,StringComparer.Ordinal))+
        ";queue="+string.Join(";",((Array)Get(game,"queue")).Cast<object>().Select(PlaybackBlock));
    private static void CheckBaselinePlayback(PantryGameplay game,PlaybackBaseline baseline)
    {
        Check(baseline.playbacks.Length==2&&baseline.playbacks.All(p=>p.level==746)&&
            baseline.playbacks.Select(p=>p.strategy).OrderBy(s=>s).SequenceEqual(new[]{0,1}),"Invalid saved746 playback fixture");
        foreach(var expected in baseline.playbacks)
        {
            string error=null;
            try {typeof(PantryFullCampaignChecks).GetMethod("SimulateClear",F).Invoke(null,new object[]{game,746,expected.strategy});}
            catch(Exception e){error=(e.InnerException??e).Message;}
            Check(error==expected.error&&error!=null,"Legacy746 playback outcome changed at strategy"+expected.strategy);
            Check(Hash(PlaybackState(game))==expected.signature,"Legacy746 blocked heads, aircraft metadata inventory, tray or target budgets changed at strategy"+expected.strategy);
            Debug.Log("EXPANDED_ART_CHECK baseline746 strategy"+expected.strategy+" matched "+expected.signature);
        }
    }
    private static void PlaySample(PantryGameplay game,int level)
    {
        Exception last=null;
        for(int strategy=0;strategy<(level==382?12:level==523?3:2);strategy++)
        {
            try
            {
                // The shared fixture performs real dispatch/target/damage; only
                // animation timestamps and popup state are advanced in tests.
                typeof(PantryFullCampaignChecks).GetMethod("SimulateClear",F).Invoke(null,new object[]{game,level,strategy});
                Check((bool)Get(game,"levelCleared"),"Representative did not clear at"+level);
                Debug.Log("EXPANDED_ART_CHECK clear"+level+" strategy"+strategy);return;
            }
            catch(Exception e){last=e.InnerException??e;}
        }
        throw last;
    }
}
