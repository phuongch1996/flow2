using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

// Inspect the player DLL before stripping/packaging, so accidental test UI fails the build.
public sealed class PantrySubmitBuildChecks : IPostBuildPlayerScriptDLLs
{
    private static readonly string[] TestMembers =
    {
        "showHomeTestTools", "homeTestToolsOpen", "DrawHomeTestTools", "DrawTestToolsPanel", "AutoWinTestLevel",
        "levelPickerOpen", "levelEntry", "levelEntryInvalid", "DrawLevelPicker", "DrawLevelEntry",
        "DrawLevelRange", "SelectHomeMode", "get_HomeLevelLimit", "get_HomeInputStyle",
        "DrawClearDataConfirmation", "ClearLocalData", "clearDataConfirmationOpen", "clearingLocalData",
        "DrawReferenceRules", "DrawReferenceNumbers", "showNumbers", "referenceScroll", "FormatRule"
    };

    private static readonly string[] IOSRatingMembers =
    {
        "ratingPromptOpen", "TryOpenRatingPrompt", "DrawRatingPrompt", "OpenRatingPage"
    };

    public int callbackOrder => 0;

    public void OnPostBuildPlayerScriptDLLs(BuildReport report)
    {
        var target = report.summary.platform;
        if (target != BuildTarget.Android && target != BuildTarget.iOS)
            return;
        var assemblies = report.GetFiles().Where(file =>
            string.Equals(Path.GetFileName(file.path), "Assembly-CSharp.dll", StringComparison.Ordinal))
            .Select(file => file.path).Distinct().ToArray();
        if (assemblies.Length == 0)
            throw new BuildFailedException("Submit UI check could not locate the compiled Assembly-CSharp.dll.");
        foreach (var assembly in assemblies)
            ValidateAssembly(assembly, target);
    }

    public static void ValidateAssembly(string path, BuildTarget target)
    {
        if (target != BuildTarget.Android && target != BuildTarget.iOS)
            return;
        try
        {
            var names = ReadMemberNames(path);
            var forbidden = target == BuildTarget.iOS ? TestMembers.Concat(IOSRatingMembers) : TestMembers;
            var leaked = forbidden.Where(names.Contains).ToArray();
            if (leaked.Length != 0)
                throw new BuildFailedException(target + " player contains test UI: " + string.Join(", ", leaked));
        }
        catch (BuildFailedException)
        {
            throw;
        }
        catch (Exception error)
        {
            throw new BuildFailedException("Submit UI check could not inspect " + path + ": " + error.GetBaseException().Message);
        }
    }

    // Use the Cecil bundled with Unity to read metadata without loading the player DLL.
    // Reflection avoids adding a project/package dependency for this Editor-only check.
    private static HashSet<string> ReadMemberNames(string path)
    {
        var cecil = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly =>
            assembly.GetType("Mono.Cecil.AssemblyDefinition", false) != null);
        if (cecil == null)
        {
            var editorDirectory = Path.GetDirectoryName(typeof(EditorApplication).Assembly.Location);
            var locations = new[]
            {
                Path.Combine(editorDirectory, "Unity.Cecil.dll"),
                Path.Combine(editorDirectory, "..", "Unity.Cecil.dll"),
                Path.Combine(EditorApplication.applicationContentsPath, "Resources", "Scripting", "Managed", "Unity.Cecil.dll"),
                Path.Combine(EditorApplication.applicationContentsPath, "Managed", "Unity.Cecil.dll")
            };
            var bundledPath = locations.FirstOrDefault(File.Exists);
            if (bundledPath == null)
                throw new FileNotFoundException("Unity's bundled Cecil metadata reader was not found.");
            cecil = Assembly.LoadFrom(bundledPath);
        }
        var assemblyType = cecil.GetType("Mono.Cecil.AssemblyDefinition", true);
        var read = assemblyType.GetMethod("ReadAssembly", new[] { typeof(string) });
        var definition = read.Invoke(null, new object[] { path });
        try
        {
            var module = assemblyType.GetProperty("MainModule").GetValue(definition);
            var names = new HashSet<string>(StringComparer.Ordinal);
            void AddTypes(IEnumerable types)
            {
                foreach (var type in types)
                {
                    var metadataType = type.GetType();
                    foreach (var collection in new[] { "Fields", "Methods" })
                        foreach (var member in (IEnumerable)metadataType.GetProperty(collection).GetValue(type))
                            names.Add((string)member.GetType().GetProperty("Name").GetValue(member));
                    AddTypes((IEnumerable)metadataType.GetProperty("NestedTypes").GetValue(type));
                }
            }
            AddTypes((IEnumerable)module.GetType().GetProperty("Types").GetValue(module));
            if (names.Count == 0)
                throw new InvalidDataException("No player fields or methods found.");
            return names;
        }
        finally
        {
            (definition as IDisposable)?.Dispose();
        }
    }
}
