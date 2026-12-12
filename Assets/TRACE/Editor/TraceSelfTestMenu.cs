using UnityEditor;
using UnityEditor.SceneManagement;

namespace Trace.EditorTools
{
    /// <summary>
    /// Menu: TRACE > Run Automated Tests. Opens the crime scene, enters Play mode and runs
    /// Trace.Testing.TraceSelfTest, which plays the procedure through and writes
    /// TestResults/TRACE_SelfTest.txt. Play mode stops by itself when the run is finished.
    /// </summary>
    public static class TraceSelfTestMenu
    {
        const string ScenePath = "Assets/TRACE/Scenes/CrimeScene.unity";

        [MenuItem("TRACE/Run Automated Tests", priority = 20)]
        static void Run()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("TRACE", "Stop Play mode first, then run the tests again.", "OK");
                return;
            }
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetBool(Trace.Testing.TraceSelfTest.FlagKey, true);
            EditorApplication.EnterPlaymode();
        }
    }
}
