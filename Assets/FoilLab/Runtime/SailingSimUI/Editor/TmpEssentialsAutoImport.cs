// TmpEssentialsAutoImport.cs - TextMeshPro refuses to render (and pops a blocking importer window) until its
// "Essential Resources" are in the project. Import them silently the first time the editor loads this module.
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SailingSim.UI.EditorTools
{
    [InitializeOnLoad]
    static class TmpEssentialsAutoImport
    {
        static TmpEssentialsAutoImport()
        {
            EditorApplication.delayCall += Run;
        }

        static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (AssetDatabase.IsValidFolder("Assets/TextMesh Pro")) return;
            var pkg = Path.GetFullPath("Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage");
            if (!File.Exists(pkg)) return;
            Debug.Log("[SailingSim UI] Importing TMP Essential Resources (one time).");
            AssetDatabase.ImportPackage(pkg, false);
        }
    }
}
