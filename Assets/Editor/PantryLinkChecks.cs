using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Tools/test-links.py checks real dispatch, tray capacity and Cherry Pick.
public static class PantryLinkChecks
{
    private const BindingFlags F = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static int assertions;
    private static object Get(object o, string n) => o.GetType().GetField(n, F)?.GetValue(o) ?? o.GetType().GetProperty(n, F)?.GetValue(o);
    private static void Set(object o, string n, object v) => o.GetType().GetField(n, F).SetValue(o, v);
    private static object Call(object o, string n, params object[] a) => o.GetType().GetMethod(n, F).Invoke(o, a);
    private static IList[] Lanes(PantryGameplay g) => ((Array)Get(g, "pending")).Cast<IList>().ToArray();
    private static Array Tray(PantryGameplay g) => (Array)Get(g, "queue");
    private static object Rule(string n) => Enum.Parse(typeof(PantryGameplay).GetNestedType("BlockRule", F), n);
    private static object Booster(string n) => Enum.Parse(typeof(PantryGameplay).GetNestedType("Booster", F), n);
    private static object Plane(int color, int ammo, int group = 0, string rule = "Normal")
    {
        var p = Activator.CreateInstance(typeof(PantryGameplay).GetNestedType("AntBlock", F), F, null,
            new[] { (object)color, ammo, Rule(rule) }, null);
        Set(p, "LinkGroup", group); return p;
    }
    private static void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
    private static void Fixture(PantryGameplay g, int firstRow = 0, int secondRow = 0)
    {
        Set(g, "practice", true); Call(g, "OpenLevel", 1);
        Set(g, "atHome", false); Set(g, "tutorialOpen", false); Set(g, "attemptActive", false);
        foreach (var l in Lanes(g)) l.Clear();
        Array.Clear(Tray(g), 0, Tray(g).Length); ((IList)Get(g, "workerTrips")).Clear();
        Set(g, "booster", Booster("None"));
        var lanes = Lanes(g);
        for (int row = 0; row < firstRow; row++) lanes[0].Add(Plane(2, 9));
        for (int row = 0; row < secondRow; row++) lanes[1].Add(Plane(3, 11));
        lanes[0].Add(Plane(0, 7, 41)); lanes[1].Add(Plane(1, 13, 41));
    }
    public static void Run()
    {
        var keys = new[] { "Pantry.Gold", "Pantry.Campaign.CurrentLevel", "Pantry.Booster.2", "Pantry.Booster.Introduction.2" };
        var prefs = keys.ToDictionary(k => k, k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k) : (int?)null);
        var host = new GameObject("LINK runtime checks"); host.SetActive(false);
        var g = host.AddComponent<PantryGameplay>(); int code = 0;
        try
        {
            CherryPickPair(g);
            FrontAndCapacity(g);
            MemberBlockers(g);
            DepletedPartner(g);
            NativeStackedPairs(g);
            CampaignGroups(g);
            ConnectionVisibility(g);
            CampaignConnectionSchedule(g);
            Debug.Log("LINK_CHECK PASS " + assertions + " assertions: visible Cherry Pick pairs, atomic dispatch, exact ammo/partners, blockers, two bays, depletion, render guards, level/practice transitions and all2000 campaign schedules.");
        }
        catch (Exception e) { code = 1; Debug.LogError("LINK_CHECK FAIL " + e); }
        finally
        {
            foreach (var p in prefs) if (p.Value.HasValue) PlayerPrefs.SetInt(p.Key, p.Value.Value); else PlayerPrefs.DeleteKey(p.Key);
            PlayerPrefs.Save(); UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }
    private static void CherryPickPair(PantryGameplay g)
    {
        for (int a = 0; a < 3; a++) for (int b = 0; b < 3; b++)
        {
            Fixture(g, a, b);
            Set(g, "booster", Booster("CherryPick"));
            Check((bool)Call(g, "CanSendBlock", 0, a), "Cherry Pick cannot select LINK at rows " + a + "/" + b);
            Check((bool)Call(g, "CanSendBlock", 1, b), "Cherry Pick depends on selected partner");
            var heads = Lanes(g).Select(l => l.Cast<object>().Where(p => (int)Get(p, "LinkGroup") == 0).ToArray()).ToArray();
            Set(g, "aircraftAnimationTime", Time.unscaledTime + 2f);
            var firstOrigin = (Vector2)Call(g, "PendingAircraftPosition", 0, a);
            var secondOrigin = (Vector2)Call(g, "PendingAircraftPosition", 1, b);
            Call(g, "SendBlock", 0, a);
            var trips = ((IList)Get(g, "workerTrips")).Cast<object>().ToArray();
            Check(trips.Length == 2, "LINK did not launch exactly two real aircraft");
            Check(trips.Any(p => (int)Get(p, "Color") == 0 && (Vector2)Get(p, "QueueOrigin") == firstOrigin) &&
                trips.Any(p => (int)Get(p, "Color") == 1 && (Vector2)Get(p, "QueueOrigin") == secondOrigin), "LINK used wrong queue origin");
            for (int l = 0; l < Lanes(g).Length; l++)
                Check(Lanes(g)[l].Cast<object>().SequenceEqual(heads[l]), "Cherry Pick moved an unrelated column head");
            Check(Tray(g).Cast<object>().Sum(p => (int)Get(p, "Remaining")) + trips.Count(p => (int)Get(p, "Target") >= 0) == 20,
                "LINK changed its two capacities");
        }
        Fixture(g, 1, 1);
        foreach (var lane in Lanes(g).Take(2))
        {
            var head = lane[0]; Set(head, "Rule", Rule("Wrapped")); lane[0] = head;
        }
        Check((bool)Call(g, "HasPlayableBlock", true), "Cherry Pick button stayed disabled with an available buried LINK pair");
        Check(!(bool)Call(g, "HasPlayableBlock", false), "Normal availability skipped blocked column heads");
        Fixture(g, 0, 3); Set(g, "booster", Booster("CherryPick"));
        Check(!(bool)Call(g, "CanSendBlock", 0, 0), "Cherry Pick reached an invisible fourth-row partner");
        Fixture(g, 3, 0); Set(g, "booster", Booster("CherryPick"));
        Check(!(bool)Call(g, "CanSendBlock", 0, 3), "Cherry Pick selected an invisible linked plane");
    }
    private static void FrontAndCapacity(PantryGameplay g)
    {
        Fixture(g, 0, 1);
        Check(!(bool)Call(g, "CanSendBlock", 0, 0), "Normal LINK skipped a buried partner");
        Check(!(bool)Call(g, "CanSendBlock", 1, 1), "Normal LINK selected a back row");
        Fixture(g); var tray = Tray(g);
        for (int i = 0; i < 4; i++) tray.SetValue(Plane(2, 9), i);
        Check(!(bool)Call(g, "CanSendBlock", 0, 0), "LINK launched into one free bay");
        Call(g, "SendBlock", 0, 0);
        Check(Lanes(g)[0].Count == 1 && Lanes(g)[1].Count == 1, "Failed dispatch removed a partner");
        tray.SetValue(Plane(0, 0), 3);
        Check((bool)Call(g, "CanSendBlock", 0, 0), "LINK needs more than two bays");
        var wrong = Lanes(g)[1][0]; Set(wrong, "LinkGroup", 42); Lanes(g)[1][0] = wrong;
        Check(!(bool)Call(g, "CanSendBlock", 0, 0), "LINK matched the wrong group");
    }
    private static void MemberBlockers(PantryGameplay g)
    {
        foreach (bool first in new[] { false, true })
        foreach (string field in new[] { "FrozenRemaining", "LockCount", "HasSwitch" })
        {
            Fixture(g, 1, 1); Set(g, "booster", Booster("CherryPick"));
            var lane = Lanes(g)[first ? 0 : 1]; var plane = lane[1];
            Set(plane, field, field == "HasSwitch" ? (object)true : 1); lane[1] = plane;
            Check(!(bool)Call(g, "CanSendBlock", 0, 1), "LINK bypassed " + field + " on " + (first ? "selected" : "partner"));
        }
        foreach (bool first in new[] { false, true })
        {
            Fixture(g, 1, 1); Set(g, "booster", Booster("CherryPick"));
            var lane = Lanes(g)[first ? 0 : 1]; var plane = lane[1]; Set(plane, "Rule", Rule("Wrapped")); lane[1] = plane;
            Check(!(bool)Call(g, "CanSendBlock", 0, 1), "LINK bypassed a wrap");
            Fixture(g, 1, 1); Set(g, "booster", Booster("CherryPick"));
            lane = Lanes(g)[first ? 0 : 1]; plane = lane[1]; Set(plane, "InPipe", true); lane[1] = plane;
            Check(!(bool)Call(g, "CanSendBlock", 0, 1), "LINK pulled a buried plane from its pipe");
        }
    }
    private static void DepletedPartner(PantryGameplay g)
    {
        Fixture(g); var lane = Lanes(g)[0]; var p = lane[0]; Set(p, "Remaining", 1); lane[0] = p;
        Call(g, "SpendMatchingCapacity", 0);
        Check(Lanes(g)[0].Count == 0 && (int)Get(Lanes(g)[1][0], "LinkGroup") == 0, "Depleted aircraft left a dangling LINK");
        Check((bool)Call(g, "CanSendBlock", 1, 0), "Surviving partner cannot launch alone");
    }
    private static void ConnectionVisibility(PantryGameplay g)
    {
        // Group IDs alone do not authorize a line in a different lesson/level.
        Fixture(g);
        Check(!(bool)Call(g, "ShouldDrawLinkConnection", 0, 0, 1, 0), "Stale Link group drew in ordinary practice");
        var lessons = typeof(PantryGameplay).GetNestedType("Lesson", F);
        Set(g, "lesson", Enum.Parse(lessons, "LinkedBoxes"));
        Check((bool)Call(g, "ShouldDrawLinkConnection", 0, 0, 1, 0), "Live practice Link pair lost its connector");
        Set(g, "lesson", Enum.Parse(lessons, "SwapBoxes"));
        Check(!(bool)Call(g, "ShouldDrawLinkConnection", 0, 0, 1, 0), "Swap practice inherited a Link connector");
        Set(g, "lesson", Enum.Parse(lessons, "LinkedBoxes"));
        var lane = Lanes(g)[1]; var plane = lane[0]; Set(plane, "Remaining", 0); lane[0] = plane;
        Check(!(bool)Call(g, "ShouldDrawLinkConnection", 0, 0, 1, 0), "Depleted partner left a connector");
        Set(plane, "Remaining", 13); lane[0] = plane;
        Lanes(g)[2].Add(Plane(2, 5, 41));
        Check(!(bool)Call(g, "ShouldDrawLinkConnection", 0, 0, 1, 0), "Malformed three-member group drew a connector");
        Fixture(g, 0, 3); Set(g, "lesson", Enum.Parse(lessons, "LinkedBoxes"));
        Check(!(bool)Call(g, "ShouldDrawLinkConnection", 0, 0, 1, 3), "Invisible partner drew a connector");

        // Transition through both normal navigation and preview/practice. Their
        // newly allocated queues must not retain the previous Link markers.
        Set(g, "practice", false); Call(g, "OpenLevel", 14);
        Check((bool)Get(g, "LinkMechanicActive"), "Authored Link level did not enable connections");
        foreach (int n in new[] { 13, 17, 21, 55, 1 })
        {
            Call(g, "OpenLevel", n);
            Check(!(bool)Get(g, "LinkMechanicActive"), "Non-Link level enabled connectors: " + n);
            Check(Lanes(g).SelectMany(l => l.Cast<object>()).All(p => (int)Get(p, "LinkGroup") == 0), "Link markers survived entering " + n);
            Lanes(g)[0].Insert(0, Plane(0, 7, 91)); Lanes(g)[1].Insert(0, Plane(1, 9, 91));
            Check(!(bool)Call(g, "ShouldDrawLinkConnection", 0, 0, 1, 0), "Stale group bypassed non-Link level contract");
            Call(g, "Restart");
            Check(Lanes(g).SelectMany(l => l.Cast<object>()).All(p => (int)Get(p, "LinkGroup") == 0), "Restart retained stale group at " + n);
        }
        Set(g, "practice", true); Call(g, "OpenLevel", (int)Enum.Parse(lessons, "LinkedBoxes") + 1);
        Check((bool)Get(g, "LinkMechanicActive"), "Linked practice does not enable Link");
        Call(g, "OpenLevel", 1);
        Check(!(bool)Get(g, "LinkMechanicActive") && Lanes(g).SelectMany(l => l.Cast<object>()).All(p => (int)Get(p, "LinkGroup") == 0),
            "Leaving Linked practice retained connections");
    }

