using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Trace.Core;
using UnityEditor;
using UnityEngine;

namespace Trace.EditorTools
{
    /// <summary>
    /// Analytics for TRACE. Collects every session file the game has saved, builds a self-contained
    /// HTML dashboard (charts, filters, session timeline) plus CSV exports, and opens the dashboard
    /// in the default browser, outside the Unity Editor.
    /// Menu: TRACE > Analytics > ...
    /// </summary>
    public static class TraceAnalyticsMenu
    {
        const string TemplatePath = "Assets/TRACE/Editor/TRACE_DashboardTemplate.html";
        const string DataToken = "/*__TRACE_DATA__*/[]/*__END__*/";
        const string DateToken = "/*__GENERATED__*/";

        static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        static string OutputDir => Path.Combine(ProjectRoot, "Analytics");
        /// <summary>Extra session files (for example copied from another computer) are read from here too.</summary>
        static string ImportDir => Path.Combine(OutputDir, "Sessions");
        static string SessionDir => Application.persistentDataPath;

        [MenuItem("TRACE/Analytics/Open Dashboard", priority = 40)]
        public static void OpenDashboard()
        {
            string path = BuildDashboard(out int count);
            if (path == null) return;
            Debug.Log($"[TRACE] Analytics dashboard built from {count} sessions: {path}");
            Application.OpenURL(new Uri(path).AbsoluteUri);
        }

        [MenuItem("TRACE/Analytics/Show Session Files", priority = 41)]
        static void ShowSessionFiles() => EditorUtility.RevealInFinder(SessionDir);

        [MenuItem("TRACE/Analytics/Archive Current Sessions", priority = 42)]
        static void ArchiveSessions()
        {
            var files = SessionFiles(SessionDir).ToList();
            if (files.Count == 0) { EditorUtility.DisplayDialog("TRACE", "There are no session files to archive.", "OK"); return; }
            if (!EditorUtility.DisplayDialog("TRACE",
                    $"Move {files.Count} session files into an archive folder so the dashboard starts empty?\n\nNothing is deleted.", "Archive", "Cancel"))
                return;
            Archive(files);
        }

        static void Archive(List<string> files)
        {
            string dir = Path.Combine(SessionDir, "archive", DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            Directory.CreateDirectory(dir);
            foreach (var f in files) File.Move(f, Path.Combine(dir, Path.GetFileName(f)));
            Debug.Log($"[TRACE] Archived {files.Count} session files to {dir}");
        }

        /// <summary>Plays every hypothetical persona through the case in Play mode, then opens the dashboard.</summary>
        [MenuItem("TRACE/Analytics/Run Persona Simulation", priority = 60)]
        static void RunPersonas()
        {
            if (EditorApplication.isPlaying) { EditorUtility.DisplayDialog("TRACE", "Stop Play mode first.", "OK"); return; }
            var files = SessionFiles(SessionDir).ToList();
            if (files.Count > 0)
            {
                int choice = EditorUtility.DisplayDialogComplex("TRACE – persona simulation",
                    $"There are {files.Count} existing session files. Archive them first, so the dashboard shows only the persona sessions? Nothing is deleted.",
                    "Archive and run", "Cancel", "Keep them and run");
                if (choice == 1) return;
                if (choice == 0) Archive(files);
            }
            if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/TRACE/Scenes/CrimeScene.unity");
            SessionState.SetBool(Trace.Testing.PersonaSimulation.FlagKey, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        static void WatchForPersonaRunEnd()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool("TRACE_PERSONA_OPEN_DASHBOARD", false))
                {
                    SessionState.SetBool("TRACE_PERSONA_OPEN_DASHBOARD", false);
                    EditorApplication.delayCall += OpenDashboard;
                }
            };
        }

        static IEnumerable<string> SessionFiles(string dir) =>
            Directory.Exists(dir) ? Directory.GetFiles(dir, "trace_session_*.json", SearchOption.TopDirectoryOnly) : Enumerable.Empty<string>();

        /// <summary>Builds Analytics/TRACE_Dashboard.html and the CSV files. Returns the dashboard path.</summary>
        public static string BuildDashboard(out int count)
        {
            count = 0;
            var template = AssetDatabase.LoadAssetAtPath<TextAsset>(TemplatePath);
            if (template == null || !template.text.Contains(DataToken))
            {
                EditorUtility.DisplayDialog("TRACE", $"Dashboard template not found at {TemplatePath}.", "OK");
                return null;
            }

            var raw = new List<string>();
            var sessions = new List<ProcedureSession>();
            foreach (var file in SessionFiles(SessionDir).Concat(SessionFiles(ImportDir)))
            {
                try
                {
                    string json = File.ReadAllText(file);
                    var s = JsonUtility.FromJson<ProcedureSession>(json);
                    if (s == null || string.IsNullOrEmpty(s.sessionId) || s.events == null) continue;
                    if (sessions.Any(x => x.sessionId == s.sessionId)) continue;   // same file in both folders
                    raw.Add(json);
                    sessions.Add(s);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[TRACE] Skipped unreadable session file {file}: {ex.Message}");
                }
            }
            count = sessions.Count;

            Directory.CreateDirectory(OutputDir);
            string data = "[" + string.Join(",\n", raw) + "]";
            data = data.Replace("</", "<\\/");   // never close the script tag early
            string html = template.text.Replace(DataToken, data)
                                       .Replace(DateToken, DateTime.Now.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture));
            string htmlPath = Path.Combine(OutputDir, "TRACE_Dashboard.html");
            File.WriteAllText(htmlPath, html, new UTF8Encoding(false));

            WriteCsv(sessions);
            return htmlPath;
        }

        static string Csv(string s) => s == null ? "" : (s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s);
        static string F(float f) => f.ToString("0.###", CultureInfo.InvariantCulture);

        static void WriteCsv(List<ProcedureSession> sessions)
        {
            var sb = new StringBuilder();
            sb.AppendLine("sessionId,player,simulated,mode,startedAt,submitted,durationSeconds,correctActions,mistakes,accuracy,evidenceRecovered,score,grade");
            foreach (var s in sessions)
                sb.AppendLine(string.Join(",", Csv(s.sessionId), Csv(s.player), s.simulated ? "1" : "0", Csv(s.mode), Csv(s.startedAt), s.submitted ? "1" : "0",
                    F(s.durationSeconds), s.correctActions, s.mistakes, F(s.accuracy), F(s.evidenceRecovered), F(s.score), Csv(s.grade)));
            File.WriteAllText(Path.Combine(OutputDir, "trace_sessions.csv"), sb.ToString(), new UTF8Encoding(false));

            sb.Clear();
            sb.AppendLine("sessionId,player,mode,time,action,evidenceId,correct,mistake,value,note");
            foreach (var s in sessions)
                foreach (var e in s.events)
                    sb.AppendLine(string.Join(",", Csv(s.sessionId), Csv(s.player), Csv(s.mode), F(e.time), Csv(e.action), Csv(e.evidenceId),
                        e.correct ? "1" : "0", Csv(e.mistake), e.value >= 0 ? F(e.value) : "", Csv(e.note)));
            File.WriteAllText(Path.Combine(OutputDir, "trace_events.csv"), sb.ToString(), new UTF8Encoding(false));
        }
    }
}
