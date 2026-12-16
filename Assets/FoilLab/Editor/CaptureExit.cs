// CaptureExit.cs — how a capture or shot tool ends. A real -batchmode run quits Unity with the code (the caller waits on the
// process); an editor the user or an agent has open is never closed: the capture leaves Play mode and logs that it is done, so
// whoever started it (a menu click, an MCP execute-method call) can keep working in the same editor.
using UnityEditor;
using UnityEngine;

namespace FoilLab.EditorTools
{
    public static class CaptureExit
    {
        public static void Done(string who, int code)
        {
            if (Application.isBatchMode) { EditorApplication.Exit(code); return; }
            if (code == 0) Debug.Log(who + ": done (editor left open)");
            else Debug.LogError(who + ": finished with code " + code + " (editor left open)");
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
        }
    }
}