    private static void NativeStackedPairs(PantryGameplay g)
    {
        void Prepare(int leading)
        {
            Set(g, "practice", false); Call(g, "OpenLevel", 140);
            foreach (var column in Lanes(g)) column.Clear();
            Array.Clear(Tray(g), 0, Tray(g).Length); ((IList)Get(g, "workerTrips")).Clear();
            Set(g, "booster", Booster("None")); Set(g, "lost", false);
            if (leading > 0) Lanes(g)[0].Add(Plane(2, 9));
            Lanes(g)[0].Add(Plane(0, 7, 41)); Lanes(g)[0].Add(Plane(1, 13, 41));
        }
        Prepare(0);
        Check((bool)Get(g, "NativeFullFrameLinks"), "Native Link metadata was not loaded");
        Check(!(bool)Call(g, "ShouldDrawLinkConnection", 0, 0, 0, 0), "Native Link drew a connector to itself");
        Check((bool)Call(g, "ShouldDrawLinkConnection", 0, 0, 0, 1), "Same-column native pair lost its connector");
        Check((bool)Call(g, "CanSendBlock", 0, 0), "Native adjacent same-column Link cannot launch");
        Call(g, "SendBlock", 0, 0);
        Check(Lanes(g)[0].Count == 0 && ((IList)Get(g, "workerTrips")).Count == 2, "Native same-column dispatch did not remove exactly two planes");
        Prepare(1); Set(g, "booster", Booster("CherryPick"));
        Check((bool)Call(g, "CanSendBlock", 0, 2), "Cherry Pick cannot select the lower native Link member");
        Call(g, "SendBlock", 0, 2);
        Check(Lanes(g)[0].Count == 1 && (int)Get(Lanes(g)[0][0], "Remaining") == 9, "Native Cherry Pick removed an unrelated head");
        Check(((IList)Get(g, "workerTrips")).Count == 2, "Native Cherry Pick did not dispatch both members");
        Prepare(0); var tray = Tray(g);
        for (int i = 0; i < 4; i++) tray.SetValue(Plane(2, 9), i);
        Check(!(bool)Call(g, "CanSendBlock", 0, 0), "Native stacked Link bypassed its two-bay requirement");
        Prepare(0); var partner = Lanes(g)[0][1]; Set(partner, "FrozenRemaining", 2); Lanes(g)[0][1] = partner;
        Check(!(bool)Call(g, "CanSendBlock", 0, 0), "Native stacked Link bypassed a frozen partner");
        Prepare(0); partner = Lanes(g)[0][1]; Set(partner, "InPipe", true); Lanes(g)[0][1] = partner;
        Check(!(bool)Call(g, "CanSendBlock", 0, 0), "Native stacked Link pulled a buried pipe member");
    }

