using System;
using System.Collections;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Tools/test-first-flight.py verifies the required first dispatch against real queues and aircraft trips.
public static class PantryFirstFlightChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static int assertions;
    private static object Get(object target, string name) => target.GetType().GetField(name, Members)?.GetValue(target)
        ?? target.GetType().GetProperty(name, Members)?.GetValue(target);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Members).SetValue(target, value);
    private static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Members).Invoke(target, args);
    private static void Check(bool condition, string message) { assertions++; if (!condition) throw new Exception(message); }
    public static void Run()
    {
        const string key = "Pantry.Tutorial.1";
        int? saved = PlayerPrefs.HasKey(key) ? (int?)PlayerPrefs.GetInt(key) : null;
        var host = new GameObject("First flight checks"); host.SetActive(false);
        var game = host.AddComponent<PantryGameplay>(); var code = 0;
        try
        {
            PlayerPrefs.DeleteKey(key); Call(game, "OpenLevel", 1); Set(game, "atHome", false);
            Check((bool)Get(game, "FirstFlightTutorialActive"), "New player did not get required first-flight tutorial");
            Call(game, "CloseTutorial");
            Check((bool)Get(game, "tutorialOpen") && !PlayerPrefs.HasKey(key), "Close/Continue bypassed required aircraft click");
            var lanes = (Array)Get(game, "pending");
            var lane = -1;
            for (var index = 0; index < lanes.Length; index++)
                if (((IList)lanes.GetValue(index)).Count > 1 && (bool)Call(game, "CanSendBlock", index, 0)) { lane = index; break; }
            Check(lane >= 0, "Fixture requires front and back aircraft");
            var column = (IList)lanes.GetValue(lane); var initialCount = column.Count;
            Check(!(bool)Call(game, "CanSendBlock", lane, 1), "A back-row plane was selectable");
            Call(game, "SendBlock", lane, 1); Call(game, "SendBlock", -1, 0);
            Check((bool)Get(game, "FirstFlightTutorialActive") && column.Count == initialCount && !PlayerPrefs.HasKey(key),
                "Invalid/back-row click completed tutorial or moved an aircraft");
            var boosterType = typeof(PantryGameplay).GetNestedType("Booster", Members);
            Set(game, "booster", Enum.Parse(boosterType, "CherryPick"));
            Call(game, "SendBlock", lane, 1);
            Check((bool)Get(game, "FirstFlightTutorialActive") && column.Count == initialCount,
                "Tutorial allowed a back-row dispatch via another selection mode");
            Set(game, "booster", Enum.Parse(boosterType, "None"));
            Set(game, "tutorialOpenedAt", Time.unscaledTime - 5f);
            var now = Time.unscaledTime;
            Call(game, "SendBlock", lane, 0);
            Check(!(bool)Get(game, "tutorialOpen") && PlayerPrefs.GetInt(key) == 1, "Valid front-row click did not complete tutorial");
            Check(column.Count == initialCount - 1, "Tutorial click did not remove actual pending aircraft");
            var trips = (IList)Get(game, "workerTrips");
            Check(trips.Count > 0, "Tutorial click did not launch a real aircraft");
            Check((float)Get(trips[0], "TransferStart") < now + .1f,
                "Tutorial pause incorrectly delayed newly launched aircraft by its whole duration");
            Call(game, "PrepareTutorial");
            Check(!(bool)Get(game, "tutorialOpen"), "Completed first-flight tutorial reopened");
            var restarted = host.AddComponent<PantryGameplay>(); Call(restarted, "OpenLevel", 1);
            Check(!(bool)Get(restarted, "FirstFlightTutorialActive"), "Restart forgot first successful click");
            PlayerPrefs.DeleteKey(key); Set(restarted, "practice", true); Call(restarted, "OpenLevel", 1);
            Check(!(bool)Get(restarted, "FirstFlightTutorialActive"), "Practice required campaign first-flight tutorial");
            Debug.Log("FIRST_FLIGHT_CHECK PASS: " + assertions + " assertions; required front-row dispatch, no skip, real aircraft timing and persistence.");
        }
        catch (Exception error) { code = 1; Debug.LogError("FIRST_FLIGHT_CHECK FAIL: " + error); }
        finally
        {
            if (saved.HasValue) PlayerPrefs.SetInt(key, saved.Value); else PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save(); UnityEngine.Object.DestroyImmediate(host);
        }
        EditorApplication.Exit(code);
    }
}
