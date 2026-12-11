#if UNITY_ANDROID
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor.Android;

internal sealed class PantryVibrationManifest : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 0;

    public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
    {
        var path = Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml");
        var document = XDocument.Load(path);
        XNamespace android = "http://schemas.android.com/apk/res/android";
        const string vibration = "android.permission.VIBRATE";
        if (document.Root.Elements("uses-permission").Any(entry => (string)entry.Attribute(android + "name") == vibration))
            return;

        document.Root.AddFirst(new XElement("uses-permission", new XAttribute(android + "name", vibration)));
        document.Save(path);
    }
}
#endif
