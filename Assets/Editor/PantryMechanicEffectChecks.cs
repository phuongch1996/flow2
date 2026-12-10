using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Tools/test-mechanic-effects.py checks real mechanic transitions and their unscaled visual lifetime.
public static class PantryMechanicEffectChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static int assertions;
    private static readonly HashSet<string> seen = new HashSet<string>();
    private static object Get(object o, string n) => o.GetType().GetField(n, Members)?.GetValue(o) ?? o.GetType().GetProperty(n, Members)?.GetValue(o);
    private static void Set(object o, string n, object v) => o.GetType().GetField(n, Members).SetValue(o, v);
    private static object Call(object o, string n, params object[] a)
    {
        try { return o.GetType().GetMethod(n, Members).Invoke(o, a); }
        catch (TargetInvocationException e) { throw new Exception(n + " failed", e.InnerException); }
    }
    private static void Check(bool c, string m) { assertions++; if (!c) throw new Exception(m); }
    private static object EnumValue(string type, string value) => Enum.Parse(typeof(PantryGameplay).GetNestedType(type, Members), value);
    private static IList Effects(PantryGameplay g) => (IList)Get(g, "mechanicEffects");
    private static int[] Board(PantryGameplay g) => (int[])Get(g, "board");
    private static int[] Hp(PantryGameplay g) => (int[])Get(g, "pixelHp");
    private static Array Lanes(PantryGameplay g) => (Array)Get(g, "pending");
    private static object Effect(PantryGameplay g, string kind)
    {
        var matches = Effects(g).Cast<object>().Where(e => Get(e, "Kind").ToString() == kind).ToArray();
        Check(matches.Length > 0, "No animation emitted for " + kind);
        foreach (var e in matches)
        {
            Check((float)Get(e, "EndAt") - (float)Get(e, "StartedAt") >= 1.5f, kind + " duration is under1.5s");
            var point = (Vector2)Get(e, "Target");
            Check(!float.IsNaN(point.x) && !float.IsNaN(point.y), kind + " has invalid target");
        }
        seen.Add(kind); return matches[0];
    }
    private static void Fixture(PantryGameplay g, string lesson)
    {
        Set(g, "practice", true); Set(g, "atHome", false); Set(g, "settingsOpen", false);
        Set(g, "speedTier", 0); Set(g, "heartShopOpen", false);
        Call(g, "OpenLevel", 1 + (int)EnumValue("Lesson", lesson));
        Check(Effects(g).Count == 0 && !(bool)Get(g, "MechanicCinematicActive"), "Level setup generated effects or retained old cinematic");
    }
    private static int Find(PantryGameplay g, string rule)
    {
        var rules = (Array)Get(g, "pixelRules");
        for (var i = 0; i < rules.Length; i++) if ((Board(g)[i] >= 0 || rule == "Lake") && rules.GetValue(i).ToString() == rule) return i;
        throw new Exception("Missing " + rule + " fixture");
    }
    private static void Destroy(PantryGameplay g, int cell) { if (Board(g)[cell] >= 0) Call(g, "DestroyPixelWithAmmo", cell); }

    public static void Run()
    {
        var keys = new[] { "Pantry.Gold", "Pantry.Mechanics.CurrentLevel", "Pantry.Booster.3", "Pantry.Booster.4" };
        var saved = keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? (int?)PlayerPrefs.GetInt(k) : null);
        var host = new GameObject("Mechanic effects checks"); host.SetActive(false); var g = host.AddComponent<PantryGameplay>(); int code = 0;
        try
        {
            HammerAndPause(g);
            CollectionAndSpecialHits(g);
            CoversAndProgression(g);
            BoardBoostersAndVictory(g);
            Check(seen.Count == Enum.GetValues(typeof(PantryGameplay).GetNestedType("MechanicEffectKind", Members)).Length,
                "Mechanic animation coverage is incomplete: " + string.Join(",", seen));
            Debug.Log("MECHANIC_FX_CHECK PASS: " + assertions + " assertions; " + seen.Count + " effect families, >=1.5s unscaled, real transitions, pause and victory ordering.");
        }
        catch (Exception error) { code = 1; Debug.LogError("MECHANIC_FX_CHECK FAIL: " + error); }
        finally
        {
            foreach (var item in saved) if (item.Value.HasValue) PlayerPrefs.SetInt(item.Key, item.Value.Value); else PlayerPrefs.DeleteKey(item.Key);
            PlayerPrefs.Save(); UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }

    private static void HammerAndPause(PantryGameplay g)
    {
        Fixture(g, "Wood"); var wood = ((IList)Get(g, "woodBarriers"))[0]; var hp = (int)Get(wood, "Hp");
        var lane = Enumerable.Range(0, Lanes(g).Length).First(i => ((IList)Lanes(g).GetValue(i)).Count > 0 &&
            Get(((IList)Lanes(g).GetValue(i))[0], "Rule").ToString() == "Hammer");
        var count = ((IList)Lanes(g).GetValue(lane)).Count;
        Call(g, "SendBlock", lane, 0); var effect = Effect(g, "Hammer");
        Check((int)Get(wood, "Hp") == hp - 1 && ((IList)Lanes(g).GetValue(lane)).Count == count - 1, "Hammer spent more than one tool or hit");
        Check((bool)Get(g, "MechanicCinematicActive") && ((Rect)Get(effect, "Area")).width > 0, "Hammer missing target area or cinematic pause");
        var animationTime = (float)Get(g, "aircraftAnimationTime"); Call(g, "Update");
        Check((float)Get(g, "aircraftAnimationTime") == animationTime, "Gameplay advanced behind hammer cinematic");
        var start = (float)Get(effect, "StartedAt"); Call(g, "UpdateMechanicEffects", start + 1.49f);
        Check(Effects(g).Count > 0, "Hammer vanished before1.5s");
        Call(g, "UpdateMechanicEffects", start + 1.7f);
        Check(Effects(g).Count == 0 && !(bool)Get(g, "MechanicCinematicActive") && (int)Get(wood, "Hp") == hp - 1, "Cinematic completion repeated damage or retained pause");
        var launched = false;
        for (var i = 0; i < Lanes(g).Length && !launched; i++)
            if (((IList)Lanes(g).GetValue(i)).Count > 0 && Get(((IList)Lanes(g).GetValue(i))[0], "Rule").ToString() != "Hammer" &&
                (bool)Call(g, "CanSendBlock", i, 0)) { Call(g, "SendBlock", i, 0); launched = true; }
        var trips = (IList)Get(g, "workerTrips"); Check(launched && trips.Count > 0, "Need real aircraft timer for pause regression");
        var trip = trips[0]; Set(trip, "NextShot", Time.unscaledTime + 10f); var before = (float)Get(trip, "NextShot");
        Call(g, "HitWood"); effect = Effect(g, "Hammer"); start = (float)Get(effect, "StartedAt");
        Call(g, "UpdateMechanicEffects", start + 1.7f);
        Check(Mathf.Abs((float)Get(trip, "NextShot") - before - 1.7f) < .01f, "Aircraft timer was not shifted after cinematic");
    }

    private static void CollectionAndSpecialHits(PantryGameplay g)
    {
        Fixture(g, "None"); Call(g, "DamagePixel", Find(g, "Normal"));
        Check(Effects(g).Count == 0, "Ordinary projectile was turned into a long mechanic animation");
        Fixture(g, "KeyLock"); Destroy(g, Find(g, "Key")); var key = Effect(g, "Key");
        Check((bool)Get(g, "lessonUnlocked") && (Vector2)Get(key, "Origin") != (Vector2)Get(key, "Target"), "Key animation did not target locked aircraft or preserve unlock");
        Fixture(g, "WrappedBox"); Destroy(g, Find(g, "Knife")); Effect(g, "Knife");
        Check(!Lanes(g).Cast<IList>().SelectMany(l => l.Cast<object>()).Any(b => Get(b, "Rule").ToString() == "Wrapped"), "Knife animation changed wrap release logic");
        foreach (var item in new[] { ("FireAnts", "Ice", "FireIce"), ("ArcherAnts", "Spider", "Spider"),
            ("BigPixel", "Big", "Big"), ("Worm", "Worm", "Worm") })
        {
            Fixture(g, item.Item1); var cell = Find(g, item.Item2); var hp = Hp(g)[cell]; Call(g, "DamagePixel", cell);
            var effect = Effect(g, item.Item3); Check(Hp(g)[cell] == hp - 1, "Visual effect changed HP damage for " + item.Item1);
            Set(g, "speedTier", 2); Set(g, "speed2Until", long.MaxValue);
            Call(g, "UpdateMechanicEffects", (float)Get(effect, "StartedAt") + 1.5f);
            Check(Effects(g).Contains(effect), "2x speed shortened mechanic animation " + item.Item1);
        }
        Fixture(g, "PixelArmor"); var armor = Find(g, "Armor"); Call(g, "DamagePixelArmor", armor, Board(g)[armor]); Effect(g, "Armor");
        Fixture(g, "PixelBomb"); Destroy(g, Find(g, "Bomb")); Call(g, "ResolvePixelBombs"); Effect(g, "Bomb");
        Fixture(g, "SymmetricPixel"); var paired = Find(g, "Symmetric"); Destroy(g, paired); Effect(g, "Symmetric");
        Fixture(g, "HiddenPixel"); var hidden = Find(g, "Hidden"); var size = (int)Get(g, "Size");
        for (var row = 0; row < hidden / size; row++) Destroy(g, row * size + hidden % size);
        Call(g, "RefreshOutside"); Effect(g, "Reveal");
        Fixture(g, "Lake"); var lake = Find(g, "Lake"); size = (int)Get(g, "Size"); var neighbor = -1;
        foreach (var offset in new[] { -size, size, -1, 1 })
        {
            var cell = lake + offset;
            if (cell >= 0 && cell < Board(g).Length && Board(g)[cell] >= 0 &&
                ((Array)Get(g, "pixelRules")).GetValue(cell).ToString() == "Normal" &&
                Mathf.Abs(cell % size - lake % size) + Mathf.Abs(cell / size - lake / size) == 1) { neighbor = cell; break; }
        }
        Check(neighbor >= 0, "Lake needs adjacent pixel"); Destroy(g, neighbor); Effect(g, "Lake");
        Fixture(g, "Piercing"); Call(g, "SendBlock", 0, 0);
        var trips = (IList)Get(g, "workerTrips"); Check(trips.Count > 0, "Piercing plane failed to launch");
        var trip = trips[0];
        Set(trip, "Ready", Time.unscaledTime - 1); Set(trip, "NextShot", Time.unscaledTime - 1);
        Call(g, "FindNextBites");
        Check((int)Get(trip, "Target") >= 0, "Piercing plane failed to target");
        Set(trip, "Hit", Time.unscaledTime - 1); Call(g, "Update"); Effect(g, "Piercing");
    }

    private static void CoversAndProgression(PantryGameplay g)
    {
        foreach (var item in new[] { ("Cave", "Cave"), ("ColorGate", "Gate"), ("PixelCrate", "Crate") })
        {
            Fixture(g, item.Item1); var cave = ((IList)Get(g, "pixelCaves"))[0];
            if ((bool)Get(cave, "IsCrate")) Destroy(g, (int)Get(cave, "Anchor"));
            else foreach (var blocker in (int[])Get(cave, "Blockers")) Destroy(g, blocker);
            Call(g, "RefreshOutside"); Check((bool)Get(cave, "Open"), "Cover failed to open " + item.Item1); Effect(g, item.Item2);
        }
        Fixture(g, "IceCover"); var ice = ((IList)Get(g, "iceCovers"))[0];
        foreach (var cell in (int[])Get(ice, "Borders")) Destroy(g, cell);
        Call(g, "RefreshOutside"); Check((bool)Get(ice, "Open"), "Ice cover failed to open"); Effect(g, "IceCover");
        Fixture(g, "SuperCave"); var super = ((IList)Get(g, "pixelCaves"))[0];
        for (var cell = 0; cell < Board(g).Length && (int)Call(g, "SuperCaveLockRemaining", super) > 0; cell++) Destroy(g, cell);
        Call(g, "OpenReadySuperCaves"); Effect(g, "SuperCave");
        Fixture(g, "BoxCollector"); var collector = ((IList)Get(g, "pixelCaves"))[0];
        var blockType = typeof(PantryGameplay).GetNestedType("AntBlock", Members);
        foreach (var color in (int[])Get(collector, "CollectorColors"))
            Call(g, "RecordCollectorPlane", Activator.CreateInstance(blockType, color, 5, EnumValue("BlockRule", "Normal")));
        Call(g, "RefreshOutside"); Check((bool)Get(collector, "Open"), "Collector did not release stored pixels"); Effect(g, "Collector");
        Fixture(g, "FortressCore"); foreach (var guard in (int[])Get(g, "fortressGuards")) Destroy(g, guard);
        Call(g, "RefreshOutside"); Check((bool)Get(g, "fortressOpen"), "Fortress core did not open"); Effect(g, "Fortress");
        Fixture(g, "Vines"); var vine = ((IList)Get(g, "vines"))[0]; var section = ((IList)Get(vine, "Sections"))[0];
        foreach (var cell in (int[])Get(section, "Cells")) while (Hp(g)[cell] > 0 && (int)Get(section, "HitsLeft") > 0) Call(g, "DamagePixel", cell);
        Call(g, "RefreshOutside"); Check((int)Get(vine, "ActiveSection") > 0, "Vine did not release next section"); Effect(g, "Vine");
    }

    private static void BoardBoostersAndVictory(PantryGameplay g)
    {
        foreach (var kind in new[] { "Gun", "Ufo" })
        {
            Fixture(g, "None"); var option = EnumValue("Booster", kind); var index = (int)option;
            ((int[])Get(g, "boosterInventory"))[index] = 1;
            var cell = Find(g, "Normal"); var remaining = (int)Get(g, "remaining");
            Call(g, "SelectBooster", option); Call(g, "UseOnBoard", cell); var effect = Effect(g, kind);
            Check((int)Get(g, "remaining") < remaining && ((int[])Get(g, "boosterInventory"))[index] == 0, "Booster effect changed damage or inventory cost");
            Check(((IList)Get(effect, "Pixels")).Count > 0 && (bool)Get(g, "MechanicCinematicActive"), "Booster did not capture affected colored pixels or pause");
            for (var target = 0; target < Board(g).Length; target++) Destroy(g, target);
            ((IList)Get(g, "workerTrips")).Clear(); Call(g, "CheckLevelClear");
            Set(g, "boardTextureDirty", false); Set(g, "victoryPopupAt", Time.unscaledTime - 1);
            Check(!(bool)Call(g, "CanShowVictory", Time.unscaledTime), "Win popup skipped unfinished mechanic animation");
            var end = Effects(g).Cast<object>().Max(e => (float)Get(e, "EndAt")); Call(g, "UpdateMechanicEffects", end + .01f);
            Check((bool)Call(g, "CanShowVictory", Time.unscaledTime), "Win popup remained blocked after animation");
        }
        Fixture(g, "None"); Check(Effects(g).Count == 0, "Mechanic animations leaked across level restart");
    }
}
