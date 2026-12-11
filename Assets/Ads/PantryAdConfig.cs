using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Firebase;
using Firebase.RemoteConfig;
using Newtonsoft.Json.Linq;
using UnityEngine;

internal sealed class PantryAdConfig
{
    private readonly Dictionary<string, object> defaults = new Dictionary<string, object>();
    private readonly Dictionary<string, object> remote = new Dictionary<string, object>();

    internal PantryAdConfig()
    {
        var template = Resources.Load<TextAsset>("AdMobRemoteConfig");
        if (template == null)
            return;

        foreach (var entry in (JObject)JObject.Parse(template.text)["parameters"])
        {
            var parameter = entry.Value;
            var value = (string)parameter["defaultValue"]["value"] ?? "";
#if UNITY_IOS
            value = (string)parameter["conditionalValues"]?["iOS"]?["value"] ?? value;
#endif
            switch ((string)parameter["valueType"])
            {
                case "BOOLEAN": defaults.Add(entry.Key, bool.Parse(value)); break;
                case "NUMBER": defaults.Add(entry.Key, long.Parse(value, CultureInfo.InvariantCulture)); break;
                default: defaults.Add(entry.Key, value); break;
            }
        }
    }

    private object Value(string key)
    {
        key = "ads_" + key;
        return remote.TryGetValue(key, out var value) || defaults.TryGetValue(key, out value) ? value : null;
    }

    internal bool Flag(string key) => Value(key) is bool enabled && enabled;
    internal int Number(string key) => Value(key) is long number ? (int)Math.Min(int.MaxValue, Math.Max(0, number)) : 0;
    internal string Unit(string key) => (Value(key) as string)?.Trim() ?? "";
    internal bool AdMob(string format) => Number(format + "_type") == 1;

    internal async Task LoadAsync(Action changed)
    {
        try
        {
            if (await FirebaseApp.CheckAndFixDependenciesAsync() != DependencyStatus.Available)
                return;
            var config = FirebaseRemoteConfig.DefaultInstance;
            Read(config, changed);
            await config.FetchAsync(TimeSpan.FromMinutes(15));
            await config.ActivateAsync();
            Read(config, changed);
        }
        catch (Exception error)
        {
            Debug.LogWarning("AdMob Remote Config: " + error.Message);
        }
    }

    private void Read(FirebaseRemoteConfig config, Action changed)
    {
        bool updated = false;
        foreach (var entry in defaults)
        {
            var field = config.GetValue(entry.Key);
            if (field.Source != ValueSource.RemoteValue)
            {
                updated |= remote.Remove(entry.Key);
                continue;
            }

            object value;
            if (entry.Value is bool)
            {
                if (!bool.TryParse(field.StringValue, out var flag)) continue;
                value = flag;
            }
            else if (entry.Value is long)
            {
                if (!long.TryParse(field.StringValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)) continue;
                value = number;
            }
            else
                value = field.StringValue;
            if (!Equals(Value(entry.Key.Substring(4)), value))
                updated = true;
            remote[entry.Key] = value;
        }
        if (updated)
            changed();
    }
}