    private static void CampaignConnectionSchedule(PantryGameplay g)
    {
        Set(g, "practice", false);
        var schedule = Resources.Load<TextAsset>("FoodHuntMechanics064").text.TrimEnd().Split('\n');
        for (int n = 1; n <= 2000; n++)
        {
            Call(g, "OpenLevel", n);
            bool expected = schedule[n - 1].Split('|')[1].Trim().Split(',').Contains("LinkedBoxes");
            Check((bool)Get(g, "LinkMechanicActive") == expected, "Link rendering schedule mismatch at " + n);
            var actual = Lanes(g).SelectMany(l => l.Cast<object>()).Where(p => (int)Get(p, "LinkGroup") > 0).ToArray();
            Check(expected ? actual.Length >= 2 : actual.Length == 0, "Link state leaked into campaign " + n);
        }
    }

    private static void CampaignGroups(PantryGameplay g)
    {
        Set(g, "practice", false);
        var rows = Resources.Load<TextAsset>("PantryLinkedPairs").text.Split('\n').Where(s => s.Contains("|") && !s.EndsWith("|"));
        int levels = 0;
        foreach (var row in rows)
        {
            int n = int.Parse(row.Split('|')[0]); Call(g, "OpenLevel", n); levels++;
            var lanes = Lanes(g);
            var groups = lanes.SelectMany((l, c) => l.Cast<object>().Select((p, r) => new { p, c, r }))
                .Where(s => (int)Get(s.p, "LinkGroup") > 0).GroupBy(s => (int)Get(s.p, "LinkGroup"));
            foreach (var group in groups)
                Check(group.Count() == 2 && (group.Select(s => s.c).Distinct().Count() == 2 || (bool)Get(g, "NativeFullFrameLinks")),
                    "Malformed LINK group in level " + n);
            var heads = new int[lanes.Length]; bool moved;
            do
            {
                moved = false;
                for (int c = 0; c < lanes.Length; c++)
                {
                    if (heads[c] >= lanes[c].Count) continue;
                    var p = lanes[c][heads[c]]; int group = (int)Get(p, "LinkGroup");
                    if (group > 0)
                    {
                        if ((bool)Get(g, "NativeFullFrameLinks") && heads[c] + 1 < lanes[c].Count &&
                            (int)Get(lanes[c][heads[c] + 1], "LinkGroup") == group)
                        {
                            heads[c] += 2; moved = true; continue;
                        }
                        int partner = Enumerable.Range(0, lanes.Length).Where(l => l != c && heads[l] < lanes[l].Count &&
                            (int)Get(lanes[l][heads[l]], "LinkGroup") == group).DefaultIfEmpty(-1).First();
                        if (partner < 0) continue;
                        heads[partner]++;
                    }
                    heads[c]++; moved = true;
                }
            } while (moved);
            Check(heads.Select((r, c) => r == lanes[c].Count).All(v => v), "Cyclic LINK queue in level " + n);
        }
        Check(levels > 400, "Campaign LINK scan incomplete");
    }
}
